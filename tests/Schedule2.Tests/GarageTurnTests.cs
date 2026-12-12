using System.Numerics;
using Schedule2.Core.Logistics;
using Xunit;

namespace Schedule2.Tests;

public class GarageTurnTests
{
    [Theory]
    [InlineData(2.8f, -1.4f)]
    [InlineData(3.2f, -1.6f)]
    [InlineData(3.44f, -1.45f)] // Measured Veeper. Its pivot is behind the midpoint of the axles.
    [InlineData(3.65f, -1.825f)]
    public void StreetTurnClearsBothJambsBeforeBoarding(float wheelbase, float rearAxle)
    {
        foreach (float roadDepth in new[] { 9.4f, 10f, 12f, 13f, 17.5f })
        {
            var start = new Vector2(15f, roadDepth);
            var (reverseTo, track) = GarageTurn.FromStreet(start, wheelbase, rearAxle);
            Assert.Null(reverseTo);
            Assert.Equal(start, track[0]);
            Assert.Equal(new Vector2(0f, 2f - rearAxle), track[^1]);
            Assert.Equal(-Vector2.UnitY, Vector2.Normalize(track[^1] - track[^2]));
            for (int i = 1; i < track.Count; i++)
            {
                var delta = track[i] - track[i - 1];
                Assert.True(delta.LengthSquared() > .001f);
                var heading = Vector2.Normalize(delta);
                var right = new Vector2(heading.Y, -heading.X);
                var centre = (track[i - 1] + track[i]) * .5f - rearAxle * heading;
                foreach (float side in new[] { -1f, 1f })
                {
                    var jamb = new Vector2(side * GarageLayout.LiftWidth / 2, GarageLayout.LiftLength / 2) - centre;
                    float along = Math.Abs(Vector2.Dot(jamb, heading)) - 2.4f;
                    float across = Math.Abs(Vector2.Dot(jamb, right)) - .95f;
                    Assert.True(Math.Max(along, across) > .16f, $"Jamb too close to van at {centre}.");
                }
            }
        }
    }

    [Theory]
    [InlineData(9.4f, 4f)]
    [InlineData(9.4f, 7f)]
    [InlineData(10f, 4f)]
    [InlineData(10f, 7f)]
    public void ShortDrivewayLeavesRoomToMoveAwayFromTheKerbBeforeTurning(float depth, float startX)
    {
        var rear = new Vector2(startX + 1.6f, depth);
        var (reverseTo, track) = GarageTurn.FromStreet(rear, 3.2f, -1.6f);
        Assert.True(reverseTo.HasValue);
        Assert.Equal(rear.Y, reverseTo.Value.Y);
        Assert.True(reverseTo.Value.X > rear.X + 1.9f);
        int crest = 0;
        for (int i = 1; i < track.Count; i++)
            if (track[i].Y > track[crest].Y) crest = i;
        Assert.True(crest > 2);
        Assert.True(track[0].X - track[crest].X > 5f);
        Assert.True(track[crest].Y > depth);
        foreach (int i in new[] { 1, crest, crest + 1 })
        {
            var direction = Vector2.Normalize(track[i] - track[i - 1]);
            Assert.True(Vector2.Dot(direction, -Vector2.UnitX) > .998f);
        }
    }

    [Theory]
    [InlineData(-3.48f, 13f, 3.44f, -1.45f)]
    [InlineData(-1.2f, 12f, 3.2f, -1.6f)]
    [InlineData(0f, 12f, 3.2f, -1.6f)]
    [InlineData(5.5f, 12f, 3.2f, -1.6f)]
    public void LateStreetArrivalBacksUpBeforeTheTurn(float alongStreet, float depth, float wheelbase, float axle)
    {
        var (reverseTo, track) = GarageTurn.FromStreet(new Vector2(alongStreet, depth), wheelbase, axle);
        Assert.True(reverseTo.HasValue);
        Assert.Equal(reverseTo.Value, track[0]);
        Assert.True(track[0].X > alongStreet);
        Assert.Equal(depth, track[0].Y);
        Assert.Equal(-Vector2.UnitX, Vector2.Normalize(track[1] - track[0]));
        Assert.Equal(0f, track[^1].X);
    }

    [Theory]
    [InlineData(2.8f, -1.4f, false)]
    [InlineData(3.2f, -1.6f, false)]
    [InlineData(3.44f, -1.45f, false)]
    [InlineData(3.65f, -1.825f, false)]
    [InlineData(2.8f, -1.4f, true)]
    [InlineData(3.2f, -1.6f, true)]
    [InlineData(3.44f, -1.45f, true)]
    [InlineData(3.65f, -1.825f, true)]
    public void RearAxleTracksClearThePostsAndLineUpWithTheLane(float wheelbase, float rear, bool facingOut)
    {
        // The lift-facing bays use a direct approach when the van faces the lift.
        for (int i = facingOut ? 0 : 34; i <= 180; i++)
        {
            float radians = i * MathF.PI / 360;
            var outward = new Vector2(MathF.Sin(radians), MathF.Cos(radians));
            foreach (float side in new[] { -1f, 1f })
            {
                var heading = new Vector2(side * outward.X, outward.Y);
                var position = heading * GarageLayout.BayRadius;
                var turn = GarageTurn.FromBay(position, -heading, wheelbase, rear, facingOut);
                Assert.NotNull(turn);
                Assert.True(Vector2.Distance(position - heading * rear, turn.PullOut[0]) < .001f);
                Assert.True(Vector2.Distance(turn.PullOut[^1], turn.LineUp[0]) < .001f);
                Assert.Equal(0, turn.LineUp[^1].X);
                float vehicleCentre = turn.LineUp[^1].Y + (facingOut ? -rear : rear);
                Assert.InRange(vehicleCentre, 3.39f, 11.01f);

                var pullEnd = Vector2.Normalize(turn.PullOut[^1] - turn.PullOut[^2]);
                var backStart = Vector2.Normalize(turn.LineUp[1] - turn.LineUp[0]);
                var backEnd = Vector2.Normalize(turn.LineUp[^1] - turn.LineUp[^2]);
                Assert.True(Vector2.Dot(pullEnd, backStart) < -.995f);
                Assert.True((facingOut ? -backEnd.Y : backEnd.Y) > .995f);
                CheckClearance(turn.PullOut, rear, 1f);
                CheckClearance(turn.LineUp, rear, -1f);
            }
        }
    }

    [Fact]
    public void DoNotPlanABayDepartureFromInsideTheLiftOrFacingTheWall()
    {
        Assert.Null(GarageTurn.FromBay(Vector2.Zero, Vector2.UnitY, 3.2f, -1.6f));
        Assert.Null(GarageTurn.FromBay(Vector2.UnitX * GarageLayout.BayRadius, Vector2.UnitX, 3.2f, -1.6f));
    }

    private static void CheckClearance(IReadOnlyList<Vector2> path, float rear, float gear)
    {
        for (int i = 1; i < path.Count; i++)
        {
            Vector2 delta = path[i] - path[i - 1];
            Assert.InRange(delta.Length(), .001f, .351f);
            Vector2 forward = Vector2.Normalize(delta) * gear;
            Vector2 centre = (path[i - 1] + path[i]) * .5f - rear * forward;
            var right = new Vector2(forward.Y, -forward.X);

            // Project a 4.8 by 1.9 m van against the wall and lower control stations.
            float longitudinal = Math.Abs(Vector2.Dot(centre, forward)) + 2.4f;
            float lateral = Math.Abs(Vector2.Dot(centre, right)) + .95f;
            Assert.True(longitudinal * longitudinal + lateral * lateral < 15.8f * 15.8f);
            Vector2 post = new Vector2(GarageLayout.CallStationX, GarageLayout.CallStationZ) - centre;
            float along = Math.Abs(Vector2.Dot(post, forward)) - 2.4f;
            float across = Math.Abs(Vector2.Dot(post, right)) - .95f;
            Assert.True(Math.Max(along, across) > .30f, $"Post too close to van at {centre}.");
        }
    }
}
