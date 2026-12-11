using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // Everything ScreenFx draws over the street, as one flat-coloured mesh made anew each frame it is needed: soft rims,
    // speed lines, the dark sheet with one clear spot, paper scraps and the dizzy stars. Units are 1080-high canvas
    // units from the middle of the screen, y up.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ScreenFxGraphic : MaskableGraphic
    {
        private const float Height = 1080f, Far = 3000f, Turn = 2f * Mathf.PI;
        private const int Sides = 64;
        private readonly List<UIVertex> vertices = new List<UIVertex>(1024);
        private readonly List<int> triangles = new List<int>(3072);
        private bool wasEmpty = true;

        public float Width => rectTransform.rect.width;

        public void Clear() { vertices.Clear(); triangles.Clear(); }

        public void Apply()
        {
            bool empty = vertices.Count == 0;
            if (!empty || !wasEmpty) SetVerticesDirty();
            wasEmpty = empty;
        }

        protected override void OnPopulateMesh(VertexHelper helper)
        {
            helper.Clear();
            if (vertices.Count > 0) helper.AddUIVertexStream(vertices, triangles);
        }

        // A soft coloured edge. toward: that side is thicker (screen direction); oneSide: only that side is drawn.
        public void Rim(Color tint, float depth, float alpha, Vector2 toward = default, bool oneSide = false)
        {
            if (depth < 2f || alpha <= 0.01f) return;
            float stretch = Width / Height, outer = Height * 0.74f, inner = Mathf.Max(0f, outer - depth * 2.4f);
            var centre = -Vector2.Scale(toward, oneSide ? new Vector2(3.2f, 1.6f) : new Vector2(0.9f, 0.7f)) * depth;
            int first = vertices.Count;
            for (int i = 0; i <= Sides; i++)
            {
                var way = Way(i * Turn / Sides);
                float share = oneSide ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.85f, Vector2.Dot(way, toward))) : 1f;
                var reach = new Vector2(way.x * stretch, way.y);
                Vertex(centre + reach * inner, tint, 0f);
                Vertex(centre + reach * outer, tint, alpha * share);
                Vertex(centre + reach * Far, tint, alpha * share);
                if (i > 0) Rings(first + (i - 1) * 3);
            }
        }

        // Wedges pointing at `at`, redrawn 14 times a second. from: where they start, as a share of the screen's radius.
        public void Lines(Color tint, float alpha, float from, float width, float time, Vector2 at, int count = 46)
        {
            if (alpha <= 0.01f) return;
            int beat = Mathf.FloorToInt(time * 14f) % 512;
            float radius = new Vector2(Width, Height).magnitude * 0.62f;
            for (int i = 0; i < count; i++)
            {
                var way = Way((i + Chance(i, beat)) / count * Turn);
                var side = new Vector2(-way.y, way.x) * (width * (0.4f + Chance(i, beat + 600)));
                Vertex(at + way * (radius * (from + Chance(i, beat + 1200) * 0.24f)), tint, alpha);
                Vertex(at + way * (radius * 1.3f) + side, tint, alpha);
                Vertex(at + way * (radius * 1.3f) - side, tint, alpha);
                Triangle(vertices.Count - 3, vertices.Count - 2, vertices.Count - 1);
            }
        }

        // Dark everywhere but a round spot.
        public void Spot(Color tint, Vector2 at, float radius, float alpha)
        {
            if (alpha <= 0.01f) return;
            int first = vertices.Count;
            for (int i = 0; i <= Sides; i++)
            {
                var way = Way(i * Turn / Sides);
                Vertex(at + way * radius, tint, 0f);
                Vertex(at + way * (radius * 1.35f), tint, alpha);
                Vertex(at + way * Far, tint, alpha);
                if (i > 0) Rings(first + (i - 1) * 3);
            }
        }

        // Paper scraps thrown up from both lower corners.
        public void Confetti(float age, int count, Color[] colors)
        {
            if (age < 0f || age > 2.6f) return;
            for (int i = 0; i < count; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                float x = side * (Width * 0.5f + 20f) - side * (180f + Chance(i, 1) * 620f) * age * (1f - age * 0.13f);
                float y = -Height * 0.5f - 20f + (900f + Chance(i, 2) * 900f) * age - 820f * age * age;
                if (y < -Height * 0.5f - 40f) continue;
                float spin = Chance(i, 3) * 6f + age * (5f + Chance(i, 4) * 7f), size = 17f + Chance(i, 5) * 17f;
                var along = Way(spin);
                var half = new Vector2(size * 0.5f, size * 0.32f * (Mathf.Abs(Mathf.Cos(spin * 1.3f)) * 0.8f + 0.2f));
                Scrap(new Vector2(x, y), along, half + Vector2.one * 2.5f, CartoonUiStyle.Ink);
                Scrap(new Vector2(x, y), along, half, colors[Mathf.FloorToInt(Chance(i, 6) * colors.Length) % colors.Length]);
            }
        }

        // Stars circling a head.
        public void Dizzy(Vector2 at, float time, float alpha)
        {
            if (alpha <= 0.01f) return;
            const int count = 4;
            for (int i = 0; i < count; i++)
            {
                float angle = time * 5f + i * Turn / count, size = 19f - 5f * Mathf.Sin(angle);
                var middle = at + new Vector2(Mathf.Cos(angle) * 92f, Mathf.Sin(angle) * 24f);
                Star(middle, size + 5f, time, CartoonUiStyle.Ink, alpha);
                Star(middle, size, time, CartoonUiStyle.Yellow, alpha);
            }
        }

        private void Star(Vector2 at, float size, float turn, Color tint, float alpha)
        {
            int middle = vertices.Count;
            Vertex(at, tint, alpha);
            for (int i = 0; i < 10; i++)
                Vertex(at + Way(i * Turn / 10f + turn) * (i % 2 == 0 ? size : size * 0.46f), tint, alpha);
            for (int i = 0; i < 10; i++) Triangle(middle, middle + 1 + i, middle + 1 + (i + 1) % 10);
        }

        private void Scrap(Vector2 at, Vector2 along, Vector2 half, Color tint)
        {
            var right = along * half.x;
            var up = new Vector2(-along.y, along.x) * half.y;
            int first = vertices.Count;
            Vertex(at - right - up, tint, 1f);
            Vertex(at - right + up, tint, 1f);
            Vertex(at + right + up, tint, 1f);
            Vertex(at + right - up, tint, 1f);
            Triangle(first, first + 1, first + 2);
            Triangle(first, first + 2, first + 3);
        }

        // Two bands between three rings of vertices; first is the inner vertex of the earlier spoke.
        private void Rings(int first)
        {
            for (int ring = first; ring < first + 2; ring++)
            {
                Triangle(ring, ring + 1, ring + 3);
                Triangle(ring + 3, ring + 1, ring + 4);
            }
        }

        private void Vertex(Vector2 at, Color tint, float alpha)
        {
            var vertex = UIVertex.simpleVert;
            vertex.position = rectTransform.rect.center + at;
            tint.a = Mathf.Clamp01(alpha);
            vertex.color = tint;
            vertices.Add(vertex);
        }

        private void Triangle(int a, int b, int c) { triangles.Add(a); triangles.Add(b); triangles.Add(c); }
        private static Vector2 Way(float angle) => new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        // The same number for the same pair every time, so a scrap keeps its path without being stored.
        private static float Chance(int index, int salt) => Mathf.Repeat(Mathf.Sin(index * 127.1f + salt * 311.7f) * 4375.85f, 1f);
    }
}
