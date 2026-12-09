using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Reuse the baked sidewalk connections; never carry someone into an isolated or closed road.
    internal sealed class UfoFlightSpace
    {
        private readonly RoadNetwork ground;
        private readonly PedestrianNetwork sidewalks;
        private readonly CapsuleCollider shape;
        private readonly HazardZoneFilter zones;
        private readonly List<RoadSurface> roads;
        private readonly RaycastHit[] hits = new RaycastHit[48];
        private readonly Collider[] overlaps = new Collider[48];
        private readonly Queue<int> pending = new Queue<int>();
        private readonly bool[] seen;
        private readonly byte[] walkability;
        private readonly float radius, half, rootLift;
        private readonly Vector3 centre;

        internal UfoFlightSpace(DeliverySession session, RoadNetwork ground, PedestrianNetwork sidewalks, CapsuleCollider shape)
        {
            this.ground = ground; this.sidewalks = sidewalks; this.shape = shape;
            zones = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
            roads = new List<RoadSurface>(ground.Roads);
            foreach (var road in roads) if (road.Footprint.size == Vector3.zero) road.UpdateFootprint();
            seen = new bool[sidewalks != null ? sidewalks.PathCount : 0];
            walkability = new byte[seen.Length];
            radius = shape.radius * Mathf.Max(Mathf.Abs(shape.transform.lossyScale.x), Mathf.Abs(shape.transform.lossyScale.z)) * 0.95f;
            half = Mathf.Max(radius, shape.height * Mathf.Abs(shape.transform.lossyScale.y) * 0.5f);
            centre = shape.transform.TransformVector(shape.center);
            rootLift = half - centre.y + 0.1f;
        }
        internal Vector3 Stand(Vector3 point) => ground.OnGround(point, rootLift);
        private void Capsule(Vector3 root, out Vector3 a, out Vector3 b)
        { a = root + centre + Vector3.up * (half - radius); b = root + centre - Vector3.up * (half - radius); }
        private bool Own(Collider other) => other == shape || other.transform.IsChildOf(shape.transform);
        internal bool Clear(Vector3 root, bool includeActors = false)
        {
            Capsule(root, out var a, out var b);
            int count = Physics.OverlapCapsuleNonAlloc(a, b, radius, overlaps, ~0, QueryTriggerInteraction.Ignore);
            if (count == overlaps.Length) return false;
            for (int i = 0; i < count; i++)
                if (!Own(overlaps[i]) && (includeActors || overlaps[i].attachedRigidbody == null)) return false;
            return true;
        }
        internal bool ClearSegment(Vector3 from, Vector3 to)
        {
            if (!Clear(from) || !Clear(to)) return false;
            var delta = to - from;
            if (delta.sqrMagnitude < 0.0001f) return true;
            Capsule(from, out var a, out var b);
            int count = Physics.CapsuleCastNonAlloc(a, b, radius, delta.normalized, hits, delta.magnitude, ~0, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            for (int i = 0; i < count; i++)
                if (!Own(hits[i].collider) && hits[i].rigidbody == null) return false;
            return true;
        }
        internal Vector3 BeamGround(Vector3 point, float height)
        {
            var floor = ground.OnGround(point, 0.12f);
            int count = Physics.RaycastNonAlloc(floor + Vector3.up * height, Vector3.down, hits, height, ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                if (Own(hits[i].collider) || hits[i].rigidbody != null || hits[i].distance >= nearest) continue;
                nearest = hits[i].distance; floor = hits[i].point + Vector3.up * 0.12f;
            }
            return floor;
        }
        private int RoadAt(Vector3 point)
        {
            int result = -1; float best = float.PositiveInfinity;
            for (int i = 0; i < roads.Count; i++)
            {
                if (!roads[i].FootprintContains(point, 2f)) continue;
                float distance = roads[i].DistanceToCentre(point);
                if (distance < best) { best = distance; result = i; }
            }
            return result;
        }
        private bool Walkable(int index)
        {
            if (walkability[index] != 0) return walkability[index] == 2;
            walkability[index] = 1;
            var path = sidewalks.Path(index);
            if (path.points.Length < 2) return false;
            var previous = Stand(path.points[0]);
            for (int i = 0; i < path.points.Length; i++)
            {
                var point = Stand(path.points[i]);
                if (!zones.PointOpen(point) || !ClearSegment(previous, point)) return false;
                previous = point;
            }
            walkability[index] = 2;
            return true;
        }
        internal bool TryLanding(Vector3 from, Vector2 range, float lift, out Vector3 destination, out float altitude)
        {
            destination = from; altitude = from.y + lift;
            if (sidewalks == null || seen.Length == 0) return false;
            System.Array.Clear(walkability, 0, walkability.Length);
            int sourceRoad = RoadAt(from), nearestPath = -1;
            if (sourceRoad < 0) return false;
            float nearest = 100f;
            for (int p = 0; p < sidewalks.PathCount; p++)
            {
                var path = sidewalks.Path(p);
                for (int i = 1; i < path.points.Length; i++)
                {
                    var a = path.points[i - 1]; var edge = path.points[i] - a;
                    var point = Stand(a + edge * Mathf.Clamp01(Vector3.Dot(from - a, edge) / Mathf.Max(0.0001f, edge.sqrMagnitude)));
                    float distance = (point - from).sqrMagnitude;
                    if (distance >= nearest || !zones.PointOpen(point) || !ClearSegment(from, point) || !Walkable(p)) continue;
                    nearest = distance; nearestPath = p;
                }
            }
            if (nearestPath < 0) return false;
            System.Array.Clear(seen, 0, seen.Length); pending.Clear();
            void Enqueue(int path)
            {
                if (path < 0 || path >= seen.Length || seen[path]) return;
                seen[path] = true; pending.Enqueue(path);
            }
            Enqueue(nearestPath);
            int inspected = 0;
            while (pending.Count > 0 && inspected++ < 128)
            {
                int index = pending.Dequeue(); var path = sidewalks.Path(index);
                if (!Walkable(index)) continue;
                if (!path.connector)
                    for (float d = 0f; d <= path.length; d += 4f)
                    {
                        sidewalks.Sample(index, d, out var feet, out _);
                        var at = Stand(feet);
                        float gap = Vector3.ProjectOnPlane(at - from, Vector3.up).magnitude;
                        if (gap < range.x || gap > range.y) continue;
                        int road = RoadAt(at);
                        if (road < 0 || road == sourceRoad || !Clear(at, true)) continue;
                        float high = Mathf.Max(from.y, at.y) + lift;
                        var up = new Vector3(from.x, high, from.z); var across = new Vector3(at.x, high, at.z);
                        if (!ClearSegment(from, up) || !ClearSegment(up, across) || !ClearSegment(across, at)) continue;
                        // Flying over a closed district is not a shortcut around its unlock wall.
                        bool open = true;
                        int steps = Mathf.Max(1, Mathf.CeilToInt(gap / 2f));
                        for (int i = 0; i <= steps; i++) open &= zones.PointOpen(Vector3.Lerp(from, at, i / (float)steps));
                        if (!open) continue;
                        destination = at; altitude = high; return true;
                    }
                Enqueue(path.reverse);
                foreach (int next in path.next)
                {
                    if (next < 0 || next >= seen.Length || seen[next]) continue;
                    var linked = sidewalks.Path(next);
                    if (linked.points.Length > 0 && ClearSegment(Stand(path.points[path.points.Length - 1]), Stand(linked.points[0]))) Enqueue(next);
                }
            }
            return false;
        }
    }
}
