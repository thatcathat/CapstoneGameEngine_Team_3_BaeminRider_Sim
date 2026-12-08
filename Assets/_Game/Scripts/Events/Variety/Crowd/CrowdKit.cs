using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryRider
{
    // events-trial Crowd pack: geometry helpers shared by the crowd, snatch and duel events.
    public static class CrowdKit
    {
        private static readonly Collider[] overlaps = new Collider[16];
        private static readonly float[] WallAngles = { 0f, 20f, -20f, 40f, -40f };

        public static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        public static float FlatDistance(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x, z = a.z - b.z;
            return Mathf.Sqrt(x * x + z * z);
        }

        public static Quaternion Facing(Vector3 direction, Quaternion fallback)
        {
            var flat = Flat(direction);
            return flat.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(flat) : fallback;
        }

        public static bool Live(DeliverySession session) => session != null && !session.IsPaused && !session.IsSettled && !session.IsMapOpen;

        // The rider's capsule reaches the sphere; jumping over a low figure clears it.
        public static bool Touches(Collider rider, Vector3 point, float radius)
            => rider != null && rider.enabled && (rider.ClosestPoint(point) - point).sqrMagnitude <= radius * radius;

        // The rider's capsule is within margin of another collider (a wide bar or float a single sphere cannot cover).
        public static bool Touches(Collider rider, Collider other, float margin)
        {
            if (rider == null || other == null || !rider.enabled || !other.enabled || !other.gameObject.activeInHierarchy) return false;
            var onOther = other.ClosestPoint(rider.bounds.center);
            var onRider = rider.ClosestPoint(onOther);
            return (onOther - onRider).sqrMagnitude <= margin * margin;
        }

        // Height of the rider's feet above a point's ground level.
        public static float FeetAbove(Collider rider, Vector3 groundPoint) => rider != null ? rider.bounds.min.y - groundPoint.y : 0f;

        public static Vector3 Ground(RoadNetwork ground, Vector3 p) => ground != null ? ground.OnGround(p, 0f) : p;

        // Free of buildings and props at body height. Moving bodies (people, cars, event figures) do not count.
        public static bool Clear(Vector3 feet, float radius = 0.3f)
        {
            int count = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * 0.55f, feet + Vector3.up * 1.45f, radius, overlaps,
                HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) if (overlaps[i].attachedRigidbody == null) return false;
            return true;
        }

        // Both kerbs of the road at a road-centre candidate, `beyond` metres past the carriageway edge; near is on the
        // candidate's side.
        public static void Kerbs(RoadNetwork ground, HazardCandidate spot, float beyond, out Vector3 near, out Vector3 far)
        {
            var across = spot.rotation * Vector3.right * ((spot.side < 0 ? -1f : 1f) * (spot.halfWidth + beyond));
            near = Ground(ground, spot.position + across);
            far = Ground(ground, spot.position - across);
        }

        // A building facade within reach of the kerb, looking outward: a door to come out of or to queue at.
        // inside > 0 puts the point inside the wall (figures appear from it), < 0 just outside.
        public static bool FindWall(Vector3 kerb, Vector3 outward, float reach, float inside, out Vector3 door)
        {
            door = default;
            float nearest = reach;
            bool found = false;
            var direction = Flat(outward).normalized;
            if (direction.sqrMagnitude < 0.01f) return false;
            foreach (float angle in WallAngles)
            {
                var ray = Quaternion.AngleAxis(angle, Vector3.up) * direction;
                if (!Physics.Raycast(kerb + Vector3.up, ray, out var hit, nearest, HazardPhysics.Everything, QueryTriggerInteraction.Ignore)) continue;
                for (var node = hit.transform; node != null; node = node.parent)
                {
                    if (!node.name.StartsWith("Building", System.StringComparison.OrdinalIgnoreCase) && node.name != "NeighborhoodBuildings") continue;
                    door = hit.point + ray * inside - Vector3.up;
                    nearest = hit.distance;
                    found = true;
                    break;
                }
            }
            return found;
        }

        // The open road along a theft candidate (the points the team's pigeon flies along), cut before a closed zone.
        public static Vector3[] RoadRoute(DeliverySession session, RoadNetwork ground, HazardCandidate spot, int count)
        {
            int open = session != null && session.ZoneMap != null
                ? PigeonSnatchHazard.OpenEscapePoints(spot, new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen), count) : count;
            var points = new Vector3[Mathf.Max(2, open)];
            for (int i = 0; i < points.Length; i++) points[i] = Ground(ground, PigeonSnatchHazard.EscapePoint(spot, i));
            return points;
        }
    }

    // A walked line of ground points, sampled by distance.
    public sealed class CrowdPolyline
    {
        private readonly Vector3[] points;
        private readonly float[] cumulative;
        public float Length { get; }

        public CrowdPolyline(Vector3[] linePoints)
        {
            points = linePoints;
            cumulative = new float[points.Length];
            for (int i = 1; i < points.Length; i++) cumulative[i] = cumulative[i - 1] + Vector3.Distance(points[i - 1], points[i]);
            Length = cumulative[cumulative.Length - 1];
        }

        public Vector3 Sample(float distance, out Vector3 forward)
        {
            if (points.Length < 2) { forward = Vector3.forward; return points.Length == 1 ? points[0] : Vector3.zero; }
            distance = Mathf.Clamp(distance, 0f, Length);
            int i = 1;
            while (i < points.Length - 1 && cumulative[i] < distance) i++;
            float span = Mathf.Max(0.0001f, cumulative[i] - cumulative[i - 1]);
            forward = CrowdKit.Flat(points[i] - points[i - 1]).normalized;
            if (forward.sqrMagnitude < 0.5f) forward = Vector3.forward;
            return Vector3.Lerp(points[i - 1], points[i], (distance - cumulative[i - 1]) / span);
        }

        // Flat distance from p to the line; along = distance along the line of the closest point.
        public float Closest(Vector3 p, out float along)
        {
            float best = float.PositiveInfinity;
            along = 0f;
            for (int i = 1; i < points.Length; i++)
            {
                var a = CrowdKit.Flat(points[i - 1]);
                var delta = CrowdKit.Flat(points[i]) - a;
                float t = Mathf.Clamp01(Vector3.Dot(CrowdKit.Flat(p) - a, delta) / Mathf.Max(0.0001f, delta.sqrMagnitude));
                float d = (a + delta * t - CrowdKit.Flat(p)).magnitude;
                if (d >= best) continue;
                best = d;
                along = Mathf.Lerp(cumulative[i - 1], cumulative[i], t);
            }
            return best;
        }
    }

    // Mash presses read from the devices, because the rider ignores its own punch and jump while an event holds it.
    public static class CrowdInput
    {
        public static int PressesThisFrame()
        {
            int presses = 0;
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.fKey.wasPressedThisFrame) presses++;
                if (keyboard.spaceKey.wasPressedThisFrame) presses++;
            }
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) presses++;
            return presses;
        }
    }
}
