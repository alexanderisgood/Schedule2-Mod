using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
        private static readonly ConcurrentDictionary<string, MissingType> Misses = new();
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

        // Some ItemInstance wrappers expose the ID only through Definition.
        // An explicit item ID always takes precedence.
        public static string? ReadItemId(object? instance)
        {
            if (instance == null) return null;
            string? id = Read(instance, "ID")?.ToString();
            if (!string.IsNullOrEmpty(id)) return id;
            return Read(instance, "Definition") is { } definition
                ? Read(definition, "ID")?.ToString() : null;
        }

        public static object? Singleton(Type? type) => type == null ? null :
            Instances.GetOrAdd(type, static t =>
            {
                const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly;
                for (Type? cursor = t; cursor != null; cursor = cursor.BaseType)
                    if (cursor.GetProperty("Instance", flags) is { } property) return property;
                return null;
            })?.GetValue(null);

        // Only Reflection.Emit assemblies can gain a type without an AssemblyLoad
        // event. Keep them weak so an optional name cannot pin a collectible plugin.
        private sealed class MissingType
        {
            internal readonly int Generation;
            internal readonly string Interop;
            internal readonly List<WeakReference<Assembly>>? Dynamic;
            internal int CheckedAt;

            internal MissingType(int generation, string interop, List<WeakReference<Assembly>>? dynamic)
            {
                Generation = generation;
                Interop = interop;
                Dynamic = dynamic;
                CheckedAt = Environment.TickCount;
            }
        }

        private static Type? Find(Assembly assembly, string name, string interop)
        {
            try { return assembly.GetType(interop, false) ?? assembly.GetType(name, false); }
            catch (Exception e) when (e is TypeLoadException || e is ReflectionTypeLoadException ||
                e is FileNotFoundException || e is FileLoadException || e is BadImageFormatException)
            {
                // Other mods can have unresolved dependencies.
                return null;
            }
        }

        public static Type? GameType(string name)
        {
            if (Types.TryGetValue(name, out var cached)) return cached;
            int generation = Volatile.Read(ref _generation);
            if (Misses.TryGetValue(name, out var miss) && miss.Generation == generation)
            {
                int now = Environment.TickCount;
                if (miss.Dynamic == null || unchecked((uint)(now - Volatile.Read(ref miss.CheckedAt))) < 1000u)
                    return null;
                Volatile.Write(ref miss.CheckedAt, now);
                foreach (var weak in miss.Dynamic)
                    if (weak.TryGetTarget(out var emitted) && Find(emitted, name, miss.Interop) is { } type)
                        return Types.GetOrAdd(name, type);
                return null;
            }
            string interop = "Il2Cpp" + name;
            List<WeakReference<Assembly>>? dynamic = null;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (Find(assembly, name, interop) is { } type) return Types.GetOrAdd(name, type);
                if (assembly.IsDynamic) (dynamic ??= new()).Add(new WeakReference<Assembly>(assembly));
            }
            Misses[name] = new MissingType(generation, interop, dynamic);
            return null;
        }
    }
}
