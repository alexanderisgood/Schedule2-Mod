using System.Collections.Generic;
using System.Linq;
using S1API.Entities;
using UnityEngine;
using UnityEngine.AI;

namespace Schedule2.Logistics
{
    public sealed partial class DispatchModule
    {
        private sealed partial class DriveLeg
        {
            private sealed class DealerMeeting
            {
                internal readonly NPC Dealer;
                internal readonly Vector3 DealerStop;
                internal Vector3 DriverStop;
                internal bool WalkUp;
                internal float WaitSince = -1f;
                internal float Closest = float.PositiveInfinity;
                internal float Expires;
                internal float BestRemaining = float.PositiveInfinity;
                internal Vector3? PreviousDestination;
                internal bool DirectedDealer;

                internal DealerMeeting(NPC dealer, Vector3 dealerStop, Vector3 driverStop, Vector3 driverPosition)
                {
                    Dealer = dealer;
                    DealerStop = dealerStop;
                    DriverStop = driverStop;
                    float walkTime = Vector3.Distance(driverPosition, driverStop) / .9f;
                    Expires = Time.time + Mathf.Clamp(walkTime + 12f, 28f, 90f);
                }
            }

            private Vector3? _dealerRoadTarget;
            private readonly List<Vector3> _failedDealerParking = new();
            private DealerMeeting? _dealerMeeting;
            private float _nextDealerMeetingCheck;
            private float _nextDealerMovementCheck;
            private float _nextDoorKnock;

            internal bool ReachDealer(NPC dealer, DispatchSaveData.DeliveryDriver driver)
            {
                bool available = DealerAvailable(dealer);
                Vector3 dealerFeet = dealer.Movement.FootPosition;
                var entrance = dealer.IsInBuilding ? DealerEntrance(dealer) : null;
                Vector3 location = entrance?.Access.position ?? dealerFeet;
                if (!_dealerRoadTarget.HasValue)
                {
                    if (!available && !entrance.HasValue)
                    {
                        driver.LastUpdate = $"Waiting for {dealer.FullName} to be free. Cargo is in the van.";
                        return false;
                    }
                    _dealerRoadTarget = location;
                }
                else if ((available || entrance.HasValue) && !_arrived && !_destination.HasValue &&
                         (location - _dealerRoadTarget.Value).sqrMagnitude > 15f * 15f)
                {
                    // A lift ride or a failed road calculation can outlast a dealer's stop.
                    // Replan between road legs, keeping an active drive and lift maneuver intact.
                    _dealerRoadTarget = location;
                    _alternateStop = null;
                    _failedDealerParking.Clear();
                    _retryAt = 0f;
                    RestoreRoadFlags();
                    _useGeneralGraph = false;
                }
                if (!GoTo(_dealerRoadTarget.Value, driver) || LeaveVehicle(driver)) return false;
                if (!available)
                {
                    EndDealerMeeting();
                    if (entrance is { } entry && dealer.IsConscious && !dealer.IsPanicking &&
                        !dealer.Dialogue.IsDialogueInProgress)
                    {
                        if ((location - _parkedAt).sqrMagnitude > MaxWalkFromParking * MaxWalkFromParking)
                        {
                            ResetDestination();
                            _dealerRoadTarget = location;
                        }
                        else VisitDealerDoor(dealer, entry.Door, entry.Access, driver);
                    }
                    else driver.LastUpdate = $"Parked nearby. Waiting for {dealer.FullName} to be free.";
                    return false;
                }

                if (WithinReach(_courier.FootPosition, dealerFeet, dealer.Transform, 3.35f))
                {
                    if (_courier.IsMoving) _courier.Stop();
                    _courier.FacePoint(dealerFeet);
                    return true;
                }

                float now = Time.time;
                Vector3 driverFeet = _courier.FootPosition;
                // A short straight-line distance can require a long walk around a wall.
                if (_dealerMeeting is { } active && _courier.IsMoving &&
                    _courier.Agent is { enabled: true, isOnNavMesh: true, pathPending: false, hasPath: true } walking &&
                    (_courier.CurrentDestination - active.DriverStop).sqrMagnitude < 1f &&
                    walking.remainingDistance < active.BestRemaining - 1f)
                {
                    active.BestRemaining = walking.remainingDistance;
                    active.Expires = Mathf.Max(active.Expires, now + 12f);
                }
                if (_dealerMeeting is { } meeting)
                {
                    // A busy dealer's schedule can override our movement request.
                    // Let the driver cover the final stretch instead of repeatedly
                    // sending both pedestrians back to the same midpoint.
                    bool arrived = (driverFeet - meeting.DriverStop).sqrMagnitude < 1.5f * 1.5f;
                    float gap = Vector3.Distance(dealerFeet, meeting.DealerStop);
                    if (!arrived || gap < meeting.Closest - .45f)
                    {
                        meeting.WaitSince = now;
                        meeting.Closest = gap;
                    }
                    if (!meeting.WalkUp && (now >= meeting.Expires || arrived && now - meeting.WaitSince >= 5f) &&
                        now >= _nextDealerMovementCheck &&
                        WalkUpPoint(dealer, dealerFeet) is { } direct)
                    {
                        meeting.WalkUp = true;
                        meeting.DriverStop = direct;
                        meeting.BestRemaining = float.PositiveInfinity;
                        meeting.Expires = now + Mathf.Clamp(Vector3.Distance(driverFeet, direct) / .9f + 12, 18, 90);
                        Logger.Msg($"Driver walking directly to {dealer.FullName} after a stalled meetup.");
                    }
                    else if (now >= meeting.Expires || meeting.WalkUp &&
                        (dealerFeet - meeting.DriverStop).sqrMagnitude > 6f * 6f)
                    {
                        EndDealerMeeting();
                        _nextDealerMeetingCheck = now + 1f;
                        driver.LastUpdate = $"Finding another way to {dealer.FullName}.";
                        return false;
                    }
                }

                if (_dealerMeeting == null)
                {
                    if (now < _nextDealerMeetingCheck) return false;
                    _nextDealerMeetingCheck = now + 2f;
                    if (Legs.Values.Any(leg => leg != this && leg._dealerMeeting?.Dealer.ID == dealer.ID))
                    {
                        driver.LastUpdate = $"Waiting for the other delivery to {dealer.FullName}.";
                        return false;
                    }
                    RestoreWalking(dealerFeet);
                    _dealerMeeting = FindDealerMeeting(dealer, dealerFeet);
                    if (_dealerMeeting == null)
                    {
                        // If the original stop is on a different footpath, use a new road approach
                        // once the dealer has actually moved away from the previous target.
                        if ((dealerFeet - _dealerRoadTarget.Value).sqrMagnitude > 15f * 15f)
                        {
                            _dealerRoadTarget = dealerFeet;
                            ResetDestination();
                            driver.LastUpdate = $"Finding parking nearer {dealer.FullName}.";
                        }
                        else driver.LastUpdate = $"Waiting for a clear place to meet {dealer.FullName}.";
                        return false;
                    }
                    Logger.Msg($"Parked at {_parkedAt:F1}. Driver walking from {driverFeet:F1} to " +
                        $"{_dealerMeeting.DriverStop:F1}. {dealer.FullName} walking from {dealerFeet:F1} to " +
                        $"{_dealerMeeting.DealerStop:F1}.");
                }

                if (now < _nextDealerMovementCheck) return false;
                _nextDealerMovementCheck = now + .5f;
                if (!_dealerMeeting.WalkUp) GuideDealerToMeeting(_dealerMeeting);
                Vector3 driverStop = _dealerMeeting.DriverStop;
                // Native pedestrian avoidance can stop a dealer short of the marker. Finish
                // the last few steps on the same walkable side as the standing dealer.
                if (!OutsideStop(driverFeet, driverStop) && (dealerFeet - driverFeet).sqrMagnitude <= 6f * 6f &&
                    _courier.Agent is { enabled: true, isOnNavMesh: true } agent &&
                    ApproachPoint(dealerFeet, dealer.Transform, agent.areaMask, null) is { } handoff)
                    driverStop = handoff;
                if (OutsideStop(_courier.FootPosition, driverStop) &&
                    (!_courier.IsMoving || (_courier.CurrentDestination - driverStop).sqrMagnitude > .65f * .65f))
                    _courier.SetDestination(driverStop);
                driver.LastUpdate = _dealerMeeting.WalkUp ? $"Walking up to {dealer.FullName}." :
                    $"Meeting {dealer.FullName} on foot.";
                return false;
            }

            private static (Component Door, Transform Access)? DealerEntrance(NPC dealer)
            {
                if (GameBridge.GetMember(dealer, "S1NPC") is not { } npc ||
                    GameBridge.GetMember(npc, "CurrentBuilding") is not Component building || building == null) return null;
                var door = GameBridge.GetMember(npc, "LastEnteredDoor") as Component;
                if (door == null || GameBridge.GetMember(door, "Building") as Component != building ||
                    GameBridge.GetMember(door, "CanKnock") is not true)
                    door = DispatchNative.Members(building, "Doors").OfType<Component>()
                        .Where(entry => entry != null && GameBridge.GetMember(entry, "CanKnock") is true)
                        .OrderBy(entry => (entry.transform.position - dealer.Movement.FootPosition).sqrMagnitude).FirstOrDefault();
                return door != null && GameBridge.GetMember(door, "CanKnock") is true &&
                    GameBridge.GetMember(door, "AccessPoint") is Transform access && access != null
                    ? (door, access) : null;
            }

            private void VisitDealerDoor(NPC dealer, Component door, Transform access, DispatchSaveData.DeliveryDriver driver)
            {
                RestoreWalking(access.position);
                if (!WalkTo(driver, access.position, door.transform, $"Walking to {dealer.FullName}'s door.",
                        $"Waiting for a path to {dealer.FullName}'s door.")) return;
                driver.LastUpdate = $"At the door. Waiting for {dealer.FullName}.";
                if (Time.time < _nextDoorKnock) return;
                _nextDoorKnock = Time.time + 8f;
                if (DispatchNative.Method(door, "CanKnockNow", 0)?.Invoke(door, null) is not true ||
                    DispatchNative.Method(door, "IsKnockValid", 1)?.Invoke(door, new object[] { "" }) is not true ||
                    GameBridge.GetMember(door, "Building") is not { } building) return;
                var occupants = DispatchNative.Members(building, "Occupants").ToArray();
                var recipient = occupants.FirstOrDefault(npc => DispatchNative.ReadString(npc, "ID") == dealer.ID);
                if (recipient == null) return;
                // A shared building normally opens a player selection menu. The clipboard
                // already identifies the resident, so use the door's native selection callback.
                var knock = occupants.Length == 1 ? DispatchNative.Method(door, "Knock", 0) :
                    DispatchNative.Method(door, "NPCSelected", 1);
                if (knock == null) return;
                knock.Invoke(door, occupants.Length == 1 ? null : new[] { recipient });
                Logger.Msg($"{Name(driver.Id)} knocked for {dealer.FullName} at {access.position:F1}.");
            }

            private DealerMeeting? FindDealerMeeting(NPC dealer, Vector3 dealerFeet)
            {
                if (_courier.Agent is not { enabled: true, isOnNavMesh: true } agent) return null;
                if ((_parkedAt - dealerFeet).sqrMagnitude > MaxWalkFromParking * MaxWalkFromParking) return null;
                Vector3 driverFeet = _courier.FootPosition;
                Vector3 separation = Vector3.ProjectOnPlane(driverFeet - dealerFeet, Vector3.up);
                Vector3 towardDriver = separation.sqrMagnitude > .1f ? separation.normalized : Vector3.forward;
                float midpoint = Mathf.Min(18f, separation.magnitude * .5f);
                foreach (float distance in new[] { midpoint, midpoint * .5f, 0f })
                {
                    Vector3 candidate = dealerFeet + towardDriver * distance;
                    if (!NavMesh.SamplePosition(candidate, out var spot, 1.4f, agent.areaMask) ||
                        Mathf.Abs(spot.position.y - dealerFeet.y) > 1.2f ||
                        !dealer.Movement.CanGetTo(spot.position)) continue;

                    // Give each pedestrian a separate destination so agent avoidance can settle.
                    for (int side = 0; side < 8; side++)
                    {
                        Vector3 offset = Quaternion.Euler(0f, side * 45f, 0f) * towardDriver * 1.15f;
                        if (NavMesh.SamplePosition(spot.position + offset, out var space, .52f, agent.areaMask) &&
                            (space.position - spot.position).sqrMagnitude >= .95f * .95f &&
                            WithinReach(space.position, spot.position, dealer.Transform, 1.95f) &&
                            _courier.CanGetTo(space.position))
                            return new DealerMeeting(dealer, spot.position, space.position, driverFeet);
                    }
                }
                // Walking to an already reachable dealer does not require a
                // second valid NPC path or permission to redirect that dealer.
                return WalkUpPoint(dealer, dealerFeet) is { } direct
                    ? new DealerMeeting(dealer, dealerFeet, direct, driverFeet) { WalkUp = true } : null;
            }

            private Vector3? WalkUpPoint(NPC dealer, Vector3 feet) =>
                (feet - _parkedAt).sqrMagnitude <= MaxWalkFromParking * MaxWalkFromParking &&
                _courier.Agent is { enabled: true, isOnNavMesh: true } agent
                    ? ApproachPoint(feet, dealer.Transform, agent.areaMask, null) : null;

            private static bool DealerAvailable(NPC dealer) => dealer.IsVisible && dealer.IsConscious &&
                !dealer.IsInBuilding && !dealer.IsInVehicle && !dealer.IsPanicking && !dealer.Dialogue.IsDialogueInProgress;

            private static bool OutsideStop(Vector3 feet, Vector3 stop) =>
                (feet - stop).sqrMagnitude > .55f * .55f;

            private static void GuideDealerToMeeting(DealerMeeting meeting)
            {
                var movement = meeting.Dealer.Movement;
                if (movement.IsMoving && (movement.CurrentDestination - meeting.DealerStop).sqrMagnitude <= .65f * .65f)
                    return;
                if (!movement.IsMoving && !OutsideStop(movement.FootPosition, meeting.DealerStop)) return;
                if (!meeting.DirectedDealer && movement.IsMoving)
                    meeting.PreviousDestination = movement.CurrentDestination;
                movement.SetDestination(meeting.DealerStop);
                meeting.DirectedDealer = true;
            }

            private void EndDealerMeeting()
            {
                var meeting = _dealerMeeting;
                _dealerMeeting = null;
                if (meeting == null || !meeting.DirectedDealer || !DealerAvailable(meeting.Dealer)) return;
                var movement = meeting.Dealer.Movement;
                if (movement.IsMoving && (movement.CurrentDestination - meeting.DealerStop).sqrMagnitude > .65f * .65f)
                    return;
                if (meeting.PreviousDestination is { } previous && movement.CanGetTo(previous))
                    movement.SetDestination(previous);
                else if (movement.IsMoving) movement.Stop();
            }
        }
    }
}
