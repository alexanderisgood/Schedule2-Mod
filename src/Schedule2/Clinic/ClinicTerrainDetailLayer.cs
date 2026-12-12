using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Schedule2.Clinic
{
    internal static class ClinicTerrainDetailLayer
    {
        private static readonly MethodInfo? ManagedRead = typeof(TerrainData).GetMethod("GetDetailLayer",
            new[] { typeof(int), typeof(int), typeof(int), typeof(int), typeof(int) });
        private static readonly MethodInfo? ManagedWrite = typeof(TerrainData).GetMethod("SetDetailLayer",
            new[] { typeof(int), typeof(int), typeof(int), typeof(int[,]) });
        private static readonly Lazy<NativeBridge> Native = new Lazy<NativeBridge>(() => new NativeBridge());

        internal static int[,] Read(TerrainData data, int x, int z, int width, int height, int layer)
        {
            if (ManagedRead?.ReturnType == typeof(int[,]))
                return (int[,])ManagedRead.Invoke(data, new object[] { x, z, width, height, layer })!;

            var values = new int[height, width];
            var cells = Native.Value.GetCells(data, x, z, width, height, layer, out _);
            for (int row = 0; row < height; row++)
            for (int column = 0; column < width; column++)
                values[row, column] = cells[row * width + column];
            return values;
        }

        internal static void Write(TerrainData data, int x, int z, int layer, int[,] values)
        {
            if (ManagedWrite != null)
            {
                ManagedWrite.Invoke(data, new object[] { x, z, layer, values });
                return;
            }
            Native.Value.Write(data, x, z, layer, values);
        }

        // Unity's native methods still accept rectangular arrays on IL2CPP, even when the generated
        // TerrainData assembly cannot represent those signatures. Wrap the returned array in-place:
        // its contiguous elements are indexable via IList<int> and Unity retains the rank/shape.
        private sealed class NativeBridge
        {
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            private delegate IntPtr GetLayer(IntPtr terrain, int x, int z, int width, int height, int layer);

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            private delegate void SetLayer(IntPtr terrain, int x, int z, int width, int height, int layer, IntPtr array);

            private readonly GetLayer _get;
            private readonly SetLayer _set;
            private readonly ConstructorInfo _array;
            private readonly PropertyInfo _pointer;

            internal NativeBridge()
            {
                Assembly interop = Assembly.Load("Il2CppInterop.Runtime");
                var api = interop.GetType("Il2CppInterop.Runtime.IL2CPP", true)!;
                var resolve = api.GetMethod("il2cpp_resolve_icall", new[] { typeof(string) })
                    ?? throw new MissingMethodException(api.FullName, "il2cpp_resolve_icall");
                IntPtr Resolve(string name)
                {
                    var pointer = (IntPtr)resolve.Invoke(null, new object[] { "UnityEngine.TerrainData::" + name })!;
                    if (pointer == IntPtr.Zero) throw new MissingMethodException("UnityEngine.TerrainData", name);
                    return pointer;
                }
                _get = Marshal.GetDelegateForFunctionPointer<GetLayer>(Resolve("GetDetailLayer"));
                _set = Marshal.GetDelegateForFunctionPointer<SetLayer>(Resolve("Internal_SetDetailLayer"));
                var array = interop.GetType("Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray`1", true)!
                    .MakeGenericType(typeof(int));
                _array = array.GetConstructor(new[] { typeof(IntPtr) })
                    ?? throw new MissingMethodException(array.FullName, ".ctor(IntPtr)");
                _pointer = typeof(TerrainData).GetProperty("Pointer")
                    ?? throw new MissingMemberException(typeof(TerrainData).FullName, "Pointer");
            }

            internal IList<int> GetCells(TerrainData data, int x, int z, int width, int height, int layer, out IntPtr pointer)
            {
                pointer = _get((IntPtr)_pointer.GetValue(data)!, x, z, width, height, layer);
                if (pointer == IntPtr.Zero)
                    throw new InvalidOperationException($"Terrain returned no density array for detail layer {layer}.");
                var cells = (IList<int>)_array.Invoke(new object[] { pointer });
                if (cells.Count != checked(width * height))
                    throw new InvalidOperationException($"Detail layer {layer} returned {cells.Count} cells for {width} x {height}.");
                return cells;
            }

            internal void Write(TerrainData data, int x, int z, int layer, int[,] values)
            {
                int height = values.GetLength(0);
                int width = values.GetLength(1);
                var cells = GetCells(data, x, z, width, height, layer, out IntPtr pointer);
                for (int row = 0; row < height; row++)
                for (int column = 0; column < width; column++)
                    cells[row * width + column] = values[row, column];
                _set((IntPtr)_pointer.GetValue(data)!, x, z, width, height, layer, pointer);
                GC.KeepAlive(cells);
            }
        }
    }
}
