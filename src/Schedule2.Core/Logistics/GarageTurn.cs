using System;
using System.Collections.Generic;
using System.Numerics;

namespace Schedule2.Core.Logistics
{
    /// <summary>Rear-axle paths between the street, the lift and the B1 parking bays.</summary>
    public sealed class GarageTurn
    {
        public IReadOnlyList<Vector2> PullOut { get; }
        public IReadOnlyList<Vector2> LineUp { get; }

        private GarageTurn(List<Vector2> pullOut, List<Vector2> lineUp)
        {
            PullOut = pullOut;
            LineUp = lineUp;
        }

        // Positive X points back up the street the van arrived on. Positive Y
        // points out through the shutter. Follow the tyre line around the corner
        // so the front of the van has room to swing before it reaches the posts.
        public static (Vector2? ReverseTo, IReadOnlyList<Vector2> Entry) FromStreet(
            Vector2 rear, float wheelbase, float rearAxle)
        {
            float radius = Math.Max(5.6f, wheelbase * 1.62f);
            float depth = Math.Max(rear.Y, radius + GarageLayout.LiftLength * .5f + .65f);
            // Back up straight when there isn't enough street left. Reversing
            // diagonally to the next lane can leave the van across the jamb.
            float shift = depth - rear.Y;
            float lead = 1.6f + MathF.Sqrt(5.3f * radius * shift);
            Vector2? reverseTo = rear.X < radius + lead ? new Vector2(radius + lead + 2f, rear.Y) : null;
            Vector2 start = reverseTo ?? rear;
            var entry = new List<Vector2> { start };
            if (shift > .01f)
            {
                // Ease out from the kerb and meet the arc tangent to the road.
                float length = start.X - radius;
                int count = (int)Math.Ceiling(length / .35f);
                for (int i = 1; i < count; i++)
                {
                    float t = (float)i / count;
                    entry.Add(new Vector2(start.X - length * t, start.Y + shift * t * t * (3f - 2f * t)));
                }
            }
            int steps = (int)Math.Ceiling(.5f * MathF.PI * radius / .35f);
            for (int i = 0; i < steps; i++)
            {
                float angle = i * .5f * MathF.PI / steps;
                entry.Add(new Vector2(radius * (1f - MathF.Sin(angle)),
                    depth - radius * (1f - MathF.Cos(angle))));
            }
            entry.Add(new Vector2(0f, depth - radius));
            // The boarding controller handles the last two metres and lift call.
            entry.Add(new Vector2(0f, 2f - rearAxle));
            return (reverseTo, entry);
        }

        // Both paths are ordered from bay to lift. For parking, follow them in
        // reverse order. Positive Y points out through the selected shutter.
        public static GarageTurn? FromBay(Vector2 position, Vector2 forward, float wheelbase,
            float rearAxle, bool facingOut = false)
        {
            if (position.Y < -.01f || position.LengthSquared() < 9f * 9f ||
                Vector2.Dot(position, forward) > -.90f * position.Length()) return null;
            // Mirror across the lift lane to handle both sides with the same turn.
            float side = position.X < 0 ? -1f : 1f;
            position.X *= side;
            forward.X *= side;
            float radius = Math.Max(5.5f, wheelbase * 1.55f);
            Vector2 start = position + rearAxle * forward;
            // Across the lift, the van needs 7.3 m to round the post. In line
            // with the shutter it can start the turn after 3.4 m.
            float staging = facingOut ? 7.3f + 3.9f * forward.Y : 11f;
            var end = new Vector2(0, staging + (facingOut ? rearAxle : -rearAxle));
            Vector2 first = start - radius * Left(forward);
            Vector2 last = end - new Vector2(radius, 0);
            Vector2 delta = last - first;
            float separation = delta.LengthSquared();
            var pullOut = new List<Vector2> { Point(start) };
            var lineUp = new List<Vector2>();

            if (facingOut)
            {
                // The van came off the platform nose first. An internal tangent
                // connects opposite turns, leaving a straight run across the aisle.
                float straight = separation - 4f * radius * radius;
                if (straight <= 0) return null;
                var offset = radius * (Left(delta) * MathF.Sqrt(straight) + 2f * radius * delta) / separation;
                Vector2 leave = first + offset;
                Vector2 reverse = last - offset;
                if (!Arc(pullOut, first, start, leave, -1)) return null;
                int steps = (int)Math.Ceiling(MathF.Sqrt(straight) / .35f);
                for (int i = 1; i <= steps; i++)
                    pullOut.Add(Point(Vector2.Lerp(leave, reverse, (float)i / steps)));
                lineUp.Add(Point(reverse));
                if (!Arc(lineUp, last, reverse, end, -1)) return null;
            }
            else
            {
                // A third circle touches both outer circles. The midpoints between
                // centres give the steering transition and the reversing point.
                if (separation < .01f || separation >= 16f * radius * radius) return null;
                Vector2 middle = (first + last) / 2f + Left(delta)
                    * MathF.Sqrt(4f * radius * radius / separation - .25f);
                Vector2 turn = (first + middle) / 2f;
                Vector2 reverse = (middle + last) / 2f;
                lineUp.Add(Point(reverse));
                if (!Arc(pullOut, first, start, turn, -1) || !Arc(pullOut, middle, turn, reverse, 1)
                    || !Arc(lineUp, last, reverse, end, 1)) return null;
            }
            return new GarageTurn(pullOut, lineUp);

            Vector2 Point(Vector2 v) => new Vector2(v.X * side, v.Y);
            bool Arc(List<Vector2> path, Vector2 centre, Vector2 a, Vector2 b, int sign)
            {
                Vector2 from = a - centre, to = b - centre;
                float sweep = MathF.Atan2(Vector2.Dot(Left(from), to), Vector2.Dot(from, to));
                if (sweep * sign <= .01f) return false;
                int steps = (int)Math.Ceiling(Math.Abs(sweep) * radius / .35f);
                for (int i = 1; i < steps; i++)
                {
                    float angle = i * sweep / steps;
                    path.Add(Point(centre + from * MathF.Cos(angle) + Left(from) * MathF.Sin(angle)));
                }
                path.Add(Point(b));
                return true;
            }
        }

        private static Vector2 Left(Vector2 v) => new Vector2(-v.Y, v.X);
    }
}
