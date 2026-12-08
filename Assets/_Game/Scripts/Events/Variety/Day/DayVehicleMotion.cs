using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day: shared moves for the parked vehicles (#84 후진 트럭, #87 견인차). They are kinematic bodies
    // that drive straight along their own axis, stay on the ground, stop at walls and parked cars, and bowl walkers over.
    public static class DayVehicleMotion
    {
        private static readonly RaycastHit[] hits = new RaycastHit[16];

        // Parks a vehicle of the given half width at the curb of the candidate's road, facing the traffic on that side
        // (right-hand traffic). Alleys have no traffic: the vehicle stands in the middle.
        public static void ParkAtCurb(Transform vehicle, HazardCandidate spot, float halfWidth, float curbOverhang)
        {
            var along = Vector3.ProjectOnPlane(spot.rotation * Vector3.forward, Vector3.up).normalized;
            if (along.sqrMagnitude < 0.5f) along = Vector3.forward;
            var right = Vector3.Cross(Vector3.up, along);
            float side = spot.side < 0 ? -1f : 1f;
            // Edge candidates sit 0.8 m inside the road edge (HazardSlotInstaller), so the centre line is found from there.
            var centre = spot.position - right * side * Mathf.Max(0f, spot.halfWidth - 0.8f);
            float offset = spot.alley ? 0f : Mathf.Max(0f, spot.halfWidth - halfWidth + curbOverhang);
            vehicle.SetPositionAndRotation(centre + right * side * offset, Quaternion.LookRotation(along * side, Vector3.up));
        }

        // The highest fixed surface under a point that a vehicle could stand on (not a roof above it).
        public static float Ground(Vector3 position, Collider[] own)
        {
            int count = Physics.RaycastNonAlloc(position + Vector3.up * 2f, Vector3.down, hits, 6f, 1, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                var c = hits[i].collider;
                if (c.attachedRigidbody != null || System.Array.IndexOf(own, c) >= 0) continue;
                if (hits[i].point.y <= position.y + 0.6f) best = Mathf.Max(best, hits[i].point.y);
            }
            return float.IsNegativeInfinity(best) ? position.y : best;
        }

        // Free distance along a direction, up to reach: walls, fixed props and traffic cars stop it; the rider, walkers,
        // loose cargo and the vehicle itself do not.
        public static float Clearance(Vector3 from, Vector3 direction, float reach, float radius, Collider[] own, Rigidbody rider)
        {
            if (reach <= 0f) return 0f;
            int count = Physics.SphereCastNonAlloc(from, radius, direction.normalized, hits, reach, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            float best = reach;
            for (int i = 0; i < count; i++)
            {
                var c = hits[i].collider;
                if (System.Array.IndexOf(own, c) >= 0) continue;
                var other = c.attachedRigidbody;
                if (other != null && (other == rider || !other.TryGetComponent<TrafficCar>(out _))) continue;
                if (hits[i].distance <= 0f) continue;
                best = Mathf.Min(best, hits[i].distance);
            }
            return best;
        }

        // A walker touched by a moving vehicle is thrown aside like by a car.
        public static void Bowl(Collision collision, Vector3 velocity)
        {
            if (velocity.sqrMagnitude < 4f) return;
            var person = collision.collider.GetComponentInParent<TrafficPedestrian>();
            if (person == null) return;
            var point = collision.contactCount > 0 ? collision.GetContact(0).point : collision.transform.position;
            var away = Vector3.ProjectOnPlane(person.transform.position - point + velocity * 0.1f, Vector3.up).normalized;
            person.TryHazardKnock(velocity * 0.6f + away * 3f + Vector3.up * 4f);
        }
    }
}
