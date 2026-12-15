using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Schedule2.Core.Logistics
{
    // Holds client GridItem/SurfaceItem initializations that arrive from FishNet
    // before the guest's Sublevel Bunker floors or wall surfaces are registered.
    public sealed class GuestPlacementQueue
    {
        public const int MaxEntries = 2048;

        private sealed class Entry
        {
            internal object Target;
            internal string ParentGuid;
            internal Action Replay;

            internal Entry(object target, string parentGuid, Action replay)
            {
                Target = target;
                ParentGuid = parentGuid;
                Replay = replay;
            }
        }

        private readonly List<Entry> _entries = new();
        private int _generation;

        public int Count => _entries.Count;
        public bool IsReplaying { get; private set; }

        public bool Enqueue(object target, string parentGuid, Action replay)
        {
            if (target == null || string.IsNullOrWhiteSpace(parentGuid) || replay == null)
                return false;

            for (int i = 0; i < _entries.Count; i++)
            {
                if (!ReferenceEquals(_entries[i].Target, target)) continue;
                _entries[i].ParentGuid = parentGuid;
                _entries[i].Replay = replay;
                return true;
            }

            if (_entries.Count >= MaxEntries)
                return false;

            _entries.Add(new Entry(target, parentGuid, replay));
            return true;
        }

        public (int Replayed, int Remaining, int Dropped) DrainReady(
            Func<string, bool> isParentReady,
            Func<object, bool> isTargetAlive,
            Action<string, Exception>? onError = null)
        {
            if (isParentReady == null) throw new ArgumentNullException(nameof(isParentReady));
            if (isTargetAlive == null) throw new ArgumentNullException(nameof(isTargetAlive));
            if (IsReplaying || _entries.Count == 0) return (0, _entries.Count, 0);

            int generation = _generation;
            var ready = new List<Entry>();
            var waiting = new List<Entry>();
            int dropped = 0;

            foreach (var entry in _entries)
            {
                if (!isTargetAlive(entry.Target))
                {
                    dropped++;
                    continue;
                }

                if (isParentReady(entry.ParentGuid))
                    ready.Add(entry);
                else
                    waiting.Add(entry);
            }

            _entries.Clear();
            _entries.AddRange(waiting);

            int replayed = 0;
            if (ready.Count > 0)
            {
                IsReplaying = true;
                try
                {
                    foreach (var entry in ready)
                    {
                        if (_generation != generation) break;
                        if (!isTargetAlive(entry.Target))
                        {
                            dropped++;
                            continue;
                        }

                        try
                        {
                            entry.Replay();
                            replayed++;
                        }
                        catch (Exception error)
                        {
                            dropped++;
                            onError?.Invoke(entry.ParentGuid, error);
                        }
                    }
                }
                finally
                {
                    IsReplaying = false;
                }
            }

            return (replayed, _entries.Count, dropped);
        }

        public void Clear()
        {
            _generation++;
            _entries.Clear();
        }

        public static IReadOnlyList<MethodInfo> FindClientInitializers(
            Type itemType, string rpcPrefix, string fallbackName, int parameterCount)
        {
            if (itemType == null) throw new ArgumentNullException(nameof(itemType));
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var methods = itemType.GetMethods(flags);
            var rpc = methods
                .Where(m => m.Name.StartsWith(rpcPrefix, StringComparison.Ordinal) &&
                    m.GetParameters().Length == parameterCount)
                .OrderBy(m => m.Name, StringComparer.Ordinal)
                .ToArray();
            if (rpc.Length > 0) return rpc;

            return methods
                .Where(m => m.Name == fallbackName && m.GetParameters().Length == parameterCount)
                .OrderBy(m => m.Name, StringComparer.Ordinal)
                .ToArray();
        }
    }
}
