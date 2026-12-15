using System;
using System.Collections.Generic;
using System.Text;

namespace Schedule2.Core.Inventory
{
    // One complete snapshot at a time. A partial or stale update must never
    // clear the last saved backpack, even if the peer disconnects mid-transfer.
    public sealed class PackTransfer
    {
        private const int FragmentSize = 3200, MaxParts = 32;
        private int _next, _total, _version = -1;
        private readonly StringBuilder _data = new();
        public int Applied { get; private set; } = -1;

        public sealed class Part
        {
            public Guid Session;
            public int Revision;
            public int Index;
            public int Count;
            public string Data = "";
        }

        public static IEnumerable<Part> Split(Guid session, int revision, string text)
        {
            var data = Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
            int count = (data.Length + FragmentSize - 1) / FragmentSize;
            if (count < 1 || count > MaxParts) throw new ArgumentOutOfRangeException(nameof(text));
            for (int index = 0; index < count; index++)
            {
                int start = index * FragmentSize;
                yield return new Part { Session = session, Revision = revision, Index = index,
                    Count = count, Data = data.Substring(start, Math.Min(FragmentSize, data.Length - start)) };
            }
        }

        public bool Accept(Guid session, Part part, Func<string, bool> commit)
        {
            if (session == Guid.Empty || session != part.Session || part.Revision < 0 ||
                part.Revision < _version || part.Revision <= Applied || part.Count is < 1 or > MaxParts ||
                part.Data == null || part.Data.Length is < 1 or > FragmentSize) return false;
            if (part.Index == 0)
            {
                _version = part.Revision;
                _data.Clear();
                _next = 0;
                _total = part.Count;
            }
            if (part.Index != _next || part.Revision != _version || part.Count != _total || _next >= _total)
                return false;
            _data.Append(part.Data);
            if (++_next < _total) return false;
            string text;
            try { text = Encoding.UTF8.GetString(Convert.FromBase64String(_data.ToString())); }
            catch (FormatException) { return false; }
            if (!commit(text)) return false;
            Applied = _version;
            return true;
        }
    }
}
