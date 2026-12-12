using System;
using S1API.Entities;
using S1API.Input;
using S1API.Logging;
using Schedule2.Core.Arcade;
using UnityEngine;

namespace Schedule2.Arcade
{
    public sealed class ArcadeModule : ISchedule2Module
    {
        private static readonly Log Logger = new Log("Schedule2.Arcade");
        private static ArcadeCycle _cycle = new();
        private static ArcadeWorld? _world;
        private static ArcadeView? _view;
        private static Component? _inventory, _controls;
        private static bool _loaded, _reported;
        private static float _inspectAt, _stockAt;
        private static int _stockAttempts;

        public int Order => 12;
        public void Initialize() { }
        public void OnPreLoad() => ArcadeCatalog.Register();
        public void OnLoadComplete()
        {
            ArcadeCatalog.Register();
            _loaded = true;
            // Register on guests for shared storage. Only the host can buy and use these.
            // The server and Oscar's shop can finish initialising after the load callback.
            _stockAt = 0;
            _stockAttempts = 10;
            if (GameBridge.IsHost) StockWhenReady();
        }

        public void OnPreSceneChange() => Stop();

        private static void StockWhenReady()
        {
            if (_stockAttempts == 0 || Time.unscaledTime < _stockAt) return;
            _stockAt = Time.unscaledTime + 1;
            --_stockAttempts;
            try
            {
                if (ArcadeCatalog.TryStock()) _stockAttempts = 0;
                else if (_stockAttempts == 0) Logger.Warning("Could not stock both arcade items at Oscar's store.");
            }
            catch (Exception ex)
            {
                if (_stockAttempts == 0) Logger.Warning($"Oscar's store unavailable: {ex.GetBaseException().Message}");
            }
        }

        internal static void Tick()
        {
            if (!_loaded) return;
            try
            {
                if (GameBridge.IsHost) UpdateHost();
                else if (_world != null) Clear();
            }
            catch (Exception ex)
            {
                if (!_reported) Logger.Warning($"Arcade update failed: {ex.GetBaseException()}");
                _reported = true;
                Clear();
                _inspectAt = Time.unscaledTime + 1f;
            }
        }

        private static void UpdateHost()
        {
            StockWhenReady();
            // Remain entirely idle between inventory polls when neither item is held.
            float dt = Time.deltaTime;
            if (_world != null && (_view != null || _world.Busy))
            {
                if (Player.Local is not { } owner || !_world.OwnedBy(owner.Transform)) Clear();
                else if (_world.Busy) _world.Step(dt);
            }
            if (_view == null && Time.unscaledTime < _inspectAt) return;
            _inspectAt = Time.unscaledTime + .05f;
            if (_inventory == null)
                _inventory = GameBridge.NativeSingleton("ScheduleOne.PlayerScripts.PlayerInventory") as Component;
            Component? active = _inventory == null ? null : GameBridge.GetMember(_inventory, "Equippable") as Component;
            var kind = ArcadeItem.None;
            if (active != null && active.gameObject.activeInHierarchy)
            {
                static string? Id(object? item) => item == null ? null : GameBridge.GetMember(item, "ID") as string;
                var id = Id(GameBridge.GetMember(_inventory!, "EquippedItem")) ?? Id(GameBridge.GetMember(active, "itemInstance"));
                kind = ArcadeCatalog.Resolve(id);
            }

            if (_view != null && (_view.Equip != active || kind == ArcadeItem.None))
            {
                _view.Release();
                _view = null;
                _cycle.Step(ArcadeItem.None, Time.time, false, false, false);
            }
            if (kind == ArcadeItem.None || active == null || Player.Local is not { } player) return;
            if (_view == null)
            {
                if (_world != null && !_world.OwnedBy(player.Transform)) Clear();
                var art = active.transform.Find(ArcadeArt.HeldName);
                if (art == null)
                {
                    if (!_reported) Logger.Warning("Equipped arcade item has no visual child.");
                    _reported = true;
                    return;
                }
                _world ??= new ArcadeWorld(player.Transform);
                _view = new ArcadeView(active, art, _world.Fx.Art, kind);
                Logger.Msg($"Equipped {kind} on {LayerMask.LayerToName(art.gameObject.layer)}.");
            }

            if (_controls == null) _controls = GameBridge.NativeSingleton("ScheduleOne.PlayerScripts.PlayerCamera") as Component;
            var camera = Camera.main;
            bool enabled = dt > 0 && camera != null && _controls != null && _inventory != null &&
                !Controls.IsTyping && Cursor.lockState == CursorLockMode.Locked &&
                !player.IsDead && !player.IsUnconscious && !player.IsInVehicle && !player.IsTased &&
                !player.IsArrested && !player.IsSleeping && !player.IsRagdolled &&
                GameBridge.GetMember(_inventory, "HotbarEnabled") is not false &&
                GameBridge.GetMember(_inventory, "EquippingEnabled") is not false &&
                GameBridge.GetMember(_controls, "CanLook") is not false &&
                GameBridge.GetMember(_controls, "activeUIElementCount") is not (> 0);
            float now = Time.time;
            bool tap = _cycle.Step(kind, now, enabled, enabled && Controls.GetButtonDown(ButtonCode.PrimaryClick),
                enabled && Controls.GetButton(ButtonCode.PrimaryClick));
            if (tap) _world!.Play(kind, camera!.transform, _view.Tip);
            _view.Pose(dt, _cycle.Charge(kind, now), _cycle.Recovering(kind, now), tap);
        }

        private static void Clear()
        {
            _view?.Release();
            _view = null;
            _world?.Dispose();
            _world = null;
            ArcadeAudio.Clear();
            _inventory = _controls = null;
            _cycle = new ArcadeCycle();
        }

        internal static void Stop()
        {
            if (!_loaded && _world == null) return;
            _loaded = _reported = false;
            _stockAttempts = 0;
            _inspectAt = 0;
            Clear();
        }
    }
}
