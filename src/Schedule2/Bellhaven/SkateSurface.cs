using UnityEngine;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    // One instance for the local mount. Never change the shared prefab,
    // simulator timestep or the collision mode of another player's board.
    internal sealed class SkateSurface
    {
        internal Rigidbody? Body;
        private bool _changed;

        // Avoid polling native network ownership in the mainland physics loop.
        internal bool NeedsStep => _changed || (Body != null && Body.position.x >= RoadStart);

        internal void Release()
        {
            Restore();
            Body = null;
        }

        private void Restore()
        {
            if (!_changed) return;
            _changed = false;
            if (Body != null && Body.collisionDetectionMode == CollisionDetectionMode.Continuous)
                Body.collisionDetectionMode = CollisionDetectionMode.Discrete;
        }

        internal void Step(MeshCollider? deck, bool owned)
        {
            var body = Body;
            if (!owned || body == null || deck == null || body.isKinematic)
            {
                Restore();
                return;
            }
            var p = body.position;
            bool road = OnRoad(p.x,p.z);
            if (!road && !Contains(p.x,p.z))
            {
                Restore();
                return;
            }
            if (!_changed && body.collisionDetectionMode == CollisionDetectionMode.Discrete)
            {
                body.collisionDetectionMode = CollisionDetectionMode.Continuous;
                _changed = true;
            }

            // A thin board can pass a one-sided triangle during a hard landing.
            // Probe only when below the highest possible surface here, and only
            // against this deck. Water, gaps between bridges and jumps stay free.
            float top = road ? RoadHeight(p.x)+.1f : Y+Ground(p.x-X,p.z-Z);
            if (p.y >= top || p.y < top-1.5f) return;
            var ray = new Ray(new Vector3(p.x,top+.3f,p.z),Vector3.down);
            if (!deck.Raycast(ray,out var hit,.65f) || hit.normal.y < .25f || p.y >= hit.point.y-.003f) return;
            p.y = hit.point.y+.085f;
            body.position = p;
            var v = body.velocity;
            if (v.y < 0) body.velocity = new Vector3(v.x,0,v.z);
        }
    }
}
