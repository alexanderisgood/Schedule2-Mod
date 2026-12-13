using System.Collections.Generic;

namespace Schedule2.Core.Market
{
    public enum GuestOfficerState { Unknown, Healthy, InactiveAvatar, DisabledBody }

    // A hat or other attachment can still be enabled on an invisible body.
    // Prefer the native Body_LOD meshes. With an unfamiliar rig, require
    // agreement from all attached skins before treating it as disabled.
    public struct GuestOfficerSkins
    {
        private bool _found, _body, _enabled, _excluded;

        public void Observe(string name, bool enabled, bool drawable)
        {
            bool body = name == "Body" || name.StartsWith("Body_LOD", System.StringComparison.Ordinal);
            if (_body && !body) return;
            if (body && !_body)
            {
                _body = true;
                _enabled = _excluded = false;
            }
            _found = true;
            _enabled |= enabled;
            _excluded |= !drawable;
        }

        public GuestOfficerState State(bool avatarActive)
        {
            if (!_found || _excluded) return GuestOfficerState.Unknown;
            // A lone attachment is insufficient evidence to switch on an entire root.
            if (!avatarActive) return _body ? GuestOfficerState.InactiveAvatar : GuestOfficerState.Unknown;
            return _enabled ? GuestOfficerState.Healthy : GuestOfficerState.DisabledBody;
        }
    }

    // Observe the same fault on the same avatar twice. A new attempt requires
    // a healthy sample, even if the officer left view and returned.
    public sealed class GuestOfficerRecovery
    {
        private readonly Dictionary<int, (int Sample, GuestOfficerState State, bool Attempted)> _missing = new();
        private int _sample;

        public void BeginSample() => _sample++;

        public bool ShouldRefresh(int avatar, GuestOfficerState state)
        {
            if (state == GuestOfficerState.Healthy) _missing.Remove(avatar);
            if (state != GuestOfficerState.InactiveAvatar && state != GuestOfficerState.DisabledBody) return false;
            if (_missing.TryGetValue(avatar, out var previous))
            {
                if (previous.Attempted || previous.Sample == _sample) return false;
                if (previous.Sample == _sample - 1 && previous.State == state)
                {
                    _missing[avatar] = (_sample, state, true);
                    return true;
                }
            }
            _missing[avatar] = (_sample, state, false);
            return false;
        }

        public void Reset()
        {
            _missing.Clear();
            _sample = 0;
        }
    }
}
