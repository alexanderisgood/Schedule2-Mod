using System;
using System.Linq;
using S1API.Interaction;
using S1API.Logging;
using Schedule2.Core.Logistics;
using Schedule2.Logistics;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using static Schedule2.Properties.BunkerGarage;

namespace Schedule2.Properties
{
    internal sealed class LandingFinishes
    {
        internal readonly Material Steel, Dark, Yellow, Lamp, Paper;
        internal readonly Material[] Stripe;
        internal readonly Action<Object> Remember;

        internal LandingFinishes(Material? concrete, Action<Object> remember)
        {
            Remember = remember;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? concrete?.shader ?? Shader.Find("Standard");
            Material Paint(string name, byte r, byte g, byte b)
            {
                var material = new Material(shader) { name = name, color = new Color32(r, g, b, 255) };
                remember(material);
                if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", .20f);
                return material;
            }
            Dark = Paint("Graphite", 30, 42, 45);
            Steel = Paint("Enamel", 77, 97, 100);
            Yellow = Paint("Safety yellow", 252, 181, 38);
            Paper = Paint("Ivory", 237, 227, 196);
            Lamp = Paint("Save indicator", 110, 252, 156);
            Lamp.EnableKeyword("_EMISSION");
            SetLampColor(Lamp, Lamp.color);
            Stripe = new[] { Paint("Receiving teal", 33, 135, 139), Paint("Lab ochre", 216, 139, 32),
                Paint("Stores red", 182, 55, 46) };
        }
    }

    internal sealed class BunkerSavePoints : IDisposable
    {
        private static readonly Log Logger = new("Schedule2.BunkerSave");
        private readonly Transform[] _terminals = new Transform[3];
        private readonly Text?[] _labels = new Text?[3];
        private readonly InteractionPrompt?[] _prompts = new InteractionPrompt?[3];
        private bool _owned, _attached, _failed;
        private float _nextUse;

        internal BunkerSavePoints(BunkerSite site, Transform root, int wing, LandingFinishes finish)
        {
            var wall = Child(root, "Landing save stations", site.Basement, site.Facing);
            var trim = new Details();
            for (int i = 0; i < 3; i++)
            {
                var p = new Vector3(wing * 1.91f, FreightTrip.Deck(i + 1) + 1.43f, 11.23f);
                var terminal = _terminals[i] = Child(wall, $"B{i + 1} save station", p);
                BunkerLift.AddCollision(terminal, Vector3.zero, new Vector3(.53f, .79f, .25f));
                void Plate(Material material, float x, float y, float z, float width, float height, float depth) =>
                    trim.Block(material, p + new Vector3(x, y, z), new Vector3(width, height, depth));
                Plate(finish.Dark, 0, 0, .07f, .53f, .79f, .10f);
                Plate(finish.Steel, 0, 0, -.029f, .48f, .73f, .16f);
                Plate(finish.Stripe[i], 0, .326f, -.115f, .48f, .065f, .02f);
                Plate(finish.Dark, 0, .09f, -.115f, .422f, .356f, .025f);
                // An illuminated disk, metal shutter and ruled label in the recess.
                Plate(finish.Lamp, 0, .164f, -.132f, .152f, .145f, .01f);
                Plate(finish.Dark, -.009f, .214f, -.139f, .092f, .05f, .008f);
                Plate(finish.Lamp, .012f, .214f, -.145f, .018f, .032f, .006f);
                Plate(finish.Dark, 0, .126f, -.139f, .11f, .062f, .008f);
                for (int line = 0; line < 2; line++)
                    Plate(finish.Paper, 0, .117f + .02f * line, -.145f, .074f, .007f, .005f);
                Plate(finish.Dark, 0, -.168f, -.118f, .38f, .093f, .042f);
                Plate(finish.Yellow, 0, -.169f, -.148f, .30f, .05f, .051f);
                for (int vent = -3; vent <= 3; vent++)
                    Plate(finish.Dark, vent * .045f, -.287f, -.115f, .02f, .046f, .015f);
                _labels[i] = Lettering(terminal, "Save prompt", new Vector3(0f, -.017f, -.114f),
                    Quaternion.identity, new Vector2(.385f, .127f), "SAVE");
            }
            trim.Install(finish.Remember, wall, "Stamped save consoles");
        }

        internal void Refresh(bool owned)
        {
            _owned = owned;
            if (!owned || _failed) return;
            if (!_attached)
            {
                _attached = true;
                try
                {
                    for (int index = 0; index < 3; index++) Attach(index);
                }
                catch (Exception error)
                {
                    Failed(error);
                    return;
                }
            }
            var manager = GameBridge.NativeSingleton("ScheduleOne.Persistence.SaveManager");
            string state = manager != null && GameBridge.GetMember(manager, "IsSaving") is true ? "SAVING" : "SAVE";
            foreach (var label in _labels)
                if (label != null && label.text != state) label.text = state;
        }

        private void Attach(int index)
        {
            var terminal = _terminals[index];
            var obj = terminal.gameObject;
            var prompt = _prompts[index] = InteractionPrompt.CreateBuilder(obj)
                .WithDisplayLocation(Child(terminal, "Save marker", new Vector3(0, .52f, -.14f)))
                .WithRange(2.45f).WithPriority(9).WithoutAngleLimit().WithMessage("Save game").Build();
            if (!GameBridge.IsHost)
            {
                prompt.SetMessage("Only the host can save").SetState(InteractionPromptState.Label);
                return;
            }

            // Wire once before Awake, just like a scene-authored SavePoint. The
            // native component owns eligibility, cooldown, feedback and persistence.
            var type = GameBridge.GetGameType("ScheduleOne.Persistence.SavePoint") ??
                throw new MissingMemberException("SavePoint");
            var native = GameBridge.GetNativeComponent(obj, "ScheduleOne.Interaction.InteractableObject") ??
                throw new MissingMemberException("InteractableObject");
            var add = typeof(GameObject).GetMethods().Single(m => m.Name == "AddComponent" &&
                m.IsGenericMethodDefinition && m.GetParameters().Length == 0).MakeGenericMethod(type);
            obj.SetActive(false);
            var point = add.Invoke(obj, null)!;
            if (!DispatchNative.SetMember(point, "IntObj", native) ||
                !DispatchNative.SetMember(point, "onSaveStart", new UnityEvent()) ||
                !DispatchNative.SetMember(point, "onSaveComplete", new UnityEvent()))
                throw new MissingMemberException("SavePoint bindings");
            var hover = DispatchNative.Method(point, "Hovered", 0) ?? throw new MissingMethodException("Hovered");
            var check = DispatchNative.Method(point, "CanSave", 1);
            var interact = DispatchNative.Method(point, "Interacted", 0) ?? throw new MissingMethodException("Interacted");
            obj.SetActive(true);
            void Invoke(bool pressed)
            {
                if (!_owned || !GameBridge.IsHost || _failed) return;
                try
                {
                    if (!pressed) { hover.Invoke(point, null); return; }
                    if (Time.unscaledTime < _nextUse || check?.Invoke(point, new object?[] { null }) is false) return;
                    _nextUse = Time.unscaledTime + .75f;
                    Inventory.BackpackModule.Snapshot();
                    interact.Invoke(point, null);
                }
                catch (Exception error) { Failed(error); }
            }
            prompt.Hovered += () => Invoke(false);
            prompt.InteractionStarted += () => Invoke(true);
        }

        private void Failed(Exception error)
        {
            _failed = true;
            Logger.Warning("Bunker save point unavailable. " + error.GetBaseException().Message);
            foreach (var prompt in _prompts)
                prompt?.SetMessage("Save point unavailable").SetState(InteractionPromptState.Invalid);
        }

        public void Dispose()
        {
            foreach (var prompt in _prompts) prompt?.Dispose();
        }
    }
}
