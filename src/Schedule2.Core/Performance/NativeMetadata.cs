using System;
using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Schedule2.Core.Performance
{
    // Cache only immutable metadata. Unity can replace an object, singleton or
    // field value between any two reads, including during a co-op reconnect.
    public static class NativeMetadata
    {
        private static readonly ConcurrentDictionary<(Type Type, string Name), Accessor> Members = new();
        private static readonly Accessor?[] Recent = new Accessor?[512];
        private static readonly ConcurrentDictionary<Type, PropertyInfo?> Instances = new();
        private static readonly ConcurrentDictionary<string, Type> Types = new();
        private static readonly ConcurrentDictionary<string, (int Generation, int At)> Misses = new();
        private static int _generation;

        static NativeMetadata()
        {
            AppDomain.CurrentDomain.AssemblyLoad += (_, _) => Interlocked.Increment(ref _generation);
        }

        private sealed class Accessor
        {
            internal readonly Type Owner;
            internal readonly string Name;
            internal readonly PropertyInfo? Property;
            internal readonly FieldInfo? Field;

            internal Accessor(Type owner, string name)
            {
                Owner = owner;
                Name = name;
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public |
                    BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                for (Type? type = owner; type != null; type = type.BaseType)
                {
                    if (type.GetProperty(name, flags) is { } property) { Property = property; break; }
                    if (type.GetField(name, flags) is { } field) { Field = field; break; }
                }
            }
        }

        public static object? Read(object target, string name)
        {
            // Most reads use the same small set of type and string literals.
            // Verify both keys on a hit. A collision only costs a dictionary lookup.
            Type owner = target.GetType();
            int index = (RuntimeHelpers.GetHashCode(owner) ^ RuntimeHelpers.GetHashCode(name)) & (Recent.Length - 1);
            var member = Volatile.Read(ref Recent[index]);
            if (member == null || member.Owner != owner || member.Name != name)
            {
                member = Members.GetOrAdd((owner, name), static key => new Accessor(key.Type, key.Name));
                Volatile.Write(ref Recent[index], member);
            }
            return member.Property != null ? member.Property.GetValue(target) : member.Field?.GetValue(target);
        }

        public static object? Singleton(Type? type) => type == null ? null :
            Instances.GetOrAdd(type, static t =>
            {
                const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly;
                for (Type? cursor = t; cursor != null; cursor = cursor.BaseType)
                    if (cursor.GetProperty("Instance", flags) is { } property) return property;
                return null;
            })?.GetValue(null);

        public static Type? GameType(string name)
        {
            if (Types.TryGetValue(name, out var cached)) return cached;
            // Optional names differ between Mono and IL2CPP. A new assembly
            // invalidates misses immediately. Retry generated types as well.
            int generation = Volatile.Read(ref _generation);
            int now = Environment.TickCount;
            if (Misses.TryGetValue(name, out var miss) && miss.Generation == generation &&
                unchecked((uint)(now - miss.At)) < 1000u) return null;
            string interop = "Il2Cpp" + name;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    var type = assembly.GetType(interop, false) ?? assembly.GetType(name, false);
                    if (type != null) return Types.GetOrAdd(name, type);
                }
                catch (Exception e) when (e is TypeLoadException || e is ReflectionTypeLoadException ||
                    e is FileNotFoundException || e is FileLoadException || e is BadImageFormatException)
                {
                    // Other mods can have unresolved dependencies.
                }
            }
            Misses[name] = (generation, now);
            return null;
        }
    }
}
