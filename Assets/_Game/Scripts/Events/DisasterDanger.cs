using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Shared, temporary danger geometry. Actors keep their existing road/sidewalk navigation.
    public sealed class DisasterDanger : MonoBehaviour
    {
        private static readonly List<DisasterDanger> active = new List<DisasterDanger>(2);
        public const float SafeSeconds = 2f;
        private readonly Vector3[] course = new Vector3[7];
        private int courseCount;
        private Vector3 start, end;
        private float urgentRadius;
        private float radius;
        private bool live;
        public static bool Any => active.Count > 0;
        public void Set(Vector3 position, Vector3 heading, float reach, float width, bool urgent = true)
        {
            start = position; end = position + Vector3.ProjectOnPlane(heading, Vector3.up).normalized * reach;
            radius = Mathf.Max(1f, width);
            urgentRadius = urgent ? radius : 0f;
            courseCount = 0;
            if (!live) { live = true; active.Add(this); }
        }
        internal void SetCourse(Vector3 body, DinosaurRoute route, float distance, float ahead, float width)
        {
            Set(body, Vector3.zero, 0f, width);
            urgentRadius = radius * 0.7f;
            course[0] = body;
            courseCount = course.Length;
            for (int i = 1; i < courseCount; i++)
                route.Sample(Mathf.Min(route.Length, distance + ahead * i / (courseCount - 1)), out course[i], out _);
        }

        public void Clear() { live = false; active.Remove(this); }
        private void OnDisable() => Clear();
        private void OnDestroy() => Clear();
        private Vector3 Closest(Vector3 point)
        {
            if (courseCount == 0) return ClosestOnSegment(point, start, end);
            var best = course[0];
            float closest = float.PositiveInfinity;
            for (int i = 1; i < courseCount; i++)
            {
                var p = ClosestOnSegment(point, course[i - 1], course[i]);
                float sq = Flat(point - p).sqrMagnitude;
                if (sq < closest) { closest = sq; best = p; }
            }
            return best;
        }

        private static Vector3 Flat(Vector3 value) => Vector3.ProjectOnPlane(value, Vector3.up);
        private static Vector3 ClosestOnSegment(Vector3 point, Vector3 start, Vector3 end)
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
                risk += Mathf.Clamp01(1f - distance / area.radius);
            }
            return risk;
        }
        public static bool IsUrgent(Vector3 point)
        {
            foreach (var area in active)
            {
                if (area == null || !area.isActiveAndEnabled || area.urgentRadius <= 0f) continue;
                var closest = area.courseCount > 0 ? area.start : area.Closest(point);
                if (Flat(point - closest).sqrMagnitude < area.urgentRadius * area.urgentRadius) return true;
            }
            return false;
        }

        public static bool TryGet(Vector3 point, out Vector3 away)
        {
            away = Vector3.zero; float strongest = 0f;
            for (int i = 0; i < active.Count; i++)
            {
                var area = active[i]; if (area == null || !area.isActiveAndEnabled) continue;
                if (area.urgentRadius <= 0f) continue;
                var delta = Flat(point - (area.courseCount > 0 ? area.start : area.Closest(point)));
                float risk = 1f - delta.magnitude / area.urgentRadius;
                if (risk <= strongest) continue;
                strongest = risk; away = delta.sqrMagnitude > 0.001f ? delta.normalized : Vector3.right;
            }
            if (strongest <= 0f) return false;
            // Pick the exit with the least combined danger, not simply the nearest source's opposite heading.
            var preferred = away;
            float safest = float.PositiveInfinity;
            for (int i = 0; i < 8; i++)
            {
                var heading = Quaternion.AngleAxis(i * 45f, Vector3.up) * preferred;
                float cost = SegmentCost(point, point + heading * 8f);
                if (cost < safest) { safest = cost; away = heading; }
            }
            return true;
        }
        internal static float SegmentCost(Vector3 from, Vector3 to)
        {
            if (!Any) return 0f;
            float sum = 0f, peak = 0f;
            for (int i = 1; i <= 4; i++)
            {
                float risk = Risk(Vector3.Lerp(from, to, i * 0.25f));
                sum += risk; peak = Mathf.Max(peak, risk);
            }
            return sum * 0.25f + peak * 0.4f + Risk(to) * 0.5f;
        }

        internal static float GroundTravelTime(Vector3[] points)
        {
            float time = 0f;
            for (int i = 1; i < points.Length; i++)
            {
                float length = Vector3.Distance(points[i - 1], points[i]);
                int samples = Mathf.Clamp(Mathf.CeilToInt(length / 3f), 1, 12);
                for (int j = 0; j < samples; j++)
                {
                    var feet = Vector3.Lerp(points[i - 1], points[i], (j + 0.5f) / samples);
                    time += length / samples / Mathf.Max(0.1f, WetMudHazard.SpeedScaleAt(feet));
                }
            }
            return time;
        }

        public static float RouteCost(Vector3[] points)
        {
            if (!Any || points == null || points.Length == 0) return 0f;
            float sum = 0f, peak = 0f;
            int count = 0;
            for (int i = 1; i < points.Length; i++)
            {
                int samples = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(points[i - 1], points[i]) / 3f), 1, 16);
                for (int j = 1; j <= samples; j++)
                {
                    float risk = Risk(Vector3.Lerp(points[i - 1], points[i], (float)j / samples));
                    sum += risk; peak = Mathf.Max(peak, risk); count++;
                }
            }
            return sum / Mathf.Max(1, count) + peak * 0.4f + Risk(points[points.Length - 1]) * 0.5f;
        }
    }

    // For ground actors without a lane graph. Only take a short, supported, open-zone route.
    internal sealed class GroundEvacuation
    {
        private readonly RaycastHit[] hits = new RaycastHit[24];
        private float scanAt, safeAt;
        private Vector3 destination;
        private bool active;

        public void Reset() { active = false; scanAt = safeAt = 0f; }

        public bool TryMove(Component actor, DeliverySession session, Vector3 feet, Vector3 home, float leash,
            out Vector3 goal, out bool started)
        {
            goal = feet;
            started = false;
            if (!active && !DisasterDanger.Any) return false;
            if (Time.time >= scanAt)
            {
                scanAt = Time.time + 0.35f;
                if (DisasterDanger.TryGet(feet, out var away))
                {
                    started = !active;
                    active = true;
                    safeAt = Time.time + DisasterDanger.SafeSeconds;
                    // Keep the current direction briefly, unless new danger or an obstacle invalidates it.
                    if (started || (destination - feet).sqrMagnitude < 0.35f
                        || DisasterDanger.Risk(destination) > 0.1f || !Clear(actor, feet, destination))
                        destination = FindGoal(actor, session, feet, home, leash, away);
                }
                else if (Time.time >= safeAt) { Reset(); return false; }
            }

            if (!active) return false;
            if ((destination - feet).sqrMagnitude > 0.04f && Clear(actor, feet, destination)
                && DisasterDanger.Risk(destination) <= DisasterDanger.Risk(feet) + 0.02f) goal = destination;
            return true;
        }

        private Vector3 FindGoal(Component actor, DeliverySession session, Vector3 from, Vector3 home, float leash, Vector3 away)
        {
            Vector3 best = from;
            float score = 2f * DisasterDanger.Risk(from);
            for (int distance = 3; distance <= leash; distance += 3)
            {
                for (int i = 0; i < 8; i++)
                {
                    var p = from + Quaternion.AngleAxis(i * 45f, Vector3.up) * away * distance;
                    if ((p - home).sqrMagnitude > leash * leash || !Supported(actor, p, out p)) continue;
                    if (session != null && session.ZoneMap != null && !session.IsZoneOpen(session.ZoneMap.ZoneAt(p))) continue;
                    if (!Clear(actor, from, p)) continue;
                    float cost = DisasterDanger.SegmentCost(from, p) + DisasterDanger.Risk(p) * 1.5f;
                    cost += distance * (0.012f + (1f - WetMudHazard.SpeedScaleAt(Vector3.Lerp(from, p, 0.5f))) * 0.016f);
                    if (cost >= score) continue;
                    score = cost;
                    best = p;
                }
            }
            return best;
        }

        private bool Clear(Component actor, Vector3 from, Vector3 to)
        {
            var delta = to - from;
            float length = delta.magnitude;
            if (length < 0.04f) return true;
            var lift = Vector3.up * 0.48f;
            int count = Physics.CapsuleCastNonAlloc(from + lift, from + Vector3.up * 1.2f,
                0.27f, delta / length, hits, length, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (!h.transform.IsChildOf(actor.transform) && h.normal.y < 0.65f) return false;
            }
            for (int i = 1; i <= Mathf.CeilToInt(length); i++)
                if (!Supported(actor, from + delta * Mathf.Min(1f, i / length), out _)) return false;
            return true;
        }

        private bool Supported(Component actor, Vector3 sample, out Vector3 feet)
        {
            feet = sample;
            int count = Physics.RaycastNonAlloc(sample + Vector3.up * 0.6f, Vector3.down, hits,
                1.3f, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.rigidbody != null || h.transform.IsChildOf(actor.transform) || h.normal.y < 0.65f || h.distance >= nearest) continue;
                nearest = h.distance; feet = h.point;
            }
            return count < hits.Length && !float.IsPositiveInfinity(nearest);
        }
    }
}
