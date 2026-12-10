using UnityEngine;

namespace DeliveryRider
{
    public sealed partial class RiderMotor
    {
        [SerializeField, Min(0f)] private float maximumCurbStep = 0.30f;
        private const float CurbSkin = 0.012f, MinimumCurbChange = 0.035f;
        private readonly Collider[] curbOverlaps = new Collider[16];

        // Keep the Rigidbody's horizontal motion and contacts. Only adjust height for a
        // verified low step, and let the usual motion code handle the velocity afterwards.
        private bool TryFollowCurb(Vector3 horizontal, Vector3 currentNormal, out Vector3 normal, out float descent)
        {
            normal = currentNormal;
            descent = 0f;
            Vector3 travel = horizontal * Time.fixedDeltaTime;
            float distance = travel.magnitude;
            if (capsule == null || maximumCurbStep < MinimumCurbChange || distance < 0.002f)
                return false;

            var bounds = capsule.bounds;
            float radius = Mathf.Min(bounds.extents.x, bounds.extents.z);
            float checkRadius = radius - CurbSkin;
            if (checkRadius <= 0f) return false;
            var foot = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            var axis = travel / distance;
            var lower = foot + Vector3.up * radius;
            var upper = bounds.center + Vector3.up * Mathf.Max(0f, bounds.extents.y - radius);
            float walkableY = Mathf.Cos(maximumSlope * Mathf.Deg2Rad);
            var raisedRay = Vector3.up * (maximumCurbStep + CurbSkin);

            // Probe the nose, not just the pivot. The capsule touches the riser
            // before its centre is above the sidewalk.
            if (TryCurbRiser(foot, axis, distance + radius + CurbSkin, out float obstacle)
                && TryCurbSurface(foot + raisedRay + axis * (obstacle + 0.06f), raisedRay.y + CurbSkin, walkableY, out var top))
            {
                float rise = top.point.y - foot.y;
                if (rise >= MinimumCurbChange && rise <= maximumCurbStep)
                {
                    var raised = Vector3.up * (rise + CurbSkin * 2f);
                    // Sweep up, across and onto the edge. Use the rounded foot's actual
                    // support height rather than jumping immediately to the top of the curb.
                    if (CurbSweepClear(lower, upper, checkRadius, raised)
                        && CurbSweepClear(lower + raised, upper + raised, checkRadius, travel)
                        && TryCurbSphereSupport(lower + raised + travel, checkRadius, raised.y + CurbSkin * 2f,
                            0.08f, out float support))
                    {
                        float lift = raised.y - support + CurbSkin;
                        var offset = Vector3.up * lift;
                        if (lift > 0.003f && CurbPoseClear(lower + offset, upper + offset, checkRadius)
                            && CurbSweepClear(lower + offset, upper + offset, checkRadius, travel))
                        {
                            body.position += offset;
                            normal = top.normal;
                            lastGroundPoint = top.point;
                            return true;
                        }
                    }
                }
            }

            float reach = Mathf.Min(groundReach, maximumCurbStep);
            if (reach < MinimumCurbChange
                || !TryCurbSurface(foot + raisedRay + travel, raisedRay.y + reach, walkableY, out var below))
                return false;

            float drop = foot.y - below.point.y;
            float slopeDrop = Vector3.Dot(currentNormal, travel) / Mathf.Max(0.01f, currentNormal.y);
            if (drop < Mathf.Max(MinimumCurbChange, slopeDrop + MinimumCurbChange) || drop > reach)
                return false;

            // Lead the descent by one physics step, only if the entire diagonal
            // path is clear. At an overlapping lip, wait for clearance rather than clip.
            if (TryCurbSphereSupport(lower + travel + Vector3.up * CurbSkin, checkRadius,
                    reach + 2f * CurbSkin, walkableY, out float aheadSupport))
            {
                float fall = aheadSupport - 2f * CurbSkin;
                var diagonal = travel + Vector3.down * fall;
                if (fall > 0.003f && CurbSweepClear(lower, upper, checkRadius, diagonal)
                    && CurbPoseClear(lower + diagonal, upper + diagonal, checkRadius))
                {
                    descent = fall;
                    normal = below.normal;
                    lastGroundPoint = below.point;
                    return true;
                }
            }

            // Once fully clear of the lip, close any small gap under the current foot.
            if (!TryCurbSphereSupport(lower + Vector3.up * CurbSkin, checkRadius, reach + CurbSkin,
                    walkableY, out float down))
                return false;

            float descend = down - 2f * CurbSkin;
            if (descend <= 0.003f) return false;
            var landing = Vector3.down * descend;
            if (!CurbSweepClear(lower, upper, checkRadius, landing)
                || !CurbPoseClear(lower + landing, upper + landing, checkRadius))
                return false;

            body.position += landing;
            normal = below.normal;
            lastGroundPoint = below.point;
            return true;
        }

        private bool TryCurbRiser(Vector3 foot, Vector3 axis, float distance, out float nearest)
        {
            nearest = float.PositiveInfinity;
            int count = Physics.RaycastNonAlloc(foot + Vector3.up * MinimumCurbChange, axis,
                bodyHits, distance, groundMask, QueryTriggerInteraction.Ignore);
            if (count == bodyHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var hit = bodyHits[i];
                if (CurbCollision(hit.collider) && hit.rigidbody == null && hit.normal.y < 0.45f
                    && Vector3.Dot(hit.normal, axis) < -0.15f)
                    nearest = Mathf.Min(nearest, hit.distance);
            }
            return !float.IsPositiveInfinity(nearest);
        }

        private bool TryCurbSurface(Vector3 origin, float distance, float minimumY, out RaycastHit closest)
        {
            closest = default;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, distance, groundMask, QueryTriggerInteraction.Ignore);
            if (count == groundHits.Length) return false;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = groundHits[i];
                if (!CurbCollision(hit.collider) || hit.rigidbody != null || hit.distance >= nearest) continue;
                nearest = hit.distance;
                closest = hit;
            }
            return nearest < float.PositiveInfinity && closest.normal.y >= minimumY;
        }

        private bool TryCurbSphereSupport(Vector3 centre, float radius, float distance, float minimumY, out float nearest)
        {
            nearest = float.PositiveInfinity;
            int count = Physics.SphereCastNonAlloc(centre, radius, Vector3.down, groundHits, distance,
                groundMask, QueryTriggerInteraction.Ignore);
            if (count == groundHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var hit = groundHits[i];
                if (CurbCollision(hit.collider) && hit.rigidbody == null && hit.normal.y >= minimumY && hit.distance > 0f)
                    nearest = Mathf.Min(nearest, hit.distance);
            }
            return !float.IsPositiveInfinity(nearest);
        }

        private bool CurbSweepClear(Vector3 lower, Vector3 upper, float radius, Vector3 displacement)
        {
            float distance = displacement.magnitude;
            int count = Physics.CapsuleCastNonAlloc(lower, upper, radius, displacement / distance,
                bodyHits, distance, ~0, QueryTriggerInteraction.Ignore);
            if (count == bodyHits.Length) return false;
            for (int i = 0; i < count; i++)
                if (CurbCollision(bodyHits[i].collider)) return false;
            return true;
        }

        private bool CurbPoseClear(Vector3 lower, Vector3 upper, float radius)
        {
            int count = Physics.OverlapCapsuleNonAlloc(lower, upper, radius, curbOverlaps, ~0, QueryTriggerInteraction.Ignore);
            if (count == curbOverlaps.Length) return false;
            for (int i = 0; i < count; i++)
                if (CurbCollision(curbOverlaps[i])) return false;
            return true;
        }

        private bool CurbCollision(Collider other)
            => other != null && other.attachedRigidbody != body && !other.transform.IsChildOf(transform)
                && !Physics.GetIgnoreLayerCollision(capsule.gameObject.layer, other.gameObject.layer)
                && !Physics.GetIgnoreCollision(capsule, other);
    }
}
