using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // The existing map road graph, used only to draw a route. It does not change delivery distances or NPC navigation.
    internal sealed class DeliveryMapRoute
    {
        [Serializable] private struct Edge { public int a, b; }
        [Serializable] private sealed class Data { public Vector2 worldMinimum, worldSize; public Vector2[] nodes; public Edge[] edges; }
        private static Data data;
        private readonly bool compatible;
        private readonly float[] cost;
        private readonly int[] previous;
        private readonly bool[] visited;
        private readonly bool[] edgeAllowed;
        private readonly List<Vector2> reverse = new List<Vector2>(64);

        public DeliveryMapRoute(Vector2 minimum, Vector2 size)
        {
            if (data == null)
            {
                var source = Resources.Load<TextAsset>("DeliveryMapRoads");
                if (source != null) data = JsonUtility.FromJson<Data>(source.text);
            }
            int count = data?.nodes?.Length ?? 0;
            compatible = data != null && (data.worldMinimum - minimum).sqrMagnitude < 0.01f && (data.worldSize - size).sqrMagnitude < 0.01f;
            cost = new float[count]; previous = new int[count]; visited = new bool[count];
            edgeAllowed = new bool[data?.edges?.Length ?? 0];
        }

        // blockedFootprint is the meteor site's blocked polygon and meteor adds the closed traffic lanes. Every road
        // edge that meets either is left out of the route.
        public void Find(Vector3 fromWorld, Vector3 toWorld, DeliverySession session, List<Vector2> output,
            IReadOnlyList<Vector2> blockedFootprint = null, MeteorStrikeEvent meteor = null)
        {
            output.Clear();
            if (!compatible || data?.nodes == null || data.edges == null || data.nodes.Length == 0) return;
            var from = new Vector2(fromWorld.x, fromWorld.z);
            var to = new Vector2(toWorld.x, toWorld.z);
            // Drawing a short line from a point already inside the crater or beside a closed lane would cross the
            // closed area; show no route instead until the rider or target is outside it again.
            if (InsideBlocked(from, blockedFootprint) || InsideBlocked(to, blockedFootprint)) return;
            if (meteor != null && (meteor.IsClosedTrafficPathNear(from) || meteor.IsClosedTrafficPathNear(to))) return;
            // The road graph is small; test every edge once instead of repeating the closure query inside Dijkstra.
            for (int i = 0; i < data.edges.Length; i++)
                edgeAllowed[i] = OpenEdge(data.edges[i], session, blockedFootprint, meteor);
            int first = NearestEdge(from, out var start);
            int last = NearestEdge(to, out var finish);
            if (first < 0 || last < 0) return;
            // The two connector segments are not graph edges, so check them too before drawing.
            if (blockedFootprint != null && blockedFootprint.Count >= 3
                && (CrossesBlocked(from, start, blockedFootprint) || CrossesBlocked(finish, to, blockedFootprint))) return;
            if (ClosedLaneNear(from, start, meteor) || ClosedLaneNear(finish, to, meteor)) return;
            output.Add(from); output.Add(start);
            if (first == last) { output.Add(finish); output.Add(to); return; }
            for (int i = 0; i < cost.Length; i++) { cost[i] = float.PositiveInfinity; previous[i] = -1; visited[i] = false; }
            Edge startEdge = data.edges[first], endEdge = data.edges[last];
            cost[startEdge.a] = Vector2.Distance(start, data.nodes[startEdge.a]);
            cost[startEdge.b] = Vector2.Distance(start, data.nodes[startEdge.b]);
            for (int step = 0; step < cost.Length; step++)
            {
                int nearest = -1; float best = float.PositiveInfinity;
                for (int i = 0; i < cost.Length; i++) if (!visited[i] && cost[i] < best) { best = cost[i]; nearest = i; }
                if (nearest < 0) break;
                visited[nearest] = true;
                for (int i = 0; i < data.edges.Length; i++)
                {
                    var edge = data.edges[i];
                    int other = edge.a == nearest ? edge.b : edge.b == nearest ? edge.a : -1;
                    if (other < 0 || visited[other] || !edgeAllowed[i]) continue;
                    float next = best + Vector2.Distance(data.nodes[nearest], data.nodes[other]);
                    if (next < cost[other]) { cost[other] = next; previous[other] = nearest; }
                }
            }
            int end = cost[endEdge.a] + Vector2.Distance(data.nodes[endEdge.a], finish)
                <= cost[endEdge.b] + Vector2.Distance(data.nodes[endEdge.b], finish) ? endEdge.a : endEdge.b;
            if (float.IsInfinity(cost[end])) { output.Clear(); return; }
            reverse.Clear();
            for (int node = end; node >= 0; node = previous[node]) reverse.Add(data.nodes[node]);
            for (int i = reverse.Count - 1; i >= 0; i--) output.Add(reverse[i]);
            output.Add(finish); output.Add(to);
        }

        private int NearestEdge(Vector2 point, out Vector2 projected)
        {
            int result = -1; float best = float.PositiveInfinity; projected = point;
            for (int i = 0; i < data.edges.Length; i++)
            {
                if (!edgeAllowed[i]) continue;
                var edge = data.edges[i];
                var a = data.nodes[edge.a]; var d = data.nodes[edge.b] - a;
                var p = a + d * Mathf.Clamp01(Vector2.Dot(point - a, d) / Mathf.Max(0.0001f, d.sqrMagnitude));
                float distance = (p - point).sqrMagnitude;
                if (distance < best) { best = distance; projected = p; result = i; }
            }
            return result;
        }

        private bool OpenEdge(Edge edge, DeliverySession session, IReadOnlyList<Vector2> blockedFootprint,
            MeteorStrikeEvent meteor)
        {
            var a = data.nodes[edge.a]; var b = data.nodes[edge.b];
            if (blockedFootprint != null && blockedFootprint.Count >= 3 && CrossesBlocked(a, b, blockedFootprint)) return false;
            if (ClosedLaneNear(a, b, meteor)) return false;
            if (session?.ZoneMap == null) return true;
            for (int i = 0; i <= 4; i++)
            {
                var p = Vector2.Lerp(a, b, i * 0.25f);
                string zone = session.ZoneMap.ZoneAt(new Vector3(p.x, 0f, p.y));
                if (zone != null && !session.IsZoneOpen(zone)) return false;
            }
            return true;
        }

        // One-metre samples are enough for the junction-sized meteor polygon; an edge is removed when any sample lies
        // inside it, so the drawn detour never crosses the crater's blocked area.
        private static bool CrossesBlocked(Vector2 a, Vector2 b, IReadOnlyList<Vector2> polygon)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b)));
            for (int i = 0; i <= steps; i++)
                if (Inside(Vector2.Lerp(a, b, i / (float)steps), polygon)) return true;
            return false;
        }

        private static bool ClosedLaneNear(Vector2 a, Vector2 b, MeteorStrikeEvent meteor)
            => meteor != null && meteor.IsClosedTrafficPathNear(a, b);

        private static bool InsideBlocked(Vector2 point, IReadOnlyList<Vector2> polygon)
            => polygon != null && polygon.Count >= 3 && Inside(point, polygon);

        private static bool Inside(Vector2 point, IReadOnlyList<Vector2> polygon)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                var a = polygon[j];
                var b = polygon[i];
                if ((a.y > point.y) != (b.y > point.y)
                    && point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }
    }
}
