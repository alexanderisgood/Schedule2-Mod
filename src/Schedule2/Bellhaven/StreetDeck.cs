using System.Collections.Generic;
using UnityEngine;

namespace Schedule2.Bellhaven
{
    internal sealed partial class StreetMesh
    {
        // The UV seams, painted lines and pavements all split the drawing
        // batches. Weld their physical vertices independently of material so
        // the board sees one continuous mesh from the tunnel to the piers.
        private sealed class DeckBuilder
        {
            private readonly Dictionary<(int,int,int),int> _index = new();
            private readonly List<Vector3> _points = new();
            private readonly List<int> _faces = new();

            private int Vertex(Vector3 v)
            {
                // Match the paving cutter's tolerance. Preserve vertical kerbs.
                var key = (Mathf.RoundToInt(v.x*20000),Mathf.RoundToInt(v.y*20000),Mathf.RoundToInt(v.z*20000));
                if (_index.TryGetValue(key,out int i)) return i;
                _index.Add(key,i=_points.Count);
                _points.Add(v);
                return i;
            }

            internal void Collect(Batch[] batches)
            {
                foreach (var batch in batches)
                {
                    var points = batch.Vertices;
                    var indices = batch.Indices;
                    for (int i=0; i<indices.Count; i+=3)
                    {
                        int a=Vertex(points[indices[i]]), b=Vertex(points[indices[i+1]]), c=Vertex(points[indices[i+2]]);
                        if (a==b || b==c || c==a) continue;
                        _faces.Add(a);
                        _faces.Add(b);
                        _faces.Add(c);
                    }
                }
            }

            internal Mesh Finish()
            {
                var mesh = new Mesh { name="Bellhaven riding surface" };
                if (_points.Count>=65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                GameBridge.SetUnityArray(mesh,"vertices",_points.ToArray());
                GameBridge.SetUnityArray(mesh,"triangles",_faces.ToArray());
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        private DeckBuilder? _deck = new();
        internal MeshCollider? RidingSurface { get; private set; }

        private void FinishDeck()
        {
            _deck!.Collect(_batches);
            var mesh = _deck.Finish();
            _deck = null;
            _assets.Add(mesh);
            RidingSurface = Node("Promenades • riding surface",Vector3.zero).gameObject.AddComponent<MeshCollider>();
            RidingSurface.sharedMesh = mesh;
        }
    }
}
