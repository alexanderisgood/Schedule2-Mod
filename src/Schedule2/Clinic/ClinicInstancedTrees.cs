using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using S1API.Logging;
using UnityEngine;

namespace Schedule2.Clinic
{
    // The game keeps baked tree translations in floating-point textures owned by its instancing manager.
    internal sealed class ClinicInstancedTrees : IDisposable
    {
        private static readonly Log Logger = new Log("Schedule2.Clinic");
        private readonly List<(object Batch, MemberInfo Slot, Texture2D Original, Texture2D Edited)> _edits = new();
        private static readonly string[] FoliageNames = { "tree", "bush", "shrub", "brush" };
        private static readonly string[] GroundNames = { "rock", "stone", "pebble", "grass", "tuft" };
        private Component? _manager;
        private MemberInfo? _drawing;
        private MethodInfo? _disable;
        private MethodInfo? _enable;

        internal void ClearFor(Func<Vector3, bool> overlaps, Func<Vector3, bool>? onPaving = null)
        {
            try
            {
                var managerType = GameBridge.GetGameType("ScheduleOne.Instancing.InstancingManager")
                    ?? throw new TypeLoadException("ScheduleOne.Instancing.InstancingManager");
                var find = typeof(UnityEngine.Object).GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .First(m => m.Name == "FindObjectOfType" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0);
                _manager = find.MakeGenericMethod(managerType).Invoke(null, null) as Component;
                if (_manager == null) throw new InvalidOperationException("Instancing manager is absent.");
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                _drawing = (MemberInfo?)managerType.GetProperty("_drawInstancedObjects", flags)
                    ?? managerType.GetField("_drawInstancedObjects", flags);
                _disable = managerType.GetMethod("DisableInstancing", flags, null, Type.EmptyTypes, null)
                    ?? throw new MissingMethodException(managerType.FullName, "DisableInstancing");
                _enable = managerType.GetMethod("EnableInstancing", flags, null, Type.EmptyTypes, null)
                    ?? throw new MissingMethodException(managerType.FullName, "EnableInstancing");
                object batches = Read(_manager, Member(managerType, "BackedInstanceObjects"))
                    ?? throw new InvalidOperationException("Baked instance list is absent.");
                // Native Il2CppSystem.List<T> exposes Count and Item even without managed IEnumerable<T>.
                var collection = batches.GetType();
                int count = (int)collection.GetProperty("Count")!.GetValue(batches)!;
                var item = collection.GetProperty("Item")!;
                var ids = new List<string>();
                for (int i = 0; i < count; i++)
                {
                    object? batch = item.GetValue(batches, new object[] { i });
                    if (batch == null) continue;
                    string id = Read(batch, Member(batch.GetType(), "Id"))?.ToString() ?? "";
                    bool vegetation = FoliageNames.Any(word => id.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!vegetation && (onPaving == null || !GroundNames.Any(word =>
                        id.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0))) continue;
                    ids.Add(id);
                    ClearBatch(batch, id, vegetation ? overlaps : onPaving!);
                }
                if (_edits.Count > 0) Refresh();
                Logger.Msg($"Clinic instancing inspected {count} batches, foliage IDs [{string.Join(", ", ids)}], edited {_edits.Count}.");
            }
            catch (Exception error)
            {
                Logger.Warning($"Clinic instancing failed: {error.GetBaseException().Message}");
                Dispose();
            }
        }

        private void ClearBatch(object batch, string id, Func<Vector3, bool> overlaps)
        {
            Type type = batch.GetType();
            MemberInfo slot = Member(type, "PositionData");
            if (Read(batch, slot) is not Texture2D source || source == null) return;
            var offset = (Vector3)Read(batch, Member(type, "PositionOffset"))!;
            int count = Math.Min((int)Read(batch, Member(type, "InstanceCount"))!, source.width * source.height);
            if (count <= 0) return;
            Texture2D? copy = null;
            try
            {
                Texture2D readable = source.isReadable ? source : (copy = Readback(source));
                var changes = new List<(int Index, Color Pixel, Vector3 World)>();
                // GetPixels returns Color[] on Mono and Il2CppStructArray<Color> on IL2CPP.
                MethodInfo getPixels = typeof(Texture2D).GetMethod("GetPixels", new[] { typeof(int) })!;
                var colors = (IEnumerable<Color>)getPixels.Invoke(readable, new object[] { 0 })!;
                int index = 0;
                foreach (Color pixel in colors)
                {
                    if (index >= count) break;
                    Vector3 world = offset + new Vector3(pixel.r, pixel.g, pixel.b);
                    if (overlaps(world))
                    {
                        Color lowered = pixel;
                        lowered.g = -5000f - offset.y;
                        changes.Add((index, lowered, world));
                    }
                    index++;
                }
                if (changes.Count == 0) return;
                if (copy == null) copy = UnityEngine.Object.Instantiate(source);
                foreach (var change in changes)
                    copy.SetPixel(change.Index % source.width, change.Index / source.width, change.Pixel);
                copy.Apply(false, false);
                Write(batch, slot, copy);
                _edits.Add((batch, slot, source, copy));
                copy = null;
                Logger.Msg($"Cleared {changes.Count} instanced {id} at {string.Join(", ", changes.Select(c => c.World.ToString()))}.");
            }
            finally
            {
                if (copy != null) UnityEngine.Object.Destroy(copy);
            }
        }

        private static Texture2D Readback(Texture2D source)
        {
            RenderTexture previous = RenderTexture.active;
            var buffer = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGBFloat,
                RenderTextureReadWrite.Linear);
            Texture2D? result = null;
            try
            {
                Graphics.Blit(source, buffer);
                RenderTexture.active = buffer;
                result = new Texture2D(source.width, source.height, TextureFormat.RGBAFloat, false, true)
                { filterMode = source.filterMode, wrapMode = source.wrapMode };
                result.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0, false);
                result.Apply(false, false);
                return result;
            }
            catch
            {
                if (result != null) UnityEngine.Object.Destroy(result);
                throw;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(buffer);
            }
        }

        private static MemberInfo Member(Type type, string name) =>
            (MemberInfo?)type.GetProperty(name) ?? type.GetField(name) ?? throw new MissingMemberException(type.FullName, name);

        private static object? Read(object obj, MemberInfo member) => member is FieldInfo field
            ? field.GetValue(obj) : ((PropertyInfo)member).GetValue(obj);

        private static void Write(object obj, MemberInfo member, object value)
        {
            if (member is FieldInfo field) field.SetValue(obj, value);
            else ((PropertyInfo)member).SetValue(obj, value);
        }

        private void Refresh()
        {
            // When rendering is off, its next EnableInstancing reads the already updated batch.
            if (_drawing != null && Read(_manager!, _drawing) is false) return;
            _disable!.Invoke(_manager, null);
            _enable!.Invoke(_manager, null);
        }

        public void Dispose()
        {
            bool restored = false;
            for (int index = _edits.Count - 1; index >= 0; index--)
            {
                var edit = _edits[index];
                if (edit.Batch is UnityEngine.Object obj && obj == null) continue;
                if ((Read(edit.Batch, edit.Slot) as Texture2D) == edit.Edited)
                {
                    Write(edit.Batch, edit.Slot, edit.Original);
                    restored = true;
                }
            }
            try
            {
                if (restored && _manager != null) Refresh();
            }
            finally
            {
                foreach (var edit in _edits)
                    if (edit.Edited != null) UnityEngine.Object.Destroy(edit.Edited);
                _edits.Clear();
            }
        }
    }
}
