using S1API.Entities;
using Schedule2.Core.Logistics;
using UnityEngine;

namespace Schedule2.Properties
{
    internal sealed partial class BunkerVehicleLift
    {
        internal const char LiftChannel = 'V';
        private readonly float[] _open = new float[Stops];
        private LiftPose? _remote;
        private float _observedAt, _sendAt;
        private bool _published;

        // The host also owns manual trips. Periodic idle snapshots place late
        // joiners at the correct landing without moving any networked vehicle.
        private void SendPose()
        {
            bool driver = Reserved;
            bool active = driver || _motion != Motion.Idle;
            if (_published == active && Time.unscaledTime < _sendAt) return;
            _published = active;
            _sendAt = Time.unscaledTime + (_motion != Motion.Idle ? .10f : driver ? .7f : 1.5f);
            if (Player.All.Count < 2) return;
            CoopLink.Broadcast(LiftChannel, new LiftPose
            {
                Depth = _motion == Motion.Moving ? LiftPose.Encode(_deck.localPosition.y, Height(1)) : _stop,
                Yaw = GarageLayout.Normalize(_yaw), Street = _open[0],
                Garage = _stop == 0 ? 0f : _open[_stop], Reserved = active, Driver = driver
            });
        }

        internal static void ReceivePose(int? peer, string message)
        {
            if (message.Length > 180 || BunkerProperty.Garage?.Lift is not { } lift) return;
            if (peer is int sender)
            {
                if (GameBridge.IsHost && CoopLink.PlayerFor(sender) is { IsLocal: false } player &&
                    CoopLink.Read<LiftPose.Button>(message) is { } button) lift.Request(player, button);
                return;
            }
            if (GameBridge.IsHost || CoopLink.Read<LiftPose>(message) is not { } pose || !pose.Valid()) return;
            lift._observedAt = Time.unscaledTime;
            // An unchanged idle heartbeat must not briefly disable the controls.
            lift._remote = !pose.Reserved && pose.Landing() == lift._stop && lift._open[lift._stop] == 1f &&
                lift._deck.localPosition.y == lift.Height(lift._stop) && lift._yaw == pose.Yaw ? null : pose;
        }

        private void ShutLandings()
        {
            for (int i = 0; i < Stops; i++) SetGate(i, 0f);
        }

        private void FollowHost()
        {
            if (_remote is not { } pose) return;
            if (Time.unscaledTime - _observedAt > 3f)
            {
                // Leave the local deck at a complete landing if traffic stops.
                ShutLandings();
                if (_yaw != 0f) RotateDeck(0f);
                _stop = Mathf.RoundToInt(LiftPose.Encode(_deck.localPosition.y, Height(1)));
                MoveDeck(Height(_stop));
                SetGate(_stop, 1f);
                _remote = null;
                return;
            }
            float dt = Mathf.Clamp(Time.deltaTime, .001f, .10f);
            int landing = pose.Landing();
            float goal = landing < 0 ? pose.Height(Height(1)) : Height(landing);
            // A late packet can span a complete trip between two rotated floors.
            // Straighten the old table before moving, then turn only the new one.
            if (_deck.localPosition.y != goal)
            {
                ShutLandings();
                if (_yaw != 0f) { FollowAngle(0f, dt); return; }
                MoveDeck(Mathf.MoveTowards(_deck.localPosition.y, goal, 7f * dt));
                return;
            }
            if (landing < 0) { ShutLandings(); return; }
            _stop = landing;
            if (_yaw != pose.Yaw)
            {
                ShutLandings();
                FollowAngle(pose.Yaw, dt);
                return;
            }
            for (int i = 0; i < Stops; i++)
                SetGate(i, i == 0 ? pose.Street : i == _stop ? pose.Garage : 0f);
            if (!pose.Reserved) _remote = null;
        }

        private void FollowAngle(float target, float dt)
        {
            float angle = GarageLayout.ShortTurn(_yaw, target);
            float step = 85f * dt;
            RotateDeck(Mathf.Abs(angle) <= step ? target : _yaw + Mathf.Sign(angle) * step);
        }
    }
}
