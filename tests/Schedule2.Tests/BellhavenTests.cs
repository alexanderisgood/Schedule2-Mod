using System;
using System.Collections.Generic;
using System.Linq;
using Schedule2.Core.Market;
using Xunit;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Tests;

public class BellhavenTests
{
    [Fact]
    public void DealerTerritoriesFitTheNativeTenAssignments()
    {
        Assert.Equal(4, Wards.Length);
        Assert.Equal(40, People.Count(p => !p.Dealer));
        Assert.Equal(4, People.Count(p => p.Dealer));
        Assert.Equal(44, People.Select(p => p.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(People.Length, People.Select(p => p.First + " " + p.Last).Distinct().Count());
        foreach (int zone in Enumerable.Range(0, Wards.Length))
        {
            var here = People.Where(p => p.WardIndex == zone).ToArray();
            var dealer = Assert.Single(here, p => p.Dealer);
            Assert.Equal(10, here.Count(p => !p.Dealer));
            Assert.Equal(here.Where(p => !p.Dealer).Select(p => p.Id), dealer.Connections());
            Assert.InRange(dealer.District.Cut, .01f, .5f);
            Assert.True(dealer.District.Fee > 0);
            Assert.Equal(10, here.Where(p => !p.Dealer).Select(p => p.MeetingName).Distinct().Count());
        }
    }

    [Fact]
    public void SavedContractAndHomeKeysAreStableOnBothPeers()
    {
        var guids = new HashSet<Guid>();
        for (int i=0; i<People.Length; i++)
        {
            var p = People[i];
            Assert.Equal(i, p.Index);
            Assert.Same(p, Find(p.Id.ToUpperInvariant()));
            Assert.True(guids.Add(Guid.ParseExact(p.Dealer ? p.HouseId : p.LocationId, "D")));
        }
        Assert.Equal("be11a001-2230-4570-a401-100000000000", Find("schedule2_bh_pia")!.LocationId);
        Assert.Equal("be11a002-2230-4570-a401-100000000003", Find("schedule2_bh_mace")!.HouseId);
        Assert.Null(Find("pia"));
        Assert.Null(Find(null));
    }

    [Fact]
    public void EachContactTreeIsReachableBeforeRecruitment()
    {
        foreach (var zone in Wards)
        {
            var starter = People.Single(p => p.District == zone && p.Slot == 0);
            var visited = new HashSet<string>();
            var queue = new Queue<Resident>();
            queue.Enqueue(starter);
            while (queue.TryDequeue(out var p))
            {
                if (!visited.Add(p.Id)) continue;
                var links = p.Connections().ToArray();
                Assert.Equal(links.Length, links.Distinct().Count());
                foreach (string id in links)
                {
                    var next = Find(id)!;
                    Assert.NotSame(p, next);
                    Assert.Same(zone, next.District);
                    Assert.Contains(p.Id, next.Connections());
                    if (!next.Dealer) queue.Enqueue(next);
                }
            }
            Assert.Equal(10, visited.Count);
        }
    }

    [Fact]
    public void StartsAtTheQuayAndFollowsMainlandProgress()
    {
        Assert.Equal(new[] { "Northtown", "Westville", "Downtown", "Docks" }, Regions);
        Assert.True(CanIntroduce(0,true,0));
        for (int i=0;i<Wards.Length;i++)
        {
            Assert.False(CanIntroduce(i,false,10));
            if (i>0) Assert.False(CanIntroduce(i,true,2));
            Assert.True(CanIntroduce(i,true,3));
        }
    }

    [Fact]
    public void EveryMarketIncludesVanillaAndExpansionDemand()
    {
        var buyers = People.Where(p => !p.Dealer).ToArray();
        foreach (var p in buyers)
        {
            Assert.InRange(p.Time / 100, 7, 23);
            Assert.InRange(p.Time % 100, 0, 59);
            Assert.True(p.Budget > 0);
            Assert.NotEqual(p.Favorite, p.Secondary);
            Assert.True(p.Affinity(p.Favorite) > p.Affinity(p.Secondary));
            foreach (var family in Enum.GetValues<Family>()) Assert.InRange(p.Affinity(family), -1f, 1f);
        }
        foreach (var zone in Wards)
        foreach (var family in Enum.GetValues<Family>())
            Assert.Contains(buyers, p => p.District == zone && p.Affinity(family) >= .68f);
        var directory = CustomerDirectory.Index(buyers.Select(p => new CustomerContact {
            Id=p.Id, Name=p.First+" "+p.Last, Area="Bellhaven / "+p.District.Name }));
        Assert.Equal(40, directory.Length);
        Assert.Equal(4, directory.Select(c=>c.Area).Distinct().Count());
    }

    [Fact]
    public void RoutesStayInZoneOnLandAndProjectInsideThePhone()
    {
        Assert.False(Contains(144.6f,-100.3f));
        Assert.True(Contains(X+LandingX,Z+LandingZ));
        Assert.Equal(0, Zone(X+LandingX,Z+LandingZ));
        var squares = new HashSet<(float,float)>();
        foreach(var p in People)
        {
            var stops = p.Dealer ? new[] {p.Home,p.Work,p.Threshold} :
                new[] {p.Home,p.Work,p.Evening,p.Meeting,p.Approach,p.Handoff};
            foreach(var stop in stops)
            {
                float x=X+stop.x, z=Z+stop.z;
                Assert.True(Contains(x,z));
                Assert.Equal(p.WardIndex, Zone(x,z));
                Assert.True(OnBank(stop,p.WardIndex<2 ? SouthBank:NorthBank));
                Assert.True(CanResume(stop));
                var map=Project(x,z);
                Assert.InRange(map.x,1024-EastExtension/2,1024+EastExtension/2);
                Assert.InRange(map.y,-1024,1024);
                Assert.InRange(Math.Abs(stop.x-(map.x-MapX)/Scale),0,.0001f);
                Assert.InRange(Math.Abs(stop.z-(map.y-MapY)/Scale),0,.0001f);
                Assert.InRange(AtlasIndex(stop),0,AtlasWidth*AtlasHeight-1);
            }
            if (!p.Dealer)
            {
                Assert.True(squares.Add(p.Meeting));
                Assert.True(squares.Add(p.Approach));
            }
        }
    }

    [Fact]
    public void FrontDoorsAndHandoffsFollowEachShopRotation()
    {
        Assert.Equal(People.Length,Addresses.Length);
        foreach(var p in People)
        {
            Point normal=p.Address.Facing;
            Point home=p.Home, entrance=p.Threshold, meeting=p.Meeting, approach=p.Approach, dealer=p.Handoff;
            Assert.InRange((home-entrance-normal*.7f).Length,0,.0001f);
            Assert.InRange((meeting-approach-normal.Right*2.8f).Length,0,.0001f);
            Assert.InRange((dealer-meeting-normal*1.2f).Length,0,.0001f);
        }
    }

    [Fact]
    public void BuildingsAreOnLevelGroundAndDoNotIntersect()
    {
        Point[] Corners(Lot l) => new[] { l.Position(-l.Width/2,-l.Depth),l.Position(l.Width/2,-l.Depth),
            l.Position(l.Width/2,0),l.Position(-l.Width/2,0) };
        bool Separate(Point[] a,Point[] b,Point axis)
        {
            float Dot(Point p) => p.x*axis.x+p.z*axis.z;
            return a.Max(Dot)<b.Min(Dot) || b.Max(Dot)<a.Min(Dot);
        }
        var lots=Addresses.Concat(Terraces).ToArray();
        for(int i=0;i<lots.Length;i++)
        {
            var lot=lots[i];
            var bank=OnBank(lot.Front,NorthBank)?NorthBank:SouthBank;
            var corners=Corners(lot);
            foreach(var p in corners)
            {
                Assert.True(OnBank(p,bank));
                Assert.InRange(Math.Abs(Ground(p.x,p.z)-Ground(lot.Front.x,lot.Front.z)),0,.3f);
            }
            foreach(var street in Streets.Where(r=>r.Kind!=Way.Rail))
            foreach(var p in street.Path)
            {
                Point d=p-lot.Front;
                Point right=lot.Facing.Right;
                float u=d.x*right.x+d.z*right.z;
                float v=d.x*lot.Facing.x+d.z*lot.Facing.z;
                Point separation=(u-Math.Clamp(u,-lot.Width/2,lot.Width/2),v-Math.Clamp(v,-lot.Depth,0));
                Assert.True(separation.Length>=street.Width/2,$"Building {i} blocks street at {p.x}, {p.z}");
            }
            for(int j=0;j<i;j++)
            {
                var earlier=Corners(lots[j]);
                var axes=new[]{lot.Facing,lot.Facing.Right,lots[j].Facing,lots[j].Facing.Right};
                Assert.True(axes.Any(axis=>Separate(corners,earlier,axis)),$"Overlap at lots {i}, {j}");
            }
        }
    }

    [Fact]
    public void PhoneMapMatchesTheChannelCrossingsHousesAndMarket()
    {
        var atlas=DrawAtlas();
        Assert.Equal(AtlasWidth*AtlasHeight,atlas.Length);
        Assert.Equal(Ink.Market,atlas[AtlasIndex((-45,-66))]);
        Assert.Equal(Ink.Landmark,atlas[AtlasIndex(ClockSquare)]);
        var cottages = DrawAtlas(businessesOpen:false);
        Assert.Equal(Ink.Roof,cottages[AtlasIndex(Puffs.Position(0,-Puffs.Depth/2))]);
        Assert.Equal(Ink.Landmark,cottages[AtlasIndex(Corner.Position(0,-Corner.Depth/2))]);
        foreach(var lot in Addresses.Concat(Terraces))
        {
            var ink = lot.Equals(Puffs) ? Ink.Blossom : lot.Equals(Corner) ? Ink.Landmark : Ink.Roof;
            Assert.Equal(ink,atlas[AtlasIndex(lot.Position(0,-lot.Depth/2))]);
        }
        foreach(var (x,s,n,width) in Bridges)
        {
            for(float z=s;z<n;z+=.25f)
                Assert.Equal(Ink.Avenue,atlas[AtlasIndex((x,z))]);
            Assert.Equal(Ink.Water,atlas[AtlasIndex((x+width*.5f+1,(s+n)*.5f))]);
        }
        foreach(var p in People)
            Assert.NotEqual(Ink.Water,atlas[AtlasIndex(p.Home)]);
        Assert.Equal(-1,AtlasIndex((-200,0)));
    }

    [Fact]
    public void ManorRoadJoinsTheOriginalStreetAndTheQuayAtGrade()
    {
        Assert.Equal(4.01f,RoadHeight(RoadStart),3);
        Assert.Equal(-105,RoadZ(RoadStart));
        Assert.Equal(296,QuayX);
        Assert.Equal(-94,RoadZ(QuayX));
        var start=Streets[0].Path[0];
        Assert.Equal(QuayX,X+start.x);
        Assert.Equal(QuayZ,Z+start.z);
        Assert.Equal(Y+Ground(start.x,start.z),RoadHeight(QuayX),3);
        Assert.True(OnBank((start.x+.01f,start.z-RoadHalfWidth),SouthBank));
        Assert.True(OnBank((start.x+.01f,start.z+RoadHalfWidth),SouthBank));
        for(float x=RoadStart;x<=QuayX;x+=.25f)
        {
            Assert.InRange(Math.Abs(RoadHeight(x)-RoadHeight(x-.25f)),0,.116f);
            Assert.InRange(Math.Abs(RoadZ(x)-RoadZ(x-.25f)),0,.064f);
            Assert.InRange(RoadHeight(x),-3.601f,4.011f);
            if(x>=163.5f && x<=191) Assert.True(RoadHeight(x)+Headroom<1.2f);
            if(x>=245) Assert.Equal(Y,RoadHeight(x),3);
        }
    }

    [Fact]
    public void SavesStayOnBothFootwaysAndBothLanes()
    {
        for(float x=RoadStart;x<=QuayX;x+=.5f)
        {
            foreach(float lane in new[]{-3.75f,-1.5f,0,1.5f,3.75f})
            {
                float z=RoadZ(x)+lane;
                Assert.True(OnRoad(x,z));
                Assert.True(CanResume((x-X,z-Z)));
            }
            Assert.False(OnRoad(x,RoadZ(x)+RoadHalfWidth+.1f));
        }
        Assert.False(CanResume((QuayX-X-1,QuayZ-Z+6)));
        Assert.False(OnRoad(RoadStart-1,StartZ));
    }

    [Fact]
    public void PhoneMapUsesOneScaleFromTheManorToBellhaven()
    {
        var coast=DrawCoast();
        Ink At(float x,float z) => coast[(int)((z-CoastBottom)*PixelsPerMetre)*CoastWidth+
            (int)((x-CoastLeft)*PixelsPerMetre)];
        Assert.Equal(CoastWidth*CoastHeight,coast.Length);
        Assert.Equal(Ink.Clear,At(160,StartZ+16));
        Assert.Equal(Ink.Market,At(X-45,Z-66));
        Assert.Equal(Ink.Landmark,At(X+ClockSquare.x,Z+ClockSquare.z));
        Assert.Equal(-EastExtension/2,Project(10.49f,-3.69f).x);
        Assert.Equal(0,Project(10.49f,-3.69f).y);
        for(float x=RoadStart;x<=QuayX+8;x+=.5f)
        {
            float z=RoadZ(x);
            Assert.True(At(x,z) is Ink.Avenue or Ink.Landmark,$"Map gap at {x}");
            Assert.InRange(Math.Abs(Project(x+.5f,z).x-Project(x,z).x-Scale*.5f),0,.00025f);
            Assert.Equal(Project(x,z).y,Project(x+.5f,z).y);
        }
    }

    [Fact]
    public void RoadsCrossBothBanksWithoutSteepSteps()
    {
        Assert.Equal(3,Bridges.Length);
        Assert.Equal(5f,Ground(-52,47));
        foreach(var road in Streets)
        {
            var prev=road.Path[0];
            foreach(var p in road.Path.Skip(1))
            {
                Assert.True(OnBank(p,NorthBank) || OnBank(p,SouthBank) ||
                    Bridges.Any(b=>Math.Abs(p.x-b.x)<b.width*.5f && p.z>=b.south && p.z<=b.north));
                Assert.InRange(Math.Abs(Ground(p.x,p.z)-Ground(prev.x,prev.z)),0,(p-prev).Length/3+.001f);
                prev=p;
            }
        }
    }

    [Fact]
    public void OldWaterfrontSaveIsRescuedButCurrentStreetsAndBridgesRemainValid()
    {
        Assert.False(CanResume((-13,-80)));
        Assert.True(CanResume((LandingX,LandingZ)));
        foreach(var lot in Addresses.Concat(Terraces))
            Assert.False(CanResume(lot.Position(0,-lot.Depth*.5f)));
        foreach(var (x,s,n,w) in Bridges)
        {
            Assert.True(CanResume((x,(s+n)/2)));
            Assert.False(CanResume((x+w,(s+n)/2)));
        }
    }

    [Fact]
    public void NeighboursMeetInPairsAwayFromTheDoorsteps()
    {
        Assert.Equal(CustomersPerWard*Wards.Length,Dusk.Length);
        Assert.Equal(Dusk.Length,Dusk.Distinct().Count());
        for(int i=0;i<Dusk.Length;i+=2)
        {
            var first=People[i+i/CustomersPerWard];
            var second=People[first.Index+1];
            Assert.InRange((first.EveningFacing+second.EveningFacing).Length,0,.0001f);
            Assert.InRange(first.EveningFacing.Length,.9999f,1.0001f);
            Assert.InRange((Dusk[i]-Dusk[i+1]).Length,1.5f,3.7f);
            Assert.Equal(i/CustomersPerWard,Zone(X+Dusk[i+1].x,Z+Dusk[i+1].z));
        }
    }
}
