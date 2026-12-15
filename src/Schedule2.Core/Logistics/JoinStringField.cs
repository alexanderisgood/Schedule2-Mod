using System;
using System.Collections.Generic;
using System.Reflection;

namespace Schedule2.Core.Logistics
{
    // Each ConfigurationReplicator.Receive*Field schedules a captured Do() on
    // LoadManager.onLoadComplete. Guard only these specific deferred callbacks.
    public static class JoinStringField
    {
        private static readonly string[] Receivers =
        {
            "ReceiveStringField", "ReceiveNPCField", "ReceiveItemField", "ReceiveObjectField",
            "ReceiveObjectListField", "ReceiveRecipeField", "ReceiveNumberField",
            "ReceiveRouteListField", "ReceiveQualityField"
        };

        // Preserve the string-only API from v0.1.151.
        public static bool IsCallback(string? name) => Receiver(name) == "ReceiveStringField";

        public static MethodInfo? Find(Type replicator, Func<MethodInfo, string?>? nativeName) =>
            FindAll(replicator, nativeName).TryGetValue("ReceiveStringField", out var callback) ? callback : null;

        public static bool IsFieldCallback(string? name) => Receiver(name) != null;

        private static string? Receiver(string? name)
        {
            if (name == null || name.Length < 2) return null;
            foreach (string receiver in Receivers)
            {
                string prefix = name[0] == '<' ? $"<{receiver}>g__Do|" : $"_{receiver}_g__Do_";
                if (name.Length <= prefix.Length || !name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                for (int i = prefix.Length; i < name.Length; i++)
                    if (name[i] < '0' || name[i] > '9') return null;
                return receiver;
            }
            return null;
        }

        public static IReadOnlyDictionary<string, MethodInfo> FindAll(Type replicator,
            Func<MethodInfo, string?>? nativeName, Action<Exception>? readError = null)
        {
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Public;
            var found = new Dictionary<string, MethodInfo>(StringComparer.Ordinal);
            var ambiguous = new HashSet<string>(StringComparer.Ordinal);
            foreach (var closure in replicator.GetNestedTypes(flags))
            {
                if (closure.ContainsGenericParameters) continue;
                foreach (var method in closure.GetMethods(flags | BindingFlags.DeclaredOnly | BindingFlags.Instance))
                {
                    if (method.ContainsGenericParameters || method.IsAbstract || method.IsSpecialName ||
                        method.ReturnType != typeof(void) || method.GetParameters().Length != 0) continue;
                    var receiver = Receiver(method.Name);
                    if (receiver == null && nativeName != null)
                    {
                        // Metadata can be unavailable for individual IL2CPP wrappers.
                        // Keep the other listeners, including ones discovered earlier.
                        try { receiver = Receiver(nativeName(method)); }
                        catch (Exception error) { readError?.Invoke(error); }
                    }
                    if (receiver == null) continue;
                    if (!found.TryAdd(receiver, method)) ambiguous.Add(receiver);
                }
            }
            foreach (var receiver in ambiguous) found.Remove(receiver);
            return found;
        }

        public static bool IsMissingReference(Exception error)
        {
            if (error is NullReferenceException) return true;
            if (error.GetType().FullName != "Il2CppInterop.Runtime.Il2CppException") return false;
            return error.Message.StartsWith("System.NullReferenceException:", StringComparison.Ordinal) ||
                   error.Message.StartsWith("NullReferenceException:", StringComparison.Ordinal);
        }
    }
}
