using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Schedule2.Bellhaven
{
    internal sealed partial class StreetMesh
    {
        // Only visual meshes participate. Gameplay anchors, NavMesh geometry,
        // colliders and networked objects never move or change active state.
        private readonly List<MeshRenderer> _islandVisuals = new();
        private readonly List<Block> _blocks = new();
        private bool _islandPass, _islandVisible = true;

        private sealed class Block
        {
            internal readonly MeshFilter Filter;
            internal readonly MeshRenderer Renderer;
            internal readonly Mesh Near;
            internal readonly Mesh? Far;
            internal readonly Bounds Bounds;
            internal bool Distant;

            public Block(MeshRenderer renderer,MeshFilter filter,Mesh near,Mesh? far)
            {
                Renderer = renderer;
                Filter = filter;
                Near = near;
                Far = far;
                Bounds = near.bounds;
            }

            internal void Refresh(Vector3 local)
            {
                // Switch a block only after the entire block is out of range.
                // A separate return distance avoids oscillation at its edge.
                float range = Distant ? 45 : 54;
                bool far = Bounds.SqrDistance(local) > range*range;
                if (far == Distant) return;
                Distant = far;
                if (Far != null) Filter.sharedMesh = far ? Far : Near;
                Renderer.shadowCastingMode = far ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }
        }

        // Keep the same rooflines, glazing, material and UVs. Strip whole
        // decorative pieces, never individual triangles of a solid shape.
        private Mesh? DistantMesh(Batch batch,string name)
        {
            if (batch.Detail.Count == 0 || batch.Indices.Count<3000) return null;
            int removed = 0;
            foreach (var (from,to) in batch.Detail) removed += to-from;
            int keep = batch.Vertices.Count-removed;
            if (keep<3 || removed<batch.Vertices.Count/6) return null;

            var vertices = new Vector3[keep];
            var uv = new Vector2[keep];
            var remap = new int[batch.Vertices.Count];
            int next=0, start=0;
            foreach (var (from,to) in batch.Detail)
            {
                for (;start<from;start++) remap[start]=next++;
                for (;start<to;start++) remap[start]=-1;
            }
            for (;start<remap.Length;start++) remap[start]=next++;
            for (int i=0; i<remap.Length; i++)
            {
                int j=remap[i];
                if (j<0) continue;
                vertices[j]=batch.Vertices[i];
                uv[j]=batch.UV[i];
            }
            var indices = new List<int>(keep*2);
            foreach (int i in batch.Indices)
                if (remap[i]>=0) indices.Add(remap[i]);

            var result = new Mesh { name=name+" • distant" };
            _assets.Add(result);
            if (keep>=65535) result.indexFormat=IndexFormat.UInt32;
            GameBridge.SetUnityArray(result,"vertices",vertices);
            GameBridge.SetUnityArray(result,"uv",uv);
            GameBridge.SetUnityArray(result,"triangles",indices.ToArray());
            result.RecalculateBounds();
            result.RecalculateNormals();
            result.UploadMeshData(true);
            return result;
        }

        private void RefreshBlocks(Vector3 player)
        {
            // The ridge blocks the town until the bend in Manor Tunnel. Keep
            // the tunnel, lights, sea and actual cliff skyline available.
            bool visible = player.x >= (_islandVisible ? 184f : 198f);
            if (visible != _islandVisible)
            {
                _islandVisible = visible;
                foreach (var renderer in _islandVisuals) renderer.enabled = visible;
            }
            if (!visible) return;
            var local = player-_root.position;
            foreach (var block in _blocks) block.Refresh(local);
        }
    }
}
