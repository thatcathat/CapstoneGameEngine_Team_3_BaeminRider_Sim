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
        internal static Mesh BuildSphere(int divisions, bool faceted)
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

        // Corner i has x, y and z high when its bits 0, 1 and 2 are set.
        private static readonly int[] CubeFaces =
        {
            0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4,
            2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5
        };

        private static Mesh BuildCube()
        {
            var points = new List<Vector3>();
            for (int i = 0; i < 8; i++) points.Add(new Vector3((i & 1) - .5f, (i >> 1 & 1) - .5f, (i >> 2 & 1) - .5f));
            return Build(points, new List<int>(CubeFaces), true, "Incident cube");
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
        internal static Mesh BuildTube(int sides, int rings, float foot, float top, float height, bool capped)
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
        // Comic exclamation mark: a bar that widens upward and a dot, yellow with a dark rim.
        private static Color AlarmPixel(Vector2 p)
        {
            float k = Mathf.Clamp01((p.y + .12f) / .82f);
            float bar = new Vector2(p.x, p.y - Mathf.Lerp(-.12f, .7f, k)).magnitude - Mathf.Lerp(.09f, .19f, k);
            float edge = Mathf.Min(bar, new Vector2(p.x, p.y + .6f).magnitude - .16f), fill = 1f - Smooth(-.015f, .015f, edge);
            return Rimmed(new Color(.275f, .11f, .094f), new Color(1f, .808f, .188f), fill, 1f - Smooth(.085f, .11f, edge));
        }

        // Five-pointed star with a brown rim, for the ones circling a dizzy head.
        private static Color StarPixel(Vector2 p)
        {
            const float half = Mathf.PI / 5f;
            float angle = Mathf.Repeat(Mathf.Atan2(p.x, p.y) + half, 2f * half) - half;
            float edge = p.magnitude / Mathf.Lerp(.46f, .92f, Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(angle) / half), 1.25f));
            return Rimmed(new Color(.47f, .243f, .078f), new Color(1f, .87f, .29f), 1f - Smooth(.7f, .76f, edge), 1f - Smooth(.95f, 1f, edge));
        }

        private static Color Rimmed(Color rim, Color inside, float fill, float alpha)
        {
            var color = Color.Lerp(rim, inside, fill);
            color.a = alpha;
            return color;
        }

        // Two chevrons of a tyre print.
        private static Color TreadPixel(Vector2 p)
        {
            float bars = Mathf.Abs(Mathf.Repeat(p.y + Mathf.Abs(p.x) * .7f, 1f) - .5f) * 2f;
            return White(Smooth(.35f, .6f, bars) * (1f - Smooth(.82f, 1f, Mathf.Abs(p.x))));
        }

        private static Mesh BuildFeather()
        {
            var mesh = BuildSphere(1, false);
            var points = mesh.vertices;
            for (int i = 0; i < points.Length; i++) points[i] = Vector3.Scale(points[i], new Vector3(.34f, .07f, 1f));
            mesh.vertices = points;
            return Finish(mesh, "Incident feather");
        }

        /* ---- the delivery bag a thief carries ---- */

        private static readonly Color[] BagColors =
            { new Color(.82f, .62f, .39f), new Color(.68f, .49f, .29f), new Color(.97f, .96f, .92f), new Color(.16f, .76f, .74f) };
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private Mesh foodBag;

        // A kraft paper bag hanging below its own origin. The old stolen food lends its material, so it bends and is lit alike.
        internal Transform CreateFoodBag(Transform parent, Material material)
        {
            if (foodBag == null) foodBag = BuildFoodBag();
            var bag = new GameObject("DeliveryBag").transform;
            bag.SetParent(parent, false);
            bag.gameObject.layer = parent.gameObject.layer;
            bag.gameObject.AddComponent<MeshFilter>().sharedMesh = foodBag;
            var picture = bag.gameObject.AddComponent<MeshRenderer>();
            var materials = new Material[BagColors.Length];
            for (int i = 0; i < materials.Length; i++) materials[i] = material;
            picture.sharedMaterials = materials;
            var block = new MaterialPropertyBlock();
            for (int i = 0; i < BagColors.Length; i++)
            {
                block.SetColor(BaseColorId, BagColors[i]);
                picture.SetPropertyBlock(block, i);
            }
            return bag;
        }

        private static Mesh BuildFoodBag()
        {
            var points = new List<Vector3>();
            var parts = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
            // A box that may narrow toward its foot.
            void Box(int part, Vector3 centre, Vector3 size, Quaternion turn, float foot = 1f)
            {
                var corners = new Vector3[8];
                for (int i = 0; i < 8; i++)
                {
                    float narrow = (i & 2) == 0 ? foot : 1f;
                    corners[i] = centre + turn * new Vector3(((i & 1) - .5f) * size.x * narrow, ((i >> 1 & 1) - .5f) * size.y, ((i >> 2 & 1) - .5f) * size.z * narrow);
                }
                foreach (int corner in CubeFaces)
                {
                    parts[part].Add(points.Count);
                    points.Add(corners[corner]);
                }
            }
            Box(0, new Vector3(0f, -.3f, 0f), new Vector3(.346f, .38f, .27f), Quaternion.identity, .82f);
            Box(1, new Vector3(0f, -.11f, 0f), new Vector3(.36f, .035f, .28f), Quaternion.identity);
            for (int side = -1; side <= 1; side += 2)
            {
                // The receipt leans with the bag's side.
                var lean = Quaternion.Euler(3.6f * side, 0f, 0f);
                Box(2, new Vector3(0f, -.3f, .124f * side), new Vector3(.17f, .2f, .016f), lean);
                Box(3, new Vector3(0f, -.25f, .129f * side), new Vector3(.172f, .05f, .016f), lean);
                for (int line = 0; line < 2; line++)
                    Box(1, new Vector3(0f, -.33f - .035f * line, .124f * side), new Vector3(.11f, .014f, .02f), lean);
                const int bends = 6;
                for (int i = 0; i < bends; i++)
                {
                    float angle = (i + .5f) / bends * Mathf.PI;
                    Box(1, new Vector3(Mathf.Cos(angle) * .085f, -.1f + Mathf.Sin(angle) * .085f, .08f * side),
                        new Vector3(.026f, .05f, .026f), Quaternion.Euler(0f, 0f, angle * Mathf.Rad2Deg));
                }
            }
            var mesh = new Mesh();
            mesh.SetVertices(points);
            mesh.subMeshCount = parts.Length;
            for (int i = 0; i < parts.Length; i++) mesh.SetTriangles(parts[i], i);
            return Finish(mesh, "Incident food bag");
        }

        // Share of the picture's half width the pool covers, leaving room for its bulges.
        private const float PuddleFill = .78f;
    }
}
