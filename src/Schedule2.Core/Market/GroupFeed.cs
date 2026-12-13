using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Schedule2.Core.Market
{
    // Only the contents of the public conversation go to a joining player. No
    // customer records, pending orders or inventory references belong in this view.
    public sealed class GroupFeed
    {
        public sealed class Item
        {
            public string Name { get; set; } = "";
            public int Available { get; set; }
            public float Price { get; set; }
        }

        public bool Joined { get; set; }
        public string GroupName { get; set; } = "";
        public int Reputation { get; set; }
        public int MemberCount { get; set; }
        public int Day { get; set; }
        public bool Posted { get; set; }
        public int PostCreatedMinute { get; set; }
        public bool ShowPrices { get; set; }
        public Item[] Listings { get; set; } = Array.Empty<Item>();
        public MarketMessage[] Reviews { get; set; } = Array.Empty<MarketMessage>();

        public static GroupFeed Capture(MarketState group, int day)
        {
            if (!group.Joined) return new GroupFeed();
            var feed = new GroupFeed
            {
                Joined = true, GroupName = group.GroupName, Day = day,
                Reputation = group.Reputation, MemberCount = group.ActiveMemberCount(),
                Reviews = group.Reviews().Take(12).Select(m => new MarketMessage
                    { Minute = m.Minute, Sender = m.Sender, Text = m.Text, ProductId = m.ProductId }).ToArray(),
                Posted = group.PostDay == day
            };
            if (!feed.Posted) return feed;
            feed.PostCreatedMinute = group.PostCreatedMinute;
            feed.ShowPrices = group.ShowPrices;
            feed.Listings = group.Listings.Select(item => new Item
            {
                Name = item.Name, Available = group.AvailableStock(item.ProductId),
                Price = group.ShowPrices ? item.Price : 0
            }).ToArray();
            return feed;
        }
    }

    // FishNet's shared channel allows 4096 characters per message. Split UTF-8
    // bytes before JSON's base64 encoding, and publish only complete snapshots.
    public sealed class GroupTransfer
    {
        private const int PartBytes = 2700;
        private const int MaxParts = 64;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        public sealed class Part
        {
            public string Ticket { get; set; } = "";
            public int Count { get; set; }
            public int Index { get; set; }
            public byte[] Bytes { get; set; } = Array.Empty<byte>();
        }

        public string Ticket { get; } = Guid.NewGuid().ToString("N");
        private byte[][]? _parts;
        private int _received;

        public static IEnumerable<Part> Split(string ticket, string json)
        {
            var bytes = Utf8.GetBytes(json);
            if (bytes.Length is 0 or > PartBytes * MaxParts)
                throw new ArgumentException("Invalid group snapshot size.");
            int count = (bytes.Length + PartBytes - 1) / PartBytes;
            for (int i = 0; i < count; i++)
            {
                int start = i * PartBytes;
                var block = new byte[Math.Min(PartBytes, bytes.Length - start)];
                Array.Copy(bytes, start, block, 0, block.Length);
                yield return new Part { Ticket = ticket, Count = count, Index = i, Bytes = block };
            }
        }

        public string? Receive(Part part)
        {
            if (part.Ticket != Ticket || part.Count is < 1 or > MaxParts ||
                part.Index < 0 || part.Index >= part.Count ||
                part.Bytes is not { Length: > 0 and <= PartBytes } ||
                part.Index < part.Count - 1 && part.Bytes.Length != PartBytes) return null;
            _parts ??= new byte[part.Count][];
            if (_parts.Length != part.Count || _parts[part.Index] != null) return null;
            _parts[part.Index] = part.Bytes;
            if (++_received != _parts.Length) return null;
            return Utf8.GetString(_parts.SelectMany(block => block).ToArray());
        }
    }
}
