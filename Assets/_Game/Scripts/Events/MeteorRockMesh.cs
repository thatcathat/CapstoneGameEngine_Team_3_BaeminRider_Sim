using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // A faceted, closed rock and branching surface fissures in one mesh. UV.x carries the fissure heat mask.
    // Uses its own random stream: changing the art never changes event scheduling or impact-site selection.
    internal static class MeteorRockMesh
    {
        private const float SurfaceLift = 0.004f;

        private sealed class Edge
        {
            public int a, b, oppositeA = -1, oppositeB = -1;
        }

        public static Mesh Build(MeteorStrikeSettings settings, int seed)
        {
            var random = new System.Random(seed);
            float phi = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var points = new List<Vector3>
            {
                new Vector3(-1, phi, 0), new Vector3(1, phi, 0), new Vector3(-1, -phi, 0), new Vector3(1, -phi, 0),
                new Vector3(0, -1, phi), new Vector3(0, 1, phi), new Vector3(0, -1, -phi), new Vector3(0, 1, -phi),
                new Vector3(phi, 0, -1), new Vector3(phi, 0, 1), new Vector3(-phi, 0, -1), new Vector3(-phi, 0, 1),
            };
            var faces = new List<int>
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
                1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
                4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
            };
            for (int i = 0; i < points.Count; i++) points[i] = points[i].normalized;
            for (int pass = 0; pass < 2; pass++)
            {
                var midpoints = new Dictionary<long, int>();
                var split = new List<int>(faces.Count * 4);
                for (int i = 0; i < faces.Count; i += 3)
                {
                    int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                    int ab = Midpoint(a, b, points, midpoints), bc = Midpoint(b, c, points, midpoints), ca = Midpoint(c, a, points, midpoints);
                    split.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                faces = split;
            }

            // Broad lobes, smaller chips and shallow pits break the spherical outline without leaving holes.
            var pits = new[] { Direction(random), Direction(random), Direction(random), Direction(random) };
            float offset = Range(random, 10f, 100f);
            for (int i = 0; i < points.Count; i++)
            {
                var direction = points[i];
                float noise = Mathf.PerlinNoise(direction.x * 2.4f + offset, direction.y * 2.4f + offset)
                    + Mathf.PerlinNoise(direction.z * 2.4f + offset, direction.x * 2.4f - offset) - 1f;
                float radius = 1f + settings.WarningRockRoughness * (noise * 1.4f + Range(random, -0.4f, 0.4f));
                foreach (var pit in pits)
                {
                    float depth = Mathf.InverseLerp(0.82f, 1f, Vector3.Dot(direction, pit));
                    radius -= depth * depth * settings.WarningRockRoughness * 0.65f;
                }
                points[i] = Vector3.Scale(direction * radius, new Vector3(1.05f, 0.9f, 1.12f));
            }

            var vertices = new List<Vector3>(3000);
            var normals = new List<Vector3>(3000);
            var colors = new List<Color>(3000);
            var heat = new List<Vector2>(3000);
            var triangles = new List<int>(3000);
            var edges = new Dictionary<long, Edge>();
            var neighbours = new List<int>[points.Count];
            for (int i = 0; i < neighbours.Length; i++) neighbours[i] = new List<int>(6);

            for (int i = 0; i < faces.Count; i += 3)
            {
                int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                var normal = Vector3.Cross(points[b] - points[a], points[c] - points[a]).normalized;
                if (Vector3.Dot(normal, points[a] + points[b] + points[c]) < 0f)
                {
                    (b, c) = (c, b);
                    normal = -normal;
                }
                var color = settings.WarningRockColor * Range(random, 0.68f, 1.3f);
                color.a = 1f;
                AddVertex(points[a], normal, color, 0f);
                AddVertex(points[b], normal, color, 0f);
                AddVertex(points[c], normal, color, 0f);
                AddEdge(a, b, c); AddEdge(b, c, a); AddEdge(c, a, b);
            }

            var used = new HashSet<long>();
            for (int fault = 0; fault < settings.WarningRockCrackCount; fault++)
            {
                int start = random.Next(points.Count);
                var heading = Vector3.ProjectOnPlane(Direction(random), points[start].normalized).normalized;
                var path = Trace(start, heading, random.Next(5, 9));
                if (path.Count < 4) continue;
                int branch = path[path.Count / 2];
                var forward = points[path[path.Count / 2 + 1]] - points[branch];
                var sideways = Vector3.Cross(points[branch].normalized, forward).normalized;
                Trace(branch, sideways * (fault % 2 == 0 ? 1f : -1f), random.Next(2, 5));
            }

            var mesh = new Mesh { name = "MeteorFacetedRock", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(0, heat);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;

            void AddVertex(Vector3 position, Vector3 normal, Color color, float glow)
            {
                triangles.Add(vertices.Count);
                vertices.Add(position); normals.Add(normal); colors.Add(color); heat.Add(new Vector2(glow, 0f));
            }

            void AddEdge(int a, int b, int opposite)
            {
                long key = Key(a, b);
                if (!edges.TryGetValue(key, out var edge))
                {
                    edge = new Edge { a = a, b = b, oppositeA = opposite };
                    edges.Add(key, edge);
                    neighbours[a].Add(b); neighbours[b].Add(a);
                }
                else edge.oppositeB = opposite;
            }

            List<int> Trace(int start, Vector3 heading, int steps)
            {
                var path = new List<int>(steps + 1) { start };
                int current = start;
                for (int step = 0; step < steps; step++)
                {
                    int next = -1;
                    float best = float.NegativeInfinity;
                    foreach (int neighbour in neighbours[current])
                    {
                        if (used.Contains(Key(current, neighbour)) || path.Contains(neighbour)) continue;
                        var direction = (points[neighbour] - points[current]).normalized;
                        float score = Vector3.Dot(direction, heading) + Range(random, -0.45f, 0.45f);
                        if (score <= best) continue;
                        best = score; next = neighbour;
                    }
                    if (next < 0) break;
                    long key = Key(current, next);
                    used.Add(key);
                    var edge = edges[key];
                    float width = settings.WarningRockCrackWidth * Range(random, 0.65f, 1.25f);
                    AddFissureSide(edge.a, edge.b, edge.oppositeA, width);
                    if (edge.oppositeB >= 0) AddFissureSide(edge.b, edge.a, edge.oppositeB, width);
                    heading = Vector3.ProjectOnPlane(points[next] - points[current], points[next].normalized).normalized;
                    current = next;
                    path.Add(current);
                }
                return path;
            }

            void AddFissureSide(int a, int b, int opposite, float width)
            {
                var from = points[a]; var to = points[b];
                var normal = Vector3.Cross(to - from, points[opposite] - from).normalized;
                if (Vector3.Dot(normal, from) < 0f) normal = -normal;
                var lift = normal * SurfaceLift;
                var coreA = from + lift; var coreB = to + lift;
                // Both strips lie on their own rock face, rather than cutting through or floating above the surface.
                var outerA = Vector3.MoveTowards(coreA, points[opposite] + lift, width * 0.7f);
                var outerB = Vector3.MoveTowards(coreB, points[opposite] + lift, width);
                AddVertex(coreA, normal, settings.WarningCrackCoreColor, 1f);
                AddVertex(coreB, normal, settings.WarningCrackCoreColor, 1f);
                AddVertex(outerB, normal, settings.WarningCrackEdgeColor, 0.12f);
                AddVertex(coreA, normal, settings.WarningCrackCoreColor, 1f);
                AddVertex(outerB, normal, settings.WarningCrackEdgeColor, 0.12f);
                AddVertex(outerA, normal, settings.WarningCrackEdgeColor, 0.12f);
            }
        }

        public static Mesh BuildFragment()
        {
            var points = new[]
            {
                new Vector3(-0.12f, 1.1f, 0f), new Vector3(0.8f, 0f, 0.1f), new Vector3(0f, 0.1f, 0.9f),
                new Vector3(-1f, 0f, 0f), new Vector3(0.1f, -0.1f, -0.7f), new Vector3(0f, -0.6f, 0.1f),
            };
            var faces = new[] { 0,1,2, 0,2,3, 0,3,4, 0,4,1, 5,2,1, 5,3,2, 5,4,3, 5,1,4 };
            var vertices = new Vector3[faces.Length];
            var normals = new Vector3[faces.Length];
            var colors = new Color[faces.Length];
            var triangles = new int[faces.Length];
            for (int i = 0; i < faces.Length; i += 3)
            {
                var a = points[faces[i]]; var b = points[faces[i + 1]]; var c = points[faces[i + 2]];
                var normal = Vector3.Cross(b - a, c - a).normalized;
                if (Vector3.Dot(normal, a + b + c) < 0f) { (b, c) = (c, b); normal = -normal; }
                var color = Color.white * (0.8f + (i / 3 % 4) * 0.15f);
                color.a = 1f;
                vertices[i] = a; vertices[i + 1] = b; vertices[i + 2] = c;
                for (int j = 0; j < 3; j++)
                {
                    normals[i + j] = normal; colors[i + j] = color; triangles[i + j] = i + j;
                }
            }
            var mesh = new Mesh { name = "MeteorFlyingShard", hideFlags = HideFlags.DontSave };
            mesh.vertices = vertices; mesh.normals = normals; mesh.colors = colors;
            mesh.uv = new Vector2[vertices.Length];
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static long Key(int a, int b) => ((long)Mathf.Min(a, b) << 32) | (uint)Mathf.Max(a, b);

        private static int Midpoint(int a, int b, List<Vector3> points, Dictionary<long, int> cache)
        {
            long key = Key(a, b);
            if (cache.TryGetValue(key, out int index)) return index;
            index = points.Count;
            points.Add((points[a] + points[b]).normalized);
            cache.Add(key, index);
            return index;
        }

        private static float Range(System.Random random, float minimum, float maximum)
            => Mathf.Lerp(minimum, maximum, (float)random.NextDouble());

        private static Vector3 Direction(System.Random random)
        {
            float y = Range(random, -1f, 1f), angle = Range(random, 0f, Mathf.PI * 2f);
            float radius = Mathf.Sqrt(1f - y * y);
            return new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
        }
    }
}
