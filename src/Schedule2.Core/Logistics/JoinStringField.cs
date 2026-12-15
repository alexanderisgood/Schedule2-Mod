using System;
using System.Reflection;

namespace Schedule2.Core.Logistics
{
    // ReceiveStringField schedules a captured, parameterless local function on
    // LoadManager.onLoadComplete. Only that function may interrupt this join.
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

        public static bool IsMissingReference(Exception error)
        {
            if (error is NullReferenceException) return true;
            if (error.GetType().FullName != "Il2CppInterop.Runtime.Il2CppException") return false;
            return error.Message.StartsWith("System.NullReferenceException:", StringComparison.Ordinal) ||
                   error.Message.StartsWith("NullReferenceException:", StringComparison.Ordinal);
        }
    }
}
