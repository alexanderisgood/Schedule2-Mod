using System;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Assets
{
    // Compact S2M meshes share one point-sampled palette and material across all their clones.
    internal sealed class PaletteMesh : IDisposable
    {
        private readonly Mesh _mesh;
        private readonly Material _material;
        private readonly Texture2D _palette;

        internal PaletteMesh(Stream input, string name, float smoothness = .14f)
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
            _material = new Material(shader) { name = name + " material" };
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
                _material.SetTexture(_material.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex", _palette);
                _material.SetFloat(_material.HasProperty("_Smoothness") ? "_Smoothness" : "_Glossiness", smoothness);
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
            if (_material != null) Object.Destroy(_material);
            if (_palette != null) Object.Destroy(_palette);
        }

        internal Vector3 Size => _mesh.bounds.size;

        internal MeshRenderer ApplyTo(GameObject target)
        {
            target.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = target.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            return renderer;
        }
    }
}
