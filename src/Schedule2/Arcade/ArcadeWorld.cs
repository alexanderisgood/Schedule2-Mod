using System;
using System.Collections.Generic;
using System.Reflection;
using S1API.Entities;
using S1API.Logging;
using Schedule2.Core.Arcade;
using Schedule2.Logistics;
using UnityEngine;

namespace Schedule2.Arcade
{
    /// <summary>Scene-local effects. The game owns any resulting NPC health and panic state.</summary>
    internal sealed class ArcadeWorld : IDisposable
    {
        internal readonly ArcadeFx Fx = new();
        private const string PersonType = "ScheduleOne.NPCs.NPC";
        private const string CarType = "ScheduleOne.Vehicles.LandVehicle";
        private const float Range = 82f;
        private const float Travel = 31f;
        private readonly List<ActorFire> _actors = new();
        private readonly List<CarFire> _cars = new();
        private readonly HashSet<Component> _seen = new();
        private static readonly Log Logger = new Log("Schedule2.Arcade");
        private readonly HashSet<string> _reported = new();
        private Vector3 _origin, _heading, _visualOffset;
        private float _distance, _trail;
        private bool _inFlight;
        private readonly Transform _player;
        private static readonly MethodInfo? Overlap = typeof(Physics).GetMethod("OverlapSphere",
            new[] { typeof(Vector3), typeof(float), typeof(int), typeof(QueryTriggerInteraction) });
        private static readonly MethodInfo? Cast = typeof(Physics).GetMethod("RaycastAll",
            new[] { typeof(Vector3), typeof(Vector3), typeof(float), typeof(int), typeof(QueryTriggerInteraction) });

        internal ArcadeWorld(Transform player) => _player = player;
        internal bool OwnedBy(Transform owner) => _player != null && _player == owner;
        internal bool Busy => _inFlight || _actors.Count != 0 || _cars.Count != 0 || Fx.Active > 0;

        internal void Play(ArcadeItem kind, Transform eye, Vector3 tip)
        {
            if (!GameBridge.IsHost || _player == null) return;
            Vector3 start = eye.position;
            Vector3 forward = eye.forward;
            if (kind == ArcadeItem.Rpg)
            {
                _origin = start;
                _heading = forward;
                _visualOffset = tip - start;
                _distance = _trail = 0f;
                _inFlight = true;
                ArcadeAudio.Launch(start);
                return;
            }
            if (kind == ArcadeItem.Uzi) Tap(_player, start, forward, tip);
        }

        internal void Tap(Transform sender, Vector3 start, Vector3 forward, Vector3 tip)
        {
            if (!GameBridge.IsHost || sender == null) return;
            ArcadeAudio.Tap(start);
            bool solid = Trace(start, forward, Range, out var hit, sender: sender);
            if (!solid && hit.collider != null) return; // Incomplete query, no verified line of sight.
            var target = PlayerContact(sender, new Ray(start, forward), solid, ref hit);
            if (!solid && target == null)
            {
                Fx.Streak(tip, tip + forward * 7f);
                return;
            }

            Fx.Streak(tip, hit.point);
            Fx.Ricochet(hit.point, hit.normal);
            if (target != null)
            {
                // S1API dispatches the game's native player health event to observers.
                // The guest never applies a second local copy of the event.
                if (!target.IsDead && !target.IsUnconscious && !target.IsSleeping &&
                    GameBridge.GetMember(target, "S1Player") is { } native &&
                    GameBridge.GetMember(native, "Health") is { } health &&
                    GameBridge.GetMember(health, "CanTakeDamage") is not false &&
                    GameBridge.GetMember(health, "Invincible") is not true) target.Damage(13);
                return;
            }
            if (FindOwner(hit.collider.transform, out bool car) is not { } owner) return;
            if (car) MarkVehicle(owner, hit.point + hit.normal * .11f, false);
            else if (Health(owner) is { } health) Hurt(health, 13f);
        }

        // Remote player capsules can be triggers or on a separate layer. Query
        // just those colliders, stopping at the nearest solid surface. Interaction
        // triggers, visual bounds and players behind scenery are never targets.
        private static Player? PlayerContact(Transform sender, Ray ray, bool solid, ref RaycastHit hit)
        {
            if (Player.All.Count < 2) return null;
            Player? target = null;
            float limit = solid ? hit.distance : Range;
            foreach (var player in Player.All)
            {
                if (player == null || player.Transform == sender || !player.Transform.gameObject.activeInHierarchy ||
                    GameBridge.GetMember(player, "S1Player") is not { } native) continue;
                if (solid && hit.collider != null && hit.collider.transform.IsChildOf(player.Transform)) target = player;
                if (GameBridge.GetMember(native, "CapCol") is Collider capsule && Closer(capsule, ray, ref limit, ref hit))
                    target = player;
                if (GameBridge.GetMember(native, "CharacterController") is Collider controller && Closer(controller, ray, ref limit, ref hit))
                    target = player;
            }
            return target;

            static bool Closer(Collider part, Ray ray, ref float distance, ref RaycastHit nearest)
            {
                if (part == null || !part.enabled || !part.gameObject.activeInHierarchy ||
                    !part.Raycast(ray, out var contact, distance) || !(contact.distance < distance)) return false;
                nearest = contact;
                distance = contact.distance;
                return true;
            }
        }

        internal void Step(float dt)
        {
            if (dt <= 0 || _player == null || !GameBridge.IsHost) return;
            Fx.Step(dt);
            // Update in reverse creation order so a contact on a long frame never
            // charges the same elapsed time to the reactions it just created.
            for (int i = _actors.Count - 1; i >= 0; --i)
            {
                var actor = _actors[i];
                if (!actor.Visible || Health(actor.Target) is not { } health) { _actors.RemoveAt(i); continue; }
                int ticks = actor.Clock.Advance(dt);
                if (ticks > 0) Hurt(health, 13f * ticks);
                if (actor.Clock.Finished || !actor.Visible) { _actors.RemoveAt(i); continue; }
                if (actor.Pulse(dt))
                    Fx.Fire(actor.Target.transform, actor.Target.transform.position + Vector3.up*.98f,
                        false, actor.Pulses%3 == 0, actor.Pulses);
            }
            for (int i = _cars.Count - 1; i >= 0; --i)
            {
                var car = _cars[i];
                if (!car.Visible) { _cars.RemoveAt(i); continue; }
                bool pop = car.Heat.Advance(dt);
                var vehicle = car.Target.transform;
                Vector3 p = vehicle.TransformPoint(car.LocalContact);
                if (pop)
                {
                    // Leave the native vehicle, storage, ownership and assigned driver intact.
                    Burst(p, Vector3.up, null, car);
                    if (GameBridge.GetMember(car.Target, "IsPlayerOwned") is false &&
                        GameBridge.GetMember(car.Target, "IsOccupied") is false &&
                        GameBridge.GetMember(car.Target, "Rb") is Rigidbody body && body != null && !body.isKinematic)
                        body.AddForce(Vector3.up * 1.55f, ForceMode.VelocityChange);
                }
                if (car.Heat.Finished) { _cars.RemoveAt(i); continue; }
                if (car.Heat.Hot && car.Pulse(dt))
                {
                    Fx.Fire(vehicle, p, true, true, car.Pulses);
                    if (car.Heat.Age > .38f)
                    {
                        var top = vehicle.TransformPoint(car.LocalRoof);
                        Fx.Fire(vehicle, top + vehicle.forward * (.48f * (car.Pulses%3 - 1)),
                            true, car.Pulses%2 == 0, car.Pulses + 2);
                    }
                }
            }
            if (_inFlight) AdvanceTrail(dt);
        }

        private void AdvanceTrail(float dt)
        {
            // Sweep the entire segment to avoid skipping thin scenery on a slow frame.
            float step = Mathf.Min(Range - _distance, Travel * dt);
            Vector3 from = _origin + _heading * _distance;
            bool contact = Trace(from, _heading, step, out var hit);
            _distance += contact ? hit.distance : step;
            // Sample at equal distances at every frame rate. Only the visual starts off-centre.
            while (_trail < _distance)
            {
                var draw = _origin + _heading*_trail + _visualOffset*Mathf.Max(0f, 1f - _trail / 3f);
                Fx.Trail(draw, _heading, Mathf.Clamp01(_trail / 3f));
                _trail += .54f;
            }
            if (!contact && _distance < Range) return;
            _inFlight = false;
            if (contact) Burst(hit.point + hit.normal*.075f, hit.normal, hit.collider, null);
        }

        private bool IsLocal(Transform node) => node == _player || node.IsChildOf(_player);

        private static Component? FindOwner(Transform node, out bool car)
        {
            car = false;
            for (Transform t = node; t != null; t = t.parent)
            {
                if (GameBridge.GetNativeComponent(t.gameObject, PersonType) is Component actor && actor != null)
                    return actor;
                if (GameBridge.GetNativeComponent(t.gameObject, CarType) is Component vehicle && vehicle != null)
                {
                    car = true;
                    return vehicle;
                }
            }
            return null;
        }

        private bool Trace(Vector3 start, Vector3 forward, float distance, out RaycastHit first,
            Transform? source = null, Transform? sender = null)
        {
            first = default;
            if (distance <= 0) return false;
            // Ignore interaction triggers. The player's own colliders and tree ambience can be
            // solid even though they should not be the surface underneath the reticle.
            const QueryTriggerInteraction mode = QueryTriggerInteraction.Ignore;
            if (!Physics.Raycast(start, forward, out first, distance, Physics.DefaultRaycastLayers, mode)) return false;
            bool Skip(Transform node) => node.IsChildOf(sender != null ? sender : _player) ||
                (source != null && node.IsChildOf(source)) ||
                GameBridge.MapTreeSound(node) != null;
            if (!Skip(first.collider.transform)) return true;
            if (Cast?.Invoke(null, new object[] { start, forward, distance, Physics.DefaultRaycastLayers, mode })
                is not { } hits)
            {
                Report("Secondary scene ray query unavailable");
                return false;
            }
            bool found = false;
            foreach (object candidate in DispatchNative.Items(hits))
            {
                if (candidate is not RaycastHit hit || hit.collider == null || hit.distance > distance ||
                    Skip(hit.collider.transform)) continue;
                distance = hit.distance;
                first = hit;
                found = true;
            }
            if (!found) first = default;
            return found;
        }

        private void Burst(Vector3 flash, Vector3 normal, Collider? direct, CarFire? vehicle)
        {
            bool secondary = vehicle != null;
            Fx.Burst(flash, normal, secondary);
            ArcadeAudio.Burst(flash, secondary);
            // Keep the flash on the paintwork. The secondary event belongs to the whole car,
            // so its own compound colliders must not occlude the nearby characters.
            Transform? source = vehicle?.Target.transform;
            var center = vehicle == null ? flash : source!.TransformPoint(vehicle.LocalRoof * .55f);
            _seen.Clear();
            if (direct != null) Affect(direct, center, true, source);
            // Unity returns a native array in the IL2CPP build.
            if (Overlap?.Invoke(null, new object[] { center, secondary ? 3.4f : 4.7f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore }) is not { } hits)
            {
                Report("Area contacts unavailable");
                return;
            }
            foreach (object result in DispatchNative.Items(hits))
                if (result is Collider part && part != null) Affect(part, center, false, source);
            _seen.Clear();
        }

        private void Affect(Collider part, Vector3 center, bool direct, Transform? source)
        {
            if (IsLocal(part.transform) || FindOwner(part.transform, out bool car) is not { } target ||
                (car && source != null) || !target.gameObject.activeInHierarchy || _seen.Contains(target)) return;

            var to = part.bounds.center - center;
            if (!direct && to.sqrMagnitude > .0001f && Trace(center, to.normalized, to.magnitude, out var blocker, source) &&
                !blocker.collider.transform.IsChildOf(target.transform)) return;
            _seen.Add(target);
            if (car) MarkVehicle(target, direct ? center : part.bounds.ClosestPoint(center), true);
            else Ignite(target);
        }

        private static object? Health(Component npc)
        {
            if (GameBridge.GetMember(npc, "isVisible") is false || GameBridge.GetMember(npc, "isInBuilding") is true ||
                GameBridge.GetMember(npc, "IsInVehicle") is true ||
                GameBridge.GetMember(npc, "Health") is not { } health ||
                GameBridge.GetMember(health, "IsDead") is true || GameBridge.GetMember(health, "Invincible") is true ||
                GameBridge.GetMember(health, "Health") is float hp && hp <= 0) return null;
            return health;
        }

        private void Report(string reason, Exception? error = null)
        {
            if (_reported.Add(reason)) Logger.Warning(error == null ? reason : $"{reason}: {error.GetBaseException().Message}");
        }

        private void Hurt(object health, float amount)
        {
            // Same host-side NPCHealth path used by S1API NPC.Damage, including generated characters.
            try
            {
                var method = health.GetType().GetMethod("TakeDamage", new[] { typeof(float), typeof(bool) });
                if (method == null) Report("NPC health event unavailable");
                else method.Invoke(health, new object[] { amount, true });
            }
            catch (Exception ex) { Report("NPC health event failed", ex); }
        }

        private void Ignite(Component npc)
        {
            foreach (var active in _actors) if (active.Target == npc) return;
            if (Health(npc) == null) return;
            _actors.Add(new ActorFire(npc));
            ArcadeAudio.Ignite(npc.transform.position);
            try
            {
                if (GameBridge.GetMember(npc, "IsConscious") is not false && GameBridge.GetMember(npc, "IsPanicked") is not true)
                    npc.GetType().GetMethod("SetPanicked_Server", Type.EmptyTypes)?.Invoke(npc, null);
            }
            catch (Exception ex) { Report("NPC reaction failed", ex); }
        }

        private void MarkVehicle(Component car, Vector3 point, bool burst)
        {
            foreach (var active in _cars)
                if (active.Target == car)
                {
                    if (!active.Heat.Hot) active.LocalContact = car.transform.InverseTransformPoint(point);
                    active.Heat.Mark(burst);
                    return;
                }
            var entry = new CarFire(car, point);
            entry.Heat.Mark(burst);
            _cars.Add(entry);
        }

        private abstract class Fire
        {
            internal readonly Component Target;
            internal bool Visible => Target != null && Target.gameObject.activeInHierarchy;
            internal int Pulses;
            private float _wait;
            protected Fire(Component target) => Target = target;
            internal bool Pulse(float dt)
            {
                _wait -= dt;
                if (_wait > 0) return false;
                _wait = .060f;
                ++Pulses;
                return true;
            }
        }

        private sealed class ActorFire : Fire
        {
            internal readonly BurnClock Clock = new();
            internal ActorFire(Component target) : base(target) { }
        }

        private sealed class CarFire : Fire
        {
            internal readonly VehicleHeat Heat = new();
            internal Vector3 LocalContact;
            internal readonly Vector3 LocalRoof;
            internal CarFire(Component target, Vector3 point) : base(target)
            {
                var root = target.transform;
                LocalContact = root.InverseTransformPoint(point);
                float height = 1.25f;
                foreach (var part in GameBridge.ComponentsInHierarchy<Collider>(root))
                {
                    if (part.isTrigger || !part.enabled || !part.gameObject.activeInHierarchy) continue;
                    height = Mathf.Max(height, part.bounds.max.y - root.position.y);
                }
                LocalRoof = root.InverseTransformPoint(root.position + Vector3.up * Mathf.Min(height, 3.4f));
            }
        }

        public void Dispose()
        {
            _inFlight = false;
            _actors.Clear();
            _cars.Clear();
            _seen.Clear();
            Fx.Dispose();
        }
    }
}
