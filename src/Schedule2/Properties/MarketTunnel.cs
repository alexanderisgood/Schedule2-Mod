using System;
using S1API.Entities;
using S1API.Entities.NPCs;
using S1API.Interaction;
using S1API.Leveling;
using S1API.Logging;
using Schedule2.Core.Logistics;
using Schedule2.Logistics;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;
using static Schedule2.Properties.BunkerGarage;
using static Schedule2.Properties.BunkerLift;
using Object = UnityEngine.Object;

namespace Schedule2.Properties
{
    // A walkable B3 passage with paired hatches. No changes to the warehouse's
    // native floor mesh or shop objects. Each interaction moves only its local rider.
    internal sealed class MarketTunnel : IDisposable
    {
        private static readonly Log Logger = new("Schedule2.MarketTunnel");
        private const float End = MarketPassage.Length;
        private readonly Transform _passage, _ladder, _hatch;
        private readonly Light[] _lights = new Light[3];
        private readonly Text? _status;
        private InteractionPrompt? _out, _back;
        private bool _owned, _located, _warned;
        private float _retry, _nextTrip, _blocked;
        internal float X { get; }
        internal bool Visiting { get; private set; }

        internal MarketTunnel(BunkerSite site, Transform root, int wing, LandingFinishes f, Material? concrete,
            bool besideGarage)
        {
            X = wing * BunkerLayout.FreightX;
            var entrance = new Vector3(X, 0, BunkerGarageSite.BunkerWall);
            // Retain the B3 doorway. Run along the outside of the bunker so
            // neither the passage nor its ladder can intersect a parking bay.
            var start = besideGarage ? entrance + new Vector3(-wing * MarketPassage.HalfWidth, 0,
                GarageLayout.MarketOffset) : entrance;
            _passage = Child(root, "Market service passage", site.At(start),
                site.Facing * Quaternion.Euler(0, besideGarage ? wing * 90f : 0f, 0));
            _hatch = Child(root, "Warehouse return hatch", Vector3.zero);
            _hatch.gameObject.SetActive(false);
            try
            {
                BuildPassage(f, concrete ?? f.Steel, besideGarage ? wing : 0);
                _ladder = Child(_passage, "Warehouse ladder", new Vector3(0, 1.17f, End - .21f));
                AddCollision(_ladder, Vector3.zero, new Vector3(.94f, 2.34f, .18f));
                _status = Sign(_passage, "Market access", new Vector3(0, 2.39f, End - .31f),
                    Quaternion.identity, new Vector2(1.94f, .29f), "MARKET   /   24H", f.Dark);
                BuildHatch(f);
            }
            catch { Dispose(); throw; }
        }

        private void BuildPassage(LandingFinishes f, Material concrete, int turn)
        {
            const float w = MarketPassage.HalfWidth, h = MarketPassage.Height;
            var trim = new Details();
            // Slab starts inside the original threshold, never above the existing floor.
            Box(_passage, "Walkway", new Vector3(0, -.11f, End / 2), new Vector3(w * 2 + .4f, .22f, End + .26f), concrete);
            Box(_passage, "Soffit", new Vector3(0, h + .10f, End / 2), new Vector3(w * 2 + .4f, .2f, End + .26f), concrete);
            Box(_passage, "Headwall", new Vector3(0, h / 2, End + .08f), new Vector3(w * 2 + .4f, h, .16f), concrete);
            var entry = turn == 0 ? _passage : Child(_passage, "B3 market doorway",
                new Vector3(turn * GarageLayout.MarketOffset, 0, w), Quaternion.Euler(0, -turn * 90f, 0));
            if (turn != 0)
            {
                Box(_passage, "End wall", new Vector3(0, h / 2, -.095f), new Vector3(w * 2 + .4f, h, .19f), concrete);
                float gap = GarageLayout.MarketOffset - w;
                Box(entry, "Threshold", new Vector3(0, -.11f, gap / 2), new Vector3(w * 2, .22f, gap + .24f), concrete);
                Box(entry, "Entry soffit", new Vector3(0, h + .10f, gap / 2), new Vector3(w * 2, .2f, gap + .24f), concrete);
                foreach (int side in new[] { -1, 1 })
                    Box(entry, "Door lining", new Vector3(side * (w + .09f), h / 2, gap / 2),
                        new Vector3(.18f, h, gap + .16f), concrete);
            }
            Sign(entry, "B3 entrance", new Vector3(0, 2.98f, -.18f), Quaternion.identity,
                new Vector2(2.36f, .43f), "MARKET   /   SHOPS", f.Dark);
            Sign(entry, "Bunker return", new Vector3(0, 2.30f, .30f), Quaternion.Euler(0, 180, 0),
                new Vector2(1.8f, .30f), "B3   /   BUNKER", f.Dark);
            foreach (int side in new[] { -1, 1 })
            {
                float cut = side == turn ? w * 2 : 0f;
                Box(_passage, "Lining", new Vector3(side * (w + .10f), h / 2, (End + cut) / 2 + .045f),
                    new Vector3(.20f, h, End - cut + .09f), concrete);
                trim.Block(f.Stripe[0], new Vector3(side * 1.205f, 1.02f, (End + cut) / 2),
                    new Vector3(.05f, .18f, End - cut));
                trim.Block(f.Yellow, new Vector3(side * .90f, .003f, End / 2), new Vector3(.054f, .006f, End));
                trim.Block(f.Steel, new Vector3(side * .98f, h - .14f, End / 2), new Vector3(.14f, .14f, End));
                trim.Block(f.Yellow, new Vector3(side * .40f, 1.27f, End - .21f), new Vector3(.074f, 2.54f, .085f));
                for (float z = .18f; z < End; z += 2.72f)
                {
                    if (z >= cut)
                    {
                        trim.Block(f.Dark, new Vector3(side * 1.17f, h / 2, z), new Vector3(.12f, h, .12f));
                        trim.Block(f.Lamp, new Vector3(side * 1.10f, .32f, z), new Vector3(.025f, .16f, .09f));
                    }
                    trim.Block(f.Dark, new Vector3(side * .55f, h - .055f, z), new Vector3(1.1f, .11f, .12f));
                    trim.Block(f.Paper, new Vector3(side * .155f, .005f, z + .70f),
                        new Vector3(.40f, .006f, .064f), Quaternion.Euler(0, side * 32, 0));
                }
            }
            for (int i = 0; i < 7; i++)
                trim.Block(f.Steel, new Vector3(0, .25f + i * .30f, End - .21f), new Vector3(.78f, .06f, .095f));
            for (int i = 0; i < _lights.Length; i++)
            {
                float z = 2.25f + i * 4.65f;
                trim.Block(f.Dark, new Vector3(0, h - .08f, z), new Vector3(1.45f, .15f, .34f));
                trim.Block(f.Paper, new Vector3(0, h - .165f, z), new Vector3(1.26f, .05f, .23f));
                var lamp = _lights[i] = AddLight(_passage, new Vector3(0, h - .37f, z), 5.6f, 2.4f);
                lamp.color = i == 2 ? new Color(.63f, 1f, .90f) : new Color(1f, .88f, .66f);
                lamp.enabled = false;
            }
            trim.Install(f.Remember, _passage, "Service steelwork");
        }

        private void BuildHatch(LandingFinishes f)
        {
            var trim = new Details();
            trim.Block(f.Dark, new Vector3(0, .012f, 0), new Vector3(1.12f, .024f, .98f));
            trim.Block(f.Steel, new Vector3(0, .027f, 0), new Vector3(1.02f, .012f, .88f));
            foreach (int side in new[] { -1, 1 })
            {
                trim.Block(f.Lamp, new Vector3(side * .52f, .035f, 0), new Vector3(.045f, .012f, .84f));
                for (int slot = -3; slot <= 3; slot++)
                    trim.Block(f.Dark, new Vector3(slot * .12f, .035f, side * .29f), new Vector3(.07f, .01f, .21f));
            }
            trim.Install(f.Remember, _hatch, "Return grate");
            Lettering(_hatch, "Return label", new Vector3(0, .034f, 0), Quaternion.Euler(90, 0, 0),
                new Vector2(.94f, .26f), "B3   BUNKER");
            AddCollision(_hatch, new Vector3(0, .022f, 0), new Vector3(1.12f, .044f, .98f));
        }

        internal bool Contains(Vector3 point)
        {
            var p = _passage.InverseTransformPoint(point);
            return MarketPassage.Contains(p.x, p.y, p.z);
        }

        private static bool Unlocked => LevelManager.Exists &&
            LevelManager.CurrentRank.GetRankIndex() >= new FullRank(Rank.Hoodlum, 5).GetRankIndex();

        private InteractionPrompt Prompt(Transform target, string name, bool returning) =>
            InteractionPrompt.CreateBuilder(target.gameObject).WithRange(2.7f).WithoutAngleLimit().WithPriority(8)
                .WithDisplayLocation(Child(target, name, returning ? Vector3.up * .45f : Vector3.back * .15f))
                .WithMessage(name).OnInteractionStarted(() => Use(returning)).Build();

        internal void Refresh(bool owned, Vector3 player)
        {
            _owned = owned;
            if (Visiting && !MarketPassage.ContinueVisit(Visiting, owned, (player - _hatch.position).sqrMagnitude))
                Visiting = false;
            bool nearby = (_passage.position - player).sqrMagnitude < 22f * 22f;
            foreach (var light in _lights)
                if (light.enabled != nearby) light.enabled = nearby;
            if (!owned)
            {
                if (_hatch.gameObject.activeSelf) _hatch.gameObject.SetActive(false);
                return;
            }
            try
            {
                _out ??= Prompt(_ladder, "Climb to the market", false);
                float now = Time.unscaledTime;
                if (!_located && now >= _retry)
                {
                    _retry = now + 8f;
                    _located = LocateHatch();
                }
                if (_located && !_hatch.gameObject.activeSelf) _hatch.gameObject.SetActive(true);
                if (_located) _back ??= Prompt(_hatch, "Return to B3 tunnel", true);
                if (!nearby) return;

                string? reason = !Unlocked ? "Requires Hoodlum V" :
                    !_located || _back == null ? "Waiting for warehouse" :
                    now < _blocked ? "Landing blocked" : null;
                SetPanel(_out, _status, reason ?? "MARKET   /   24H", reason ?? "Climb to the market",
                    reason == null ? Color.green : Color.yellow, reason == null);
            }
            catch (Exception error) { Warn(error); }
        }

        // Resolve the shared shop aisle from the two ground-floor vendors, never
        // from the player's own Docks Warehouse, a map marker or a single moving NPC.
        private bool LocateHatch()
        {
            if (NPC.Get<OscarHolland>() is not { } oscar || NPC.Get<StanCarney>() is not { } stan) return false;
            var a = oscar.Position;
            var b = stan.Position;
            var axis = Vector3.ProjectOnPlane(b - a, Vector3.up);
            if (axis.magnitude is < 1.5f or > 38f || Mathf.Abs(a.y - b.y) > 2f) return false;
            var middle = (a + b) * .5f;
            var across = Vector3.Cross(Vector3.up, axis.normalized);
            var forward = Vector3.ProjectOnPlane(oscar.Transform.forward + stan.Transform.forward, Vector3.up);
            if (Vector3.Dot(across, forward) < 0) across = -across;
            foreach (float offset in new[] { 2.8f, -2.8f, 1.6f, -1.6f, 0f, 4.2f, -4.2f })
                if (TryLanding(middle + across * offset, a, true)) return true;

            // A counter or partition can hide the other stall from the aisle.
            // Look for a customer-side floor in front of either vendor as well.
            foreach (float distance in new[] { 2.6f, 3.5f, 1.9f })
            {
                if (TryLanding(a + Vector3.ProjectOnPlane(oscar.Transform.forward, Vector3.up).normalized * distance, a, false) ||
                    TryLanding(b + Vector3.ProjectOnPlane(stan.Transform.forward, Vector3.up).normalized * distance, b, false))
                    return true;
            }
            return false;

            bool TryLanding(Vector3 sample, Vector3 vendor, bool shared)
            {
                if (NavMesh.SamplePosition(sample, out var nav, 1.42f, NavMesh.AllAreas) &&
                    Mathf.Abs(nav.position.y - middle.y) <= 1.12f && Place(nav.position)) return true;
                // Some versions omit the public aisle from the NPC navigation mesh.
                // Check the physical floor and standing room on those versions too.
                if (!Physics.Raycast(sample + Vector3.up * .35f, Vector3.down, out var hit, 1.55f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    Mathf.Abs(hit.point.y - middle.y) > 1.12f) return false;
                return Place(hit.point);

                bool Place(Vector3 point)
                {
                    if (!SafeFloor(point, out var floor)) return false;
                    var eye = floor + Vector3.up * 1.38f;
                    if (!ClearView(eye, vendor) || shared && !ClearView(eye, b)) return false;
                    var look = Vector3.ProjectOnPlane(vendor - floor, Vector3.up);
                    if (look.sqrMagnitude < 1.5f || (floor - a).sqrMagnitude < 1.5f ||
                        (floor - b).sqrMagnitude < 1.5f) return false;
                    _hatch.SetPositionAndRotation(floor, Quaternion.LookRotation(look));
                    return true;
                }
            }
        }

        private static bool ClearView(Vector3 from, Vector3 vendor)
        {
            var end = new Vector3(vendor.x, from.y, vendor.z);
            return !Physics.Linecast(from, Vector3.MoveTowards(end, from, .85f),
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        private static bool SafeFloor(Vector3 at, out Vector3 feet)
        {
            feet = default;
            if (!Physics.Raycast(at + Vector3.up * .38f, Vector3.down, out var hit, .69f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.normal.y < .94f) return false;
            feet = hit.point;
            return !Physics.CheckCapsule(feet + Vector3.up * .44f, feet + Vector3.up * 1.57f, .36f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        private void Use(bool returning)
        {
            try
            {
                if (Player.Local is not { } player || !player.IsLocal) return;
                bool onFoot = !player.IsInVehicle && !player.IsSkating && !player.IsSleeping &&
                    !player.IsDead && !player.IsUnconscious && !player.IsRagdolled && !player.IsArrested && !player.IsTased;
                var origin = returning ? _hatch : _ladder;
                float now = Time.unscaledTime;
                if (!MarketPassage.CanTravel(_owned, onFoot, returning, returning || Unlocked,
                    _located && _back != null, (player.Position - origin.position).sqrMagnitude, _nextTrip - now)) return;
                var target = returning ? _passage : _hatch;
                var facing = target.rotation * (returning ? Quaternion.Euler(0, 180, 0) : Quaternion.identity);
                foreach (float x in new[] { 0f, -.72f, .72f })
                {
                    var at = target.TransformPoint(new Vector3(x, 0, returning ? MarketPassage.ReturnDepth : 0));
                    if (!SafeFloor(at, out var ground)) continue;
                    _nextTrip = now + 1.25f;
                    if (!BunkerWorld.RecoverPlayer(ground + Vector3.up * .06f, facing))
                        throw new InvalidOperationException("Player movement unavailable");
                    Visiting = !returning;
                    // The zone normally polls once a game minute. Wake the shops
                    // on arrival without changing the clock or the quest unlock.
                    if (Visiting && GameBridge.NativeSingleton("ScheduleOne.Map.DarkMarket") is { } market &&
                        GameBridge.GetMember(market, "AccessZone") is { } zone &&
                        GameBridge.GetMember(zone, "IsOpen") is false)
                        DispatchNative.Method(zone, "SetIsOpen", 1)?.Invoke(zone, new object[] { true });
                    return;
                }
                _blocked = now + 2f;
            }
            catch (Exception error) { Warn(error); }
        }

        private void Warn(Exception error)
        {
            if (!_warned) Logger.Warning($"Market connection unavailable. {error.GetBaseException().Message}");
            _warned = true;
        }

        public void Dispose()
        {
            _out?.Dispose();
            _back?.Dispose();
            if (_hatch != null) Object.Destroy(_hatch.gameObject);
            if (_passage != null) Object.Destroy(_passage.gameObject);
        }
    }
}
