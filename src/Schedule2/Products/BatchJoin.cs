using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using S1API.Logging;
using S1API.Products;
using Schedule2.Core.Coop;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;
using Schedule2.Logistics;
using Schedule2.Market;
using Schedule2.Properties;
using UnityEngine;

namespace Schedule2.Products
{
    // S1API 3.2.5 sends the digest of provider data, but sends descriptors only
    // for its own generated mixes. Request our missing recipes after pre-load,
    // before S1API compares the two lists and releases player inventory data.
    internal static class BatchJoin
    {
        private static readonly Log Logger = new("Schedule2.Join");
        private static readonly Queue<CoopMessage> Inbox = new();
        private static readonly Queue<string> Outbox = new();
        private static MethodInfo? _process, _descriptors;
        private static Func<string, bool>? _registered;
        private static object? _pending;
        private static BatchTransfer? _transfer;
        private static float _retry, _deadline;
        private static bool _resuming, _warned;

        internal static void Install()
        {
            try
            {
                var assembly = typeof(CustomProductSaveProviderRegistry).Assembly;
                const string products = "S1API.Internal.Products.";
                var registry = assembly.GetType(products + "CustomProductDefinitionRegistry", true)!;
                var runtime = assembly.GetType(products + "CustomProductManifestRuntime", true)!;
                const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
                _descriptors = registry.GetMethod("GetSaveDescriptors", flags) ??
                    throw new MissingMethodException(registry.FullName, "GetSaveDescriptors");
                var registered = registry.GetMethod("IsRegistered", flags, null, new[] { typeof(string) }, null)
                    ?? throw new MissingMethodException(registry.FullName, "IsRegistered");
                _registered = (Func<string, bool>)registered.CreateDelegate(typeof(Func<string, bool>));
                _process = runtime.GetMethod("ProcessManifest", flags);
                if (_process == null || _process.ReturnType != typeof(void) ||
                    _process.GetParameters().Length != 1 ||
                    _process.GetParameters()[0].ParameterType.FullName != products + "CustomProductManifestData")
                    throw new MissingMethodException(runtime.FullName, "ProcessManifest");
                new HarmonyLib.Harmony("schedule2.batch-join").Patch(_process,
                    prefix: new HarmonyMethod(typeof(BatchJoin), nameof(BeforeValidation)));
                Logger.Msg("Saved batch exchange ready before product validation.");
            }
            catch (Exception error)
            {
                Logger.Warning("Saved batch exchange unavailable. Keeping normal S1API validation. " +
                    error.GetBaseException().Message);
            }
        }

        private static bool BeforeValidation(object __0)
        {
            if (_resuming || GameBridge.IsHost || _registered == null) return true;
            try
            {
                if (ReferenceEquals(_pending, __0)) return false;
                ClearPending();
                var missing = new BatchTransfer();
                foreach (object item in DispatchNative.Members(__0, "Entries"))
                {
                    if (GameBridge.GetMember(item, "ProductId") is not string id ||
                        GameBridge.GetMember(item, "ProviderVersion") is not 1) continue;
                    var provider = GameBridge.GetMember(item, "ProviderId") as string;
                    if (provider == BatchProducts.ProviderId && BatchTransfer.IsBatchId(id))
                    {
                        if (!_registered(id)) missing.Require(id);
                        // S1API keeps registrations across scenes, while the guest
                        // composition cache is scoped to this connection.
                        else if (MarketSaveData.Compositions?.ContainsKey(id) != true &&
                            LocalDescriptor(id) is { } json && BatchTransfer.DescriptorId(BatchTransfer.Prefix, json) == id &&
                            CoopLink.Read<BatchProducts.BatchDescriptor>(json) is { } data)
                            BatchProducts.Remember(id, data);
                    }
                    else if (provider == OpioidProductKind.SaveProviderId && !_registered(id) &&
                        OpioidCatalog.TryGetBatch(id, out var spec, out int cuts) && cuts is >= 2 and <= 256)
                        OpioidRegistry.RegisterBatch(spec, cuts);
                }
                if (missing.Remaining == 0)
                {
                    PrepareGeneratedMixes(__0);
                    return true;
                }
                _transfer = missing;
                _pending = __0;
                _deadline = Time.realtimeSinceStartup + 15;
                Logger.Msg($"Requesting {missing.Remaining} missing saved batch recipe(s) before player spawn.");
                return false;
            }
            catch (Exception error)
            {
                ClearPending();
                Logger.Warning($"Could not prepare saved batches: {error.GetBaseException().Message}");
                return true;
            }
        }

        internal static void Enqueue(CoopMessage message)
        {
            if (Inbox.Count >= 128 || (message.Peer.HasValue ? BatchTransfer.RequestedId(message.Text) == null : _transfer == null))
                return;
            Inbox.Enqueue(message);
        }

        private static void Respond(int peer, string request)
        {
            if (BatchTransfer.RequestedId(request) is { } id && Descriptor(id) is { } json &&
                BatchTransfer.Reply(request, json) is { } reply)
                BunkerJoin.Channel?.ToClient(peer, reply);
        }

        internal static string? Descriptor(string id) => GameBridge.IsHost ? LocalDescriptor(id) : null;

        private static string? LocalDescriptor(string id)
        {
            if (_descriptors?.Invoke(null, null) is not Array entries) return null;
            foreach (var row in entries)
            {
                if (row == null || GameBridge.GetMember(row, "ProductId") as string != id ||
                    GameBridge.GetMember(row, "ProviderId") as string != BatchProducts.ProviderId ||
                    GameBridge.GetMember(row, "ProviderVersion") is not 1 ||
                    GameBridge.GetMember(row, "ProviderData") is not string json) continue;
                return json;
            }
            return null;
        }

        // S1API recreates generated mixes from scalar data, without calling
        // our mix factory. Restore the same local profiles before it compares
        // the two inventories. S1API still owns creation and validation.
        private static void PrepareGeneratedMixes(object manifest)
        {
            try
            {
                var profiles = new HashSet<string>(StringComparer.Ordinal);
                foreach (object row in DispatchNative.Members(manifest, "Entries"))
                    if (GameBridge.GetMember(row, "PresentationProfileId") is string { Length: > 0 } &&
                        GameBridge.GetMember(row, "ProductId") is string id)
                        profiles.Add(id);

                var mixes = new List<string>();
                foreach (object row in DispatchNative.Members(manifest, "GeneratedDescriptors"))
                {
                    if (GameBridge.GetMember(row, "ProductId") is not string id ||
                        !id.StartsWith("schedule2:mix/", StringComparison.Ordinal) ||
                        GameBridge.GetMember(row, "ProductKindId") is not string kind) continue;
                    if (kind == "schedule2:batch") mixes.Add(id);
                    else if (profiles.Contains(id) && GameBridge.GetMember(row, "ProductName") is string name)
                    {
                        if (kind == LabProducts.KindId) LabProducts.RestoreMix(id, name);
                        else if (kind == OpioidCatalog.ProductKindId &&
                            OpioidCatalog.TryGetProduct(id, name, out var spec, out _))
                            OpioidRegistry.RegisterPresentation(id, spec);
                    }
                }
                if (mixes.Count == 0 || MarketSaveData.Compositions is not { } recipes) return;
                int restored = 0;
                foreach (var (id, composition) in BatchIdentity.Descendants(recipes, mixes))
                {
                    if (profiles.Contains(id)) BatchProducts.Remember(id, composition);
                    else recipes[id] = composition;
                    restored++;
                }
                Logger.Msg($"Matched {restored}/{mixes.Count} generated mix(es) to their saved batches.");
            }
            catch (Exception error)
            {
                Logger.Warning($"Could not prepare generated mixes: {error.GetBaseException().Message}");
            }
        }

        internal static void Tick()
        {
            if (Inbox.Count == 0 && _pending == null) return;
            try
            {
                for (int i = 0; i < 8 && Inbox.Count > 0; i++)
                {
                    var message = Inbox.Dequeue();
                    if (!CoopLink.IsCurrent(message)) continue;
                    if (message.Peer is int peer) Respond(peer, message.Text);
                    else _transfer?.Receive(message.Text, BatchProducts.RestoreFromHost);
                }
                if (_transfer == null || _pending == null) return;
                if (GameBridge.IsHost) { ClearPending(); return; }
                float now = Time.realtimeSinceStartup;
                if (_transfer.Remaining == 0 || now >= _deadline)
                {
                    Resume();
                    return;
                }
                if (BunkerJoin.Channel is not { } channel) return;
                if (Outbox.Count == 0 && now >= _retry)
                {
                    foreach (string request in _transfer.Requests()) Outbox.Enqueue(request);
                    _retry = now + 2f;
                }
                for (int i = 0; i < 8 && Outbox.Count != 0; i++)
                {
                    if (!channel.TryToHost(Outbox.Peek())) break;
                    Outbox.Dequeue();
                }
            }
            catch (Exception error)
            {
                if (!_warned) Logger.Warning($"Saved batch exchange failed: {error.GetBaseException().Message}");
                _warned = true;
                // A transient failure on one recipe must not abort the other
                // requests. Only successful restores leave the missing set.
                if (_pending == null) return;
                Outbox.Clear();
                _retry = Time.realtimeSinceStartup + 2;
                if (Time.realtimeSinceStartup >= _deadline) Resume();
            }
        }

        // Never alter the manifest, set the acceptance flag or synthesize an ack.
        // Even a timeout returns the original object to S1API for its own decision.
        private static void Resume()
        {
            if (_pending == null || _transfer == null) return;
            var manifest = _pending;
            if (_transfer.Remaining != 0)
                Logger.Warning($"Still missing {_transfer.Remaining} saved batch recipe(s). Returning to S1API validation.");
            else
            {
                PrepareGeneratedMixes(manifest);
                Logger.Msg("Restored the requested batch definitions. Resuming S1API product validation.");
            }
            ClearPending();
            _resuming = true;
            try { _process!.Invoke(null, new[] { manifest }); }
            finally { _resuming = false; }
        }

        private static void ClearPending()
        {
            _pending = null;
            _transfer = null;
            _warned = false;
            _retry = _deadline = 0;
            Outbox.Clear();
        }

        internal static void Reset()
        {
            Inbox.Clear();
            ClearPending();
        }
    }
}
