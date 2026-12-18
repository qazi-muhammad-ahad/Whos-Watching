using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace WhosWatching
{
    // Runtime NavMesh for server-side bots, baked once from the arena's physics colliders.
    // Uses the built-in AI module (no NavMeshSurface package, nothing authored in the scene).
    public static class BotNav
    {
        static NavMeshDataInstance instance;
        static bool attempted, available;
        static readonly NavMeshPath scratch = new();
        public static bool Available => available;

        public static void Ensure(ArenaGameplay arena)
        {
            if (attempted || !arena) return;
            attempted = true;
            try
            {
                var bounds = ArenaBounds(arena);
                var sources = new List<NavMeshBuildSource>();
                // Exclude the Player (8) and GazeTarget (9) layers: bodies are not terrain.
                NavMeshBuilder.CollectSources(bounds, ~((1 << 8) | (1 << 9)), NavMeshCollectGeometry.PhysicsColliders, 0,
                    new List<NavMeshBuildMarkup>(), sources);
                // Match the player's CharacterController (radius 0.4, height 2, step 0.3, slope 45°).
                var settings = NavMesh.GetSettingsByID(0);
                settings.agentRadius = 0.4f; settings.agentHeight = 2f;
                settings.agentClimb = 0.35f; settings.agentSlope = 45f;
                var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
                if (data == null) { Debug.LogWarning("[Bots] NavMesh build returned no data; bots will steer directly."); return; }
                instance = NavMesh.AddNavMeshData(data);
                available = instance.valid;
                Debug.Log($"[Bots] Runtime NavMesh built from {sources.Count} sources: {(available ? "ok" : "failed")}.");
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[Bots] NavMesh build failed, bots will steer directly: " + ex.Message);
                available = false;
            }
        }

        public static void Release()
        {
            if (instance.valid) NavMesh.RemoveNavMeshData(instance);
            instance = default; attempted = false; available = false;
        }

        static Bounds ArenaBounds(ArenaGameplay arena)
        {
            var b = new Bounds(arena.transform.position, Vector3.one);
            if (arena.SpawnA) b.Encapsulate(arena.SpawnA.position);
            if (arena.SpawnB) b.Encapsulate(arena.SpawnB.position);
            foreach (var c in arena.Checkpoints) if (c) b.Encapsulate(c.position);
            foreach (var h in arena.CrateHomes) b.Encapsulate(h);
            b.Expand(new Vector3(24, 0, 24));
            b.SetMinMax(new Vector3(b.min.x, Mathf.Min(b.min.y, arena.DeathHeight + 1) - 2, b.min.z),
                        new Vector3(b.max.x, b.max.y + 14, b.max.z));
            return b;
        }

        // Fills `corners` with a walkable route (possibly partial). Returns false when no route is known,
        // in which case the caller steers straight at the goal.
        public static bool Route(Vector3 from, Vector3 to, List<Vector3> corners)
        {
            corners.Clear();
            if (!available) return false;
            if (!NavMesh.SamplePosition(from, out var start, 2.5f, NavMesh.AllAreas)) return false;
            if (!NavMesh.SamplePosition(to, out var end, 4f, NavMesh.AllAreas)) return false;
            if (!NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, scratch)) return false;
            if (scratch.status == NavMeshPathStatus.PathInvalid || scratch.corners.Length == 0) return false;
            corners.AddRange(scratch.corners);
            return true;
        }
    }
}
