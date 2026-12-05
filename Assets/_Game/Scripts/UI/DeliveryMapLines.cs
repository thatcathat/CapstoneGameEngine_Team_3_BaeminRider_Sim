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

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Path(vh, Future, 2f, new Color32(179, 197, 173, 220));
            Path(vh, Route, 7f, new Color32(255, 254, 248, 240));
            Path(vh, Route, 3.5f, RouteColor);
            for (int i = 0; i + 1 < Leaders.Count; i += 2) Segment(vh, Leaders[i], Leaders[i + 1], 1f, new Color32(84, 128, 113, 180));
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
