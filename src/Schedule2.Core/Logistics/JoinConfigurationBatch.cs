using System;
using System.Collections.Generic;
using System.Reflection;
using Schedule2.Core.Performance;

namespace Schedule2.Core.Logistics
{
    // One guest's load-complete event. Keep each concrete closure together with
    // its method, since many different settings can share the same method.
    public sealed class JoinConfigurationBatch
    {
        private readonly int _frame;
        private readonly IReadOnlyDictionary<MethodBase, string> _installed;
        private readonly List<(MethodBase Apply, object Target)?> _pending = new();
        private readonly Dictionary<(MethodBase, object, int), int> _positions = new();
        private bool _closed;
        private MethodBase? _retrying;
        private bool _failed;

        public JoinConfigurationBatch(int frame, IReadOnlyDictionary<MethodBase, string> installed)
        {
            _frame = frame;
            _installed = installed;
        }

        // Each Receive*Field(int fieldIndex, ...) call creates a fresh closure.
        // Mono captures the replicator in <>4__this. Interop exposes __4__this
        // and can create different managed wrappers for the same native object.
        private static (MethodBase, object, int) FieldKey(MethodBase method, object target)
        {
            try
            {
                if (NativeMetadata.Read(target, "fieldIndex") is int index && index >= 0 &&
                    (NativeMetadata.Read(target, "<>4__this") ?? NativeMetadata.Read(target, "__4__this")) is { } owner &&
                    method.DeclaringType?.DeclaringType?.IsInstanceOfType(owner) == true)
                {
                    if (NativeMetadata.Read(owner, "Pointer") is IntPtr pointer && pointer != IntPtr.Zero)
                        return (method, pointer, index);
                    return (method, owner, index);
                }
            }
            catch (Exception) { /* An unreadable capture must not interrupt the load event. */ }
            return (method, target, -1);
        }

        public void OnSuccess(MethodBase method, object target)
        {
            if (_positions.Count > 0 && _positions.Remove(FieldKey(method, target), out int previous))
                _pending[previous] = null;
        }

        public Exception? OnFailure(MethodBase method, object target, Exception error, int frame, bool remote)
        {
            if (!remote || !_installed.ContainsKey(method) || !JoinStringField.IsMissingReference(error))
                return error;
            if (_retrying == method)
            {
                // Harmony also runs the finalizer during a reflected retry.
                _failed = true;
                return null;
            }
            if (_closed || frame != _frame) return error;
            // Keep the newest value in its original order relative to other
            // fields. An older retry could otherwise undo an assignment.
            var key = FieldKey(method, target);
            if (_positions.TryGetValue(key, out int previous)) _pending[previous] = null;
            _positions[key] = _pending.Count;
            _pending.Add((method, target));
            return null;
        }

        public void Retry(Func<bool> stillConnected, Action<string> warn)
        {
            if (_closed) return;
            _closed = true;
            if (_positions.Count == 0) return;
            int retried = 0, missing = 0;
            var affected = new HashSet<string>();
            for (int i = 0; i < _pending.Count; i++)
            {
                if (_pending[i] is not { } pending) continue;
                if (!stillConnected()) return;
                var (apply, target) = pending;
                retried++;
                affected.Add(_installed[apply]);
                _retrying = apply;
                _failed = false;
                try { apply.Invoke(target, null); }
                catch (Exception error)
                {
                    _failed = true;
                    if (!JoinStringField.IsMissingReference(error.GetBaseException()))
                        warn($"{_installed[apply]} retry failed ({error.GetBaseException().GetType().Name}).");
                }
                finally { _retrying = null; }
                if (_failed) missing++;
            }
            if (stillConnected())
                warn($"Guest load retried {retried} deferred field(s) ({string.Join(", ", affected)}), {missing} still unavailable.");
        }
    }
}
