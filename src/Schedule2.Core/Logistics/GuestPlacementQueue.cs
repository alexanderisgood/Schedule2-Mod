using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Schedule2.Core.Logistics
{
    // One Main scene's pending client initializers. IL2CPP can hand us different
    // managed wrappers for the same Unity object, so the game supplies its instance ID.
    public sealed class GuestPlacementQueue
    {
        public const int MaxEntries = 2048;

        private sealed class Entry
        {
            internal readonly object Target;
            internal readonly string ParentGuid;
            internal readonly Action Replay;

            internal Entry(object target, string parentGuid, Action replay)
            {
                Target = target;
                ParentGuid = parentGuid;
                Replay = replay;
            }
        }

        private readonly Dictionary<object, Entry> _entries = new();
        private readonly Func<object, object> _identity;

        public GuestPlacementQueue(Func<object, object>? identity = null) =>
            _identity = identity ?? (target => target);

        public int Count => _entries.Count;
        public bool IsReplaying { get; private set; }

        public void Cancel(object target)
        {
            if (_entries.Count != 0) _entries.Remove(_identity(target));
        }

        public bool Enqueue(object target, string parentGuid, Action replay)
        {
            if (target == null || string.IsNullOrWhiteSpace(parentGuid) || replay == null) return false;
            var key = _identity(target);
            if (_entries.Count >= MaxEntries && !_entries.ContainsKey(key)) return false;
            _entries[key] = new Entry(target, parentGuid, replay);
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

            int replayed = 0, dropped = 0;
            IsReplaying = true;
            try
            {
                // A replay can trigger another initializer or a scene change. Superseded
                // entries must never run, including ones already present in this snapshot.
                foreach (var pair in _entries.ToArray())
                {
                    var entry = pair.Value;
                    if (!_entries.TryGetValue(pair.Key, out var current) || current != entry) continue;
                    try
                    {
                        bool alive = isTargetAlive(entry.Target);
                        if (alive && !isParentReady(entry.ParentGuid)) continue;
                        if (!_entries.TryGetValue(pair.Key, out current) || current != entry) continue;
                        _entries.Remove(pair.Key);
                        if (!alive) { dropped++; continue; }
                        entry.Replay();
                        replayed++;
                    }
                    catch (Exception error)
                    {
                        if (_entries.TryGetValue(pair.Key, out current) && current == entry) _entries.Remove(pair.Key);
                        dropped++;
                        onError?.Invoke(entry.ParentGuid, error);
                    }
                }
            }
            finally { IsReplaying = false; }
            return (replayed, _entries.Count, dropped);
        }

        public void Clear() => _entries.Clear();

        // The item itself also has a GUID. Prefer the named parent parameter.
        // Generated interop methods may expose only argument numbers.
        public static string? FindParent(MethodBase method, object?[] args, ISet<Guid> parents)
        {
            var parameters = method.GetParameters();
            if (parameters.Length != args.Length) return null;
            string? match = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (parameters[i].ParameterType != typeof(string)) continue;
                string name = parameters[i].Name ?? "";
                bool namedParent = name.IndexOf("grid", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("surface", StringComparison.OrdinalIgnoreCase) >= 0;
                string? text = args[i] as string;
                bool known = Guid.TryParse(text, out var guid) && guid != Guid.Empty && parents.Contains(guid);
                if (namedParent) return known ? text : null;
                if (known && !name.Equals("GUID", StringComparison.OrdinalIgnoreCase) &&
                    name.IndexOf("item", StringComparison.OrdinalIgnoreCase) < 0) match = text;
            }
            return match;
        }

        public static IReadOnlyList<MethodInfo> FindClientInitializers(
            Type itemType, string rpcPrefix, string fallbackName, int parameterCount)
        {
            if (itemType == null) throw new ArgumentNullException(nameof(itemType));
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var methods = itemType.GetMethods(flags);
            bool Compatible(MethodInfo method)
            {
                var parameters = method.GetParameters();
                return method.ReturnType == typeof(void) && !method.ContainsGenericParameters &&
                    parameters.Length == parameterCount && parameters.Count(p => p.ParameterType == typeof(string)) == 2 &&
                    !parameters.Any(p => p.ParameterType.IsByRef);
            }
            var rpc = methods.Where(m => m.Name.StartsWith(rpcPrefix, StringComparison.Ordinal)).ToArray();
            if (rpc.Length > 0) return rpc.Where(Compatible).ToArray();

            // Never replay an outgoing FishNet wrapper on a client.
            if (methods.Any(m => m.Name.StartsWith("RpcWriter___", StringComparison.Ordinal) &&
                m.Name.Contains(fallbackName, StringComparison.Ordinal))) return Array.Empty<MethodInfo>();
            return methods.Where(m => m.Name == fallbackName && Compatible(m)).ToArray();
        }
    }
}
