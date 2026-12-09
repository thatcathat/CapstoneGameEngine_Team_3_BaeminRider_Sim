using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Shared, temporary danger geometry. Actors keep their existing road/sidewalk navigation.
    public sealed class DisasterDanger : MonoBehaviour
    {
        private static readonly List<DisasterDanger> active = new List<DisasterDanger>(2);
        private Vector3 start, end;
        private float radius;
        private bool live;
        public static bool Any => active.Count > 0;
        public void Set(Vector3 position, Vector3 heading, float reach, float width)
        {
            start = position; end = position + Vector3.ProjectOnPlane(heading, Vector3.up).normalized * reach;
            radius = Mathf.Max(1f, width);
            if (!live) { live = true; active.Add(this); }
        }
        public void Clear() { live = false; active.Remove(this); }
        private void OnDisable() => Clear();
        private void OnDestroy() => Clear();
        private Vector3 Closest(Vector3 point)
        {
            var delta = Vector3.ProjectOnPlane(end - start, Vector3.up);
            float t = delta.sqrMagnitude > 0.001f ? Mathf.Clamp01(Vector3.Dot(point - start, delta) / delta.sqrMagnitude) : 0f;
            return start + delta * t;
        }
        public static float Risk(Vector3 point)
        {
            float risk = 0f;
            for (int i = 0; i < active.Count; i++)
            {
                var area = active[i];
                if (area == null || !area.isActiveAndEnabled) continue;
                float distance = Vector3.ProjectOnPlane(point - area.Closest(point), Vector3.up).magnitude;
                risk = Mathf.Max(risk, Mathf.Clamp01(1f - distance / area.radius));
            }
            return risk;
        }
        public static bool TryGet(Vector3 point, out Vector3 away)
        {
            away = Vector3.zero; float strongest = 0f;
            for (int i = 0; i < active.Count; i++)
            {
                var area = active[i]; if (area == null || !area.isActiveAndEnabled) continue;
                var delta = Vector3.ProjectOnPlane(point - area.Closest(point), Vector3.up);
                float risk = 1f - delta.magnitude / area.radius;
                if (risk <= strongest) continue;
                strongest = risk; away = delta.sqrMagnitude > 0.001f ? delta.normalized : Vector3.right;
            }
            return strongest > 0f;
        }
        public static float RouteCost(Vector3[] points)
        {
            if (!Any || points == null || points.Length == 0) return 0f;
            float sum = 0f;
            const int samples = 6;
            for (int i = 0; i < samples; i++) sum += Risk(points[i * (points.Length - 1) / (samples - 1)]);
            return sum / samples + Risk(points[points.Length - 1]) * 0.5f;
        }
    }
}
