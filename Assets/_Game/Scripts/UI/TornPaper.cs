using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // A receipt sheet torn at the top and bottom, with an ink outline and dashed rules across it.
    // Graphic does not bring its own renderer, and without one it silently draws nothing.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class TornPaper : MaskableGraphic
    {
        // Pixels on the receipt's own layout, shared with the flying paper (ReceiptSheet).
        public const int Teeth = 48;
        internal const float DesignWidth = 760f;
        public const float Edge = 4f, ToothHeight = 10f, Body = Edge + ToothHeight;
        private const float Border = 2.5f, Feather = 1f;
        // Serialized, so that a copy of the receipt (the flying paper's print) keeps its rules.
        [SerializeField] private float[] rules = System.Array.Empty<float>();
        [SerializeField] private float ruleSide;
        [SerializeField] private bool showRules = true;

        private float patternScale = 1f;
        public float PatternScale
        {
            set
            {
                if (Mathf.Approximately(patternScale, value)) return;
                patternScale = value;
                SetVerticesDirty();
            }
        }

        // Distances of the dashed rules from the top.
        public float[] Rules { set { rules = value; SetVerticesDirty(); } }
        public float RuleSide { set { ruleSide = value; SetVerticesDirty(); } }
        public bool ShowRules { set { if (showRules == value) return; showRules = value; SetVerticesDirty(); } }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var area = rectTransform.rect;
            float left = area.xMin + Edge * patternScale, right = area.xMax - Edge * patternScale;
            float top = area.yMax - Body * patternScale, bottom = area.yMin + Body * patternScale;
            float tooth = ToothHeight * patternScale;
            float pitch = (DesignWidth - 2f * Edge) / Teeth * patternScale;
            int teeth = Mathf.Max(1, Mathf.RoundToInt((right - left) / pitch));
            float step = (right - left) / teeth;
            Quad(mesh, new Vector2(left, bottom), new Vector2(left, top), new Vector2(right, top), new Vector2(right, bottom), color);
            for (int i = 0; i < teeth; i++)
            {
                float x = left + i * step;
                Tooth(mesh, new Vector2(x, top), new Vector2(x + step, top), tooth);
                Tooth(mesh, new Vector2(x, bottom), new Vector2(x + step, bottom), -tooth);
            }
            Line(mesh, new Vector2(left, bottom), new Vector2(left, top));
            Line(mesh, new Vector2(right, bottom), new Vector2(right, top));
            if (!showRules) return;
            var faint = (Color)CartoonUiStyle.Ink;
            faint.a = 0.35f;
            foreach (float rule in rules)
                for (float x = area.xMin + ruleSide; x < area.xMax - ruleSide; x += 13f)
                {
                    float y = area.yMax - rule, end = Mathf.Min(x + 8f, area.xMax - ruleSide);
                    Quad(mesh, new Vector2(x, y - 1f), new Vector2(x, y + 1f), new Vector2(end, y + 1f), new Vector2(end, y - 1f), faint);
                }
        }

        private void Tooth(VertexHelper mesh, Vector2 from, Vector2 to, float height)
        {
            var tip = new Vector2((from.x + to.x) * 0.5f, from.y + height);
            int first = mesh.currentVertCount;
            mesh.AddVert(from, color, Vector4.zero);
            mesh.AddVert(tip, color, Vector4.zero);
            mesh.AddVert(to, color, Vector4.zero);
            mesh.AddTriangle(first, first + 1, first + 2);
            Line(mesh, from, tip);
            Line(mesh, tip, to);
        }

        // An ink line with soft sides: the overlay canvas has no antialiasing of its own.
        private void Line(VertexHelper mesh, Vector2 from, Vector2 to)
        {
            var across = Vector2.Perpendicular((to - from).normalized);
            Color ink = CartoonUiStyle.Ink, clear = new Color(ink.r, ink.g, ink.b, 0f);
            float inner = (Border - Feather) * 0.5f * patternScale, outer = (Border + Feather) * 0.5f * patternScale;
            int first = mesh.currentVertCount;
            for (int i = 0; i < 4; i++)
            {
                var offset = across * (i == 0 ? -outer : i == 1 ? -inner : i == 2 ? inner : outer);
                var shade = i == 0 || i == 3 ? clear : ink;
                mesh.AddVert(from + offset, shade, Vector4.zero);
                mesh.AddVert(to + offset, shade, Vector4.zero);
            }
            for (int i = 0; i < 3; i++)
            {
                int a = first + i * 2;
                mesh.AddTriangle(a, a + 1, a + 3);
                mesh.AddTriangle(a, a + 3, a + 2);
            }
        }

        private static void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color shade)
        {
            int first = mesh.currentVertCount;
            mesh.AddVert(a, shade, Vector4.zero);
            mesh.AddVert(b, shade, Vector4.zero);
            mesh.AddVert(c, shade, Vector4.zero);
            mesh.AddVert(d, shade, Vector4.zero);
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first, first + 2, first + 3);
        }
    }
}
