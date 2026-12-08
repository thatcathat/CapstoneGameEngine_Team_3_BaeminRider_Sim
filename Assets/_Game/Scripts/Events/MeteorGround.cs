using UnityEngine;

namespace DeliveryRider
{
    // One ground source for the warning, crater, fence, explosion and aftermath. Static roofs are never preferred.
    internal sealed class MeteorGround
    {
        private readonly LayerMask mask;
        private readonly float rayY;
        private readonly RaycastHit[] hits = new RaycastHit[32];
        public MeshCollider Collider { get; }

        public MeteorGround(Vector3 centre, LayerMask groundMask)
        {
            mask = groundMask;
            rayY = centre.y + 200f;
            var ray = new Ray(new Vector3(centre.x, rayY, centre.z), Vector3.down);
            float deepest = -1f;
            foreach (var candidate in Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!IsGround(candidate.name) || candidate.isTrigger || candidate.attachedRigidbody != null
                    || (mask.value & (1 << candidate.gameObject.layer)) == 0) continue;
                if (!candidate.Raycast(ray, out var hit, 400f) || hit.normal.y <= 0f || hit.distance <= deepest) continue;
                deepest = hit.distance;
                Collider = candidate;
            }
        }

        public static bool IsGround(string name) => name == "Ground" || name.StartsWith("DistrictGround");

        public float Height(Vector2 point, float fallback)
        {
            var ray = new Ray(new Vector3(point.x, rayY, point.y), Vector3.down);
            if (Collider != null && Collider.Raycast(ray, out var ground, 400f) && ground.normal.y > 0f) return ground.point.y;
            int count = Physics.RaycastNonAlloc(ray, hits, 400f, mask, QueryTriggerInteraction.Ignore);
            // An overfull non-alloc buffer has unspecified contents: use all hits for this rare fallback.
            var samples = count == hits.Length ? Physics.RaycastAll(ray, 400f, mask, QueryTriggerInteraction.Ignore) : hits;
            if (samples != hits) count = samples.Length;
            float deepest = -1f, y = fallback;
            for (int i = 0; i < count; i++)
            {
                var hit = samples[i];
                if (hit.rigidbody != null || hit.normal.y < 0.7f || hit.distance <= deepest) continue;
                deepest = hit.distance;
                y = hit.point.y;
            }
            return y;
        }
    }
}
