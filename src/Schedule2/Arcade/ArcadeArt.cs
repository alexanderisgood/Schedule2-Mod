using System;
using System.IO;
using Schedule2.Assets;
using Schedule2.Core.Arcade;
using UnityEngine;
using UnityEngine.Rendering;

namespace Schedule2.Arcade
{
    // The FBX and the embedded triangle stream are exported from the same Blender object.
    // A single shared palette draw per prop avoids a shader bundle for each game backend.
    internal sealed class ArcadeArt : IDisposable
    {
        internal const string HeldName = "Schedule 2 arcade prop";
        private readonly PaletteMesh _model;

        internal ArcadeArt(Stream input, string name) => _model = new PaletteMesh(input, name);

        internal static ArcadeArt Load(string prefix, string name)
        {
            using var stream = typeof(ArcadeArt).Assembly.GetManifestResourceStream(prefix + ".s2m") ??
                throw new InvalidOperationException($"Missing {name} mesh.");
            return new ArcadeArt(stream, name);
        }

        // Remote avatars need only a renderer. Never clone a first-person
        // equippable, its input scripts or its Viewmodel layer onto another player.
        internal GameObject ForAvatar(ArcadeItem kind)
        {
            var prop = new GameObject("Schedule 2 arcade display");
            prop.SetActive(false);
            prop.transform.localScale = Vector3.one * (kind == ArcadeItem.Uzi ? .93f : .63f);
            _model.ApplyTo(prop);
            return prop;
        }

        public void Dispose() => _model.Dispose();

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
            float scale = held ? (kind == ArcadeItem.Uzi ? .93f : .63f) : .29f / _model.Size.z;
            node.localScale = Vector3.one * scale;
            if (held)
            {
                // The FBX pivot rests on the shelf. Centre the painted body on the held pivot.
                node.localPosition = Vector3.down * (_model.Size.y - (kind == ArcadeItem.Uzi ? .091f : .176f)) * scale;
            }
            else node.localRotation = Quaternion.Euler(0, 90f, 0);
            var mr = _model.ApplyTo(go);
            if (held)
            {
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            return go;
        }
    }
}
