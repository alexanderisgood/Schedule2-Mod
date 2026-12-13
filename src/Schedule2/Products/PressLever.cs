using System;
using System.Reflection;
using S1API.Entities;
using S1API.Input;
using Schedule2.Core.Lab;
using Schedule2.Logistics;
using Schedule2.UI;
using UnityEngine;

namespace Schedule2.Products
{
    internal sealed partial class PressLever
    {
        private static PressLever? _current;
        private readonly PressStroke _stroke = new(Time.unscaledTime);
        private readonly Vector3 _origin;
        private readonly Func<bool> _stillValid;
        private readonly Action<bool> _onComplete;
        private readonly GameObject _root = new("Schedule 2 press lever");
        private Action? _removeExit;
        private bool _cancel;

        private PressLever(Vector3 origin, Func<bool> stillValid, Action<bool> onComplete)
        {
            _origin = origin;
            _stillValid = stillValid;
            _onComplete = onComplete;
        }

        internal static bool Active => _current != null;

        internal static bool Start(string productName, Func<bool> stillValid, Action<bool> onComplete)
        {
            if (Active) return false;
            try
            {
                if (Player.Local is not { } player || !CanOperate(player) || !stillValid()) return false;
                var lever = new PressLever(player.Position, stillValid, onComplete);
                _current = lever;
                lever.Build(productName);
                lever.Draw();
                lever.ListenForExit();
                return true;
            }
            catch (Exception error)
            {
                Reset();
                ClinicUI.ReportFailure("Showing the press lever", error);
                return false;
            }
        }

        private static bool CanOperate(Player player) => Application.isFocused && Time.timeScale > 0 &&
            Cursor.lockState == CursorLockMode.Locked && !Controls.IsTyping && !player.IsDead &&
            !player.IsUnconscious && !player.IsArrested && !player.IsTased && !player.IsRagdolled &&
            !player.IsSleeping && !player.IsReadyToSleep && !player.IsInVehicle && !player.IsSkating;

        internal static void Tick()
        {
            if (_current is not { } lever) return;
            try
            {
                // If this update precedes GameInput, leave its listener in place
                // through this frame so Escape closes just the press.
                if (!lever._cancel && (Controls.GetButtonDown(ButtonCode.Escape) ||
                    Controls.GetButtonDown(ButtonCode.Back)))
                {
                    lever._cancel = true;
                    if (lever._removeExit != null) return;
                }
                bool valid = !lever._cancel && lever._root != null && lever._root.activeInHierarchy &&
                    Player.Local is { } player && CanOperate(player) &&
                    (player.Position - lever._origin).sqrMagnitude <= 1.5f * 1.5f && lever._stillValid();
                if (_current != lever) return;
                var result = lever._stroke.Step(Time.unscaledTime, valid && Controls.GetButtonDown(ButtonCode.Interact),
                    valid && Controls.GetButton(ButtonCode.Interact), valid);
                if (lever._stroke.Phase == PressPhase.Cancelled || result.HasValue)
                {
                    Reset();
                    if (result is bool precise) lever._onComplete(precise);
                }
                else lever.Draw();
            }
            catch (Exception error)
            {
                if (_current == lever) Reset();
                ClinicUI.ReportFailure("Operating the press lever", error);
            }
        }

        internal static void Reset()
        {
            if (_current is not { } lever) return;
            _current = null;
            try { lever._removeExit?.Invoke(); }
            catch (Exception error) { ClinicUI.ReportFailure("Removing the press exit listener", error); }
            if (lever._root == null) return;
            lever._root.SetActive(false);
            UnityEngine.Object.Destroy(lever._root);
        }

        // GameInput has no public S1API wrapper for its native exit queue.
        // Keep the binding optional so the regular Back/Escape check still works.
        private void ListenForExit()
        {
            try
            {
                var input = GameBridge.GetGameType("ScheduleOne.GameInput");
                var action = GameBridge.GetGameType("ScheduleOne.ExitAction");
                var listener = input?.GetNestedType("ExitDelegate", BindingFlags.Public | BindingFlags.NonPublic);
                if (input == null || action == null || listener == null ||
                    input.GetMethod("RegisterExitListener", new[] { listener, typeof(int) }) is not { } add ||
                    input.GetMethod("DeregisterExitListener", new[] { listener }) is not { } remove) return;
                var method = typeof(PressLever).GetMethod(nameof(Exit), BindingFlags.NonPublic | BindingFlags.Instance)!
                    .MakeGenericMethod(action);
                object? callback;
                if (typeof(Delegate).IsAssignableFrom(listener)) callback = method.CreateDelegate(listener, this);
                else
                {
                    var managed = typeof(Action<>).MakeGenericType(action);
                    callback = listener.GetMethod("op_Implicit", new[] { managed })?.Invoke(null,
                        new object[] { method.CreateDelegate(managed, this) });
                }
                if (callback == null) return;
                add.Invoke(null, new[] { callback, 2 });
                _removeExit = () => remove.Invoke(null, new[] { callback });
            }
            catch (Exception error) { ClinicUI.ReportFailure("Binding the press exit listener", error); }
        }

        private void Exit<T>(T action) where T : class
        {
            if (_current != this || action == null) return;
            try
            {
                if (GameBridge.GetMember(action, "Used") is true ||
                    GameBridge.GetMember(action, "Type")?.ToString() is { } type && type != "Primary") return;
                _cancel = true;
                DispatchNative.SetMember(action, "Used", true);
            }
            catch (Exception error) { ClinicUI.ReportFailure("Closing the press lever", error); }
        }
    }
}
