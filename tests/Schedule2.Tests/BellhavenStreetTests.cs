using System;
using System.Collections.Generic;
using System.Linq;
using Schedule2.Core.Bellhaven;
using Xunit;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Tests;

public class BellhavenStreetTests
{
    [Fact]
    public void FreightSidingClearsTheFootpathAndFitsTheParkedCars()
    {
        var rail = Assert.Single(Streets, s => s.Kind == Way.Rail);
        foreach (var road in Streets.Where(s => s.Kind is Way.Avenue or Way.Lane))
        foreach (var p in road.Path)
        for (int i=1; i<rail.Path.Length; i++)
        {
            var a = rail.Path[i-1];
            var v = rail.Path[i]-a;
            var t = Math.Clamp(((p.x-a.x)*v.x+(p.z-a.z)*v.z)/(v.x*v.x+v.z*v.z),0,1);
            Assert.True((p-(a+v*t)).Length > (rail.Width+road.Width)/2 + 1.72f);
        }
        for (int i=0; i<FreightStops.Length; i++)
        {
            var (centre,forward) = FreightCar(i);
            Assert.Equal(rail.Path[FreightStops[i]].Pair,centre.Pair);
            Assert.InRange(forward.Length,.999f,1.001f);
            if (i>0) Assert.True((centre-FreightCar(i-1).centre).Length > 8.6f);
        }
    }

    [Fact]
    public void AnIntersectingKerbSplitsTheAdjacentRoadEdgeToo()
    {
        var floor = new PavingMesh<int>(p => -Math.Max(0, 1-Math.Abs(p.x-2)));
        floor.Add(0,(0,0),(4,0),(0,2),followProfile:true);
        floor.Add(1,(4,0),(0,0),(0,-2));
        var seams = new[]{ new HashSet<(float,float)>(), new HashSet<(float,float)>() };
        floor.Draw((paint,a,b,c) =>
        {
            foreach (var point in new[]{a,b,c})
                if (point.At.z == 0) seams[paint].Add((point.At.x,point.Height));
        });
        Assert.Contains((2f,-1f),seams[0]);
        Assert.True(seams[0].SetEquals(seams[1]));
    }

    [Fact]
    public void PavementEdgesRunForwardOnBothSidesOfEveryBend()
    {
        foreach (var road in Streets.Where(r => r.Kind is Way.Avenue or Way.Lane))
        for (int i=1; i<road.Path.Length; i++)
        {
            Point u = StreetGrade.Side(road,i-1), v = StreetGrade.Side(road,i);
            foreach (int side in new[] { -1, 1 })
            {
                float radius = side * (road.Width/2 + (road.Kind == Way.Avenue ? 1.72f : 1.44f));
                var edge = road.Path[i] + v*radius - (road.Path[i-1] + u*radius);
                Assert.True(edge.x*u.z < edge.z*u.x && edge.x*v.z < edge.z*v.x,
                    $"Fold at {road.Path[i].Pair} on side {side}");
            }
        }
    }

    [Fact]
    public void RoadDropsBelowTheWalkAndMeetsItAtCrossingsAndBridges()
    {
        var grade = StreetGrade.Shared;
        var first = Streets[0];
        var u = StreetGrade.Side(first,30);
        var p = first.Path[30];
        Assert.Equal(StreetGrade.Depth, grade.Drop(p), 4);
        foreach (int side in new[] { -1, 1 })
        {
            var kerb = p + u * (side*first.Width/2);
            Assert.Equal(StreetGrade.Depth, grade.Drop(kerb), 4);
            Assert.Equal(StreetGrade.Depth/2, grade.Drop(kerb + u*(side*StreetGrade.Bevel/2)), 3);
            Assert.Equal(0, grade.Drop(kerb + u*(side*.5f)));
        }
        foreach (var (index,station) in Crosswalks)
        {
            var road = Streets[index];
            for (float x=-road.Width/2-.5f; x<=road.Width/2+.5f; x+=.1f)
            {
                var at = road.Path[station] + StreetGrade.Side(road,station)*x;
                Assert.Equal(Ground(at.x,at.z), grade.Height(at), 4);
            }
        }
        foreach (var (x,south,north,_) in Bridges)
        {
            for (float offset=-2.25f; offset<=2.25f; offset+=.25f)
            {
                Assert.Equal(0, grade.Drop((x+offset,south)), 4);
                Assert.Equal(0, grade.Drop((x+offset,north)), 4);
            }
        }
        Assert.Equal(0, grade.Drop(first.Path[0]));
    }

    [Fact]
    public void PavingStitchesBothSidesOfABendAtATJunction()
    {
        var floor = new PavingMesh<int>(p => Math.Min(0,Math.Abs(p.x-2)-1));
        floor.Add(0,(0,0),(4,0),(0,2));
        floor.Add(1,(0,0),(0,-2),(2,0));
        floor.Add(1,(2,0),(0,-2),(4,0));
        int count = 0;
        float area = 0;
        floor.Draw((_,a,b,c) =>
        {
            var bend = Assert.Single(new[]{a,b,c}, corner => corner.At.Pair == (2f,0f));
            Assert.Equal(-1,bend.Height);
            Point u = b.At-a.At, v = c.At-a.At;
            area += (u.x*v.z - u.z*v.x)/2;
            count++;
        });
        Assert.Equal(4,count);
        Assert.Equal(8,area);
    }

    [Fact]
    public void StreetReservationsCutOnlyTheUnderlyingBank()
    {
        var plan = new PavingPlan<int>();
        plan.Add(0, 1, (0,0),(4,0),(4,4),(0,4));
        plan.Mask(2, (0,0),(2,0),(2,4),(0,4));
        plan.Add(1, 3, (0,0),(1,0),(1,4),(0,4));
        var areas = new float[2];
        plan.Draw((i,a,b,c) =>
            areas[i] += ((b.x-a.x)*(c.z-a.z) - (b.z-a.z)*(c.x-a.x)) / 2);
        Assert.Equal(new float[] {8,4},areas);
    }

    [Fact]
    public void EachShiftHasValidClockTimesAndAReachableDestination()
    {
        foreach (var resident in People)
        {
            var stops = Routine(resident).ToArray();
            Assert.Equal(stops, Routine(resident).ToArray());
            Assert.Equal(Activity.Home, stops[0].Task);
            Assert.Contains(stops, s => s.Task == Activity.Work);
            Assert.Contains(stops, s => s.Task is Activity.Errand or Activity.Phone);
            Assert.Equal(resident.Dealer ? Activity.Home : Activity.Rest, stops[^1].Task);
            for (int i = 0; i < stops.Length; i++)
            {
                var stop = stops[i];
                Assert.InRange(stop.Time / 100, 7, 23);
                Assert.InRange(stop.Time % 100, 0, 59);
                Assert.Equal(stop.Minute, stop.Time / 100 * 60 + stop.Time % 100);
                Assert.True(CanResume(stop.Place), resident.Id + " " + stop.Task);
                Assert.InRange(stop.Facing.Length, .99f, 1.01f);
                if (i > 0)
                {
                    Assert.True(stop.Minute >= stops[i-1].Minute + stops[i-1].Duration + 10);
                    Assert.True((stop.Place - stops[i-1].Place).Length > 1);
                }
            }
            if (!resident.Dealer)
            {
                Assert.Equal(stops[0].Minute + 1440, stops[^1].Minute + stops[^1].Duration);
                Assert.Equal(resident.Threshold, stops[^1].Place.Pair);
            }
        }
        Assert.True(Routine(People[0]).First().Time < Routine(People[PeoplePerWard]).First().Time);
    }

    [Fact]
    public void EveningPairsFaceOneAnotherAndShiftsDoNotShareStandingSpace()
    {
        var all = People.Select(p => Routine(p).ToArray()).ToArray();
        foreach (var p in People.Where(p => !p.Dealer))
        {
            var a = all[p.Index].Single(s => s.Task == Activity.Meet);
            var b = all[p.WardIndex * PeoplePerWard + (p.Slot ^ 1)].Single(s => s.Task == Activity.Meet);
            Assert.Equal(a.Minute, b.Minute);
            Assert.True(((b.Place-a.Place).Unit - a.Facing).Length < .001f);
        }

        var occupied = new List<(int start, int end, Point at, string id)>();
        foreach (var p in People)
        {
            var stops = all[p.Index];
            for (int i = 0; i < stops.Length; i++)
            {
                var s = stops[i];
                if (s.Task == Activity.Rest) continue;
                int end = i == stops.Length-1 ? 1440 : stops[i+1].Minute;
                foreach (var prev in occupied)
                    if (prev.start < end && s.Minute < prev.end)
                        Assert.True((s.Place - prev.at).Length > .8f, p.Id + " near " + prev.id + " at " + s.Time);
                occupied.Add((s.Minute, end, s.Place, p.Id));
            }
        }
    }

    [Fact]
    public void HouseholdAndContractRegistriesHaveSeparatePersistentKeys()
    {
        var ids = new HashSet<Guid>();
        var houses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in People)
        {
            Assert.True(houses.Add(p.HomeName));
            Assert.True(ids.Add(Guid.Parse(p.HouseId)));
            if (!p.Dealer) Assert.True(ids.Add(Guid.Parse(p.LocationId)));
        }
        Assert.Equal(84, ids.Count);
    }

    [Fact]
    public void LaundryUsesAnUnassignedLevelLotAndPreservesIndoorSaves()
    {
        var door = Laundry.Position(0,1.1f);
        var centre = Laundry.Position(0,-Laundry.Depth/2);
        Assert.Equal(0, Zone(X + door.x, Z + door.z));
        Assert.True(CanResume(door));
        Assert.False(CanResume(centre));
        Assert.True(CanResume(centre, businessesOpen:true));
        Assert.Contains(People.SelectMany(Routine), s => (s.Place-door).Length < 3);
        foreach (var lot in Addresses.Concat(Terraces.Where((_,i) => i != 0 && i != PuffsLot)))
            Assert.False(CanResume(lot.Position(0,-lot.Depth/2), businessesOpen:true));
        Assert.Equal("schedule2_quaylaundry", LaundryCode);
    }

    [Fact]
    public void NewShopsHaveIndependentKeysAndReachableErrands()
    {
        Assert.Equal(3, new[] { LaundryCode, PuffsCode, CornerCode }.Distinct().Count());
        Assert.Equal((Laundry.Width,Laundry.Depth), (Puffs.Width,Puffs.Depth));
        var inside = Puffs.Position(0,-Puffs.Depth/2);
        Assert.True(CanResume(inside, businessesOpen:true));
        Assert.False(CanResume(inside));
        Assert.False(CanResume(Corner.Position(0,-1), businessesOpen:true));
        foreach (var shop in new[] { Corner, Puffs })
        {
            Assert.True(CanResume(shop.Position(0,1.1f)));
            Assert.Contains(People.SelectMany(Routine), s => s.Task == Activity.Errand &&
                (s.Place-shop.Position(0,1.1f)).Length < 3);
        }
    }

    [Fact]
    public void AvenueStartsOnTheBridgeWithContinuousGradeAndTextureScale()
    {
        var first = Streets[0];
        Assert.Equal(2 * LaneEdge, first.Width);
        Assert.Equal((QuayX-X, QuayZ-Z), first.Path[0].Pair);
        Assert.Equal(first.Path[0].z, first.Path[1].z);
        Assert.Equal(Y, RoadHeight(QuayX));
        Assert.Equal(4.08f, RoadHeight(RoadStart) + Kerb(RoadStart), 4);
        Assert.Equal(.09f, Kerb(Portal), 4);
        Assert.Equal(0, Kerb(QuayX));
        Assert.Equal(0, AsphaltV(0));
        Assert.Equal(-1, AsphaltV(5));
        for (float x = RoadStart; x < QuayX; x += .5f)
            Assert.InRange(Math.Abs(Kerb(x+.5f)-Kerb(x)),0,.021f);
    }

    [Fact]
    public void ClosingAPavementOutlineDoesNotDoublePaintTheUnderlyingRoad()
    {
        var plan = new PavingPlan<int>();
        plan.Add(0, 0, (0,0),(4,0),(4,4),(0,4));
        plan.Add(1, 1, (0,0),(2,0),(2,0),(2,4),(0,4),(0,0));
        var areas = new float[2];
        plan.Draw((i,a,b,c) =>
            areas[i] += ((b.x-a.x)*(c.z-a.z) - (b.z-a.z)*(c.x-a.x)) / 2);
        Assert.Equal(new float[] { 8, 8 }, areas);
    }

    [Fact]
    public void PavingRemovesHiddenAreasRegardlessOfWindingAndInsertionOrder()
    {
        var plan = new PavingPlan<int>();
        plan.Add(1, 5, (-20,-3),(-20,3),(20,3),(20,-3));
        plan.Add(0, 0, (-20,-20),(20,-20),(20,20),(-20,20));
        plan.Add(2, 5, (-3,-20),(-3,20),(3,20),(3,-20));
        plan.Add(3, 6, (0,-2),(2,0),(0,2),(-2,0));
        plan.Add(4, 6, (-2,0),(0,2),(2,0),(0,-2));
        plan.Add(5, 7, (1,1),(1,1),(1,1));
        var areas = new float[6];
        plan.Draw((i,a,b,c) =>
        {
            float area = ((b.x-a.x)*(c.z-a.z) - (b.z-a.z)*(c.x-a.x)) / 2;
            Assert.True(area > 0);
            areas[i] += area;
        });
        Assert.Equal(new float[] {1156,204,232,0,8,0}, areas);
    }
}
