using System;
using System.Collections.Generic;
using System.Linq;

namespace Schedule2.Core.Market
{
    public sealed class WalkUpOffer
    {
        private string? _customer;
        private float _amount, _until;
        private readonly Dictionary<string, int> _contents = new(StringComparer.Ordinal);

        public void Clear()
        {
            _customer = null;
            _contents.Clear();
        }

        public void Submit(string customer, float amount, IReadOnlyDictionary<string, int> items, float now)
        {
            Clear();
            if (string.IsNullOrWhiteSpace(customer) || !float.IsFinite(amount) || amount <= 0 ||
                !float.IsFinite(now) || items.Count == 0 || items.Values.Any(value => value <= 0)) return;
            foreach (var pair in items) _contents.Add(pair.Key, pair.Value);
            _customer = customer;
            _amount = amount;
            _until = now + 12f;
        }

        public int Confirm(string customer, float paid, IReadOnlyDictionary<string, int> items, float now)
        {
            if (_customer == null || !float.IsFinite(now) || now > _until) { Clear(); return 0; }
            if (customer != _customer || !float.IsFinite(paid) || paid <= 0 || Math.Abs(paid - _amount) > .01f ||
                items.Count != _contents.Count || items.Any(p => !_contents.TryGetValue(p.Key, out int n) || p.Value != n))
                return 0;
            Clear();
            return Math.Max(1, checked((int)Math.Round(paid / 20d, MidpointRounding.AwayFromZero)));
        }
    }
}
