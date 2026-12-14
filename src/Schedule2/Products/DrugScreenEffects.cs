using System;
using S1API.Entities;
using S1API.Input;
using S1API.Logging;
using Schedule2.Config;
using Schedule2.Core.Effects;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;
using Schedule2.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Products
{
    // Only local consumption enters this adapter. Keep one owner so
    // an earlier product expiring cannot remove a later product's camera or scene.
    internal static class DrugScreenEffects
    {
        private static readonly Log Logger = new("Schedule2.Effects");
        private static readonly TripSelector Trips = new(new System.Random());
        private static string? _product;
        private static bool? _firstWasFallback;
        private static LeanPose? _pose;
        private static EffectPlan _plan;
        private static Transform? _owner, _friend;
        private static GameObject? _root;
        private static CharacterController? _controller;
        private static EffectArt? _art;
        private static EffectStage? _stage;
        private static EffectOverlay? _overlay;
        private static float _age, _lookupAt, _friendship;
        private static Camera? _movedCamera;
        private static Quaternion _originalRotation, _effectRotation;
        private static float _originalFov, _effectFov;
        private static bool _rotated, _zoomed;

        internal static void PlayBatch(string productId, BatchComposition batch, bool guestFallback = false)
        {
            if (EffectPlan.FromBatch(batch) is { } plan)
                Play(productId, plan, OpioidCatalog.TryGetBatch(batch.Primary, out _, out _) ? batch.Cuts : 0, guestFallback);
            else if (_plan.IsHybrid) Reset();
        }

        internal static void Play(string productId, EffectPlan plan, int cuts = 0, bool guestFallback = false)
        {
            try
            {
                // A local ConsumeProduct and S1API's replicated effect callback can
                // arrive in either order. Don't roll a second trip or restart its timer.
                if (_stage != null && _owner != null && Player.Local?.Transform == _owner &&
                    EffectUse.TryPair(_product, ref _firstWasFallback, productId, guestFallback)) return;
                Reset();
                if (plan.Strength <= 0 || Player.Local is not { } player || player.IsDead || player.IsUnconscious) return;
                _owner = player.Transform;
                _product = productId;
                _firstWasFallback = guestFallback;
                plan = Trips.Draw(plan);
                _plan = plan;
                if (plan.Activity.Kind == EffectKind.FentLean) _pose = LeanPose.ForPlayer(player);
                _root = new GameObject("Schedule 2 " + plan.Activity.Name);
                _root.SetActive(false);
                _art = new EffectArt(_root.transform);
                _stage = new EffectStage(plan, _owner, _root, _art);
                _overlay = new EffectOverlay(_root.transform, plan, cuts);
                Logger.Msg($"Started {plan.Activity.Name} for {plan.Seconds}s" +
                           (plan.Accent == null ? "." : $" with {plan.Accent.Name}."));
            }
            catch (Exception ex)
            {
                ClinicUI.ReportFailure("Starting " + plan.Activity.Name, ex);
                Reset();
            }
        }

        internal static void Clear(string productId)
        {
            if (string.Equals(productId, _product, StringComparison.OrdinalIgnoreCase)) Reset();
        }

        internal static void ClearOtherHybrid(string productId)
        {
            if (_plan.IsHybrid && !string.Equals(productId, _product, StringComparison.OrdinalIgnoreCase)) Reset();
        }

        internal static void Reset()
        {
            RestoreCamera();
            _product = null;
            _firstWasFallback = null;
            _pose = null;
            _owner = _friend = null;
            _controller = null;
            _age = _lookupAt = _friendship = 0;
            if (_root != null) _root.SetActive(false);
            _stage?.Dispose();
            _overlay?.Dispose();
            _art?.Dispose();
            if (_root != null) Object.Destroy(_root);
            _root = null;
            _stage = null;
            _overlay = null;
            _art = null;
            _plan = default;
        }

        internal static void LateUpdate()
        {
            if (_stage == null) return;
            try
            {
                float dt = Time.deltaTime;
                _age += dt;
                if (_age >= _plan.Seconds || _root == null || _owner == null || Player.Local is not { } player ||
                    player.Transform != _owner || player.IsDead || player.IsUnconscious || player.IsSleeping)
                {
                    Reset();
                    return;
                }
                var camera = dt <= 0 || dt > .3f || Cursor.lockState != CursorLockMode.Locked
                    ? null : Camera.main;
                if (camera == null || Controls.IsTyping || player.IsInVehicle || player.IsSkating || player.IsRagdolled ||
                    player.IsArrested || player.IsTased)
                {
                    if (_root.activeSelf)
                    {
                        _root.SetActive(false);
                        _stage.Suspend();
                        _friend = null;
                        _lookupAt = 0;
                    }
                    return;
                }

                var view = camera.transform;
                var kind = _plan.Activity.Kind;
                if (_controller == null && (_plan.Main.IsOpioid ||
                    kind is EffectKind.MoonBoots or EffectKind.SnowGlobe or EffectKind.ShadowTag))
                {
                    var movement = GameBridge.NativeSingleton("ScheduleOne.PlayerScripts.PlayerMovement");
                    _controller = (movement == null ? null : GameBridge.GetMember(movement, "Controller") as CharacterController)
                                  ?? _owner.GetComponentInChildren<CharacterController>();
                }
                var feet = _owner.position;
                bool controlled = _controller != null && _controller.enabled && _controller.gameObject.activeInHierarchy;
                if (controlled) feet.y = _controller!.bounds.min.y;
                bool grounded = controlled ? _controller!.isGrounded : kind == EffectKind.ShadowTag;
                bool jump = (_plan.IsHybrid || kind == EffectKind.DanceFloor || kind == EffectKind.Hearts ||
                            (kind == EffectKind.MoonBoots && controlled)) && Controls.GetButtonDown(ButtonCode.Jump);
                int missing = kind == EffectKind.Relief ? Mathf.FloorToInt(player.MaxHealth - player.CurrentHealth) : 0;
                if (kind == EffectKind.Hearts && _age >= _lookupAt)
                {
                    _lookupAt = _age + .17f;
                    _friend = _stage.PersonInSight(view, out _friendship);
                }
                if (!_root.activeSelf) _root.SetActive(true);
                bool reduced = ModConfig.ReduceEffectMotion;
                bool busy = (kind is EffectKind.HeavyLids or EffectKind.FentLean) &&
                            (player.Crouched || Controls.GetButton(ButtonCode.PrimaryClick) ||
                             Controls.GetButton(ButtonCode.SecondaryClick));
                _stage.Step(view, feet, _age, dt, grounded, jump, missing,
                    reduced, ModConfig.EffectSound, _friend, _friendship, busy);

                if (_stage.Lift > 0 && controlled)
                {
                    var flags = _controller!.Move(Vector3.up * _stage.Lift);
                    if ((flags & CollisionFlags.Above) != 0) _stage.HitCeiling();
                }
                if (_stage.Recovery > 0) player.Heal(_stage.Recovery);
                _overlay!.Draw(_age, _stage, reduced);
                if (!reduced)
                {
                    _pose?.Apply(view, _stage.Response.Lean);
                    ApplyCamera(camera, view, kind, _stage);
                }
            }
            catch (Exception ex)
            {
                ClinicUI.ReportFailure("Updating " + _plan.Activity.Name, ex);
                Reset();
            }
        }

        // Only undo the fields we actually wrote, and only while the game has left
        // those values in place. Never fight the game's own camera or zoom.
        internal static void RestoreCamera()
        {
            _pose?.Restore();
            if (_movedCamera is not { } camera) return;
            _movedCamera = null;
            if (camera == null) return;
            if (_rotated)
            {
                var transform = camera.transform;
                if (Mathf.Abs(Quaternion.Dot(transform.localRotation, _effectRotation)) > .999999f)
                    transform.localRotation = _originalRotation;
            }
            if (_zoomed && Mathf.Approximately(camera.fieldOfView, _effectFov)) camera.fieldOfView = _originalFov;
        }

        private static void ApplyCamera(Camera camera, Transform view, EffectKind kind, EffectStage stage)
        {
            float t = _age;
            // Limit the nod when already looking down. Never cross the vertical
            // or change the player's stored yaw and pitch.
            float pitch = stage.Response.Pitch;
            if (pitch > 0)
            {
                float downward = Mathf.Asin(Mathf.Clamp(-view.forward.y, -1, 1)) * Mathf.Rad2Deg;
                pitch = Mathf.Min(pitch, Mathf.Max(0, 85 - downward));
            }
            float roll = stage.Response.Tilt, fov = 0;
            switch (kind)
            {
                case EffectKind.Bubbles: roll += _plan.Level(t) * (.62f * Mathf.Sin(t * .82f)); break;
                case EffectKind.AlleyCats: roll += _plan.Level(t) * (.84f * Mathf.Sin(t * .62f)); break;
                case EffectKind.DanceFloor: roll += _plan.Level(t) * (.64f * Mathf.Sin(t * Mathf.PI)); break;
                case EffectKind.Bloom:
                    float amount = _plan.Level(t);
                    roll += amount * (1.35f * Mathf.Sin(t * .49f));
                    fov = 1.65f * amount * Mathf.Sin(t * .86f);
                    break;
                case EffectKind.MoonBoots: fov = 2.6f * (stage.Pulse * _plan.WorldLevel(t)); break;
                case EffectKind.SnowGlobe: fov = -.83f * _plan.Level(t) * Mathf.Sin(t * 1.05f); break;
                case EffectKind.ShadowTag:
                    fov = -1.4f * _plan.Level(t) - 1.2f * (stage.Pulse * _plan.WorldLevel(t));
                    break;
                case EffectKind.Hearts: fov = 1.13f * _plan.Level(t) * Mathf.Sin(t * .7f); break;
            }
            if (pitch < .005f && Mathf.Abs(roll) < .005f && Mathf.Abs(fov) < .005f) return;
            _movedCamera = camera;
            _rotated = roll != 0 || pitch != 0;
            if (_rotated)
            {
                _originalRotation = view.localRotation;
                _effectRotation = _originalRotation * Quaternion.Euler(pitch, 0, roll);
                view.localRotation = _effectRotation;
            }
            _zoomed = false;
            if (fov != 0)
            {
                _originalFov = camera.fieldOfView;
                _effectFov = _originalFov + fov;
                _zoomed = _effectFov > 20 && _effectFov < 125;
                if (_zoomed) camera.fieldOfView = _effectFov;
            }
        }
    }
}
