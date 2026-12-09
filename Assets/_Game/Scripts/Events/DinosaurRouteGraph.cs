using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Event-owned graph of the existing road and sidewalk samples. Traffic reservations are untouched.
    internal sealed class DinosaurRouteGraph
    {
        private sealed class Node
        {
            internal Vector3 position;
            internal readonly List<int> links = new List<int>();
            internal readonly List<int> roads = new List<int>(2);
            internal bool sidewalk;
        }
        private readonly List<Node> nodes = new List<Node>();
        private readonly Dictionary<Vector2Int, List<int>> cells = new Dictionary<Vector2Int, List<int>>();
        private readonly TrafficNetwork traffic;
        private readonly PedestrianNetwork pedestrians;
        private bool ready;
        private float[] costs;
        private int[] next;
        private bool[] open;
        private readonly Dictionary<long, bool> clearance = new Dictionary<long, bool>();
        internal int Count => nodes.Count;
        internal Vector3 Position(int index) => nodes[index].position;
        internal float Cost(int index) => costs[index];
        internal bool Open(int index) => open[index];
        internal DinosaurRouteGraph(TrafficNetwork traffic, PedestrianNetwork pedestrians)
        { this.traffic = traffic; this.pedestrians = pedestrians; }
        private static Vector2Int Cell(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / 6f), Mathf.FloorToInt(p.z / 6f));
        private int Add(Vector3 position, int road)
        {
            var key = Cell(position); int found = -1;
            for (int x = -1; x <= 1 && found < 0; x++) for (int z = -1; z <= 1 && found < 0; z++)
                if (cells.TryGetValue(key + new Vector2Int(x, z), out var bucket))
                    foreach (int index in bucket)
                        if ((nodes[index].position - position).sqrMagnitude < 0.16f) { found = index; break; }
            if (found < 0)
            {
                found = nodes.Count; nodes.Add(new Node { position = position });
                if (!cells.TryGetValue(key, out var bucket)) cells[key] = bucket = new List<int>();
                bucket.Add(found);
            }
            if (road < 0) nodes[found].sidewalk = true;
            else if (!nodes[found].roads.Contains(road)) nodes[found].roads.Add(road);
            return found;
        }
        private void Link(int a, int b)
        {
            if (a == b || nodes[a].links.Contains(b)) return;
            nodes[a].links.Add(b); nodes[b].links.Add(a);
        }
        internal IEnumerator Prepare()
        {
            if (ready) yield break;
            for (int kind = 0; kind < 2; kind++)
            {
                int count = kind == 0 ? traffic.PathCount : pedestrians != null ? pedestrians.PathCount : 0;
                for (int path = 0; path < count; path++)
                {
                    float length = kind == 0 ? traffic.Path(path).length : pedestrians.Path(path).length;
                    int samples = Mathf.Max(1, Mathf.CeilToInt(length / 5f)), previous = -1;
                    for (int sample = 0; sample <= samples; sample++)
                    {
                        float along = length * sample / samples; Vector3 point;
                        if (kind == 0) traffic.Sample(path, along, out point, out _);
                        else pedestrians.Sample(path, along, out point, out _);
                        int node = Add(point, kind == 0 ? path : -1);
                        if (previous >= 0) Link(previous, node);
                        previous = node;
                    }
                    if (path % 48 == 47) yield return null;
                }
            }
            // Join nearby carriageway/sidewalk samples. Swept full-body checks later reject
            // walls, narrow gaps and corners with insufficient turning space.
            for (int i = 0; i < nodes.Count; i++)
            {
                var key = Cell(nodes[i].position);
                for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++)
                    if (cells.TryGetValue(key + new Vector2Int(x, z), out var bucket))
                        foreach (int other in bucket)
                            if (other > i && (nodes[i].position - nodes[other].position).sqrMagnitude <= 30.25f) Link(i, other);
                if (i % 256 == 255) yield return null;
            }
            costs = new float[nodes.Count]; next = new int[nodes.Count]; open = new bool[nodes.Count]; ready = true;
        }
        private readonly struct Visit : IComparable<Visit>
        {
            internal readonly int node;
            internal readonly float cost;
            internal Visit(int node, float cost) { this.node = node; this.cost = cost; }
            public int CompareTo(Visit other) { int order = cost.CompareTo(other.cost); return order != 0 ? order : node.CompareTo(other.node); }
        }
        internal IEnumerator FindApproaches(Vector3 player, Vector3 forward, HazardZoneFilter zones, float reach, DinosaurSpace space, bool development = false)
        {
            var queue = new SortedSet<Visit>();
            clearance.Clear();
            float nearestGoal = float.PositiveInfinity;
            double slice = Time.realtimeSinceStartupAsDouble;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (Time.realtimeSinceStartupAsDouble - slice > 0.002)
                { yield return null; slice = Time.realtimeSinceStartupAsDouble; }
                var node = nodes[i]; bool available = node.sidewalk;
                foreach (int road in node.roads) available |= traffic.IsPathOpen(road);
                open[i] = available && zones.PointOpen(node.position);
                costs[i] = float.PositiveInfinity; next[i] = -1;
                var delta = Vector3.ProjectOnPlane(node.position - player, Vector3.up);
                if (!open[i] || delta.magnitude > reach || (!development && Vector3.Dot(delta, forward) < -reach * 0.5f)) continue;
                // Validate the direction of an actual incoming road, not the rider's look direction.
                bool reachable = false;
                foreach (int link in node.links)
                {
                    if (!zones.PointOpen(nodes[link].position) || !CanTravel(link, i, space)) continue;
                    reachable = true; break;
                }
                if (!reachable) continue;
                nearestGoal = Mathf.Min(nearestGoal, delta.magnitude);
                costs[i] = delta.magnitude;
            }
            if (float.IsPositiveInfinity(nearestGoal)) yield break;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (costs[i] > nearestGoal + 2f) { costs[i] = float.PositiveInfinity; continue; }
                costs[i] *= 2f; queue.Add(new Visit(i, costs[i]));
            }
            int work = 0;
            while (queue.Count > 0)
            {
                var visit = queue.Min; queue.Remove(visit);
                if (visit.cost != costs[visit.node] || visit.cost > 400f) continue;
                foreach (int link in nodes[visit.node].links)
                {
                    if (Time.realtimeSinceStartupAsDouble - slice > 0.002)
                    { yield return null; slice = Time.realtimeSinceStartupAsDouble; }
                    if (!open[link]) continue;
                    float cost = visit.cost + Vector3.Distance(nodes[link].position, nodes[visit.node].position);
                    if (cost >= costs[link]) continue;
                    if (!CanTravel(link, visit.node, space)) continue;
                    if (!float.IsPositiveInfinity(costs[link])) queue.Remove(new Visit(link, costs[link]));
                    costs[link] = cost; next[link] = visit.node; queue.Add(new Visit(link, cost));
                }
                if (++work % 128 == 0) yield return null;
            }
        }
        private bool CanTravel(int from, int to, DinosaurSpace space)
        {
            long key = ((long)from << 32) | (uint)to;
            if (!clearance.TryGetValue(key, out bool clear))
            { clear = space.CorridorClear(nodes[from].position, nodes[to].position); clearance.Add(key, clear); }
            return clear;
        }
        internal List<Vector3> Trace(int start, Vector3 player, float exitDistance, DinosaurSpace space)
        {
            var result = new List<Vector3>(); var visited = new HashSet<int>(); int node = start;
            while (node >= 0 && visited.Add(node) && result.Count < 180)
            {
                result.Add(nodes[node].position);
                if (next[node] < 0) break;
                node = next[node];
            }
            if (result.Count < 2) return null;
            var heading = (result[result.Count - 1] - result[result.Count - 2]).normalized;
            float length = 0f;
            for (int step = 0; step < 60 && length < exitDistance; step++)
            {
                int choice = -1; float best = float.NegativeInfinity;
                foreach (int link in nodes[node].links)
                {
                    if (!open[link] || visited.Contains(link)) continue;
                    if (!CanTravel(node, link, space)) continue;
                    var direction = (nodes[link].position - nodes[node].position).normalized;
                    float dot = Vector3.Dot(heading, direction);
                    if (dot < -0.2f) continue;
                    float score = Vector3.ProjectOnPlane(nodes[link].position - player, Vector3.up).magnitude + dot * 8f;
                    if (score > best) { best = score; choice = link; }
                }
                if (choice < 0) return null;
                length += Vector3.Distance(nodes[choice].position, nodes[node].position);
                heading = (nodes[choice].position - nodes[node].position).normalized;
                node = choice; visited.Add(node); result.Add(nodes[node].position);
            }
            return length >= exitDistance ? result : null;
        }
        internal bool NearPath(Vector3 position)
        {
            var key = Cell(position);
            for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++)
                if (cells.TryGetValue(key + new Vector2Int(x, z), out var bucket))
                    foreach (int node in bucket)
                        if (open[node] && (nodes[node].position - position).sqrMagnitude < 25f) return true;
            return false;
        }
    }
}
