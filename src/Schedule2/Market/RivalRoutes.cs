using System.Collections.Generic;
using System.Linq;
using S1API.Entities;
using S1API.Map;
using S1API.Map.Buildings;
using Schedule2.Core.Market;
using UnityEngine;
using UnityEngine.AI;

namespace Schedule2.Market
{
    internal static partial class RivalMarket
    {
        private sealed class Stop
        {
            internal readonly string Name;
            internal readonly Vector3 Position;
            internal readonly Vector3 Facing;

            internal Stop(string name, Vector3 position, Vector3 facing)
            {
                Name = name;
                Position = position;
                Facing = facing;
            }
        }

        private sealed class Route
        {
            internal readonly List<Stop> Stops;
            internal int Leg;

            internal Route(List<Stop> stops, int leg)
            {
                Stops = stops;
                Leg = leg;
            }
        }

        private static readonly Dictionary<string, Route> Routes = new Dictionary<string, Route>();

        internal static string[] StopsIn(Region district) => district.ToString() switch
        {
            "Westville" => new[] { "Alleyway behind Top Tattoo", "Behind the western Gas Mart",
                "Behind the construction site", "Next to the statue in the west park" },
            "Uptown" => new[] { "Behind the Crimson Canary", "Behind Handy Hank's",
                "Wharf near french restaurant", "Graveyard" },
            "Northtown" => new[] { "Behind Sauerkraut Supreme Pizzeria", "Behind Taco Ticklers", "Basketball court" },
            "Downtown" => new[] { "Behind the casino", "Behind diner", "Behind the auto shop" },
            "Docks" => new[] { "Behind the shipping containers at the docks", "Brick warehouse at the docks",
                "Behind Randy's bait & tackle", "Behind pawn shop" },
            "Suburbia" => new[] { "Behind the suburbs bus stop", "Behind green house", "Residential park" },
            _ => System.Array.Empty<string>()
        };

        private static List<Stop> ResolveStops(Region district)
        {
            var stops = new List<Stop>();
            var station = Building.Get<PoliceStation>();
            var policeStation = station == null ? null : GameBridge.GetMember(station, "_gameBuilding") as Component;
            foreach (string name in StopsIn(district))
            {
                var stand = DeliveryLocation.GetByName(name)?.CustomerStandPoint;
                if (stand == null || !NavMesh.SamplePosition(stand.position, out var hit, 1.4f, NavMesh.AllAreas)) continue;
                if (policeStation != null && (policeStation.transform.position - hit.position).sqrMagnitude < 35f * 35f)
                    continue;
                stops.Add(new Stop(name, hit.position, stand.forward));
            }
            return stops;
        }

        private static void UpdateRoute(int now, RivalDealer dealer, NPC? npc, Region district, ref MapPOI? pin)
        {
            if (npc == null) return;
            int leg = (now + (npc is NicoCruz ? 50 : 0)) / 105;
            if (!Routes.TryGetValue(npc.ID, out var route))
            {
                var stops = ResolveStops(district);
                if (stops.Count == 0 || !npc.IsConscious)
                {
                    SetVisible(npc, false);
                    return;
                }

                var first = stops[leg % stops.Count];
                npc.Region = district;
                npc.Movement.Warp(first.Position);
                npc.Movement.FacePoint(first.Position + first.Facing);
                SetVisible(npc, true);
                Routes[npc.ID] = route = new Route(stops, leg);
                Logger.Msg($"{npc.FullName} started near {first.Name}. Route stops: {string.Join(", ", stops.Select(stop => stop.Name))}.");
            }

            if (pin == null || pin.IsRemoved) pin = PinDealer(npc);
            if (route.Leg == leg || dealer.Contest != null || !Outside(npc) || now - dealer.LastImpactMinute < 60 ||
                (npc is NicoCruz && Time.realtimeSinceStartup - _nicoDefendedAt < 20f)) return;

            route.Leg = leg;
            for (int offset = 0; offset < route.Stops.Count; offset++)
            {
                var next = route.Stops[(leg + offset) % route.Stops.Count];
                if ((npc.Position - next.Position).sqrMagnitude < 4f || !npc.Movement.CanGetTo(next.Position)) continue;
                npc.Movement.SetDestination(next.Position);
                Logger.Msg($"{npc.FullName} walking to {next.Name} at {next.Position}.");
                return;
            }
        }
    }
}
