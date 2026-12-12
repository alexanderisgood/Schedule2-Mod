using System;
using System.IO;
using Schedule2.Core.Arcade;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Schedule2.Arcade
{
    // The FBX and the embedded triangle stream are exported from the same Blender object.
    // A single shared palette draw per prop avoids a shader bundle for each game backend.
    internal sealed class ArcadeArt : IDisposable
    {
        internal const string HeldName = "Schedule 2 arcade prop";
        private readonly Mesh _mesh;
        private readonly Material _enamel;
        private readonly Texture2D _palette;

        internal ArcadeArt(Stream input, string name)
        {
            using var reader = new BinaryReader(input);
            if (reader.ReadUInt32() != 0x314D3253) throw new InvalidDataException("Unknown Schedule 2 model.");
            int points = reader.ReadUInt16();
            int faces = reader.ReadUInt16();
            int colors = reader.ReadByte();
            if (points == 0 || faces == 0 || faces > 20000 || colors == 0 ||
                input.Length != 9 + colors * 3 + points * 12 + faces * 7)
                throw new InvalidDataException($"Bad {name} model size.");

            var inks = new Color[colors];
            for (int i = 0; i < colors; ++i)
                inks[i] = new Color32(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), 255);
            var positions = new Vector3[points];
            for (int i = 0; i < points; ++i)
                positions[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

            // Duplicate triangle corners for hard edges. Each face samples the centre of one swatch.
            var vertices = new Vector3[faces * 3];
            var uv = new Vector2[vertices.Length];
            var indices = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i += 3)
            {
                for (int j = 0; j < 3; j++)
                {
                    vertices[i + j] = positions[reader.ReadUInt16()];
                    indices[i + j] = i + j;
                }
                int swatch = reader.ReadByte();
                if (swatch >= colors) throw new InvalidDataException($"Bad {name} palette index.");
                uv[i] = uv[i + 1] = uv[i + 2] = new Vector2((swatch + .5f) / colors, .5f);
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")
                ?? throw new InvalidOperationException("No compatible prop shader.");
            _mesh = new Mesh { name = name };
            _enamel = new Material(shader) { name = name + " enamel" };
            _palette = new Texture2D(colors, 1, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = name + " palette"
            };
            try
            {
                GameBridge.SetUnityArray(_mesh, "vertices", vertices);
                GameBridge.SetUnityArray(_mesh, "uv", uv);
                GameBridge.SetUnityArray(_mesh, "triangles", indices);
                _mesh.RecalculateNormals();
                _mesh.RecalculateBounds();
                for (int i = 0; i < colors; i++) _palette.SetPixel(i, 0, inks[i]);
                _palette.Apply(false, true);
                _enamel.SetTexture(_enamel.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex", _palette);
                _enamel.SetFloat(_enamel.HasProperty("_Smoothness") ? "_Smoothness" : "_Glossiness", .14f);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            if (_mesh != null) Object.Destroy(_mesh);
            if (_enamel != null) Object.Destroy(_enamel);
            if (_palette != null) Object.Destroy(_palette);
        }

        internal static Vector3 Position(ArcadeItem kind) => kind == ArcadeItem.Uzi
            ? new Vector3(.167f, -.119f, .474f) : new Vector3(.255f, -.197f, .465f);

        internal static Vector3 Angles(ArcadeItem kind) => kind == ArcadeItem.Uzi
            ? new Vector3(-6f, -11f, -5f) : new Vector3(-6f, -10f, -4f);

        internal GameObject Attach(Transform holder, ArcadeItem kind, bool held)
        {
            var go = new GameObject(held ? HeldName : "Shelf model");
            var node = go.transform;
            node.SetParent(holder, false);
            int layer = held ? LayerMask.NameToLayer("Viewmodel") : -1;
            go.layer = layer < 0 ? holder.gameObject.layer : layer;
            float scale = held ? (kind == ArcadeItem.Uzi ? .93f : .63f) : .29f / _mesh.bounds.size.z;
            node.localScale = Vector3.one * scale;
            if (held)
            {
                // The FBX pivot rests on the shelf. Centre the painted body on the held pivot.
                node.localPosition = Vector3.down * (_mesh.bounds.size.y - (kind == ArcadeItem.Uzi ? .091f : .176f)) * scale;
            }
            else node.localRotation = Quaternion.Euler(0, 90f, 0);
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _enamel;
            if (held)
            {
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            return go;
        }
    }
}
