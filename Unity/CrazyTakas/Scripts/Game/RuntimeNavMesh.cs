using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace CrazyTakas
{
    /// <summary>
    /// Bakes the NavMesh when the scene starts using Unity's built-in NavMeshBuilder,
    /// so no extra package (AI Navigation) is needed. Objects with NavIgnore are skipped.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class RuntimeNavMesh : MonoBehaviour
    {
        public Bounds bounds = new Bounds(new Vector3(24, 2, 18), new Vector3(52, 8, 40));
        public float agentRadius = 0.35f;
        public float agentHeight = 1.9f;
        public float agentClimb = 0.3f;

        NavMeshDataInstance instance;

        void Awake() => Build();

        public void Build()
        {
            var markups = new List<NavMeshBuildMarkup>();
            foreach (var n in FindObjectsByType<NavIgnore>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                markups.Add(new NavMeshBuildMarkup { root = n.transform, ignoreFromBuild = true });

            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, markups, sources);
            // triggers must not block the floor
            sources.RemoveAll(s => s.component is Collider col && col.isTrigger);

            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = agentRadius;
            settings.agentHeight = agentHeight;
            settings.agentClimb = agentClimb;
            settings.agentSlope = 40f;

            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            if (data == null) { Debug.LogError("RuntimeNavMesh: bake failed"); return; }
            instance = NavMesh.AddNavMeshData(data);
            Debug.Log($"RuntimeNavMesh: baked from {sources.Count} colliders.");
        }

        void OnDestroy()
        {
            if (instance.valid) instance.Remove();
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(bounds.center, bounds.size);
        }
    }
}
