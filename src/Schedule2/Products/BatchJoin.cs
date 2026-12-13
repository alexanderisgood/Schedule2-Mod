using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using S1API.Logging;
using S1API.Products;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;
using Schedule2.Logistics;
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
        private static readonly Queue<(int? Peer, string Text)> Inbox = new();
        private static readonly Queue<string> Outbox = new();
        private static MethodInfo? _process, _descriptors;
        private static Func<string, bool>? _registered;
        private static object? _pending;
        private static BatchTransfer? _transfer;
        private static float _retry, _deadline;
        private static bool _resuming;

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
                        GameBridge.GetMember(item, "ProviderVersion") is not 1 || _registered(id)) continue;
                    var provider = GameBridge.GetMember(item, "ProviderId") as string;
                    if (provider == BatchProducts.ProviderId && BatchTransfer.IsBatchId(id))
                        missing.Require(id);
                    else if (provider == OpioidProductKind.SaveProviderId &&
                        OpioidCatalog.TryGetBatch(id, out var spec, out int cuts) && cuts is >= 2 and <= 256)
                        OpioidRegistry.RegisterBatch(spec, cuts);
                }
                if (missing.Remaining == 0) return true;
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

        internal static void Enqueue(int? peer, string text)
        {
            if (Inbox.Count >= 128 || (peer.HasValue ? BatchTransfer.RequestedId(text) == null : _transfer == null))
                return;
            Inbox.Enqueue((peer, text));
        }

        private static void Respond(int peer, string request)
        {
            if (BatchTransfer.RequestedId(request) is { } id && Descriptor(id) is { } json &&
                BatchTransfer.Reply(request, json) is { } reply)
                BunkerJoin.Channel?.ToClient(peer, reply);
        }

        internal static string? Descriptor(string id)
        {
            if (!GameBridge.IsHost || _descriptors?.Invoke(null, null) is not Array entries) return null;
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

        internal static void Tick()
        {
            if (Inbox.Count == 0 && _pending == null) return;
            try
            {
                for (int i = 0; i < 8 && Inbox.Count > 0; i++)
                {
                    var (peer, text) = Inbox.Dequeue();
                    if (GameBridge.IsHost != peer.HasValue) continue;
                    if (peer.HasValue) Respond(peer.Value, text);
                    else _transfer?.Receive(text, BatchProducts.RestoreFromHost);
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
                for (int i = 0; i < 8 && Outbox.Count != 0; i++) channel.ToHost(Outbox.Dequeue());
            }
            catch (Exception error)
            {
                Logger.Warning($"Saved batch exchange failed: {error.GetBaseException().Message}");
                if (_pending != null) Resume();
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
            else Logger.Msg("Restored the requested batch definitions. Resuming S1API product validation.");
            ClearPending();
            _resuming = true;
            try { _process!.Invoke(null, new[] { manifest }); }
            finally { _resuming = false; }
        }

        private static void ClearPending()
        {
            _pending = null;
            _transfer = null;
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
