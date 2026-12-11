using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // A flat colour over the whole screen with a round hole in it (DebtPrologue).
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class PrologueIris : MaskableGraphic
    {
        private const int Sides = 72;
        private const float SoftEdge = 1.5f;
        private Vector2 centre;
        private float hole, reach;

        // Pixels from the middle of the screen; reach must cover every corner.
        public void Set(Vector2 middle, float radius, float outer)
        {
            if (middle == centre && radius == hole && outer == reach) return;
            centre = middle;
            hole = radius;
            reach = outer;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper helper)
        {
            helper.Clear();
            Color32 full = color, clear = new Color32(full.r, full.g, full.b, 0);
            var origin = rectTransform.rect.center + centre;
            for (int i = 0; i <= Sides; i++)
            {
                float angle = i * 2f * Mathf.PI / Sides;
                var way = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                helper.AddVert(origin + way * hole, hole > 0f ? clear : full, Vector2.zero);
                helper.AddVert(origin + way * (hole + SoftEdge), full, Vector2.zero);
                helper.AddVert(origin + way * Mathf.Max(reach, hole + SoftEdge), full, Vector2.zero);
                if (i == 0) continue;
                int a = i * 3 - 3, b = i * 3;
                for (int ring = 0; ring < 2; ring++)
                {
                    helper.AddTriangle(a + ring, a + ring + 1, b + ring);
                    helper.AddTriangle(b + ring, a + ring + 1, b + ring + 1);
                }
            }
        }
    }
}
