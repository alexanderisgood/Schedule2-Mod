using System.Collections.Generic;
using UnityEngine;

namespace Schedule2.Bellhaven
{
    internal sealed partial class StreetMesh
    {
        private enum Finish { Paint, Asphalt, Pavement, Concrete, Tunnel, Quay, Brickwork, Warehouse, Cliff, Count }

        // Borrow shared materials from the loaded map. Never instantiate, edit,
        // export or dispose them. A renamed/missing renderer falls back locally.
        private void ReadFinishes()
        {
            var map = GameObject.Find("Map/Hyland Point")?.transform;
            if (map == null) return;
            void Read(Finish kind, string path, string name)
            {
                var node = map.Find(path);
                if (node == null) return;
                var renderer = node.GetComponent<MeshRenderer>();
                if (renderer == null) return;
                var mat = renderer.sharedMaterial;
                if (mat != null && (mat.name == name || mat.name == name + " (Instance)")) _batches[(int)kind].Shared = mat;
            }
            const string street = "Roads/Road straight 10m (123)/StraightRoad_10m/";
            Read(Finish.Asphalt, street + "Road", "straight road 10m mat");
            Read(Finish.Pavement, street + "SideWalk", "Straightroad_10m_sidewalks");
            Read(Finish.Concrete, "Region_Downtown/RE Office/ModularPath 2m Straight Concrete/modularpath_2m_straight", "concrete_grey2");
            Read(Finish.Tunnel, "Cliffs/Manor Cliffs/manor tunnel/Wall", "manor basement mat");
            Read(Finish.Quay, "Region_Docks/RetainingWall/Docks retaining wall (EMC Merge)", "concrete_browngrey dark");
            Read(Finish.Brickwork, "Region_Downtown/TownCenter/TownHall/townhall/BrickTriangle", "brick dark light orange");
            Read(Finish.Warehouse, "Region_Docks/Fish Warehouse/fishwarehouse/BrickTrim (5)", "brick dark orange");
            Read(Finish.Cliff, "Cliffs/Spikey rock/Spiky rocks (EMC Merge)", "cliff_bottom");
        }

        private sealed class Batch
        {
            public Material? Shared;
            public readonly List<Vector3> Vertices = new();
            public readonly List<Vector2> UV = new();
            public readonly List<int> Indices = new();
            public readonly List<(int from,int to)> Detail = new();
        }

        private Batch[] _batches = new Batch[(int)Finish.Count];

        private bool Available(Finish finish) => _batches[(int)finish].Shared != null;

        private void Quad(int color, Finish finish, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector2 ta, Vector2 tb, Vector2 tc, Vector2 td)
        {
            if (!Available(finish)) Face(color, a, b, c, d);
            else Append(_batches[(int)finish], a, b, c, d, ta, tb, tc, td);
        }

        private static void Append(Batch batch, Vector3 a, Vector3 b, Vector3 c, Vector3? d,
            Vector2 ta, Vector2 tb, Vector2 tc, Vector2 td)
        {
            var points = batch.Vertices;
            var uv = batch.UV;
            var faces = batch.Indices;
            int start = points.Count;
            points.Add(a); points.Add(b); points.Add(c);
            uv.Add(ta); uv.Add(tb); uv.Add(tc);
            faces.Add(start); faces.Add(start + 1); faces.Add(start + 2);
            if (!d.HasValue) return;
            points.Add(d.Value); uv.Add(td);
            faces.Add(start); faces.Add(start + 2); faces.Add(start + 3);
        }

        private void Face(int color, Vector3 a, Vector3 b, Vector3 c, Vector3? d = null, Finish finish = Finish.Paint)
        {
            if (finish == Finish.Paint || !Available(finish))
            {
                var uv = new Vector2((color + .5f) / Palette.Length, .5f);
                Append(_batches[0], a, b, c, d, uv, uv, uv, uv);
                return;
            }

            // Metre-scaled planar UVs for the wall and rock shaders. Use the
            // same origin across neighbouring faces to preserve mortar courses.
            Vector3 normal = Vector3.Cross(b-a, c-a).normalized;
            bool horizontal = Mathf.Abs(normal.y) > .7f;
            Vector3 right = horizontal ? Vector3.right : Vector3.Cross(Vector3.up, normal).normalized;
            Vector3 up = horizontal ? Vector3.forward : Vector3.up;
            Vector2 Map(Vector3 p) => new(Vector3.Dot(p, right)*.25f, Vector3.Dot(p, up)*.25f);
            Append(_batches[(int)finish], a, b, c, d, Map(a), Map(b), Map(c), Map(d ?? c));
        }
    }
}
