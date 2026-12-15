using System.Collections.Generic;
using System.Linq;

namespace Schedule2.Core.Logistics
{
    // Snapshot native instance IDs for one click. IL2CPP can return different
    // managed wrappers for the same pot between the prefix and postfix.
    public sealed class PotGroupSelection
    {
        private readonly int _property;
        private readonly int[] _pots;

        private PotGroupSelection(int property, int[] pots)
        {
            _property = property;
            _pots = pots;
        }

        public static PotGroupSelection? Capture(int count, IEnumerable<(int Pot, int Property)> selection)
        {
            if (count <= 0) return null;
            var pots = new List<int>();
            int site = 0;
            foreach (var (pot, property) in selection)
            {
                // An unavailable item has no identity. Never drop a missing
                // entry and mistake a mixed or stale selection for a pot group.
                if (pot == 0 || property == 0 || (site != 0 && site != property) || pots.Contains(pot))
                    return null;
                site = property;
                pots.Add(pot);
            }
            return pots.Count == count ? new PotGroupSelection(site, pots.ToArray()) : null;
        }

        public bool Unchanged(PotGroupSelection? current) => current != null &&
            current._property == _property && current._pots.SequenceEqual(_pots);

        public bool CanAdd((int Pot, int Property) target) =>
            target.Pot != 0 && target.Property == _property && !_pots.Contains(target.Pot);
    }
}
