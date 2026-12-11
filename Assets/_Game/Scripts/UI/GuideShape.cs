using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The new-game guide's drawn parts (FirstRunGuide.View, approved HTML Tools/IncidentViewer/guide.html, option 1):
    // a rounded panel with one ink line round it and, for a bubble, round its tail too; a mouse with its left button
    // lit; the four corners that turn the dimmed screen's square hole into a rounded one.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class GuideShape : MaskableGraphic
    {
        internal enum Look { Panel, Mouse, HoleCorners }
        internal enum Tail { None, Top, Bottom, Left, Right }
        internal const float TailLength = 20f, TailHalf = 17f;
        private const float Feather = 1f;
        private const int CornerSteps = 8;

        private readonly List<Vector2> path = new List<Vector2>(48);
        private Look look;
        private Tail tail;
        private float radius, tailAt, border, halo;
        private Color borderColor = CartoonUiStyle.Ink, accent = Color.white;

        // color fills the shape; an alpha of 0 leaves it open. halo: ink on both sides of the border line.
        internal void Set(Look shape, float cornerRadius, float borderWidth, Color line, float haloWidth = 0f)
        {
            look = shape;
            radius = cornerRadius;
            border = borderWidth;
            borderColor = line;
            halo = haloWidth;
            raycastTarget = false;
            SetVerticesDirty();
        }

        internal Color Accent { set { if (accent == value) return; accent = value; SetVerticesDirty(); } }
        internal float Radius { set { if (Mathf.Approximately(radius, value)) return; radius = value; SetVerticesDirty(); } }

        // at: along the edge, from the shape's centre.
        internal void SetTail(Tail side, float at)
        {
            if (tail == side && Mathf.Abs(tailAt - at) < 0.1f) return;
            tail = side;
            tailAt = at;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var area = rectTransform.rect;
            if (area.width <= 0f || area.height <= 0f) return;
            float round = Mathf.Min(radius, Mathf.Min(area.width, area.height) * 0.5f);
            if (look == Look.HoleCorners) { Corners(mesh, area, round); return; }
            BuildPath(area, round, Tail.None);
            if (color.a > 0f) Fan(mesh, area.center, path, color, true);
            if (look == Look.Mouse) { Mouse(mesh, area, round); return; }
            if (tail != Tail.None)
            {
                TailPoints(area, out var from, out var tip, out var to);
                int first = mesh.currentVertCount;
                mesh.AddVert(from, color, Vector4.zero);
                mesh.AddVert(tip, color, Vector4.zero);
                mesh.AddVert(to, color, Vector4.zero);
                mesh.AddTriangle(first, first + 1, first + 2);
                BuildPath(area, round, tail);
            }
            if (halo > 0f) Stroke(mesh, path, border + halo * 2f, CartoonUiStyle.Ink, true);
            // A shape without a border still gets soft edges.
            Stroke(mesh, path, border > 0f ? border : Feather, border > 0f ? borderColor : color, true);
        }

        private void Mouse(VertexHelper mesh, UnityEngine.Rect area, float round)
        {
            float split = area.yMax - area.height * 0.41f, middle = area.center.x;
            var button = new List<Vector2> { new Vector2(area.xMin, split) };
            Arc(button, new Vector2(area.xMin + round, area.yMax - round), round, 180f);
            button.Add(new Vector2(middle, area.yMax));
            button.Add(new Vector2(middle, split));
            Fan(mesh, new Vector2((area.xMin + middle) * 0.5f, split), button, accent, true);
            Stroke(mesh, new List<Vector2> { new Vector2(area.xMin, split), new Vector2(area.xMax, split) }, border, borderColor, false);
            Stroke(mesh, new List<Vector2> { new Vector2(middle, split), new Vector2(middle, area.yMax) }, border, borderColor, false);
            Stroke(mesh, path, border, borderColor, true);
        }

        private void Corners(VertexHelper mesh, UnityEngine.Rect area, float round)
        {
            for (int i = 0; i < 4; i++)
            {
                bool right = i == 1 || i == 2, low = i >= 2;
                var corner = new Vector2(right ? area.xMax : area.xMin, low ? area.yMin : area.yMax);
                path.Clear();
                Arc(path, corner + new Vector2(right ? -round : round, low ? round : -round), round, 180f - 90f * i);
                Fan(mesh, corner, path, color, false);
            }
        }

        // Clockwise from the top left corner.
        private void BuildPath(UnityEngine.Rect area, float round, Tail side)
        {
            path.Clear();
            Vector2 from = default, tip = default, to = default;
            if (side != Tail.None) TailPoints(area, out from, out tip, out to);
            for (int i = 0; i < 4; i++)
            {
                bool right = i == 1 || i == 2, low = i >= 2;
                Arc(path, new Vector2(right ? area.xMax - round : area.xMin + round, low ? area.yMin + round : area.yMax - round), round, 180f - 90f * i);
                var edge = i == 0 ? Tail.Top : i == 1 ? Tail.Right : i == 2 ? Tail.Bottom : Tail.Left;
                if (edge != side) continue;
                Add(path, from);
                Add(path, tip);
                Add(path, to);
            }
            if (path.Count > 1 && (path[0] - path[path.Count - 1]).sqrMagnitude < 0.01f) path.RemoveAt(path.Count - 1);
        }

        private void TailPoints(UnityEngine.Rect area, out Vector2 from, out Vector2 tip, out Vector2 to)
        {
            bool upright = tail == Tail.Top || tail == Tail.Bottom;
            float sign = tail == Tail.Top || tail == Tail.Right ? 1f : -1f;
            var root = upright ? new Vector2(area.center.x + tailAt, sign > 0f ? area.yMax : area.yMin)
                : new Vector2(sign > 0f ? area.xMax : area.xMin, area.center.y + tailAt);
            var along = upright ? new Vector2(sign * TailHalf, 0f) : new Vector2(0f, -sign * TailHalf);
            from = root - along;
            to = root + along;
            tip = root + (upright ? new Vector2(0f, sign * TailLength) : new Vector2(sign * TailLength, 0f));
        }

        // A quarter turn clockwise from the angle (degrees).
        private static void Arc(List<Vector2> points, Vector2 center, float round, float start)
        {
            for (int i = 0; i <= CornerSteps; i++)
            {
                float angle = (start - 90f * i / CornerSteps) * Mathf.Deg2Rad;
                Add(points, center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * round);
            }
        }

        private static void Add(List<Vector2> points, Vector2 point)
        {
            if (points.Count == 0 || (points[points.Count - 1] - point).sqrMagnitude > 0.01f) points.Add(point);
        }

        private static void Fan(VertexHelper mesh, Vector2 center, List<Vector2> points, Color fill, bool closed)
        {
            int first = mesh.currentVertCount, count = points.Count;
            mesh.AddVert(center, fill, Vector4.zero);
            foreach (var point in points) mesh.AddVert(point, fill, Vector4.zero);
            for (int i = 0; i < (closed ? count : count - 1); i++) mesh.AddTriangle(first, first + 1 + i, first + 1 + (i + 1) % count);
        }

        // One joined line with soft sides: the overlay canvas has no antialiasing of its own.
        private static void Stroke(VertexHelper mesh, List<Vector2> points, float width, Color line, bool closed)
        {
            int count = points.Count, first = mesh.currentVertCount;
            if (count < 2) return;
            float inner = Mathf.Max(0f, (width - Feather) * 0.5f), outer = (width + Feather) * 0.5f;
            var clear = new Color(line.r, line.g, line.b, 0f);
            for (int i = 0; i < count; i++)
            {
                var before = closed || i > 0 ? points[i] - points[(i + count - 1) % count] : points[1] - points[0];
                var after = closed || i < count - 1 ? points[(i + 1) % count] - points[i] : before;
                Vector2 a = Vector2.Perpendicular(before.normalized), b = Vector2.Perpendicular(after.normalized);
                var across = (a + b).normalized;
                across /= Mathf.Max(0.4f, Vector2.Dot(across, a));
                mesh.AddVert(points[i] - across * outer, clear, Vector4.zero);
                mesh.AddVert(points[i] - across * inner, line, Vector4.zero);
                mesh.AddVert(points[i] + across * inner, line, Vector4.zero);
                mesh.AddVert(points[i] + across * outer, clear, Vector4.zero);
            }
            for (int i = 0; i < (closed ? count : count - 1); i++)
                for (int band = 0; band < 3; band++)
                {
                    int here = first + i * 4 + band, next = first + (i + 1) % count * 4 + band;
                    mesh.AddTriangle(here, here + 1, next + 1);
                    mesh.AddTriangle(here, next + 1, next);
                }
        }
    }
}
