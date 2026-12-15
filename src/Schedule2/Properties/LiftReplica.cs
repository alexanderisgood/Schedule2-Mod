using S1API.Entities;
using Schedule2.Core.Logistics;
using UnityEngine;

namespace Schedule2.Properties
{
    internal sealed partial class BunkerVehicleLift
    {
        internal const char LiftChannel = 'V';
        private readonly float[] _open = { 0f, 0f };
        private LiftPose? _remote;
        private float _observedAt, _sendAt;
        private bool _published;

        // Only Dispatch drives the remote replica. The game's vehicle network
        // owns the van itself. No guest message can move a host platform.
        private void SendPose()
        {
            if (_reservation == null && !_published) return;
            if (!GameBridge.IsHost || Player.All.Count < 2) { _published = false; return; }
            bool active = Reserved;
            if (!active && !_published || active && _published && Time.unscaledTime < _sendAt) return;
            _published = active;
            _sendAt = Time.unscaledTime + (_motion == Motion.Idle ? .7f : .10f);
            CoopLink.Broadcast(LiftChannel, new LiftPose
            {
                Depth = Mathf.Clamp01(_deck.localPosition.y / Lower), Yaw = GarageLayout.Normalize(_yaw),
                Street = _open[0], Garage = _open[1], Reserved = active
            });
        }

        internal static void ReceivePose(int? peer, string message)
        {
            if (peer.HasValue || GameBridge.IsHost || message.Length > 180 ||
                BunkerProperty.Garage?.Lift is not { } lift || lift._motion != Motion.Idle ||
                CoopLink.Read<LiftPose>(message) is not { } pose || !pose.Valid()) return;
            lift._observedAt = Time.unscaledTime;
            lift._remote = pose;
        }

        private bool FollowHost()
        {
            if (_remote is not { } pose) return false;
            if (Time.unscaledTime - _observedAt > 3f)
            {
                // Lost the driver snapshot. Restore a complete, callable landing.
                _remote = null;
                _stop = _deck.localPosition.y < Lower * .5f ? 1 : 0;
                if (_stop == 0) RotateDeck(0f);
                MoveDeck(Height(_stop));
                SetGate(0, 1 - _stop);
                SetGate(1, _stop);
                return false;
            }
            float dt = Mathf.Clamp(Time.deltaTime, .001f, .10f);
            float angle = GarageLayout.ShortTurn(_yaw, pose.Yaw);
            if (_deck.localPosition.y == Lower && Mathf.Abs(angle) > .001f)
            {
                SetGate(1, 0f);
                float step = 85f * dt;
                RotateDeck(Mathf.Abs(angle) <= step ? pose.Yaw : _yaw + Mathf.Sign(angle) * step);
                return true;
            }
            float goal = Lower * pose.Depth;
            if (_deck.localPosition.y != goal)
            {
                SetGate(0, 0f);
                SetGate(1, 0f);
                // Catch up a late join before applying the landing angle.
                MoveDeck(Mathf.MoveTowards(_deck.localPosition.y, goal, 7f * dt));
                return true;
            }
            if (pose.Depth != 0f && pose.Depth != 1f) return true;
            _stop = pose.Depth == 1f ? 1 : 0;
            SetGate(0, pose.Street);
            SetGate(1, pose.Garage);
            if (!pose.Reserved) _remote = null;
            return true;
        }
    }
}
