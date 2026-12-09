using System.Collections.Generic;
using System.Collections;
using UnityEngine;

namespace DeliveryRider
{
    // A fixed, straight sequence of existing open traffic paths. No teleporting or following the rider at junctions.
    internal sealed class DinosaurRoute
    {
        internal readonly List<Vector3> points = new List<Vector3>();
        private readonly List<float> lengths = new List<float>();
        internal float Length => lengths.Count > 0 ? lengths[lengths.Count - 1] : 0f;
        private void Add(Vector3 point)
        {
            if (points.Count > 0 && (points[points.Count - 1] - point).sqrMagnitude < 0.0001f) return;
            float length = points.Count == 0 ? 0f : Length + Vector3.Distance(points[points.Count - 1], point);
            points.Add(point); lengths.Add(length);
        }
        internal void Sample(float distance, out Vector3 point, out Vector3 forward)
        {
            int i = lengths.BinarySearch(Mathf.Clamp(distance, 0f, Length));
            if (i < 0) i = ~i - 1;
            i = Mathf.Clamp(i, 0, points.Count - 2);
            point = Vector3.Lerp(points[i], points[i + 1], Mathf.InverseLerp(lengths[i], lengths[i + 1], distance));
            forward = Vector3.ProjectOnPlane(points[i + 1] - points[i], Vector3.up).normalized;
        }
        internal static bool HiddenByHorizon(Camera camera, RoadNetwork ground, Vector3 feet, float height)
        {
            if (camera == null) return false;
            var top = CurvedWorld.Bend(feet + Vector3.up * height);
            var eye = camera.transform.position;
            // Terrain is physically flat; compare the view ray with the shader-bent terrain instead.
            for (int i = 1; i < 20; i++)
            {
                float t = i / 20f;
                var p = Vector3.Lerp(eye, feet, t);
                float floor = CurvedWorld.Bend(ground.OnGround(p, 0f)).y;
                if (floor > Mathf.Lerp(eye.y, top.y, t) + 0.25f) return true;
            }
            return false;
        }
        internal static IEnumerator Find(DeliverySession session, TrafficNetwork traffic, RoadNetwork ground,
            Camera camera, DinosaurSettings settings, float radius, System.Action<DinosaurRoute, string> complete)
        {
            var player = session.Player;
            var forward = Vector3.ProjectOnPlane(player.forward, Vector3.up).normalized;
            var open = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
            var blockers = new Collider[32];
            double frameStarted = Time.realtimeSinceStartupAsDouble;
            for (int lane = 0; lane < traffic.PathCount; lane++)
            {
                var path = traffic.Path(lane);
                if (path.IsConnector || !traffic.IsPathOpen(lane)) continue;
                for (float along = 2f; along < path.length; along += 12f)
                {
                    if (Time.realtimeSinceStartupAsDouble - frameStarted > 0.002)
                    { yield return null; frameStarted = Time.realtimeSinceStartupAsDouble; }
                    traffic.Sample(lane, along, out var start, out var heading);
                    var delta = Vector3.ProjectOnPlane(start - player.position, Vector3.up);
                    float distance = delta.magnitude;
                    if (distance < settings.SpawnDistance.x || distance > settings.SpawnDistance.y
                        || Vector3.Dot(delta.normalized, forward) < Mathf.Cos(settings.FrontAngle * Mathf.Deg2Rad)
                        || Vector3.Dot(heading, -forward) < 0.9f || !open.PointOpen(start)) continue;
                    // Keep its highest vertex inside the camera's range and fully behind the curved ground.
                    if (Vector3.Distance(camera.transform.position, CurvedWorld.Bend(start + Vector3.up * settings.Height)) > camera.farClipPlane - 10f
                        || !HiddenByHorizon(camera, ground, start + heading * settings.Height, settings.Height)) continue;
                    var route = Build(traffic, lane, along, heading, distance + settings.ExitDistance, open);
                    if (route.Length < distance + settings.ExitDistance - 5f) continue;
                    float closest = float.PositiveInfinity;
                    foreach (var point in route.points) closest = Mathf.Min(closest, Vector3.ProjectOnPlane(point - player.position, Vector3.up).magnitude);
                    if (closest > settings.LaneReach || !Clear(route, settings.Height, radius, blockers)) continue;
                    complete(route, ""); yield break;
                }
            }
            complete(null, "전방에 지평선 출현·통과가 가능한 열린 직선 도로가 없습니다.");
        }
        private static DinosaurRoute Build(TrafficNetwork traffic, int lane, float along, Vector3 heading, float reach, HazardZoneFilter open)
        {
            var result = new DinosaurRoute();
            var visited = new HashSet<int>();
            for (int step = 0; step < 30 && lane >= 0 && visited.Add(lane); step++)
            {
                var path = traffic.Path(lane);
                while (along < path.length)
                {
                    traffic.Sample(lane, along, out var point, out var direction);
                    if (!open.PointOpen(point) || Vector3.Dot(direction, heading) < 0.9f) return result;
                    result.Add(point);
                    if (result.Length >= reach) return result;
                    along += 4f;
                }
                traffic.Sample(lane, path.length, out var end, out _);
                result.Add(end);
                int next = -1; float best = 0.9f;
                foreach (int candidate in path.next)
                {
                    if (!traffic.IsPathOpen(candidate) || visited.Contains(candidate)) continue;
                    traffic.Sample(candidate, Mathf.Min(2f, traffic.Path(candidate).length), out _, out var direction);
                    float dot = Vector3.Dot(heading, direction);
                    if (dot > best) { best = dot; next = candidate; }
                }
                lane = next; along = 0f;
            }
            return result;
        }
        private static bool Clear(DinosaurRoute route, float height, float radius, Collider[] hits)
        {
            for (int i = 0; i < route.points.Count; i++)
            {
                var point = route.points[i];
                int count = Physics.OverlapCapsuleNonAlloc(point + Vector3.up * radius, point + Vector3.up * Mathf.Max(radius, height - radius),
                    radius, hits, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
                if (count == hits.Length) return false;
                for (int j = 0; j < count; j++)
                    if (hits[j].attachedRigidbody == null && hits[j].bounds.max.y > point.y + 0.4f) return false;
            }
            return true;
        }
    }
}
