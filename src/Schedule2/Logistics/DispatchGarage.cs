using System;
using System.Collections.Generic;
using System.Linq;
using Schedule2.Core.Logistics;
using Schedule2.Properties;
using UnityEngine;

namespace Schedule2.Logistics
{
    public sealed partial class DispatchModule
    {
        private sealed partial class DriveLeg
        {
            private const float AisleRadius = 8.35f;
            private Queue<Vector3>? _garagePath;
            private float? _garageDirection;
            private bool _usingGarageControls;
            private bool _nearMotorPool;
            private bool _atGarageRoad;
            private Queue<RoadManeuver>? _streetTurn;
            private bool _alignedForLift;
            private float? _pickupYaw;
            private bool _leavingMotorPool;
            private bool _clearedMotorPool;
            private bool _clearedDriveway;
            private RoadManeuver? _garageHill;
            private string? _garageBay;

            private bool ReachGarageBay(BunkerGarage garage, DispatchNative.Stop stop,
                DispatchSaveData.DeliveryDriver driver)
            {
                if (_garageBay != stop.Id)
                {
                    ClearGarageManeuver();
                    _garageBay = stop.Id;
                }
                var site = garage.Site;
                Vector3 position = Car.transform.position;
                int floor = site.FloorAt(position);
                bool inShaft = garage.Lift.InShaft(position);
                int targetFloor = GarageLayout.FloorForBay(stop.BayNumber);
                if (targetFloor == 0 || site.FloorAt(stop.Marker.position) != targetFloor)
                {
                    driver.LastUpdate = "Check the motor pool bay.";
                    return false;
                }
                if (garage.Lift.Carries(Car) || inShaft && garage.Lift.IsMoving)
                {
                    driver.LastUpdate = $"Taking the lift to B{targetFloor}.";
                    return false;
                }
                if (floor == 0)
                {
                    if (!_atGarageRoad)
                    {
                        // The native road target is opposite the lift. Take over
                        // while there is still room to turn off the street.
                        _nearMotorPool = FlatDistanceSquared(position, site.RoadConnection) < 28f * 28f;
                        if (!inShaft && !OnGarageApproach(site, position) &&
                            !GoToRoad(site.RoadConnection, driver, dockApproach: true)) return false;
                        if (!_arrived && _destination.HasValue) Arrive();
                        ResetDestination();
                        _nearMotorPool = false;
                        _atGarageRoad = true;
                    }
                    if (!EnterAssignedVehicle(driver, false)) return false;
                    BeginGarageCreep();
                    if (!garage.Lift.ReadyFor(Car, 0))
                    {
                        HoldGarageBrake();
                        driver.LastUpdate = "Waiting for the motor pool lift at the surface.";
                        return false;
                    }
                    if (!_alignedForLift)
                    {
                        if (!LineUpOnStreet(site, driver)) return false;
                        _alignedForLift = true;
                    }
                    BoardAndSend(garage, driver, 0, targetFloor, stop.Marker.eulerAngles.y + 180f);
                    return false;
                }

                // Check the actual storey before the horizontal arrival tolerance.
                // Stacked bays can have identical X/Z positions.
                if (floor != targetFloor)
                {
                    BoardFromGarage(garage, driver, floor, targetFloor, inShaft, stop.Marker.eulerAngles.y + 180f);
                    return false;
                }
                if (inShaft && !garage.Lift.ReadyFor(Car, targetFloor))
                {
                    HoldGarageBrake();
                    driver.LastUpdate = "Waiting for the garage lift doors.";
                    return false;
                }
                if (!EnterAssignedVehicle(driver, true)) return false;

                var target = stop.Marker.position + stop.Marker.forward * 1.45f;
                if (inShaft && _garagePath == null)
                {
                    _bayTurn ??= BackIntoBay(site, target);
                }
                if (FlatDistanceSquared(position, target) > .34f * .34f)
                {
                    if (!FinishBayTurn(driver, parking: true)) return false;
                    if (_garagePath == null)
                    {
                        _garagePath = _bayTurn != null ? new Queue<Vector3>() :
                            new Queue<Vector3>(AislePath(site, position, target, inShaft));
                        _garagePath.Enqueue(target);
                    }
                    if (!FollowGaragePath(driver, 1.30f, $"Driving to {stop.BayName}.")) return false;
                }
                Arrive();
                garage.Lift.Release(Car);
                ClearGarageManeuver();
                Logger.Msg($"{Name(driver.Id)} reached {stop.BayName} at {position:F1}.");
                return true;
            }

            private bool LeaveGarage(BunkerGarage garage, Vector3 destination, DispatchSaveData.DeliveryDriver driver)
            {
                var site = garage.Site;
                Vector3 position = Car.transform.position;
                int floor = site.FloorAt(position);
                bool inShaft = garage.Lift.InShaft(position);
                if (_clearedMotorPool && floor == 0 && !inShaft) return true;
                if (!_leavingMotorPool)
                {
                    if (floor == 0 && !inShaft) return true;
                    ClearGarageManeuver();
                    _leavingMotorPool = true;
                }
                if (garage.Lift.Carries(Car) || inShaft && garage.Lift.IsMoving)
                {
                    driver.LastUpdate = "Taking the van up to the surface.";
                    return false;
                }

                if (floor > 0)
                {
                    BoardFromGarage(garage, driver, floor, 0, inShaft);
                    return false;
                }

                if (inShaft && !garage.Lift.ReadyFor(Car, 0))
                {
                    HoldGarageBrake();
                    driver.LastUpdate = "Waiting for the surface lift door.";
                    return false;
                }
                if (!EnterAssignedVehicle(driver, false)) return false;
                BeginGarageCreep();
                if (!_clearedDriveway)
                {
                    _garageMerge ??= GarageDeparture(site, destination);
                    if (!DriveRoadManeuver(_garageMerge, out bool clear, mergeOntoRoad: true))
                    {
                        driver.LastUpdate = clear ? "Merging from the motor pool onto the street." :
                            "Waiting for the motor pool driveway to clear.";
                        return false;
                    }
                    garage.Lift.Release(Car);
                    _clearedDriveway = true;
                    _garageHill = ContinueDownGarageStreet(site);
                }
                if (_garageHill != null && !DriveRoadManeuver(_garageHill, out bool streetClear, mergeOntoRoad: true,
                        speedLimit: 11f))
                {
                    driver.LastUpdate = streetClear ? "Driving down the hill from the motor pool." :
                        "Waiting for traffic to clear below the motor pool.";
                    return false;
                }

                ResetDestination();
                ClearGarageManeuver();
                _clearedMotorPool = true;
                Logger.Msg($"{Name(driver.Id)} drove out of the motor pool to {Car.transform.position:F1}, " +
                    $"heading {Car.transform.eulerAngles.y:F0}°.");
                return true;
            }

            private RoadManeuver GarageDeparture(BunkerGarageSite site, Vector3 destination)
            {
                Vector3 outward = site.Facing * Vector3.forward;
                Vector3 right = site.Facing * Vector3.right;
                Vector3 road = site.RoadConnection;
                float direction = Vector3.Dot(Car.transform.forward, outward) < 0f ? -1f : 1f;
                Vector3 heading = Vector3.Dot(destination - road, right) > 0f ? right : -right;
                Vector3 alongStreet = heading * direction;
                Vector3 drivewayCenter = road - right * Vector3.Dot(road - site.Surface, right);
                // Use the full road width to turn after the van clears the headhouse.
                Vector3 laneProbe = drivewayCenter + outward * 3f + alongStreet * 8f;
                Vector3 lane = DispatchNative.NearbyRoads(laneProbe)
                    .Where(point => FlatDistanceSquared(laneProbe, point) < 4f * 4f)
                    .OrderBy(point => FlatDistanceSquared(laneProbe, point)).DefaultIfEmpty(laneProbe).First();
                const float turnRadius = 6.2f;
                float laneDepth = Vector3.Dot(lane - drivewayCenter, outward);
                Vector3 turnStart = drivewayCenter + outward * (laneDepth - turnRadius);
                var points = new List<Vector3> { site.LiftPoint(0, 0f) };
                AddQuarterTurn(points, turnStart, outward, alongStreet, turnRadius);
                points.Add(drivewayCenter + outward * laneDepth + alongStreet * 10.2f);
                var merge = new RoadManeuver(points, direction);
                Logger.Msg($"Motor pool departure: lane ends at {merge.End:F2}, travel {(direction > 0f ? "forward" : "reverse")}.");
                return merge;
            }

            private RoadManeuver? ContinueDownGarageStreet(BunkerGarageSite site)
            {
                // The upper lane's graph has a turn through the trees. At the bottom of this
                // straight stretch, navigation stays on the connected city streets.
                var knownDriveway = new Vector3(93f, 4f, -76.9f);
                if ((site.RoadConnection - knownDriveway).sqrMagnitude > 4f ||
                    Vector3.Dot(Car.transform.forward, Vector3.forward) < .75f) return null;
                Vector3 start = Car.transform.position;
                var townLane = new Vector3(91.4f, .02f, -11.8f);
                if (start.z >= townLane.z - 2f) return null;
                Vector3 straight = start + Vector3.forward * Mathf.Min(10f, (townLane.z - start.z) / 2f);
                straight.x = townLane.x;
                return new RoadManeuver(new[] { start, straight, townLane }, 1f);
            }

            private Queue<RoadManeuver>? _bayTurn;

            private bool OnGarageApproach(BunkerGarageSite site, Vector3 position)
            {
                Vector3 outward = site.Facing * Vector3.forward;
                Vector3 right = site.Facing * Vector3.right;
                float depth = Vector3.Dot(position - site.Surface, outward);
                float offset = Vector3.Dot(position - site.Surface, right);
                float alongStreet = Vector3.Dot(Car.transform.forward, right);
                if (Mathf.Abs(position.y - site.Surface.y) > 3f) return false;
                if (Mathf.Abs(offset) <= 4f && depth >= 0f && depth <= site.ApronLength + 3f) return true;
                return _nearMotorPool && Mathf.Abs(offset) <= 15f &&
                    Mathf.Abs(Vector3.Dot(position - site.RoadConnection, outward)) < 5f &&
                    Mathf.Abs(alongStreet) > .8f && offset * alongStreet < 0f;
            }

            private bool LineUpOnStreet(BunkerGarageSite site, DispatchSaveData.DeliveryDriver driver)
            {
                if (_streetTurn == null)
                {
                    Vector3 outward = site.Facing * Vector3.forward;
                    Vector3 right = site.Facing * Vector3.right;
                    Vector3 front = Vector3.ProjectOnPlane(Car.transform.forward, Vector3.up).normalized;
                    Vector3 position = Car.transform.position;
                    if (site.IsLiftShaft(position)) return true;
                    // Coasting past the turn is especially easy on a hill. Use the
                    // pose after braking, not the last native navigation waypoint.
                    if (GameBridge.GetMember(Car, "Rb") is Rigidbody body &&
                        Vector3.ProjectOnPlane(body.velocity, Vector3.up).sqrMagnitude > 1.5f * 1.5f)
                    {
                        HoldGarageBrake();
                        driver.LastUpdate = "Slowing down for the motor pool.";
                        return false;
                    }
                    float alongStreet = Vector3.Dot(front, right);
                    if (Mathf.Abs(alongStreet) < .7f)
                    {
                        // Already pointed into (or reversing into) the driveway.
                        if (Mathf.Abs(Vector3.Dot(position - site.Surface, right)) < .65f &&
                            Mathf.Abs(alongStreet) < .28f) return true;
                        _garagePath ??= new Queue<Vector3>(new[] { site.Approach });
                        return FollowGaragePath(driver, .55f, "Lining up with the driveway.");
                    }

                    Vector3 back = -Mathf.Sign(alongStreet) * right;
                    Vector3 rear = position + front * _rearAxle;
                    var local = new System.Numerics.Vector2(Vector3.Dot(rear - site.Surface, back),
                        Vector3.Dot(rear - site.Surface, outward));
                    Vector3 World(System.Numerics.Vector2 p) => site.Surface + p.X * back + p.Y * outward;
                    var route = GarageTurn.FromStreet(local, _wheelbase, _rearAxle);
                    _streetTurn = new Queue<RoadManeuver>();
                    if (route.ReverseTo is { } setup)
                        _streetTurn.Enqueue(new RoadManeuver(new[] { rear, World(setup) }, -1f));
                    _streetTurn.Enqueue(new RoadManeuver(route.Entry.Select(World).ToArray(), 1f));
                    Logger.Msg($"Motor pool turn from {position:F2}, heading {Car.transform.eulerAngles.y:F1}°, " +
                        $"rear {local}, wheelbase {_wheelbase:F2}, reverse first {route.ReverseTo.HasValue}.");
                }
                if (_streetTurn.Count == 0) return true;
                var part = _streetTurn.Peek();
                if (DriveRoadManeuver(part, out bool clear, speedLimit: 4.2f, followRearAxle: true, parkingTurn: true))
                    _streetTurn.Dequeue();
                driver.LastUpdate = !clear ? "Waiting for the motor pool driveway to clear." :
                    part.Direction < 0f ? "Backing up to line up with the driveway." : "Turning into the motor pool.";
                return false;
            }

            // Unity returns a different array type under IL2CPP.
            private static readonly System.Reflection.MethodInfo? GarageOverlap = typeof(Physics).GetMethod(
                "OverlapBox", new[] { typeof(Vector3), typeof(Vector3), typeof(Quaternion), typeof(int), typeof(QueryTriggerInteraction) });

            private Transform? GarageCornerObstacle(Vector3 position, Vector3 forward, float direction, float steering)
            {
                // The centre probe misses a neighbouring van when our front corner
                // swings out. Check the whole body half a metre along the turn.
                float step = direction * .5f;
                float yaw = step / _wheelbase * Mathf.Tan(Mathf.Clamp(steering, -1f, 1f) * 34f * Mathf.Deg2Rad);
                Vector3 heading = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f) * forward;
                Vector3 axle = position + _rearAxle * forward + (forward + heading) * (step * .5f);
                Vector3 centre = axle + heading * (_wheelbase * .5f) + Vector3.up * .83f;
                var halfSize = new Vector3(1.06f, .5f, Mathf.Max(2.48f, _wheelbase * .5f + .86f));
                if (GarageOverlap?.Invoke(null, new object[] { centre, halfSize, Quaternion.LookRotation(heading),
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore }) is not { } hits) return null;
                foreach (var hit in DispatchNative.Items(hits))
                {
                    if (hit is not Collider part || part == null) continue;
                    var obstacle = part.transform;
                    if (obstacle.IsChildOf(Car.transform) || obstacle.IsChildOf(_employee.transform)) continue;
                    // A streamed-in tree sound can appear after entrance landscaping.
                    // Keep looking for any real obstruction in the same corner.
                    if (_streetTurn is { Count: > 0 } && GameBridge.MapTreeSound(obstacle) != null) continue;
                    return obstacle;
                }
                return null;
            }

            private Queue<RoadManeuver>? BackIntoBay(BunkerGarageSite site, Vector3 target)
            {
                var center = site.Landing(site.FloorAt(target));
                var ray = Vector3.ProjectOnPlane(target - center, Vector3.up).normalized;
                // A save may resume with a van already on an unaligned platform.
                // Use the aisle in that case, never try to drive through a side rail.
                if (Vector3.Dot(Car.transform.forward, ray) > -.96f) return null;
                var rear = Car.transform.position + Car.transform.forward * _rearAxle;
                var end = target - ray * _rearAxle;
                return new Queue<RoadManeuver>(new[]
                {
                    new RoadManeuver(new[] { rear, center + ray * 6.7f, end }, -1f)
                });
            }

            private bool FinishBayTurn(DispatchSaveData.DeliveryDriver driver, bool parking = false)
            {
                if (_bayTurn == null || _bayTurn.Count == 0) return true;
                BeginGarageCreep();
                var part = _bayTurn.Peek();
                if (DriveRoadManeuver(part, out bool clear, speedLimit: 3.8f, followRearAxle: true, parkingTurn: true))
                    _bayTurn.Dequeue();
                driver.LastUpdate = !clear ? "Waiting for the garage aisle to clear." :
                    parking ? "Lining up with the loading bay." :
                    part.Direction > 0f ? "Turning out of the bay." : "Backing into the lift lane.";
                return false;
            }


            private void BoardFromGarage(BunkerGarage garage, DispatchSaveData.DeliveryDriver driver,
                int from, int destination, bool inShaft, float? bayYaw = null)
            {
                if (!EnterAssignedVehicle(driver, true)) return;
                var site = garage.Site;
                var center = site.Landing(from);
                // Capture the radial line in the source bay, before making steering corrections.
                var inward = Vector3.ProjectOnPlane(center - Car.transform.position, Vector3.up);
                if (!inShaft && inward.sqrMagnitude > 1f)
                    _pickupYaw ??= GarageLayout.Normalize(Quaternion.LookRotation(inward).eulerAngles.y -
                        site.Facing.eulerAngles.y);
                if (!garage.Lift.ReadyFor(Car, from, inShaft ? null : _pickupYaw))
                {
                    HoldGarageBrake();
                    driver.LastUpdate = $"Waiting for the B{from} turntable to line up.";
                    return;
                }
                if (!_alignedForLift && !inShaft)
                {
                    var approach = center - garage.Lift.BoardingFacing * Vector3.forward * 6.7f;
                    _garagePath ??= new Queue<Vector3>(new[] { approach });
                    if (!FollowGaragePath(driver, .52f, "Lining up with the lower lift door.")) return;
                    _alignedForLift = true;
                }
                BoardAndSend(garage, driver, from, destination, bayYaw);
            }

            private void BoardAndSend(BunkerGarage garage, DispatchSaveData.DeliveryDriver driver,
                int from, int destination, float? bayYaw)
            {
                _garagePath = null;
                BeginGarageCreep();
                Vector3 position = Car.transform.position;
                Vector3 center = garage.Site.LiftPoint(from, 0f);
                float distance = FlatDistanceSquared(position, center);
                Vector3 shaftAxis = garage.Lift.BoardingFacing * Vector3.forward;
                float alignment = Vector3.Dot(Car.transform.forward, shaftAxis);
                float offset = Vector3.Dot(position - center, garage.Lift.BoardingFacing * Vector3.right);
                if (from > 0 && (Mathf.Abs(alignment) < .83f || Mathf.Abs(offset) > .72f))
                {
                    // If a turn ran wide, take the clear aisle back to the marked approach.
                    // Sending the van into the throat side-on wedges it against both guards.
                    _alignedForLift = false;
                    CreepToward(position, center - shaftAxis * 9.5f, 3.2f, .83f);
                    driver.LastUpdate = "Straightening the van outside the lift.";
                    return;
                }
                if (distance > .75f * .75f)
                {
                    bool clear = CreepToward(position, center, distance < 2.25f ? 2.5f : 4.8f, .83f);
                    driver.LastUpdate = clear ? "Driving onto the lift platform." : "Waiting for the lift entrance to clear.";
                    return;
                }

                HoldGarageBrake();
                driver.LastUpdate = "Centering the van on the lift.";
                if (!garage.Lift.SendVehicle(Car, destination, bayYaw)) return;
                driver.LastUpdate = "Taking the lift to " + GarageLayout.Landing(destination) + ".";
                Logger.Msg($"{Name(driver.Id)} boarded the motor pool lift with their assigned van at {position:F1}.");
            }

            private List<Vector3> AislePath(BunkerGarageSite site, Vector3 position, Vector3 target, bool fromShaft)
            {
                Vector3 center = site.Landing(site.FloorAt(target));
                Vector3 toward = Vector3.ProjectOnPlane(target - center, Vector3.up).normalized;
                Vector3 outward = Vector3.ProjectOnPlane(position - center, Vector3.up).normalized;
                if (fromShaft)
                {
                    Vector3 door = Vector3.ProjectOnPlane(Car.transform.forward, Vector3.up).normalized;
                    outward = door;
                }
                if (outward.sqrMagnitude < .1f) outward = toward;
                float arc = Vector3.SignedAngle(outward, toward, Vector3.up);
                if (fromShaft && Mathf.Abs(arc) <= 30f)
                    return new List<Vector3> { center + outward * 6.1f };
                int legs = Mathf.CeilToInt(Mathf.Abs(arc) / 22.5f);
                var points = new List<Vector3>(legs + 2) { center + outward * AisleRadius };
                for (int leg = 1; leg <= legs; leg++)
                    points.Add(center + Quaternion.Euler(0, arc * leg / legs, 0) * outward * AisleRadius);
                return points;
            }

            private bool FollowGaragePath(DispatchSaveData.DeliveryDriver driver, float finalTolerance, string status)
            {
                BeginGarageCreep();
                Vector3 position = Car.transform.position;
                while (_garagePath!.Count > 0)
                {
                    float tolerance = _garagePath.Count == 1 ? finalTolerance : 1.42f;
                    if (FlatDistanceSquared(position, _garagePath.Peek()) > tolerance * tolerance) break;
                    _garagePath.Dequeue();
                    _garageDirection = null;
                }
                if (_garagePath.Count == 0)
                {
                    _garagePath = null;
                    return true;
                }
                var next = _garagePath.Peek();
                var forward = Vector3.ProjectOnPlane(Car.transform.forward, Vector3.up).normalized;
                var remaining = Vector3.ProjectOnPlane(next - position, Vector3.up).normalized;
                // Commit to the turn instead of shifting repeatedly on a perpendicular waypoint.
                float alignment = Vector3.Dot(forward, remaining);
                _garageDirection ??= alignment < -.32f ? -1f : 1f;
                if (alignment * _garageDirection.Value < -.90f)
                    _garageDirection = -_garageDirection.Value;
                bool clear = CreepToward(position, next, 5.4f, .83f, _garageDirection.Value);
                driver.LastUpdate = clear ? status : "Waiting for the motor pool driveway to clear.";
                return false;
            }

            private void BeginGarageCreep()
            {
                if (_usingGarageControls) return;
                if (_agent != null) DispatchNative.Method(_agent, "StopNavigating", 0)?.Invoke(_agent, null);
                StartDockExit();
                _usingGarageControls = true;
            }

            private void HoldGarageBrake()
            {
                if (_usingGarageControls) HoldManeuverBrake();
            }

            private void ClearGarageManeuver()
            {
                ReleaseDockControls();
                _garagePath = null;
                _garageDirection = null;
                _garageMerge = null;
                _garageHill = null;
                _clearedDriveway = false;
                _usingGarageControls = false;
                _nearMotorPool = false;
                _atGarageRoad = false;
                _streetTurn = null;
                _alignedForLift = false;
                _pickupYaw = null;
                _bayTurn = null;
                _leavingMotorPool = false;
                _clearedMotorPool = false;
                _garageBay = null;
            }

            private static float FlatDistanceSquared(Vector3 from, Vector3 to) =>
                Vector3.ProjectOnPlane(from - to, Vector3.up).sqrMagnitude;
        }
    }
}
