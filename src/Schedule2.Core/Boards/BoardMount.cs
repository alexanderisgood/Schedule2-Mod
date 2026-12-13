using System;

namespace Schedule2.Core.Boards
{
    // Only the local rider knows the hotbar selection. The spawned equippable
    // can still be the donor or be missing until the hand animation finishes.
    public sealed class BoardMount
    {
        public const string Afterburner = "schedule2_afterburner";
        public const string Gold = "goldenskateboard";
        private float _expires;

        public void Observe(string? selected, float now)
        {
            if (!string.IsNullOrEmpty(selected)) _expires = Is(selected, Afterburner) ? now + .75f : 0;
        }

        public bool Matches(string? spawned, string? selected, float now, bool linkedHand = false)
        {
            if (Is(spawned, Afterburner)) return true;
            if (!string.IsNullOrEmpty(spawned) && !Is(spawned, Gold)) return false;
            // A native link from our marked hand to this exact board survives
            // the inventory changing to its donor during a network mount.
            if (linkedHand) return true;
            return string.IsNullOrEmpty(selected) ? now < _expires : Is(selected, Afterburner);
        }

        // A native rider, when available, takes precedence over prefab ownership.
        // A hand or a hotbar item alone cannot confer control over another board.
        public static bool LocalControl(bool owner, int boardOwner, int playerOwner, bool? riderMatches) =>
            riderMatches ?? (owner || boardOwner >= 0 && boardOwner == playerOwner);

        public void Clear() => _expires = 0;

        private static bool Is(string? value, string id) => string.Equals(value, id, StringComparison.OrdinalIgnoreCase);
    }
}
