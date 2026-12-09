using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // The in-game map's road graph (Resources/DeliveryMapRoads, the route line the player follows on the phone), with the
    // same rules as DeliveryMapRoute: edges through closed zones or across the meteor footprint are left out.
    internal sealed class MeasureRoute3
    {
        [Serializable] private struct Edge { public int a, b; }
        [Serializable] private sealed class Data { public Vector2 worldMinimum, worldSize; public Vector2[] nodes; public Edge[] edges; }

        private readonly Data data;
        private readonly bool[] zoneOpen, allowed;
        private readonly float[] cost;
        private readonly int[] previous;
        private readonly bool[] visited;
        private readonly List<Vector2> reverse = new List<Vector2>(64);

        private MeasureRoute3(Data source, DeliverySession session)
        {
            data = source;
            zoneOpen = new bool[data.edges.Length];
            allowed = new bool[data.edges.Length];
            cost = new float[data.nodes.Length];
            previous = new int[data.nodes.Length];
            visited = new bool[data.nodes.Length];
            // Zones do not change during a day, so their part of the edge rule is worked out once.
            for (int i = 0; i < data.edges.Length; i++) zoneOpen[i] = EdgeInOpenZones(data.edges[i], session);
        }

        public static MeasureRoute3 Create(DeliverySession session)
        {
            var text = Resources.Load<TextAsset>("DeliveryMapRoads");
            if (text == null) throw new InvalidOperationException("Resources/DeliveryMapRoads is missing");
            var parsed = JsonUtility.FromJson<Data>(text.text);
            if (parsed?.nodes == null || parsed.edges == null || parsed.nodes.Length == 0) throw new InvalidOperationException("DeliveryMapRoads has no graph");
            return new MeasureRoute3(parsed, session);
        }

        public int NodeCount => data.nodes.Length;

        // Fills output with world points (y = from.y) from near `from` to `to`. False when no open route exists.
        public bool Find(Vector3 fromWorld, Vector3 toWorld, IReadOnlyList<Vector2> blocked, List<Vector3> output)
        {
            output.Clear();
            var from = new Vector2(fromWorld.x, fromWorld.z);
            var to = new Vector2(toWorld.x, toWorld.z);
            bool useBlocked = blocked != null && blocked.Count >= 3;
            for (int i = 0; i < data.edges.Length; i++)
                allowed[i] = zoneOpen[i] && (!useBlocked || !Crosses(data.nodes[data.edges[i].a], data.nodes[data.edges[i].b], blocked));
            int first = NearestEdge(from, out var start);
            int last = NearestEdge(to, out var finish);
            if (first < 0 || last < 0) return false;
            float y = fromWorld.y;
            output.Add(Lift(start, y));
            if (first != last)
            {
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
                        if (other < 0 || visited[other] || !allowed[i]) continue;
                        float next = best + Vector2.Distance(data.nodes[nearest], data.nodes[other]);
                        if (next < cost[other]) { cost[other] = next; previous[other] = nearest; }
                    }
                }
                int end = cost[endEdge.a] + Vector2.Distance(data.nodes[endEdge.a], finish)
                    <= cost[endEdge.b] + Vector2.Distance(data.nodes[endEdge.b], finish) ? endEdge.a : endEdge.b;
                if (float.IsInfinity(cost[end])) { output.Clear(); return false; }
                reverse.Clear();
                for (int node = end; node >= 0; node = previous[node]) reverse.Add(data.nodes[node]);
                for (int i = reverse.Count - 1; i >= 0; i--) output.Add(Lift(reverse[i], y));
            }
            output.Add(Lift(finish, y));
            output.Add(new Vector3(to.x, toWorld.y, to.y));
            return true;
        }

        private static Vector3 Lift(Vector2 p, float y) => new Vector3(p.x, y, p.y);

        // Copy of the game's internal MeteorFootprint geometry (same rule as the phone map's route).
        private static bool Contains(Vector2 point, IReadOnlyList<Vector2> polygon)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                var a = polygon[j]; var b = polygon[i];
                var edge = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(point - a, edge) / Mathf.Max(1e-8f, edge.sqrMagnitude));
                if ((point - a - edge * t).sqrMagnitude <= 1e-8f) return true;
                if ((a.y > point.y) != (b.y > point.y) && point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        private static bool Crosses(Vector2 a, Vector2 b, IReadOnlyList<Vector2> polygon)
        {
            if (Contains(a, polygon) || Contains(b, polygon)) return true;
            for (int i = 0; i < polygon.Count; i++)
            {
                var c = polygon[i]; var d = polygon[(i + 1) % polygon.Count];
                float abC = Cross(b - a, c - a), abD = Cross(b - a, d - a);
                float cdA = Cross(d - c, a - c), cdB = Cross(d - c, b - c);
                if (abC * abD > 0f || cdA * cdB > 0f) continue;
                if (Mathf.Max(a.x, b.x) < Mathf.Min(c.x, d.x) || Mathf.Max(c.x, d.x) < Mathf.Min(a.x, b.x)
                    || Mathf.Max(a.y, b.y) < Mathf.Min(c.y, d.y) || Mathf.Max(c.y, d.y) < Mathf.Min(a.y, b.y)) continue;
                return true;
            }
            return false;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private int NearestEdge(Vector2 point, out Vector2 projected)
        {
            int result = -1; float best = float.PositiveInfinity; projected = point;
            for (int i = 0; i < data.edges.Length; i++)
            {
                if (!allowed[i]) continue;
                var edge = data.edges[i];
                var a = data.nodes[edge.a]; var d = data.nodes[edge.b] - a;
                var p = a + d * Mathf.Clamp01(Vector2.Dot(point - a, d) / Mathf.Max(0.0001f, d.sqrMagnitude));
                float distance = (p - point).sqrMagnitude;
                if (distance < best) { best = distance; projected = p; result = i; }
            }
            return result;
        }

        private bool EdgeInOpenZones(Edge edge, DeliverySession session)
        {
            if (session == null || session.ZoneMap == null) return true;
            var a = data.nodes[edge.a]; var b = data.nodes[edge.b];
            for (int i = 0; i <= 4; i++)
            {
                var p = Vector2.Lerp(a, b, i * 0.25f);
                string zone = session.ZoneMap.ZoneAt(new Vector3(p.x, 0f, p.y));
                if (zone != null && !session.IsZoneOpen(zone)) return false;
            }
            return true;
        }
    }
}
