using System;
using System.Collections.Generic;
using Schedule2.Clinic;
using UnityEngine;
using static Schedule2.Core.Bellhaven.BellhavenPlan;

namespace Schedule2.Bellhaven
{
    // The cut, parking markers and two underground clearances belong to the loaded
    // scene. Never serialize them or modify a terrain outside the surveyed junction.
    internal sealed class ManorRoad : IDisposable
    {
        private const string Hyland = "Map/Hyland Point/";
        private readonly Stack<Action> _undo = new();

        public void Dispose()
        {
            while (_undo.Count>0)
            {
                try { _undo.Pop()(); }
                catch (Exception ex) { Town.Warn("Restore manor junction",ex); }
            }
        }

        internal Func<float,float> Open()
        {
            var terrain = GameObject.Find(Hyland+"Main Terrain")?.GetComponent<Terrain>();
            var cap = GameObject.Find(Hyland+"Roads/Road Cap (5)");
            if (terrain==null || cap==null ||
                Vector3.Distance(cap.transform.position,new Vector3(RoadStart,4,StartZ))>.15f)
                throw new InvalidOperationException("Hyland Manor road end has moved.");
            var data=terrain.terrainData;
            var origin=terrain.GetPosition();
            var size=data.size;
            if (Mathf.Abs(origin.x+size.x-Ridge)>.1f || Mathf.Abs(origin.z+270)>.1f ||
                Mathf.Abs(size.z-512)>.1f || data.holesResolution!=2048 || Mathf.Abs(size.x-512)>.1f)
                throw new InvalidOperationException("Unexpected Hyland terrain bounds.");

            // Only raise the bottom edge of the two existing colliders into
            // clearance above the tunnel. The surface boundary stays intact.
            ClearBore("Wall (8)");
            ClearBore("Wall (9)");
            MoveExit("@Properties/Manor/Manor parking/ExitPoint", -105);
            MoveExit(Hyland+"Region_Suburbia/Stevenson House/Hanson house parking/ExitPoint", -106.5f);

            int x=Mathf.RoundToInt((RoadStart-origin.x)*4);
            int z=Mathf.RoundToInt((StartZ-RoadHalfWidth-origin.z)*4);
            int width=Mathf.RoundToInt((Portal+2.5f-RoadStart)*4);
            int depth=Mathf.RoundToInt(8*RoadHalfWidth);
            var cut = new RoadCut(data,x,z,width,depth);
            _undo.Push(cut.Restore);
            cut.Open();
            if (!data.IsHole(x+width-1,z+depth/2))
                throw new InvalidOperationException("Terrain did not open above the ramp.");
            _undo.Push(()=>{ if(cap!=null) cap.SetActive(true); });
            cap.SetActive(false);
            var planting=new ClinicLandscaping();
            _undo.Push(planting.Dispose);
            planting.ClearTerrainTrees(terrain,cap.transform.position,at=>
                at.x>=RoadStart && at.x<=Portal+2.5f && Mathf.Abs(at.z-StartZ)<4.85f);
            terrain.Flush();
            return worldZ=>origin.y+data.GetInterpolatedHeight(1,(worldZ-origin.z)/size.z);
        }

        private void ClearBore(string wall)
        {
            var box=GameObject.Find("Map/World Boundaries/"+wall+"/Cube")?.GetComponent<BoxCollider>();
            if (box==null || !box.enabled) return;
            var bounds=box.bounds;
            if (bounds.min.y>=1.2f) return;
            if (bounds.center.x<165 || bounds.center.x>175 || Mathf.Abs(bounds.center.z-StartZ)>11 ||
                bounds.max.y<5 || Vector3.Dot(box.transform.up,Vector3.up)<.999f)
                throw new InvalidOperationException("Unexpected position of "+wall);
            var center=box.center;
            var size=box.size;
            float trim=(1.2f-bounds.min.y)*size.y/bounds.size.y;
            _undo.Push(()=>{ if(box!=null) { box.size=size; box.center=center; } });
            box.size=size-Vector3.up*trim;
            box.center=center+Vector3.up*(trim*.5f);
        }

        // These transforms include their own occupancy detectors. Keep vehicles
        // leaving the two existing lots on flat road, clear of the retaining walls.
        private void MoveExit(string path,float z)
        {
            var marker=GameObject.Find(path)?.transform;
            if (marker==null) return;
            var original=marker.position;
            if (!OnRoad(original.x,original.z) || original.x>Portal) return;
            _undo.Push(()=>{ if(marker!=null) marker.position=original; });
            marker.position=new Vector3(RoadStart-4,original.y,z);
        }
    }
}
