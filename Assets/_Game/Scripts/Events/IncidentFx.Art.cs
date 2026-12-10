using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Small meshes and pictures built once per scene for IncidentFx.
    public sealed partial class IncidentFx
    {
        // Balls stuck together: x, y, z, radius. Every vertex is pushed out to the furthest ball in its direction.
        private static readonly Vector4[] PuffBalls =
        {
            new Vector4(.2f, .06f, .1f, .27f), new Vector4(-.19f, .08f, .12f, .25f), new Vector4(.02f, .24f, 0f, .25f),
            new Vector4(-.08f, .02f, -.22f, .26f), new Vector4(.2f, .04f, -.17f, .22f), new Vector4(.02f, -.02f, .25f, .23f),
            new Vector4(-.02f, -.14f, 0f, .28f)
        };

        private static Mesh BuildPuff()
        {
            var mesh = BuildSphere(3, false);
            var points = mesh.vertices;
            for (int i = 0; i < points.Length; i++)
            {
                var direction = points[i].normalized;
                float reach = .2f;
                foreach (var ball in PuffBalls)
                {
                    Vector3 centre = ball;
                    float along = Vector3.Dot(centre, direction);
                    float inside = ball.w * ball.w - centre.sqrMagnitude + along * along;
                    if (inside > 0f) reach = Mathf.Max(reach, along + Mathf.Sqrt(inside));
                }
                points[i] = direction * (reach * 1.05f);
            }
            mesh.vertices = points;
            return Finish(mesh, "Incident puff");
        }

        // Icosphere of diameter one. Faceted keeps hard edges for rubble.
        private static Mesh BuildSphere(int divisions, bool faceted)
        {
            float g = (1f + Mathf.Sqrt(5f)) * .5f;
            var points = new List<Vector3>
            {
                new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
                new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
                new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1)
            };
            for (int i = 0; i < points.Count; i++) points[i] = points[i].normalized * .5f;
            var faces = new List<int>
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
            };
            for (int pass = 0; pass < divisions; pass++)
            {
                var middles = new Dictionary<long, int>();
                var finer = new List<int>(faces.Count * 4);
                int Middle(int a, int b)
                {
                    long key = ((long)Mathf.Min(a, b) << 32) | (uint)Mathf.Max(a, b);
                    if (middles.TryGetValue(key, out int found)) return found;
                    points.Add((points[a] + points[b]).normalized * .5f);
                    return middles[key] = points.Count - 1;
                }
                for (int i = 0; i < faces.Count; i += 3)
                {
                    int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                    int ab = Middle(a, b), bc = Middle(b, c), ca = Middle(c, a);
                    finer.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                faces = finer;
            }
            return Build(points, faces, faceted, "Incident ball");
        }

        private static Mesh BuildCube()
        {
            var points = new List<Vector3>();
            for (int i = 0; i < 8; i++) points.Add(new Vector3((i & 1) - .5f, (i >> 1 & 1) - .5f, (i >> 2 & 1) - .5f));
            var faces = new List<int>
            {
                0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4,
                2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5
            };
            return Build(points, faces, true, "Incident cube");
        }

        private static Mesh Build(List<Vector3> points, List<int> faces, bool faceted, string label)
        {
            if (faceted)
            {
                var corners = new List<Vector3>(faces.Count);
                foreach (int index in faces) corners.Add(points[index]);
                points = corners;
                for (int i = 0; i < faces.Count; i++) faces[i] = i;
            }
            var mesh = new Mesh();
            mesh.SetVertices(points);
            mesh.SetTriangles(faces, 0);
            return Finish(mesh, label);
        }

        private static Mesh Finish(Mesh mesh, string label)
        {
            mesh.name = label;
            mesh.hideFlags = HideFlags.DontSave;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Upright tube: centred when capped, otherwise standing on the origin. uv.y runs from the foot to the top.
        private static Mesh BuildTube(int sides, int rings, float foot, float top, float height, bool capped)
        {
            var points = new List<Vector3>();
            var uvs = new List<Vector2>();
            var faces = new List<int>();
            float down = capped ? height * .5f : 0f;
            for (int y = 0; y <= rings; y++)
            for (int x = 0; x <= sides; x++)
            {
                float v = y / (float)rings;
                points.Add(Around(x / (float)sides) * Mathf.Lerp(foot, top, v) + Vector3.up * (v * height - down));
                uvs.Add(new Vector2(x / (float)sides, v));
                if (y == rings || x == sides) continue;
                int a = y * (sides + 1) + x, b = a + sides + 1;
                faces.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
            }
            if (capped)
                for (int end = 0; end < 2; end++)
                {
                    int centre = points.Count;
                    float y = end * height - down, radius = end == 0 ? foot : top;
                    points.Add(Vector3.up * y);
                    uvs.Add(Vector2.zero);
                    for (int x = 0; x <= sides; x++)
                    {
                        points.Add(Around(x / (float)sides) * radius + Vector3.up * y);
                        uvs.Add(Vector2.zero);
                    }
                    for (int x = 1; x <= sides; x++)
                        faces.AddRange(end == 0 ? new[] { centre, centre + x, centre + x + 1 } : new[] { centre, centre + x + 1, centre + x });
                }
            var mesh = new Mesh();
            mesh.SetVertices(points);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(faces, 0);
            return Finish(mesh, "Incident tube");
        }

        // Split into cells so a large mark follows the bent road.
        private static Mesh BuildQuad()
        {
            const int cells = 8;
            var points = new List<Vector3>();
            var uvs = new List<Vector2>();
            var faces = new List<int>();
            for (int y = 0; y <= cells; y++)
            for (int x = 0; x <= cells; x++)
            {
                var uv = new Vector2(x, y) / cells;
                points.Add(new Vector3(uv.x - .5f, uv.y - .5f, 0f));
                uvs.Add(uv);
                if (x == cells || y == cells) continue;
                int a = y * (cells + 1) + x, b = a + cells + 1;
                faces.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
            }
            var mesh = new Mesh();
            mesh.SetVertices(points);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(faces, 0);
            return Finish(mesh, "Incident quad");
        }

        // The painter receives -1..1 across and up the picture.
        private static Texture2D Draw(int side, Func<Vector2, Color> painter)
        {
            var texture = new Texture2D(side, side, TextureFormat.RGBA32, true)
            { name = "Incident picture", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var pixels = new Color32[side * side];
            for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
                pixels[y * side + x] = painter(new Vector2((x + .5f) / side * 2f - 1f, (y + .5f) / side * 2f - 1f));
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private static Color White(float alpha) => new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
        private static Color SoftPixel(Vector2 p) => White(Mathf.Pow(Mathf.Clamp01(1f - p.magnitude), 1.8f));
        private static Color RingPixel(Vector2 p)
            => White(Smooth(.62f, .9f, p.magnitude) * (1f - Smooth(.93f, .99f, p.magnitude)));
        // Full at the foot, gone at the far end: shell skid lines and the spotlight cone.
        private static Color StreakPixel(Vector2 p) => White(.5f - .5f * p.y);

        private static Color SparklePixel(Vector2 p)
        {
            float a = Mathf.Abs(p.x), b = Mathf.Abs(p.y);
            return White((1f - Mathf.Min(a + 7f * b, b + 7f * a)) * 2.2f);
        }

        private static Color HeartPixel(Vector2 p)
        {
            float x = p.x * 1.25f, y = p.y * 1.25f + .12f, body = x * x + y * y - .55f;
            return White(1f - Smooth(-.012f, .012f, body * body * body - x * x * y * y * y * 1.25f));
        }

        // Cartoon bang: white inside, orange rim.
        private static Color BurstPixel(Vector2 p)
        {
            float angle = Mathf.Atan2(p.y, p.x);
            float reach = .6f + .3f * Mathf.Pow(Mathf.Abs(Mathf.Cos(angle * 4f)), 1.6f) * (.85f + .15f * Mathf.Cos(angle * 2f + .6f));
            float edge = p.magnitude / reach, fill = 1f - Smooth(.78f, .82f, edge);
            return new Color(1f, Mathf.Lerp(.59f, 1f, fill), Mathf.Lerp(.24f, 1f, fill), 1f - Smooth(.97f, 1f, edge));
        }

        // Uneven pool with a pale rim.
        private static Color PuddlePixel(Vector2 p)
        {
            float angle = Mathf.Atan2(p.y, p.x);
            float reach = PuddleFill * (1f + .1f * Mathf.Sin(angle * 3f + 1f) + .07f * Mathf.Sin(angle * 5f) + .04f * Mathf.Sin(angle * 8f + 2f));
            float edge = p.magnitude / reach, rim = Smooth(.86f, .95f, edge);
            return new Color(Mathf.Lerp(.36f, .62f, rim), Mathf.Lerp(.55f, .78f, rim), Mathf.Lerp(.68f, .88f, rim), 1f - Smooth(.97f, 1f, edge));
        }
        // Share of the picture's half width the pool covers, leaving room for its bulges.
        private const float PuddleFill = .78f;
    }
}
