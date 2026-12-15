using System;
using System.Collections.Generic;
using System.Reflection;

namespace Schedule2.Core.Logistics
{
    // One guest's load-complete event. Keep each concrete closure together with
    // its method, since many different settings can share the same method.
    public sealed class JoinConfigurationBatch
    {
        private readonly int _frame;
        private readonly IReadOnlyDictionary<MethodBase, string> _installed;
        private readonly List<(MethodBase Apply, object Target)> _pending = new();
        private bool _closed;
        private MethodBase? _retrying;
        private bool _failed;

        public JoinConfigurationBatch(int frame, IReadOnlyDictionary<MethodBase, string> installed)
        {
            _frame = frame;
            _installed = installed;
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
            _pending.Add((method, target));
            return null;
        }

        public void Retry(Func<bool> stillConnected, Action<string> warn)
        {
            if (_closed) return;
            _closed = true;
            if (_pending.Count == 0) return;
            int missing = 0;
            var affected = new HashSet<string>();
            foreach (var (apply, target) in _pending)
            {
                if (!stillConnected()) return;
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
                warn($"Guest load retried {_pending.Count} deferred field(s) ({string.Join(", ", affected)}), {missing} still unavailable.");
        }
    }
}
