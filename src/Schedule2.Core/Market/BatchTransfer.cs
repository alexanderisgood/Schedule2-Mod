using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Schedule2.Core.Market
{
    // The player save already uses the first 96 bits of SHA-256 as each recipe's ID.
    // Send the exact saved JSON. Re-serializing can change its digest or S1API's hash.
    public sealed class BatchTransfer
    {
        public const string Prefix = "schedule2:batch_";
        public const string UnpressedPrefix = "schedule2:unpressed_";
        private const int IdLength = 40;
        private const int HeaderLength = 1 + 32 + IdLength;
        public const int MaxLength = 4096;
        private readonly string _nonce = Guid.NewGuid().ToString("N");
        private readonly HashSet<string> _needed = new(StringComparer.Ordinal);
        public int Remaining => _needed.Count;

        public static string DescriptorId(string prefix, string json) => prefix + Digest(json).Substring(0, 24);

        internal static string Digest(string value)
        {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(value)))
                .Replace("-", "").ToLowerInvariant();
        }

        public static bool IsBatchId(string? id)
        {
            if (id == null || id.Length != IdLength || !id.StartsWith(Prefix, StringComparison.Ordinal)) return false;
            for (int i = Prefix.Length; i < id.Length; i++)
                if (id[i] is not (>= '0' and <= '9' or >= 'a' and <= 'f')) return false;
            return true;
        }

        public static string? PressedId(string? packet)
        {
            if (packet == null || !packet.StartsWith(UnpressedPrefix, StringComparison.Ordinal)) return null;
            string id = Prefix + packet.Substring(UnpressedPrefix.Length);
            return IsBatchId(id) ? id : null;
        }

        public void Require(string id)
        {
            if (IsBatchId(id)) _needed.Add(id);
        }

        public IEnumerable<string> Requests()
        {
            foreach (string id in _needed) yield return "R" + _nonce + id;
        }

        public static string? RequestedId(string request)
        {
            if (request.Length != HeaderLength || request[0] != 'R' ||
                !Guid.TryParseExact(request.Substring(1, 32), "N", out _)) return null;
            string id = request.Substring(33);
            return IsBatchId(id) ? id : null;
        }

        public static string? Reply(string request, string json) =>
            json.Length > 0 && json.Length <= MaxLength - HeaderLength &&
            RequestedId(request) is { } id && DescriptorId(Prefix, json) == id ? request + json : null;

        public bool Receive(string packet, Func<string, string, bool> restore)
        {
            if (packet.Length <= HeaderLength || packet.Length > MaxLength || packet[0] != 'R' ||
                packet.Substring(1, 32) != _nonce) return false;
            string id = packet.Substring(33, IdLength);
            if (!_needed.Contains(id)) return false;
            string json = packet.Substring(HeaderLength);
            if (DescriptorId(Prefix, json) != id || !restore(id, json)) return false;
            _needed.Remove(id);
            return true;
        }
    }
}
