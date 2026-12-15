using System;
using System.Collections.Generic;
using System.Reflection;

namespace Schedule2.Core.Logistics
{
    // ConfigurationReplicator.Receive*Field methods (ReceiveStringField, ReceiveNPCField,
    // ReceiveObjectField, etc.) each schedule a captured, parameterless local function Do()
    // on LoadManager.onLoadComplete. An unhandled NullReferenceException in any one of them
    // aborts LoadAsClient before the loading screen closes.
    public static class JoinStringField
    {
        public static bool IsCallback(string? name)
        {
            if (name == null) return false;
            const string mono = "<ReceiveStringField>g__Do|";
            const string interop = "_ReceiveStringField_g__Do_";
            int start = name.StartsWith(mono, StringComparison.Ordinal) ? mono.Length :
                name.StartsWith(interop, StringComparison.Ordinal) ? interop.Length : -1;
            if (start < 0 || start == name.Length) return false;
            for (int i = start; i < name.Length; i++)
                if (name[i] < '0' || name[i] > '9') return false;
            return true;
        }

        public static bool IsFieldCallback(string? name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return MatchesPattern(name!, "<Receive", "Field>g__Do|") ||
                   MatchesPattern(name!, "_Receive", "Field_g__Do_");
        }

        private static bool MatchesPattern(string name, string prefix, string middle)
        {
            if (!name.StartsWith(prefix, StringComparison.Ordinal)) return false;
            int middleIndex = name.IndexOf(middle, prefix.Length, StringComparison.Ordinal);
            if (middleIndex <= prefix.Length) return false;

            for (int i = prefix.Length; i < middleIndex; i++)
            {
                char c = name[i];
                if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))) return false;
            }

            int digitsStart = middleIndex + middle.Length;
            if (digitsStart >= name.Length) return false;
            for (int i = digitsStart; i < name.Length; i++)
                if (name[i] < '0' || name[i] > '9') return false;

            return true;
        }

        public static MethodInfo? Find(Type replicator, Func<MethodInfo, string?>? nativeName)
        {
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Public;
            MethodInfo? found = null;
            foreach (var closure in replicator.GetNestedTypes(flags))
            {
                if (closure.ContainsGenericParameters) continue;
                foreach (var method in closure.GetMethods(flags | BindingFlags.DeclaredOnly | BindingFlags.Instance))
                {
                    if (method.ContainsGenericParameters || method.IsAbstract || method.IsSpecialName ||
                        method.ReturnType != typeof(void) || method.GetParameters().Length != 0) continue;
                    if (!IsCallback(method.Name) && !IsCallback(nativeName?.Invoke(method))) continue;
                    if (found != null) return null;
                    found = method;
                }
            }
            return found;
        }

        public static IReadOnlyList<MethodInfo> FindAll(Type replicator, Func<MethodInfo, string?>? nativeName)
        {
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Public;
            var results = new List<MethodInfo>();
            foreach (var closure in replicator.GetNestedTypes(flags))
            {
                if (closure.ContainsGenericParameters) continue;
                MethodInfo? matchInClosure = null;
                bool ambiguous = false;
                foreach (var method in closure.GetMethods(flags | BindingFlags.DeclaredOnly | BindingFlags.Instance))
                {
                    if (method.ContainsGenericParameters || method.IsAbstract || method.IsSpecialName ||
                        method.ReturnType != typeof(void) || method.GetParameters().Length != 0) continue;
                    if (!IsFieldCallback(method.Name) && !IsFieldCallback(nativeName?.Invoke(method))) continue;
                    if (matchInClosure != null)
                    {
                        ambiguous = true;
                        break;
                    }
                    matchInClosure = method;
                }
                if (!ambiguous && matchInClosure != null)
                    results.Add(matchInClosure);
            }
            return results;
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
