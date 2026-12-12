using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace Schedule2.Editor
{
    public static class VerifyBunkerRoutes
    {
        // Match BunkerWorld's floor datum, import rotation and BunkerProperty's local bake.
        private const float FloorRise = 4.1f;
        private const float VoxelSize = .06f;
        private const string ModelPath = "Assets/Models/bunker_interior.fbx";

        [MenuItem("Schedule2/Check bunker walking routes")]
        public static void Run()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null || AssetImporter.GetAtPath(ModelPath) is not ModelImporter { isReadable: true })
                throw new InvalidOperationException("The bunker interior needs a readable mesh for the garage opening.");

            // The game adds a MeshCollider for every mesh in this model. Supply those
            // meshes directly so the check never changes the open scene or its physics.
            var origin = new Vector3(0f, -1000f, 0f);
            var placement = Matrix4x4.TRS(origin - Vector3.up * .24f, Quaternion.Euler(0, 180, 0),
                model.transform.localScale);
            var sources = new List<NavMeshBuildSource>();
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Mesh,
                    transform = placement * model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix,
                    sourceObject = filter.sharedMesh
                });

            // A short step limit exercises the two flights. A wide capsule exercises
            // the aisles outside the guards that lead to the four rear rooms on B1/B2.
            foreach (float radius in new[] { .30f, .50f, .60f })
            foreach (float step in new[] { .15f, .25f })
            {
                var settings = NavMesh.GetSettingsByIndex(0);
                settings.agentHeight = 1.9f;
                settings.agentSlope = 45f;
                settings.agentRadius = radius;
                settings.agentClimb = step;
                settings.overrideVoxelSize = true;
                settings.voxelSize = VoxelSize;
                Check(sources, settings, origin);
            }
            Debug.Log("[Schedule2] Bunker routes passed for 6 test profiles across all 3 floors.");
        }

        private static void Check(List<NavMeshBuildSource> sources, NavMeshBuildSettings settings, Vector3 origin)
        {
            var bounds = new Bounds(Vector3.up * 6.03f, new Vector3(26.38f, 12.64f, 23.38f));
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, origin, Quaternion.identity);
            if (data == null) throw new InvalidOperationException("Could not build a navigation mesh for the bunker.");
            var mesh = NavMesh.AddNavMeshData(data);
            try
            {
                var filter = new NavMeshQueryFilter { agentTypeID = settings.agentTypeID, areaMask = NavMesh.AllAreas };
                var path = new NavMeshPath();
                var entry = Sample(new Vector3(0, 2 * FloorRise, -6.35f));
                Visit(0, FloorRise, 10.32f);
                Visit(0, FloorRise, 5.15f);
                Visit(0, 2 * FloorRise, 10.35f);
                for (int level = 0; level < 3; level++)
                {
                    float y = level * FloorRise;
                    Visit(0, y, -4.15f);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Visit(side * 6.45f, y, -9.70f);
                        Visit(side * 7.55f, y, 8.35f);
                    }
                }

                Vector3 Sample(Vector3 at)
                {
                    if (NavMesh.SamplePosition(origin + at, out var hit, .55f, filter) &&
                        Mathf.Abs(hit.position.y - origin.y - at.y) < .25f) return hit.position;
                    throw Failure("No floor", at);
                }

                void Visit(float x, float y, float z)
                {
                    var target = new Vector3(x, y, z);
                    Vector3 goal = Sample(target);
                    if (!NavMesh.CalculatePath(entry, goal, filter, path) || path.status != NavMeshPathStatus.PathComplete ||
                        !NavMesh.CalculatePath(goal, entry, filter, path) || path.status != NavMeshPathStatus.PathComplete)
                        throw Failure("Incomplete return trip", target);
                }

                Exception Failure(string reason, Vector3 point) => new InvalidOperationException(
                    $"{reason} at {point:F2} for radius {settings.agentRadius:F2} and step {settings.agentClimb:F2}.");
            }
            finally
            {
                if (mesh.valid) mesh.Remove();
                UnityEngine.Object.DestroyImmediate(data);
            }
        }
    }
}
