using System;

namespace Schedule2.Core.Logistics
{
    // Public floor numbers match the cabin buttons. B3 is at the model origin.
    public sealed class FreightTrip
    {
        public enum Phase { Ready, Closing, Travelling, Opening }
        public int Floor { get; private set; } = 1;
        public int Target { get; private set; } = 1;
        public Phase State { get; private set; }
        public float Height { get; private set; } = Deck(1);
        public float Open { get; private set; } = 1f;
        private const float DoorTime = .8f;
        private float _elapsed;

        public static float Deck(int floor) => (3 - floor) * BunkerLayout.Rise;

        public static int Nearest(float height) =>
            Math.Clamp(3 - (int)Math.Round(height / BunkerLayout.Rise), 1, 3);

        public bool Start(int target, bool fromCar, bool aboard, bool occupied, bool blocked)
        {
            if (State != Phase.Ready || target is < 1 or > 3 || Floor == target ||
                blocked || (fromCar ? !aboard : occupied || aboard)) return false;
            Target = target;
            State = Phase.Closing;
            return true;
        }

        public void Step(float dt, bool blocked)
        {
            if (State == Phase.Ready || !(dt > 0f)) return;
            dt = Math.Min(dt, .07f);
            if (State == Phase.Closing && blocked)
            {
                Target = Floor;
                State = Phase.Opening;
            }
            switch (State)
            {
                case Phase.Closing:
                    Open = Math.Max(0f, Open - dt / DoorTime);
                    if (Open == 0f)
                    {
                        _elapsed = 0f;
                        State = Phase.Travelling;
                    }
                    break;
                case Phase.Travelling:
                    _elapsed += dt;
                    float seconds = 1.05f + Math.Abs(Target - Floor) * 1.55f;
                    float t = Math.Min(_elapsed / seconds, 1f);
                    Height = Deck(Floor) + (Deck(Target) - Deck(Floor)) * (t * t * (3f - 2f * t));
                    if (t == 1f)
                    {
                        Floor = Target;
                        Height = Deck(Floor);
                        State = Phase.Opening;
                    }
                    break;
                case Phase.Opening:
                    Open = Math.Min(1f, Open + dt / DoorTime);
                    if (Open == 1f) State = Phase.Ready;
                    break;
            }
        }

        // Guests send only the button they pressed. Position and door state
        // are always derived from the host's trip.
        public sealed class Button
        {
            public int Floor;
            public bool Inside;
        }

        public sealed class Pose
        {
            public int Floor, Target;
            public float Height, Open;
            public bool Ready;
            public bool Valid() => Floor is >= 1 and <= 3 && Target is >= 1 and <= 3 &&
                Open is >= 0f and <= 1f && Height >= Math.Min(Deck(Floor), Deck(Target)) &&
                Height <= Math.Max(Deck(Floor), Deck(Target)) &&
                (Open == 0f || Height == Deck(Floor)) && (!Ready || Floor == Target && Open == 1f);
        }

        public Pose Snapshot() => new()
        {
            Floor = Floor, Target = Target, Height = Height, Open = Open, Ready = State == Phase.Ready
        };
    }
}
