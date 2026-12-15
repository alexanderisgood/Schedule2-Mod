using System;
using System.Collections.Generic;

namespace Schedule2.Core.Logistics
{
    // One guest load. A vehicle can still be assembling after the short retries
    // have elapsed. Keep its latest request off the timer until load completion.
    public sealed class JoinVehicleVisibility<T> where T : class
    {
        public sealed class Request
        {
            public int Id { get; }
            public T Vehicle { get; }
            public bool Visible { get; internal set; }
            internal float Due;
            internal int Attempts;

            internal Request(int id, T vehicle, bool visible, float now)
            {
                Id = id;
                Vehicle = vehicle;
                Visible = visible;
                Due = now + .35f;
            }
        }

        private const int TimedAttempts = 3;
        private readonly Func<T, bool> _alive;
        private readonly Dictionary<int, Request> _pending = new();
        private readonly SortedSet<Request> _waiting = new(Comparer<Request>.Create((a, b) =>
            a.Due == b.Due ? a.Id.CompareTo(b.Id) : a.Due.CompareTo(b.Due)));
        private int? _completionFrame;

        public JoinVehicleVisibility(Func<T, bool> alive) => _alive = alive;

        public bool Loading => !_completionFrame.HasValue;
        public int Count => _pending.Count;
        public bool HasWork => _waiting.Count != 0;

        public void FinishLoad(int frame)
        {
            if (!Loading) return;
            _completionFrame = frame;
            foreach (var request in _pending.Values)
                if (request.Attempts == TimedAttempts) _waiting.Add(request);
        }

        public static bool MissingReference(Exception error) =>
            error.GetType().FullName == "Il2CppInterop.Runtime.Il2CppException" && JoinStringField.IsMissingReference(error) &&
            error.Message.Contains("LandVehicle.SetVisible", StringComparison.Ordinal);

        public bool Defer(int id, T vehicle, bool visible, float now, int frame)
        {
            // S1API's completion listener runs before the remaining Unity listeners.
            if (!Loading && _completionFrame != frame)
            {
                // A later gameplay call supersedes any older deferred request.
                Cancel(id);
                return false;
            }
            if (_pending.TryGetValue(id, out var request))
            {
                if (_alive(request.Vehicle))
                {
                    request.Visible = visible;
                    return true;
                }
                // Unity may recycle an instance ID after the old vehicle despawns.
                Cancel(id);
            }
            _pending[id] = request = new Request(id, vehicle, visible, now);
            _waiting.Add(request);
            return true;
        }

        public void Cancel(int id)
        {
            if (_pending.Remove(id, out var request)) _waiting.Remove(request);
        }

        public Request? TakeDue(float now)
        {
            while (_waiting.Min is { } request && now >= request.Due)
            {
                _waiting.Remove(request);
                if (_alive(request.Vehicle)) return request;
                _pending.Remove(request.Id);
            }
            return null;
        }

        // A successful native call can cancel its own request in the Harmony finalizer.
        public bool IsPending(Request request) =>
            _pending.TryGetValue(request.Id, out var current) && current == request;

        public bool Reschedule(Request request, float now)
        {
            if (!IsPending(request)) return false;
            if (++request.Attempts < TimedAttempts)
            {
                request.Due = now + .35f * (1 << request.Attempts);
                _waiting.Add(request);
                return true;
            }
            if (Loading && request.Attempts == TimedAttempts) return true;
            _pending.Remove(request.Id);
            return false;
        }
    }
}
