using System;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The flying receipt: a sheet that bends without stretching, worked out here and drawn flat on an overlay canvas as
    // seen through a lens of its own. It needs no lit material and cannot cut into the town or the clouds.
    // Lengths are in receipt heights; x right, y up, z toward the viewer.
    // Graphic does not bring its own renderer, and without one it silently draws nothing.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ReceiptSheet : MaskableGraphic
    {
        public struct Pose
        {
            public float X, Y, Distance;
            // Radians, turned about z first, then y, then x.
            public Vector3 Turn;
            // Flutter in radians, how far the ends bend away, the curl across, and the half length already stuck flat.
            public float Wave, Bow, Curl, Held;
            public float Time;
            // 0 is lit by the sky, 1 shows the receipt's plain colours.
            public float Calm;
        }

        public const float FieldOfView = 58f;
        private const int Columns = 24, Rows = 44; // Two teeth to a column.
        private const float Width = DeliveryDayHud.ReceiptWidth, Height = DeliveryDayHud.ReceiptHeight;
        private static readonly Vector3 Light = new Vector3(-0.55f, 0.35f, 0.76f).normalized;
        private static readonly Vector3 ShadeTint = new Vector3(0.74f, 0.75f, 0.86f), BackTint = new Vector3(0.87f, 0.86f, 0.84f);
        private readonly Vector3[] points = new Vector3[(Columns + 1) * (Rows + 1)];
        private readonly Vector2[] seen = new Vector2[(Columns + 1) * (Rows + 1)];
        private readonly Vector3[] normals = new Vector3[(Columns + 1) * (Rows + 1)];
        private readonly float[] cellDepth = new float[Columns * Rows];
        private readonly int[] order = new int[Columns * Rows];
        private Texture printed;
        private Pose pose;
        private Vector3 warmth = Vector3.one;
        private float focal;
        private Vector2 printSize = new Vector2(Width, Height);

        public override Texture mainTexture => printed != null ? printed : s_WhiteTexture;

        public void SetPrint(Texture texture, Color light) => SetPrint(texture, light, new Vector2(Width, Height));

        public void SetPrint(Texture texture, Color light, Vector2 size)
        {
            printSize = size;
            printed = texture;
            SetVerticesDirty();
            warmth = new Vector3(light.r, light.g, light.b);
            SetMaterialDirty();
        }

        public void Show(Pose next) { pose = next; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (printed == null || pose.Distance <= 0f) return;
            focal = rectTransform.rect.height / (2f * Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad));
            Bend();
            for (int i = 0; i < cellDepth.Length; i++)
            {
                int a = i / Columns * (Columns + 1) + i % Columns;
                cellDepth[i] = points[a].z + points[a + Columns + 2].z;
                order[i] = i;
            }
            // Farthest first, as there is no depth test: the paper can cover itself while it folds.
            Array.Sort(cellDepth, order);
            foreach (int cell in order) AddCell(mesh, cell % Columns, cell / Columns);
        }

        private float S(int row) => (0.5f - TornPaper.Body / printSize.y) * (1f - 2f * row / Rows);
        private float U(int column) => (printSize.x - 2f * TornPaper.Edge) / printSize.y * (column / (float)Columns - 0.5f);

        // The angle along the sheet is summed from the middle outward, so its length never changes.
        private void Bend()
        {
            float segment = S(0) - S(1);
            for (int c = 0; c <= Columns; c++)
            {
                float u = U(c), x = u * (1f - 0.25f * pose.Curl * pose.Curl * u * u);
                for (int way = -1; way <= 1; way += 2)
                {
                    float y = 0f, z = -pose.Curl * u * u * 2f;
                    for (int k = 0; k <= Rows / 2; k++)
                    {
                        if (k > 0)
                        {
                            float angle = Angle(way * (k - 0.5f) * segment, u);
                            y += way * Mathf.Cos(angle) * segment;
                            z -= way * Mathf.Sin(angle) * segment;
                        }
                        int at = (Rows / 2 - way * k) * (Columns + 1) + c;
                        points[at] = Turned(new Vector3(x, y, z)) + new Vector3(pose.X, pose.Y, -pose.Distance);
                        float scale = focal / Mathf.Max(0.05f, -points[at].z);
                        seen[at] = new Vector2(points[at].x, points[at].y) * scale;
                    }
                }
            }
            for (int r = 0; r <= Rows; r++)
                for (int c = 0; c <= Columns; c++)
                {
                    var along = Point(r, Mathf.Min(Columns, c + 1)) - Point(r, Mathf.Max(0, c - 1));
                    var up = Point(Mathf.Max(0, r - 1), c) - Point(Mathf.Min(Rows, r + 1), c);
                    normals[r * (Columns + 1) + c] = Vector3.Cross(along, up).normalized;
                }
        }

        private Vector3 Point(int row, int column) => points[row * (Columns + 1) + column];

        private float Angle(float s, float u)
        {
            float free = Mathf.Max(0f, Mathf.Abs(s) - pose.Held), loose = pose.Held > 0f ? Mathf.Min(1f, free / 0.12f) : 1f, t = pose.Time;
            return 2f * pose.Bow * Mathf.Sign(s) * free + loose * pose.Wave
                * (Mathf.Sin(s * 6.4f - t * 12.5f + u * 1.5f) * (0.75f + s * 0.5f) + 0.38f * Mathf.Sin(s * 11f + t * 8.3f - u * 2.2f));
        }

        private Vector3 Turned(Vector3 p)
        {
            float sin = Mathf.Sin(pose.Turn.z), cos = Mathf.Cos(pose.Turn.z);
            p = new Vector3(p.x * cos - p.y * sin, p.x * sin + p.y * cos, p.z);
            sin = Mathf.Sin(pose.Turn.y); cos = Mathf.Cos(pose.Turn.y);
            p = new Vector3(p.x * cos + p.z * sin, p.y, p.z * cos - p.x * sin);
            sin = Mathf.Sin(pose.Turn.x); cos = Mathf.Cos(pose.Turn.x);
            return new Vector3(p.x, p.y * cos - p.z * sin, p.y * sin + p.z * cos);
        }

        private void AddCell(VertexHelper mesh, int column, int row)
        {
            int a = row * (Columns + 1) + column, b = a + 1, c = a + Columns + 1, d = c + 1;
            Vector2 across = seen[d] - seen[a], other = seen[b] - seen[c];
            bool front = across.x * other.y - across.y * other.x > 0f;
            int first = mesh.currentVertCount;
            Add(mesh, seen[a], row, column, Shade(a, front), front, 0f);
            Add(mesh, seen[b], row, column + 1, Shade(b, front), front, 0f);
            Add(mesh, seen[d], row + 1, column + 1, Shade(d, front), front, 0f);
            Add(mesh, seen[c], row + 1, column, Shade(c, front), front, 0f);
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first, first + 2, first + 3);
            if (row == 0) AddTeeth(mesh, a, b, a + Columns + 1, b + Columns + 1, 0, column, front, 1f);
            if (row == Rows - 1) AddTeeth(mesh, c, d, a, b, Rows, column, front, -1f);
        }

        // The torn edge, carried on in the direction the sheet ends in.
        private void AddTeeth(VertexHelper mesh, int left, int right, int leftIn, int rightIn, int row, int column, bool front, float way)
        {
            float length = TornPaper.ToothHeight / printSize.y / (S(0) - S(1));
            var shade = Shade(left, front);
            for (int i = 0; i < 2; i++)
            {
                float from = i * 0.5f, middle = from + 0.25f;
                var root = Vector2.Lerp(seen[left], seen[right], middle);
                var tip = root + (root - Vector2.Lerp(seen[leftIn], seen[rightIn], middle)) * length;
                int first = mesh.currentVertCount;
                Add(mesh, Vector2.Lerp(seen[left], seen[right], from), row, column + from, shade, front, 0f);
                Add(mesh, tip, row, column + middle, shade, front, way * TornPaper.ToothHeight / printSize.y);
                Add(mesh, Vector2.Lerp(seen[left], seen[right], from + 0.5f), row, column + from + 0.5f, shade, front, 0f);
                mesh.AddTriangle(first, first + 1, first + 2);
            }
        }

        private void Add(VertexHelper mesh, Vector2 at, int row, float column, Color shade, bool front, float beyond)
        {
            float v = 0.5f + S(row) + beyond;
            float u = 0.5f + (printSize.x - 2f * TornPaper.Edge) / printSize.x * (column / Columns - 0.5f);
            // The back has nothing printed on it: it takes the blank strip beside the text.
            mesh.AddVert(at, shade, front ? new Vector4(u, v) : new Vector4(22f / printSize.x, Mathf.Clamp(v, 0.04f, 0.96f)));
        }

        private Color Shade(int at, bool front)
        {
            float facing = Vector3.Dot(normals[at], Light);
            float lit = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.35f, 0.8f, front ? facing : Mathf.Abs(facing)));
            var tint = Vector3.Scale(warmth, Vector3.Lerp(ShadeTint, Vector3.one * 1.14f, lit));
            if (!front) tint = Vector3.Scale(tint, BackTint);
            tint = Vector3.Lerp(tint, Vector3.one, pose.Calm);
            return new Color(Mathf.Min(1f, tint.x), Mathf.Min(1f, tint.y), Mathf.Min(1f, tint.z), 1f);
        }
    }
}
