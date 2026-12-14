using System;
using System.Collections.Generic;
using System.Linq;
using S1API.Entities;
using S1API.Entities.NPCs.PoliceOfficers;
using S1API.GameTime;
using S1API.Items;
using S1API.Logging;
using Schedule2.Core.Market;
using Schedule2.Core.Performance;
using Schedule2.Logistics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Market
{
    public sealed class PatrolShift : ISchedule2Module
    {
        private static readonly Func<NPC?>[] Roster =
        {
            NPC.Get<OfficerBailey>, NPC.Get<OfficerCooper>, NPC.Get<OfficerGreen>,
            NPC.Get<OfficerHoward>, NPC.Get<OfficerJackson>, NPC.Get<OfficerLee>,
            NPC.Get<OfficerLopez>, NPC.Get<OfficerMurphy>, NPC.Get<OfficerOakley>
        };
        private static readonly string[] StandardItems = { "m1911", "revolver" };
        private static readonly Log Logger = new("Schedule2.Patrol");
        private static readonly Dictionary<int, GameObject> Props = new();
        private static readonly (NPC? Wrapper, Behaviour? Native, float ResolveAt)[] Officers =
            new (NPC?, Behaviour?, float)[Roster.Length];
        internal static int OfficerCount => Roster.Length;
        private static GameObject? _model;
        private static Material[]? _paint;
        private static bool _running, _warned;
        public int Order => 32;
        public void Initialize() { }
        public void OnPreLoad() => Stop();
        public void OnPreSceneChange() => Stop();

        public void OnLoadComplete()
        {
            Stop();
            _running = true;
            TimeManager.OnTick += Tick;
        }

        internal static void Stop()
        {
            if (!_running) return;
            _running = false;
            TimeManager.OnTick = (TimeManager.OnTick - Tick) ?? delegate { };
            foreach (var prop in Props.Values) if (prop != null) Object.Destroy(prop);
            Props.Clear();
            Array.Clear(Officers, 0, Officers.Length);
            if (_model != null) Object.Destroy(_model);
            if (_paint != null) foreach (var material in _paint) if (material != null) Object.Destroy(material);
            _model = null;
            _paint = null;
            _warned = false;
        }

        // The guest and the game tick share one lookup. A missing ID would otherwise
        // make S1API inspect every NPC's data and search every built-in wrapper type.
        internal static NPC? ResolveOfficer(int index, float now, out Behaviour? native)
        {
            ref var entry = ref Officers[index];
            native = entry.Native;
            if (now < entry.ResolveAt && (entry.Wrapper == null || native != null)) return entry.Wrapper;

            // Retry a destroyed object immediately. Stagger subsequent retries, including
            // failed constructors, while inactive live objects can wake at any time.
            entry = (null, null, now + 5f + index * .15f);
            native = null;
            var wrapper = Roster[index]();
            if (wrapper == null) return null;
            native = GameBridge.GetMember(wrapper, "S1NPC") as Behaviour;
            if (native == null)
            {
                // Get<T> can still return the first wrapper while it is being retired.
                foreach (var replacement in NPC.All)
                {
                    if (replacement == null || replacement.GetType() != wrapper.GetType() ||
                        GameBridge.GetMember(replacement, "S1NPC") is not Behaviour live || live == null) continue;
                    native = live;
                    wrapper = replacement;
                    break;
                }
                if (native == null) return null;
            }
            entry.Wrapper = wrapper;
            entry.Native = native;
            return wrapper;
        }

        private static void Tick()
        {
            using var timing = FrameTiming.Measure(FrameArea.Patrol);
            if (!_running || Player.Local == null || TimeManager.SleepInProgress || TimeManager.IsEndOfDay) return;
            int day = TimeManager.ElapsedDays;
            float now = Time.unscaledTime;
            var hands = new Transform?[Roster.Length];
            for (int i = 0; i < Roster.Length; i++)
            {
                try
                {
                    var officer = ResolveOfficer(i, now, out _);
                    if (officer == null) continue;
                    if (GameBridge.IsHost) Refresh(officer, day, i);
                    if (!officer.IsVisible || !officer.IsConscious || officer.IsInBuilding || officer.IsInVehicle ||
                        officer.IsPanicking || !officer.Transform.gameObject.activeInHierarchy) continue;
                    hands[i] = FreeHand(officer);
                }
                catch (Exception error) { Warn(error); }
            }
            try
            {
                int[] selected = PatrolRotation.OnFoot(day, hands.Select(h => h != null).ToArray());
                foreach (int key in Props.Keys.ToArray())
                {
                    if (selected.Contains(key) && Props[key] != null && Props[key].transform.parent == hands[key]) continue;
                    if (Props[key] != null) Object.Destroy(Props[key]);
                    Props.Remove(key);
                }
                foreach (int i in selected)
                {
                    if (Props.ContainsKey(i)) continue;
                    if (_model == null) _model = MakeProp();
                    var prop = Object.Instantiate(_model, hands[i], false);
                    Props[i] = prop;
                    prop.SetActive(true);
                }
            }
            catch (Exception error) { Warn(error); }
        }

        private static void Warn(Exception error)
        {
            if (!_warned) Logger.Warning($"Patrol refresh unavailable: {error.GetBaseException().Message}");
            _warned = true;
        }

        private static void Refresh(NPC npc, int day, int index)
        {
            if (MarketSaveData.PatrolShift is not { } ledger || !PatrolRotation.Due(day, npc.ID, ledger) ||
                DispatchNative.DealerInventory(npc) is not { } inventory) return;
            var slots = DispatchNative.Members(inventory, "ItemSlots").ToArray();
            if (slots.Length == 0) return;
            // Mark a stocked officer as checked too, so a missing item stays
            // missing until tomorrow even if the host reloads this save.
            foreach (var slot in slots)
            {
                if (GameBridge.GetMember(slot, "ItemInstance") is { } item &&
                    StandardItems.Contains(DispatchNative.ReadString(item, "ID"), StringComparer.OrdinalIgnoreCase))
                {
                    ledger[npc.ID] = day;
                    return;
                }
            }
            for (int attempt = 0; attempt < StandardItems.Length; attempt++)
            {
                string id = StandardItems[(day + index + attempt) % StandardItems.Length];
                if (ItemManager.GetDefinition(id) == null) continue;
                if (npc.Inventory.CanItemFit(id) && npc.Inventory.TryInsert(id, 1, true))
                    ledger[npc.ID] = day;
                return;
            }
        }

        // Resolve the same animated anchor that the native avatar uses. Yield to
        // every real equipped object, including phones and dialogue animations.
        private static Transform? FreeHand(NPC officer)
        {
            if (GameBridge.GetMember(officer, "S1NPC") is not { } native ||
                GameBridge.GetMember(native, "Avatar") is not { } avatar ||
                GameBridge.GetMember(avatar, "Animation") is not { } rig ||
                GameBridge.GetMember(rig, "RightHandContainer") is not Transform hand || hand == null) return null;
            var anchor = GameBridge.GetMember(rig, "RightHandAlignmentPoint") as Transform;
            for (int i = 0; i < hand.childCount; i++)
            {
                var child = hand.GetChild(i);
                if (child == anchor || !child.gameObject.activeSelf ||
                    child.name.StartsWith("S2 Patrol", StringComparison.Ordinal)) continue;
                if (GameBridge.ComponentsInHierarchy<Renderer>(child).Any(r => r.enabled)) return null;
            }
            return anchor != null ? anchor : hand;
        }

        // A stylised, non-interactive uniform prop. No AI, colliders or gameplay scripts.
        private static GameObject MakeProp()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ??
                throw new InvalidOperationException("No patrol prop shader.");
            var colours = new Color32[] { new(30, 39, 58, 255), new(58, 83, 118, 255),
                new(230, 184, 67, 255), new(168, 192, 204, 255) };
            var paints = _paint = colours.Select(tint => new Material(shader) { color = tint }).ToArray();
            var root = new GameObject("S2 Patrol • District");
            root.SetActive(false);
            root.transform.localRotation = Quaternion.Euler(36, -13, 0);
            Block("Navy", 0, 0, .048f, .06f, .073f, .108f, .45f);
            Block("Blue", 1, 0, .058f, .24f, .084f, .088f, .23f);
            Block("Tail", 0, 0, .03f, -.24f, .062f, .079f, .18f, -9);
            Block("Tip", 0, 0, .06f, .415f, .047f, .048f, .13f);
            Block("Inset", 0, 0, -.043f, .12f, .054f, .136f, .075f, -12);
            Block("Inlay", 1, 0, -.021f, -.022f, .05f, .11f, .05f, 14);
            Block("Trim", 3, 0, .105f, .035f, .044f, .017f, .135f);
            foreach (float z in new[] { .265f, .295f }) Block("Stripe", 2, 0, .058f, z, .086f, .09f, .013f);
            Block("Badge", 2, 0, .047f, -.065f, .076f, .036f, .036f, 45);
            return root;

            void Block(string name, int swatch, float x, float y, float z, float w, float h, float d, float tilt = 0)
            {
                var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                piece.name = name;
                piece.transform.SetParent(root.transform, false);
                piece.transform.localPosition = new Vector3(x, y, z);
                piece.transform.localScale = new Vector3(w, h, d);
                piece.transform.localRotation = Quaternion.Euler(tilt, 0, 0);
                piece.GetComponent<Renderer>().sharedMaterial = paints[swatch];
                if (piece.GetComponent<Collider>() is { } collider)
                {
                    collider.enabled = false;
                    Object.Destroy(collider);
                }
            }
        }
    }
}
