using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using S1API.Items;
using S1API.Products;
using Schedule2.Core.Market;
using Schedule2.Logistics;
using Schedule2.Market;
using UnityEngine;

namespace Schedule2.Products
{
    // Registration makes a stack readable. Discovery adds it to Products.
    // Native discovery can arrive before a guest finishes registering a blend.
    internal static class BatchCatalog
    {
        private const char Channel = 'B';
        private static readonly Dictionary<int, float> LastPoll = new();
        private static readonly Dictionary<int, float> LastRecipe = new();
        private static readonly Queue<string> Requests = new();
        private static readonly HashSet<string> GuestDiscoveries = new(StringComparer.Ordinal);
        private static int _discoveryFrame = -1;
        private static float _next;

        // All pages in the guest's receive queue for a frame can share one
        // snapshot. Host authorization and listing checks remain live.
        private static bool GuestKnows(string id)
        {
            int frame = Time.frameCount;
            if (frame != _discoveryFrame)
            {
                GuestDiscoveries.Clear();
                foreach (var product in ProductManager.DiscoveredProducts) GuestDiscoveries.Add(product.ID);
                _discoveryFrame = frame;
            }
            return GuestDiscoveries.Contains(id);
        }

        private sealed class Page
        {
            public string[] Ids = Array.Empty<string>();
            public string Id = "";
            public string? Descriptor;
            [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
            public int Part;
            [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
            public int Parts;
        }

        internal static void RequestRecipe(string id) => CoopLink.Send(null, Channel, "!" + id);

        internal static void Check()
        {
            if (GameBridge.IsHost) return;
            if (Requests.Count != 0)
            {
                for (int i = 0; i < 6 && Requests.Count != 0; i++)
                    CoopLink.Send(null, Channel, Requests.Dequeue());
                return;
            }
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 12;
            CoopLink.Send(null, Channel, "?");
        }

        internal static void Receive(int? peer, string body)
        {
            if (peer is int sender)
            {
                if (body.Length <= 520 && CoopLink.Read<string>(body) is { Length: <= 257 } request &&
                    (body.Length <= 64 || request.StartsWith("!", StringComparison.Ordinal))) Respond(sender, request);
                return;
            }
            if (CoopLink.Read<Page>(body) is not { } page) return;
            if (page.Parts != 0)
            {
                ProductRecipes.Receive(page.Id, page.Part, page.Parts, page.Ids);
                return;
            }
            if (page.Descriptor != null)
            {
                if (BatchProducts.RestoreFromHost(page.Id, page.Descriptor) && BatchTransfer.IsBatchId(page.Id) &&
                    !WeedCuts.Labels.Hidden(page.Id) &&
                    !GuestKnows(page.Id))
                    CoopLink.Send(null, Channel, "+" + page.Id);
                return;
            }
            if (page.Ids is not { Length: > 0 and <= 48 }) return;
            // Powder, hidden cuts and missing definitions never need discovery
            // checks. Avoid materializing the native Products list for those pages.
            foreach (var id in page.Ids)
            {
                if (string.IsNullOrEmpty(id) || Requests.Count >= 512) break;
                if (BatchTransfer.IsBatchId(id))
                {
                    if (MarketSaveData.Compositions?.ContainsKey(id) != true ||
                        ItemManager.GetDefinition(id) is not CustomProductDefinition) Requests.Enqueue("?" + id);
                    else if (!WeedCuts.Labels.Hidden(id) && !GuestKnows(id)) Requests.Enqueue("+" + id);
                }
                else if (id.StartsWith(PillBatches.Prefix, StringComparison.Ordinal) &&
                    (LabSaveData.Unpressed?.ContainsKey(id) != true || ItemManager.GetDefinition(id) == null))
                    Requests.Enqueue("?" + id);
            }
            Check();
        }

        private static void Respond(int peer, string request)
        {
            if (CoopLink.PlayerFor(peer) is not { } player || CoopLink.Connection(player) is not { } owner) return;
            if (request == "?")
            {
                if (LastPoll.TryGetValue(peer, out float last) && Time.unscaledTime - last < 5) return;
                LastPoll[peer] = Time.unscaledTime;
                var ids = ProductManager.DiscoveredProducts.Select(p => p.ID).Where(BatchTransfer.IsBatchId)
                    .Concat(MarketSaveData.Compositions?.Keys.Where(WeedCuts.Labels.Hidden) ?? Enumerable.Empty<string>())
                    .Concat(LabSaveData.Unpressed?.Keys.AsEnumerable() ?? Enumerable.Empty<string>()).Distinct().ToArray();
                for (int i = 0; i < ids.Length; i += 48)
                    CoopLink.Send(peer, Channel, new Page { Ids = ids.Length <= 48 ? ids : ids[i..Math.Min(i + 48, ids.Length)] });
                return;
            }
            if (request.Length < 2) return;
            string id = request.Substring(1);
            if (request[0] == '!')
            {
                if (LastRecipe.TryGetValue(peer, out float sent) && Time.unscaledTime - sent < .10f) return;
                LastRecipe[peer] = Time.unscaledTime;
                if (WeedCuts.Labels.Hidden(id) || !ProductManager.DiscoveredProducts.Any(p => p.ID == id)) return;
                var lines = ProductRecipes.LocalLines(id);
                const int size = ProductRecipes.RowsPerPage;
                int count = (lines.Length + size - 1) / size;
                for (int i = 0; i < count; i++)
                    CoopLink.Send(peer, Channel, new Page { Id = id, Part = i, Parts = count,
                        Ids = lines.Skip(i * size).Take(size).ToArray() });
                return;
            }
            if (!BatchTransfer.IsBatchId(id))
            {
                if (request[0] == '?' && LabSaveData.Unpressed?.TryGetValue(id, out var powder) == true)
                    CoopLink.Send(peer, Channel, new Page { Id = id, Descriptor = JsonConvert.SerializeObject(powder, Formatting.None) });
                return;
            }
            // Cut stock is synced for the inventory only. It must never be
            // discoverable as a second product, even at a peer's request.
            if (WeedCuts.Labels.Hidden(id))
            {
                if (request[0] != '?' || MarketSaveData.Compositions?.ContainsKey(id) != true) return;
            }
            else if (!ProductManager.DiscoveredProducts.Any(p => p.ID == id)) return;
            if (request[0] == '?' && BatchJoin.Descriptor(id) is { } descriptor)
                CoopLink.Send(peer, Channel, new Page { Id = id, Descriptor = descriptor });
            else if (request[0] == '+' && GameBridge.NativeSingleton("ScheduleOne.Product.ProductManager") is { } manager &&
                     DispatchNative.Method(manager, "SetProductDiscovered", 3) is { } discover &&
                     discover.GetParameters()[0].ParameterType.IsInstanceOfType(owner))
                discover.Invoke(manager, new object[] { owner, id, ProductManager.ListedProducts.Any(p => p.ID == id) });
        }

        internal static void Reset()
        {
            _discoveryFrame = -1;
            GuestDiscoveries.Clear();
            LastPoll.Clear();
            LastRecipe.Clear();
            Requests.Clear();
            _next = 0;
        }
    }
}
