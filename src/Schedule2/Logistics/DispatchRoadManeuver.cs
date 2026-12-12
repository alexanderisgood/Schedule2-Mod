using System.Collections.Generic;
using UnityEngine;

namespace Schedule2.Logistics
{
    public sealed partial class DispatchModule
    {
        private sealed partial class DriveLeg
        {
            private RoadManeuver? _garageMerge;
            private RoadManeuver? _warehouseTurn;
            private readonly float _wheelbase;
            private readonly float _rearAxle;

            private static (float Wheelbase, float RearAxle) MeasureAxles(Transform vehicle)
            {
                float front = float.NegativeInfinity;
                float rear = float.PositiveInfinity;
                foreach (var wheel in GameBridge.ComponentsInHierarchy<WheelCollider>(vehicle))
                {
                    float axle = vehicle.InverseTransformPoint(wheel.transform.TransformPoint(wheel.center)).z;
                    front = Mathf.Max(front, axle);
                    rear = Mathf.Min(rear, axle);
                }
                return front > rear ? (Mathf.Clamp(front - rear, 1.6f, 4.5f), rear) : (3.2f, -1.6f);
            }

            private static void AddQuarterTurn(List<Vector3> points, Vector3 start, Vector3 entering,
                Vector3 leaving, float radius)
            {
                points.Add(start);
                for (int step = 1; step <= 12; step++)
                {
                    float angle = step * Mathf.PI / 24f;
                    points.Add(start + radius * (entering * Mathf.Sin(angle) + leaving * (1f - Mathf.Cos(angle))));
                }
            }

            private bool DriveRoadManeuver(RoadManeuver route, out bool clear, bool mergeOntoRoad = false,
                float speedLimit = 4.6f, bool followRearAxle = false, bool parkingTurn = false)
            {
                Vector3 position = Car.transform.position;
                Vector3 travel = Vector3.ProjectOnPlane(Car.transform.forward, Vector3.up).normalized * route.Direction;
                Vector3 steeringPivot = followRearAxle
                    ? Car.transform.TransformPoint(new Vector3(0f, 0f, _rearAxle))
                    : position;
                if (route.CanFinish(steeringPivot, travel, mergeOntoRoad ? 2.4f : 1.45f, parkingTurn ? .15f : 1f))
                {
                    clear = true;
                    if (mergeOntoRoad && route.Direction > 0f) return true;
                    HoldManeuverBrake();
                    return GameBridge.GetMember(Car, "Rb") is not Rigidbody body ||
                        Vector3.ProjectOnPlane(body.velocity, Vector3.up).sqrMagnitude <= .18f;
                }

                bool backingIntoBay = parkingTurn && route.Direction < 0f && _garageBay != null && _bayTurn?.Count == 1;
                float lookAhead = parkingTurn ? 1.45f : followRearAxle ? 2.2f : speedLimit > 6f ? 4.4f : 2.8f;
                // Long wheelbases need to start unwinding the steering earlier
                // on the last reverse curve, before the rear corner runs wide.
                if (backingIntoBay) lookAhead = Mathf.Lerp(1.45f, 2.55f, Mathf.InverseLerp(3.2f, 3.65f, _wheelbase));
                Vector3 target = route.LookAhead(steeringPivot, lookAhead);
                Vector3 offset = Vector3.ProjectOnPlane(target - steeringPivot, Vector3.up);
                float lateral = Vector3.Dot(offset, Vector3.Cross(Vector3.up, travel));
                float curvature = 2f * lateral / Mathf.Max(1.9f, offset.sqrMagnitude);
                float steering = Mathf.Atan(_wheelbase * curvature) * Mathf.Rad2Deg / 34f * route.Direction;
                float sensorDistance = 3.5f;
                if (backingIntoBay)
                {
                    // A full-length cast sees the wall behind the wheel stop.
                    // Slow down and check to .45 m beyond the planned rear
                    // bumper, including the .65 m radius of the obstacle probe.
                    float distance = Mathf.Max(0f, Vector3.Dot(route.End - steeringPivot, travel));
                    if (distance < 2f) speedLimit = 2.2f;
                    float bumper = Mathf.Max(2.75f, 1f - _rearAxle);
                    sensorDistance = Mathf.Min(sensorDistance, bumper + distance - .20f);
                }
                clear = CreepToward(position, target, speedLimit, .83f, route.Direction, steering, sensorDistance);
                return false;
            }

            private void HoldManeuverBrake()
            {
                DispatchNative.SetMember(Car, "overrideControls", true);
                DispatchNative.SetMember(Car, "throttleOverride", 0f);
                DispatchNative.SetMember(Car, "steerOverride", 0f);
                DispatchNative.SetMember(Car, "handbrakeOverride", true);
                _controlsOverridden = true;
            }

            private sealed class RoadManeuver
            {
                private readonly IReadOnlyList<Vector3> _points;
                private readonly float[] _distance;
                private float _progress;
                private bool _ending;
                internal readonly float Direction;
                internal Vector3 End => _points[_points.Count - 1];
                private Vector3 Heading => Flat(End - _points[_points.Count - 2]).normalized;

                internal RoadManeuver(IReadOnlyList<Vector3> points, float direction)
                {
                    _points = points;
                    _distance = new float[points.Count];
                    for (int i = 1; i < points.Count; i++)
                        _distance[i] = _distance[i - 1] + Flat(points[i] - points[i - 1]).magnitude;
                    Direction = direction;
                }

                internal bool CanFinish(Vector3 position, Vector3 travel, float laneTolerance, float endTolerance)
                {
                    if (_ending) return true;
                    Vector3 fromEnd = Flat(position - End);
                    Vector3 heading = Heading;
                    float ahead = Vector3.Dot(fromEnd, heading);
                    float across = Vector3.Dot(fromEnd, Vector3.Cross(Vector3.up, heading));
                    _ending = ahead >= -endTolerance && Mathf.Abs(across) < laneTolerance && Vector3.Dot(travel, heading) > .85f;
                    return _ending;
                }

                internal Vector3 LookAhead(Vector3 position, float distance)
                {
                    // Follow progress along the curve even when the wheels run outside individual waypoints.
                    float closest = float.PositiveInfinity;
                    float progress = _progress;
                    for (int i = 1; i < _points.Count; i++)
                    {
                        if (_distance[i] < _progress - .25f) continue;
                        if (_distance[i - 1] > _progress + 6f) break;
                        Vector3 delta = Flat(_points[i] - _points[i - 1]);
                        if (delta.sqrMagnitude < .001f) continue;
                        Vector3 fromStart = Flat(position - _points[i - 1]);
                        float t = Mathf.Clamp01(Vector3.Dot(fromStart, delta) / delta.sqrMagnitude);
                        float error = (fromStart - delta * t).sqrMagnitude;
                        if (error >= closest) continue;
                        closest = error;
                        progress = Mathf.Lerp(_distance[i - 1], _distance[i], t);
                    }
                    _progress = Mathf.Max(_progress, progress);

                    float target = _progress + distance;
                    for (int i = 1; i < _points.Count; i++)
                    {
                        if (_distance[i] < target) continue;
                        float fraction = Mathf.InverseLerp(_distance[i - 1], _distance[i], target);
                        return Vector3.Lerp(_points[i - 1], _points[i], fraction);
                    }
                    return End + Heading * Mathf.Max(target - _distance[_distance.Length - 1],
                        Vector3.Dot(Flat(position - End), Heading) + distance);
                }

                private static Vector3 Flat(Vector3 value) => Vector3.ProjectOnPlane(value, Vector3.up);
            }
        }
    }
}
