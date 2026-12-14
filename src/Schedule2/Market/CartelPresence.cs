using System;
using S1API.Cartel;
using S1API.Entities;
using S1API.GameTime;
using S1API.Logging;
using S1API.Map;
using Schedule2.Clinic;
using Schedule2.Core.Market;
using Schedule2.Core.Performance;
using UnityEngine;
using UnityEngine.AI;

namespace Schedule2.Market
{
    public sealed class CartelPresence : ISchedule2Module
    {
        private static readonly Log Logger = new("Schedule2.Cartel");
        private static readonly Region[] Districts =
        {
            Region.Northtown, Region.Westville, Region.Downtown, Region.Docks, Region.Uptown, Region.Suburbia
        };
        private static CartelCircuit _raul = new(Districts.Length, false);
        private static CartelCircuit _tomas = new(Districts.Length, true);
        private static int _nextCheck, _players, _resendAt;
        private static bool _running, _warned;

        public int Order => 31;
        public void Initialize() { }
        public void OnPreLoad() => Stop();
        public void OnPreSceneChange() => Stop();

        public void OnLoadComplete()
        {
            Stop();
            if (!GameBridge.IsHost) return;
            _raul = new CartelCircuit(Districts.Length, false);
            _tomas = new CartelCircuit(Districts.Length, true);
            _players = _nextCheck = 0;
            _resendAt = -1;
            _warned = false;
            _running = true;
            TimeManager.OnTick += Tick;
            Tick();
        }

        internal static void Stop()
        {
            if (!_running) return;
            TimeManager.OnTick = (TimeManager.OnTick - Tick) ?? delegate { };
            _running = false;
        }

        private static void Tick()
        {
            using var timing = FrameTiming.Measure(FrameArea.Cartel);
            try
            {
                if (!_running || !GameBridge.IsHost || Player.Local == null) return;
                int now = ClinicModule.Now;
                if (now < _nextCheck || TimeManager.SleepInProgress || TimeManager.IsEndOfDay) return;
                _nextCheck = now + 4;

                // S1API reapplies physical visibility just after spawning a client wrapper.
                // Reassert the story gate once the joining player has had a tick to spawn.
                int players = Player.All.Count;
                if (players > _players) _resendAt = now + 4;
                _players = players;
                bool resend = _resendAt >= 0 && now >= _resendAt;
                if (resend) _resendAt = -1;

                // Native hostility and scripted encounters stay entirely with the game.
                var status = Cartel.Instance?.Status;
                bool active = status is CartelStatus.Truced or CartelStatus.Hostile;
                UpdateWalker(ClinicContacts.Spawned<RaulSoto>(), _raul, now, active, resend);
                UpdateWalker(ClinicContacts.Spawned<TomasVega>(), _tomas, now, active, resend);
            }
            catch (Exception error)
            {
                if (!_warned) Logger.Warning($"Cartel walk delayed: {error.GetBaseException().Message}");
                _warned = true;
            }
        }

        private static void UpdateWalker(NPC? npc, CartelCircuit circuit, int now, bool active, bool resend)
        {
            if (npc == null) return;
            if (!active)
            {
                if (!resend && !npc.IsVisible) return;
                if (!npc.Dialogue.IsDialogueInProgress)
                    RivalMarket.SetVisible(npc, false, resend);
                return;
            }
            // A visible walker between departures has no work. A hidden one
            // still needs the story gate checked even while its route is paused.
            bool due = circuit.Due(now);
            if (!due && npc.IsVisible) return;
            if (!npc.IsConscious || npc.IsInBuilding || npc.IsInVehicle || npc.IsPanicking ||
                npc.IsUnsettled || npc.Dialogue.IsDialogueInProgress) return;
            RivalMarket.SetVisible(npc, true);
            if (!due || GameBridge.GetMember(npc, "S1NPC") is not { } native ||
                GameBridge.GetMember(native, "Behaviour") is not { } behaviour) return;

            // S1API's fallback schedule has priority -1. Yield to every native response above it,
            // including a stationary NPC in combat, and never replace a walk already in progress.
            if (GameBridge.GetMember(behaviour, "activeBehaviour") is { } current &&
                GameBridge.GetMember(current, "Priority") is not -1) return;
            var movement = npc.Movement;
            if (movement.IsMoving) return;
            circuit.Depart(now, (district, lap) => Walk(movement, Districts[district], lap));
        }

        private static bool Walk(NPCMovement movement, Region district, int lap)
        {
            var names = RivalMarket.StopsIn(district);
            for (int offset = 0; offset < names.Length; ++offset)
            {
                var stand = DeliveryLocation.GetByName(names[(lap + offset) % names.Length])?.CustomerStandPoint;
                if (stand == null) continue;
                // Use the landmark for orientation only. Leave the actual delivery spot clear.
                Vector3 side = stand.right * (lap % 2 == 0 ? 3.5f : -3.5f);
                if (!NavMesh.SamplePosition(stand.position + side, out var hit, 1.25f, NavMesh.AllAreas) ||
                    (movement.FootPosition - hit.position).sqrMagnitude < 16f) continue;
                if (!movement.CanGetTo(hit.position)) return false;
                movement.SetDestination(hit.position);
                return true;
            }
            return false;
        }
    }
}
