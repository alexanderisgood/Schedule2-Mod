using System;

namespace Schedule2.Core.Boards
{
    // Cosmetic snapshots on the reliable K channel. Board, Mode and Fuel
    // remain readable by earlier builds. Rider is a player network object ID,
    // never a connection chosen by the sending client.
    public sealed class BoardSignal
    {
        public int Board = -1, Rider = -1;
        public JetMode Mode;
        public float Fuel;
        public int Tilt = -1;
        public bool Jump;

        public const float Lifetime = 2.5f;

        public static BoardSignal Capture(int board, int rider, BoostDrive drive, float now) => new()
        {
            Board = board, Rider = rider, Mode = drive.Mode, Fuel = drive.Charge(now),
            Tilt = (int)MathF.Round(drive.Tilt * 100), Jump = drive.JumpGauge
        };

        public BoardSignal Dismount() => new() { Board = Board, Rider = Rider, Mode = JetMode.Dismounted };

        public bool Valid() => Board >= 0 && Rider >= -1 && (uint)Mode <= (uint)JetMode.Dismounted &&
            Fuel >= 0 && Fuel <= 1 && Tilt >= -1 && Tilt <= 100;

        public bool MatchesRider(int rider) => Rider < 0 || Rider == rider;

        // Some observers have neither ActiveSkateboard nor visible owner IDs.
        // Only a host relay naming both objects can fill that gap. The server
        // itself requires a native mount link or matching FishNet ownership.
        public bool MatchesMount(int board, int rider, bool local, bool linked, int boardOwner, int riderOwner,
            bool fromHost, bool? riderMatches = null)
        {
            if (board != Board || !MatchesRider(rider) || riderMatches == false) return false;
            // Some server-spawned boards keep the host as network owner.
            // Only reciprocal native links can override that for cosmetics.
            if (linked && riderMatches == true && Rider >= 0) return true;
            if (local) return false;
            if (boardOwner >= 0 && riderOwner >= 0) return boardOwner == riderOwner;
            return linked || fromHost && Rider >= 0;
        }

        public float Charge(float age) => Math.Clamp(Fuel + age /
            (Jump || Tilt < 0 ? BoostDrive.JumpRecharge : BoostDrive.Recharge), 0, 1);

        public JetMode ModeAt(float age)
        {
            // A delayed stop must not leave exhaust running. A snapshot from
            // the middle of a burst has only the remaining burn time left.
            if (age >= .55f) return JetMode.Coasting;
            if (Tilt >= 0 && (Mode == JetMode.Forward && Fuel * BoostDrive.Recharge + age >= BoostDrive.Burn ||
                Mode == JetMode.Lifting && Fuel * BoostDrive.JumpRecharge + age >= BoostDrive.LiftTime))
                return JetMode.Coasting;
            return Mode;
        }

        public float TiltAt(float age, float timeInMode) => ModeAt(age) switch
        {
            JetMode.Lifting => 1,
            JetMode.Tilting => Math.Clamp(Tilt < 0 ? timeInMode / BoostDrive.Hold :
                Tilt * .01f + age / BoostDrive.Hold, 0, 1),
            _ => 0
        };
    }
}
