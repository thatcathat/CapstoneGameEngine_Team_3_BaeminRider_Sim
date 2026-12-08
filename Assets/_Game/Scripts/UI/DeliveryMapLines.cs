using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // UI geometry stays in viewport pixels, so zooming never enlarges the route strokes or pin leader lines.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class DeliveryMapLines : MaskableGraphic
    {
        public readonly List<Vector2> Route = new List<Vector2>(96);
        public readonly List<Vector2> Future = new List<Vector2>(96);
        public readonly List<Vector2> Leaders = new List<Vector2>(16);
        public Color RouteColor = new Color32(37, 151, 123, 255);
        public bool CallPreview;
        private static readonly Color RouteOutline = new Color32(255, 254, 248, 240);

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (CallPreview)
            {
                DashedApproach(vh);
                Path(vh, Future, 7f, RouteOutline);
                Path(vh, Future, 3.5f, RouteColor);
            }
            else
            {
                Path(vh, Future, 2f, new Color32(179, 197, 173, 220));
                Path(vh, Route, 7f, RouteOutline);
                Path(vh, Route, 3.5f, RouteColor);
            }
            for (int i = 0; i + 1 < Leaders.Count; i += 2)
            {
                var color = new Color32(84, 128, 113, 180);
                Segment(vh, Leaders[i], Leaders[i + 1], 1f, color);
                if (CallPreview)
                {
                    Disc(vh, Leaders[i], 3.4f, RouteOutline);
                    Disc(vh, Leaders[i], 2.3f, CartoonUiStyle.Ink);
                }
            }
        }

        private void DashedApproach(VertexHelper vh)
        {
            const float dash = 6f, gap = 5f;
            float remaining = dash;
            bool drawing = true;
            for (int i = 1; i < Route.Count; i++)
            {
                var start = Route[i - 1];
                var edge = Route[i] - start;
                float length = edge.magnitude;
                if (length < 0.001f) continue;
                var direction = edge / length;
                for (float offset = 0f; offset < length - 0.001f;)
                {
                    float step = Mathf.Min(length - offset, remaining);
                    if (drawing)
                    {
                        var a = start + direction * offset;
                        var b = start + direction * (offset + step);
                        Segment(vh, a, b, 6f, RouteOutline);
                        Segment(vh, a, b, 3f, RouteColor);
                    }
                    offset += step;
                    remaining -= step;
                    if (remaining < 0.001f)
                    {
                        drawing = !drawing;
                        remaining = drawing ? dash : gap;
                    }
                }
            }
        }

        private static void Path(VertexHelper vh, List<Vector2> path, float width, Color color)
        {
            for (int i = 0; i < path.Count; i++)
            {
                if (i > 0) Segment(vh, path[i - 1], path[i], width, color);
                Disc(vh, path[i], width * 0.5f, color);
            }
        }

        private static void Segment(VertexHelper vh, Vector2 a, Vector2 b, float width, Color color)
        {
            var d = b - a;
            if (d.sqrMagnitude < 0.01f) return;
            var n = new Vector2(-d.y, d.x).normalized * width * 0.5f;
            int i = vh.currentVertCount;
            vh.AddVert(a - n, color, Vector2.zero); vh.AddVert(a + n, color, Vector2.zero);
            vh.AddVert(b + n, color, Vector2.zero); vh.AddVert(b - n, color, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
        }

        private static void Disc(VertexHelper vh, Vector2 p, float r, Color color)
        {
            int i = vh.currentVertCount;
            vh.AddVert(p, color, Vector2.zero);
            for (int j = 0; j < 8; j++)
            {
                float angle = j * Mathf.PI / 4f;
                vh.AddVert(p + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r, color, Vector2.zero);
            }
            for (int j = 0; j < 8; j++) vh.AddTriangle(i, i + j + 1, i + (j + 1) % 8 + 1);
        }
    }
}
