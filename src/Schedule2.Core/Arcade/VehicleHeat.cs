using System;

namespace Schedule2.Core.Arcade
{
    /// <summary>One timeline per visible car. A secondary flash cannot start a new chain.</summary>
    public sealed class VehicleHeat
    {
        private const float PopAt = .38f;
        private const float CoolAt = 7f;
        private int _marks;
        private float _idle;

        public float Age { get; private set; }
        public bool Hot { get; private set; }
        public bool Finished => Hot ? Age >= CoolAt : _idle >= 3f;

        public void Mark(bool burst)
        {
            if (Hot) return;
            if (_idle >= 3f) _marks = 0;
            _idle = 0;
            if (burst || ++_marks >= 12) Hot = true;
        }

        public bool Advance(float elapsed)
        {
            if (elapsed <= 0) return false;
            if (!Hot)
            {
                _idle += elapsed;
                return false;
            }
            bool pending = Age < PopAt;
            Age = Math.Min(Age + elapsed, CoolAt);
            return pending && Age >= PopAt;
        }
    }
}
