using System;
using S1API.Lifecycle;

namespace Schedule2
{
    // S1API caches each Saveable across worlds and only replaces fields it
    // finds on disk. Keep the outgoing values for a possible final save,
    // then initialize defaults before the next world's files are read.
    internal sealed class SaveBinding<T> where T : class
    {
        private readonly Action<T> _clear;
        private T? _departing;
        internal T? Current { get; private set; }

        internal SaveBinding(Action<T> clear) => _clear = clear;

        internal void Created(T data)
        {
            if (Current == null) _clear(data);
            Loaded(data);
        }

        internal void Loaded(T data)
        {
            // A late preload callback must never clear deserialized data.
            CancelPending();
            Current = data;
        }

        internal void Leave()
        {
            if (Current == null) return;
            _departing = Current;
            Current = null;
            GameLifecycle.OnPreLoad += Prepare;
        }

        private void Prepare()
        {
            if (_departing is not { } data) return;
            CancelPending();
            _clear(data);
        }

        private void CancelPending()
        {
            if (_departing == null) return;
            GameLifecycle.OnPreLoad -= Prepare;
            _departing = null;
        }
    }
}
