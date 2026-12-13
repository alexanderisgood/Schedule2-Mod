using System.Collections.Generic;

namespace Schedule2.Core.Market
{
    // Observe each individual avatar twice before refreshing. A new attempt
    // requires a healthy sample, even if the officer left view and returned.
    public sealed class GuestOfficerRecovery
    {
        private readonly Dictionary<int, (int Sample, bool Attempted)> _missing = new();
        private int _sample;

        public void BeginSample() => _sample++;

        public bool WaitingForVisible(int avatar) =>
            _missing.TryGetValue(avatar, out var previous) && previous.Attempted;

        public bool ShouldRefresh(int avatar)
        {
            if (_missing.TryGetValue(avatar, out var previous))
            {
                if (previous.Attempted || previous.Sample == _sample) return false;
                if (previous.Sample == _sample - 1)
                {
                    _missing[avatar] = (_sample, true);
                    return true;
                }
            }
            _missing[avatar] = (_sample, false);
            return false;
        }

        public void Visible(int avatar) => _missing.Remove(avatar);

        public void Reset()
        {
            _missing.Clear();
            _sample = 0;
        }
    }
}
