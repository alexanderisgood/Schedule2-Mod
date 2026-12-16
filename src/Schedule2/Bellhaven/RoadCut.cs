using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Schedule2.Bellhaven
{
    // Only the open part of the ramp needs a hole. Preserve all pre-existing
    // road cutouts in the original 16 x 8.5 metre patch on scene teardown.
    internal sealed class RoadCut
    {
        private readonly TerrainData _data;
        private readonly int _x, _z;
        private readonly bool[,] _before;
        private readonly Native? _native;
        private readonly MethodInfo? _write;

        internal RoadCut(TerrainData data,int x,int z,int width,int depth)
        {
            _data=data;
            _x=x;
            _z=z;
            var read=typeof(TerrainData).GetMethod("GetHoles",new[]{typeof(int),typeof(int),typeof(int),typeof(int)});
            _write=typeof(TerrainData).GetMethod("SetHoles",new[]{typeof(int),typeof(int),typeof(bool[,])});
            if (read?.ReturnType==typeof(bool[,]) && _write!=null)
                _before=(bool[,])read.Invoke(data,new object[]{x,z,width,depth})!;
            else
            {
                _native=new Native();
                _before=new bool[depth,width];
                _native.Transfer(data,x,z,_before,false);
            }
        }

        internal void Open() => Write(new bool[_before.GetLength(0),_before.GetLength(1)]);
        internal void Restore() { if (_data!=null) Write(_before); }

        private void Write(bool[,] values)
        {
            if (_native!=null) _native.Transfer(_data,_x,_z,values,true);
            else _write!.Invoke(_data,new object[]{_x,_z,values});
        }

        // IL2CPP's generated TerrainData wrapper omits rectangular arrays. As
        // with clinic planting, retain Unity's rank and shape by filling an
        // array obtained from the engine, keeping its wrapper alive during use.
        private sealed class Native
        {
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            private delegate IntPtr Read(IntPtr data,int x,int z,int w,int h);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            private delegate void Set(IntPtr data,int x,int z,int w,int h,IntPtr cells);

            private readonly Read _read;
            private readonly Set _set;
            private readonly ConstructorInfo _array;
            private readonly PropertyInfo _pointer;

            internal Native()
            {
                var runtime=Assembly.Load("Il2CppInterop.Runtime");
                var resolve=runtime.GetType("Il2CppInterop.Runtime.IL2CPP",true)!
                    .GetMethod("il2cpp_resolve_icall",new[]{typeof(string)})
                    ?? throw new MissingMethodException("il2cpp_resolve_icall");
                IntPtr Resolve(string name)
                {
                    var ptr=(IntPtr)resolve.Invoke(null,new object[]{"UnityEngine.TerrainData::"+name})!;
                    if(ptr==IntPtr.Zero) throw new MissingMethodException(name);
                    return ptr;
                }
                _read=Marshal.GetDelegateForFunctionPointer<Read>(Resolve("Internal_GetHoles"));
                _set=Marshal.GetDelegateForFunctionPointer<Set>(Resolve("Internal_SetHoles"));
                _array=runtime.GetType("Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray`1",true)!
                    .MakeGenericType(typeof(bool)).GetConstructor(new[]{typeof(IntPtr)})
                    ?? throw new MissingMethodException("IL2CPP terrain array");
                _pointer=typeof(TerrainData).GetProperty("Pointer") ?? throw new MissingMemberException("TerrainData.Pointer");
            }

            internal void Transfer(TerrainData data,int x,int z,bool[,] mask,bool write)
            {
                var terrain=(IntPtr)_pointer.GetValue(data)!;
                int h=mask.GetLength(0),w=mask.GetLength(1);
                var pointer=_read(terrain,x,z,w,h);
                if (pointer==IntPtr.Zero) throw new InvalidOperationException("No terrain hole array");
                var cells=(IList<bool>)_array.Invoke(new object[]{pointer});
                if (cells.Count!=mask.Length) throw new InvalidOperationException("Wrong hole mask size");
                for(int row=0;row<h;row++)
                for(int col=0;col<w;col++)
                    if(write) cells[row*w+col]=mask[row,col];
                    else mask[row,col]=cells[row*w+col];
                if (write) _set(terrain,x,z,w,h,pointer);
                GC.KeepAlive(cells);
                GC.KeepAlive(data);
            }
        }
    }
}
