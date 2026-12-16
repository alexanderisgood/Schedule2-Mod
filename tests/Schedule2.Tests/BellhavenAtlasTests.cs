using static Schedule2.Core.Bellhaven.BellhavenPlan;
using Xunit;

namespace Schedule2.Tests;

public class BellhavenAtlasTests
{
    [Fact]
    public void OnlyTheApproachRoadPaintsOverTheNativeMap()
    {
        var sheet = DrawCoast();
        for (int col = 0; col < CoastWidth; col++)
        {
            float x = CoastLeft + (col + .5f) / PixelsPerMetre;
            if (x >= 10.49f + 1024/Scale - .5f) break;
            for (int row = 0; row < CoastHeight; row++)
            {
                float z = CoastBottom + (row + .5f) / PixelsPerMetre;
                Assert.Equal(OnRoad(x, z), sheet[row*CoastWidth+col] != Ink.Clear);
            }
        }
    }

    [Fact]
    public void WardNamesAndProgressSitOverOpenWaterClearOfMeetingPins()
    {
        var sheet = DrawCoast();
        Assert.Equal(Wards.Length, WardLabels.Length);
        foreach (var p in WardLabels)
        {
            int left = (int)((X+p.x-CoastLeft-WardLabelWidth/2)*PixelsPerMetre);
            int bottom = (int)((Z+p.z-CoastBottom-WardLabelHeight/2)*PixelsPerMetre);
            for (int y = 0; y < WardLabelHeight*PixelsPerMetre; y++)
            for (int x = 0; x < WardLabelWidth*PixelsPerMetre; x++)
                Assert.Equal(Ink.Water, sheet[(bottom+y)*CoastWidth+left+x]);

            foreach (var person in People)
            {
                var point = person.Dealer ? person.Handoff : person.Meeting;
                Assert.True(Math.Abs(point.x-p.x) > WardLabelWidth/2 + 6 ||
                            Math.Abs(point.z-p.z) > WardLabelHeight/2 + 6, person.Id);
            }
        }
    }

    [Fact]
    public void CrosswalksMatchTheSurveyAndLanesDoNotCutAcrossTheAvenue()
    {
        var atlas = DrawAtlas();
        foreach (var (road, station) in Crosswalks)
            Assert.Equal(Ink.Landmark, atlas[AtlasIndex(Streets[road].Path[station])]);
        Assert.Equal(Ink.Avenue, atlas[AtlasIndex(Streets[7].Path[0])]);
    }
}
