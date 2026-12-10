using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // One planned charge through roads and sidewalks; it never steers after an escaping rider.
    internal sealed class DinosaurRoute
    {
        internal readonly List<Vector3> points = new List<Vector3>();
        private readonly List<float> lengths = new List<float>();
        internal float Length => lengths.Count > 0 ? lengths[lengths.Count - 1] : 0f;
        internal float EncounterDistance { get; private set; }
        private void Add(Vector3 point)
        {
            if (points.Count > 0 && (points[points.Count - 1] - point).sqrMagnitude < 0.0001f) return;
            float length = points.Count == 0 ? 0f : Length + Vector3.Distance(points[points.Count - 1], point);
            points.Add(point); lengths.Add(length);
        }
        private Vector3 Point(float distance)
        {
            int i = lengths.BinarySearch(Mathf.Clamp(distance, 0f, Length));
            if (i < 0) i = ~i - 1;
            i = Mathf.Clamp(i, 0, points.Count - 2);
            return Vector3.Lerp(points[i], points[i + 1], Mathf.InverseLerp(lengths[i], lengths[i + 1], distance));
        }
        internal void Sample(float distance, out Vector3 point, out Vector3 forward)
        {
            point = Point(distance);
            forward = Vector3.ProjectOnPlane(Point(Mathf.Min(Length, distance + 1.5f)) - Point(Mathf.Max(0f, distance - 1.5f)), Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.1f) forward = (points[points.Count - 1] - points[points.Count - 2]).normalized;
        }
        // The widened cone can include a crossing street, but never a rear approach.
        internal static bool InEntranceCone(Vector3 delta, Vector3 forward, float frontAngle, bool allowSideSpawn)
        {
            const float SideEntranceAngle = 110f;
            float angle = allowSideSpawn ? Mathf.Max(frontAngle, SideEntranceAngle) : frontAngle;
            return Vector3.Dot(Vector3.ProjectOnPlane(delta, Vector3.up).normalized, forward) >= Mathf.Cos(angle * Mathf.Deg2Rad);
        }

        internal static IEnumerator Find(DeliverySession session, DinosaurRouteGraph graph, RoadNetwork ground,
            Camera camera, DinosaurSettings settings, DinosaurSpace space, Vector3? previousSpawn,
            System.Action<DinosaurRoute, string> complete, bool development, bool allowSideSpawn)
        {
            var player = session.Player.position;
            var forward = Vector3.ProjectOnPlane(session.Player.forward, Vector3.up).normalized;
            var open = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
            yield return graph.Prepare();
            yield return graph.FindApproaches(player, forward, open, settings.LaneReach, space, development);
            bool allowOffscreen = development || allowSideSpawn;
            var order = new List<int>();
            float maximum = Mathf.Max(settings.SpawnDistance.y, settings.BuildingSpawnDistance.y);
            for (int i = 0; i < graph.Count; i++)
            {
                var delta = Vector3.ProjectOnPlane(graph.Position(i) - player, Vector3.up);
                if (!graph.Open(i) || float.IsPositiveInfinity(graph.Cost(i)) || delta.magnitude > maximum
                    || delta.magnitude < Mathf.Min(settings.SpawnDistance.x, settings.BuildingSpawnDistance.x)
                    || (!development && !InEntranceCone(delta, forward, settings.FrontAngle, allowSideSpawn))) continue;
                order.Add(i);
            }
            for (int i = order.Count - 1; i > 0; i--)
            { int j = Random.Range(0, i + 1); int swap = order[i]; order[i] = order[j]; order[j] = swap; }
            var choices = new List<DinosaurRoute>(8);
            double slice = Time.realtimeSinceStartupAsDouble;
            int connected = 0, concealed = 0;
            foreach (int start in order)
            {
                if (Time.realtimeSinceStartupAsDouble - slice > 0.002)
                { yield return null; slice = Time.realtimeSinceStartupAsDouble; }
                var raw = graph.Trace(start, player, settings.ExitDistance, space);
                if (raw == null) continue;
                var route = Rounded(raw, settings);
                if (route == null) continue;
                connected++;
                route.Sample(0f, out var spawn, out var heading);
                var hidden = space.Hidden(spawn, heading, allowOffscreen);
                if (hidden == DinosaurSpace.Concealment.None) continue;
                var range = hidden == DinosaurSpace.Concealment.Horizon ? settings.SpawnDistance : settings.BuildingSpawnDistance;
                float separation = Vector3.ProjectOnPlane(spawn - player, Vector3.up).magnitude;
                if (separation < range.x || separation > range.y) continue;
                concealed++;
                bool fits = false;
                yield return Fit(route, graph, ground, space, open, player, settings, good => fits = good);
                if (!fits) continue;
                route.Sample(0f, out spawn, out heading);
                hidden = space.Hidden(spawn, heading, allowOffscreen);
                if (hidden == DinosaurSpace.Concealment.None
                    || !development && !InEntranceCone(spawn - player, forward,
                        settings.FrontAngle, allowSideSpawn)) continue;
                range = hidden == DinosaurSpace.Concealment.Horizon ? settings.SpawnDistance : settings.BuildingSpawnDistance;
                separation = Vector3.ProjectOnPlane(spawn - player, Vector3.up).magnitude;
                if (separation < range.x || separation > range.y) continue;
                if (previousSpawn.HasValue && choices.Count > 0 && Vector3.Distance(spawn, previousSpawn.Value) < 35f) continue;
                choices.Add(route);
                // Return the first new valid entrance instead of fitting eight complete routes.
                if (development || !previousSpawn.HasValue || Vector3.Distance(spawn, previousSpawn.Value) >= 35f) break;
            }
            if (previousSpawn.HasValue)
            {
                bool different = choices.Exists(r => Vector3.Distance(r.points[0], previousSpawn.Value) >= 35f);
                if (different) choices.RemoveAll(r => Vector3.Distance(r.points[0], previousSpawn.Value) < 35f);
            }
            complete(choices.Count > 0 ? choices[Random.Range(0, choices.Count)] : null,
                choices.Count > 0 ? "" : $"출현 후보 {order.Count}개 · 연결·회전 {connected}개 · 가림·거리 {concealed}개: 몸체가 통과하고 미리 보이는 경로가 없습니다. 넓은 도로 쪽에서 다시 호출하세요.");
        }
        private static DinosaurRoute Rounded(List<Vector3> raw, DinosaurSettings settings)
        {
            var corners = new List<Vector3> { raw[0] };
            for (int i = 1; i < raw.Count - 1; i++)
            {
                var incoming = raw[i] - corners[corners.Count - 1];
                var outgoing = raw[i + 1] - raw[i];
                if (Vector3.Angle(incoming, outgoing) >= 12f) corners.Add(raw[i]);
            }
            corners.Add(raw[raw.Count - 1]);
            float turning = 0f;
            var result = new DinosaurRoute(); result.Add(corners[0]);
            for (int i = 1; i < corners.Count - 1; i++)
            {
                var before = corners[i] - corners[i - 1]; var after = corners[i + 1] - corners[i];
                float angle = Vector3.Angle(before, after);
                if (angle > 110f) return null;
                turning += angle;
                if (turning > settings.MaximumTurns * 100f + 25f) return null;
                float trim = Mathf.Min(settings.TurnRadius * Mathf.Tan(angle * 0.5f * Mathf.Deg2Rad), Mathf.Min(before.magnitude, after.magnitude) * 0.4f);
                var entry = corners[i] - before.normalized * trim;
                var exit = corners[i] + after.normalized * trim;
                result.Add(entry);
                int samples = Mathf.Max(2, Mathf.CeilToInt(trim * 2f));
                for (int n = 1; n <= samples; n++)
                {
                    float t = n / (float)samples;
                    result.Add((1f - t) * (1f - t) * entry + 2f * (1f - t) * t * corners[i] + t * t * exit);
                }
            }
            result.Add(corners[corners.Count - 1]);
            var dense = new DinosaurRoute();
            for (float d = 0f; d < result.Length; d += 1.5f) dense.Add(result.Point(d));
            dense.Add(result.Point(result.Length));
            return dense;
        }
        private static IEnumerator Fit(DinosaurRoute route, DinosaurRouteGraph graph, RoadNetwork ground, DinosaurSpace space,
            HazardZoneFilter zones, Vector3 player, DinosaurSettings settings, System.Action<bool> complete)
        {
            double slice = Time.realtimeSinceStartupAsDouble;
            // Choose lateral offsets across the whole route, so a post is avoided gradually
            // rather than snapping sideways at the first blocked sample.
            const int lanes = 7;
            int count = route.points.Count;
            var positions = new Vector3[count, lanes];
            var costs = new float[count, lanes];
            var previousOffset = new int[count, lanes];
            float Offset(int lane) => lane == 0 ? 0f : ((lane + 1) / 2) * 0.8f * (lane % 2 == 1 ? 1f : -1f);
            for (int i = 0; i < count; i++)
            {
                route.Sample(route.lengths[i], out var point, out var forward);
                bool reachable = false;
                for (int lane = 0; lane < lanes; lane++)
                {
                    float offset = Offset(lane);
                    var candidate = ground.OnGround(point + Vector3.Cross(Vector3.up, forward) * offset, 0f);
                    positions[i, lane] = candidate; costs[i, lane] = float.PositiveInfinity; previousOffset[i, lane] = -1;
                    if (!zones.PointOpen(candidate) || !graph.NearPath(candidate) || !space.Clear(candidate, forward)) continue;
                    float penalty = offset * offset * 0.04f;
                    if (i == 0) costs[i, lane] = penalty;
                    else for (int before = 0; before < lanes; before++)
                    {
                        float shift = offset - Offset(before);
                        if (Mathf.Abs(shift) > (route.lengths[i] - route.lengths[i - 1]) * 0.65f + 0.01f) continue;
                        float cost = costs[i - 1, before] + penalty + shift * shift * 2f;
                        if (cost < costs[i, lane]) { costs[i, lane] = cost; previousOffset[i, lane] = before; }
                    }
                    reachable |= !float.IsPositiveInfinity(costs[i, lane]);
                }
                if (!reachable) { complete(false); yield break; }
                if (Time.realtimeSinceStartupAsDouble - slice > 0.002)
                { yield return null; slice = Time.realtimeSinceStartupAsDouble; }
            }
            int choice = 0;
            for (int lane = 1; lane < lanes; lane++) if (costs[count - 1, lane] < costs[count - 1, choice]) choice = lane;
            var selected = new Vector3[count];
            for (int i = count - 1; i >= 0; i--) { selected[i] = positions[i, choice]; choice = previousOffset[i, choice]; }
            var adjusted = new DinosaurRoute();
            foreach (var point in selected) adjusted.Add(point);
            adjusted.Sample(0f, out var previous, out var lastHeading);
            float closest = float.PositiveInfinity;
            for (int i = 1; i < adjusted.points.Count; i++)
            {
                adjusted.Sample(adjusted.lengths[i], out var point, out var heading);
                int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Vector3.Distance(previous, point) / 0.6f, Vector3.Angle(lastHeading, heading) / 3f)));
                for (int step = 1; step <= steps; step++)
                {
                    float t = step / (float)steps;
                    var at = Vector3.Lerp(previous, point, t);
                    var direction = Vector3.Slerp(lastHeading, heading, t).normalized;
                    if (!zones.PointOpen(at) || !space.Clear(at, direction)) { complete(false); yield break; }
                    if (Time.realtimeSinceStartupAsDouble - slice > 0.002)
                    { yield return null; slice = Time.realtimeSinceStartupAsDouble; }
                }
                float separation = Vector3.ProjectOnPlane(point - player, Vector3.up).magnitude;
                if (separation < closest) { closest = separation; adjusted.EncounterDistance = adjusted.lengths[i]; }
                previous = point; lastHeading = heading;
            }
            if (closest > settings.LaneReach || adjusted.Length - adjusted.EncounterDistance < settings.ExitDistance - 5f)
            { complete(false); yield break; }
            // Do not choose a blind corner that would stop the grace-limited approach before
            // the dinosaur can ever become visible. There must be room to reveal, then slow down.
            bool revealRoom = false;
            float revealBefore = adjusted.EncounterDistance - space.MouthReach - settings.BiteRadius - 4f;
            for (float d = 0f; d < revealBefore; d += 3f)
            {
                adjusted.Sample(d, out var point, out var heading);
                if (space.Visible(point, heading)) { revealRoom = true; break; }
                if (Time.realtimeSinceStartupAsDouble - slice > 0.002)
                { yield return null; slice = Time.realtimeSinceStartupAsDouble; }
            }
            if (!revealRoom) { complete(false); yield break; }
            route.points.Clear(); route.lengths.Clear();
            foreach (var point in adjusted.points) route.Add(point);
            route.EncounterDistance = adjusted.EncounterDistance;
            complete(true);
        }
    }
}
