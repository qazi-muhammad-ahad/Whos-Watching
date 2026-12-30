using System;
using System.Collections.Generic;
using UnityEngine;

namespace WhosWatching
{
    [Serializable]
    public sealed class CrateSpawnLayout
    {
        [Serializable]
        public struct Point
        {
            public Vector3 Position;
            public bool Disabled;
        }

        public Point[] Points = Array.Empty<Point>();
        public Bounds PlayArea;
        [Min(0)] public float BaseRadius = 4;
        [Min(0)] public float ZoneRadius = 3;
        [Min(0.8f)] public float Separation = 2;
        [Min(0.1f)] public float FloorTolerance = 0.6f;
        [Min(0.35f)] public float Clearance = 0.45f;
        public LayerMask GroundLayers = 1;
        [Min(1)] public int ActiveLimit = 6;
        [Min(1)] public int PerTeamLimit = 3;
        [Min(0.1f)] public float WorldSeconds = 60;
        [Min(0.1f)] public float DroppedSeconds = 60;
        [Min(0.1f)] public float RetrySeconds = 1;

        static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            a.y = b.y;
            return Vector3.Distance(a, b);
        }

        public bool TryFloor(Vector3 candidate, Vector3 a, Vector3 b, Transform[] zones, out Vector3 position, bool carrier = false)
        {
            position = default;
            if (!PlayArea.Contains(candidate) || HorizontalDistance(candidate, a) <= BaseRadius ||
                HorizontalDistance(candidate, b) <= BaseRadius) return false;
            foreach (var zone in zones)
                if (zone && HorizontalDistance(candidate, zone.position) <= ZoneRadius) return false;

            // Require support under the centre and the corners, not just a ray over a ledge.
            for (int i = 0; i < 5; i++)
            {
                Vector3 offset = i == 0 ? Vector3.zero : new Vector3(
                    (i & 1) == 0 ? Clearance : -Clearance, 0, i <= 2 ? Clearance : -Clearance);
                if (!Physics.Raycast(candidate + offset + Vector3.up * FloorTolerance, Vector3.down,
                    out var hit, 2 * FloorTolerance, GroundLayers, QueryTriggerInteraction.Ignore) ||
                    hit.normal.y < 0.9f || !PlayArea.Contains(hit.point)) return false;
                if (i == 0) position = hit.point;
                else if (Mathf.Abs(hit.point.y - position.y) > 0.12f) return false;
            }
            position += Vector3.up * 0.08f;
            return !Physics.CheckBox(position + Vector3.up * Clearance,
                new Vector3(Clearance, Clearance, Clearance), Quaternion.identity,
                carrier ? ~((1 << 8) | (1 << 9)) : ~0, QueryTriggerInteraction.Ignore);
        }

        // Reservoir selection gives every eligible point equal probability in one pass.
        public bool TrySelect(Vector3 a, Vector3 b, Transform[] zones, List<Vector3> occupied,
            System.Random random, out Vector3 location)
        {
            location = default;
            int eligible = 0;
            foreach (var point in Points)
            {
                if (point.Disabled || !TryFloor(point.Position, a, b, zones, out var candidate)) continue;
                bool blocked = false;
                foreach (var other in occupied)
                    if (Vector3.Distance(candidate, other) < Mathf.Max(Separation, Clearance * 2))
                    { blocked = true; break; }
                if (!blocked && random.Next(++eligible) == 0) location = candidate;
            }
            return eligible != 0;
        }
    }
}
