using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Fall: a handful of visual pieces (pot shards, snow lumps, box flaps, sparks) thrown out from a
    // point with gravity, then hidden. Pieces are children of the event so they vanish with it.
    public sealed class FallDebris : MonoBehaviour
    {
        [SerializeField] private Transform[] pieces = System.Array.Empty<Transform>();
        [Header("Test values")]
        [SerializeField, Min(0f)] private float spread = 4f;
        [SerializeField, Min(0f)] private float lift = 4f;
        [SerializeField, Min(0.1f)] private float seconds = 1.1f;
        [SerializeField, Min(0f)] private float spinDegrees = 540f;
        [SerializeField, Min(0f)] private float gravity = 14f;
        private Vector3[] velocities, spins, scales;
        private float until, floorY;

        public void Configure(Transform[] parts) => pieces = parts;

        private void Awake()
        {
            velocities = new Vector3[pieces.Length];
            spins = new Vector3[pieces.Length];
            scales = new Vector3[pieces.Length];
            for (int i = 0; i < pieces.Length; i++) scales[i] = pieces[i] != null ? pieces[i].localScale : Vector3.one;
            Hide();
        }

        // Throws every piece out from origin; push adds a shared direction (for example the hit direction).
        public void Burst(Vector3 origin, Vector3 push = default, float floor = float.NegativeInfinity)
        {
            if (velocities == null || velocities.Length != pieces.Length) Awake();
            floorY = float.IsNegativeInfinity(floor) ? origin.y - 3f : floor;
            until = Time.time + seconds;
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i] == null) continue;
                var dir = Random.insideUnitSphere;
                dir.y = Mathf.Abs(dir.y);
                velocities[i] = new Vector3(dir.x, 0f, dir.z) * spread + Vector3.up * (lift * Random.Range(0.6f, 1.2f)) + push;
                spins[i] = Random.onUnitSphere * spinDegrees;
                pieces[i].position = origin + dir * 0.2f;
                pieces[i].rotation = Random.rotation;
                pieces[i].localScale = scales[i];
                pieces[i].gameObject.SetActive(true);
            }
        }

        private void Update()
        {
            if (until <= 0f) return;
            if (Time.time >= until) { Hide(); return; }
            float dt = Time.deltaTime;
            for (int i = 0; i < pieces.Length; i++)
            {
                var piece = pieces[i];
                if (piece == null) continue;
                velocities[i] += Vector3.down * (gravity * dt);
                var next = piece.position + velocities[i] * dt;
                if (next.y < floorY) { next.y = floorY; velocities[i] = new Vector3(velocities[i].x * 0.5f, -velocities[i].y * 0.3f, velocities[i].z * 0.5f); }
                piece.position = next;
                piece.Rotate(spins[i] * dt, Space.World);
                float left = until - Time.time;
                if (left < 0.25f) piece.localScale *= Mathf.Max(0f, 1f - dt * 4f);
            }
        }

        private void Hide()
        {
            until = 0f;
            foreach (var piece in pieces) if (piece != null) piece.gameObject.SetActive(false);
        }
    }
}
