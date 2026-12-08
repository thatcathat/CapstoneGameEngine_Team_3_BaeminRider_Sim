using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Exact, shared geometry for candidate validation, map routes and the physical site's containment checks.
    internal static class MeteorFootprint
    {
        public static bool Contains(Vector2 point, IReadOnlyList<Vector2> polygon)
        {
            if (polygon == null || polygon.Count < 3) return false;
            bool inside = false;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                var a = polygon[j]; var b = polygon[i];
                var edge = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(point - a, edge) / Mathf.Max(1e-8f, edge.sqrMagnitude));
                if ((point - a - edge * t).sqrMagnitude <= 1e-8f) return true;
                if ((a.y > point.y) != (b.y > point.y)
                    && point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        public static bool Crosses(Vector2 a, Vector2 b, IReadOnlyList<Vector2> polygon)
        {
            if (polygon == null || polygon.Count < 3) return false;
            if (Contains(a, polygon) || Contains(b, polygon)) return true;
            for (int i = 0; i < polygon.Count; i++)
            {
                var c = polygon[i]; var d = polygon[(i + 1) % polygon.Count];
                float abC = Cross(b - a, c - a), abD = Cross(b - a, d - a);
                float cdA = Cross(d - c, a - c), cdB = Cross(d - c, b - c);
                if (abC * abD > 0f || cdA * cdB > 0f) continue;
                if (Mathf.Max(a.x, b.x) < Mathf.Min(c.x, d.x) || Mathf.Max(c.x, d.x) < Mathf.Min(a.x, b.x)
                    || Mathf.Max(a.y, b.y) < Mathf.Min(c.y, d.y) || Mathf.Max(c.y, d.y) < Mathf.Min(a.y, b.y)) continue;
                return true;
            }
            return false;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
