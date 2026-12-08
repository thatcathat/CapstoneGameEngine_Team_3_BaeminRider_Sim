using UnityEngine;

namespace DeliveryRider
{
    // 24 Commuter rush: a subway exit on the sidewalk floods; commuters burst out in a fan and dash across the road.
    // Each commuter is a separate hazard, so a rider caught in the stream pinballs from one to the next. Wait for the
    // stream to pass or go round it. Placed on sidewalk spots whose forward faces the road.
    public sealed class CommuterRushHazard : RollActorHazard
    {
        [Header("Commuters (test values)")]
        [SerializeField] private Vector3 mouth = new Vector3(0f, 0f, -0.4f);
        [SerializeField, Range(0f, 180f)] private float spreadDegrees = 110f;
        [SerializeField] private Vector2 speedRange = new Vector2(6f, 8.5f);
        [SerializeField, Min(0f)] private float releaseInterval = 0.09f;
        [SerializeField, Min(1f)] private float travel = 13f;
        [SerializeField, Min(0.1f)] private float radius = 0.33f;
        [SerializeField, Min(0.1f)] private float height = 1.75f;
        [SerializeField, Min(0f)] private float knock = 6f;
        [SerializeField, Min(0f)] private float knockUp = 4.5f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.7f;
        private Vector3[] feet = System.Array.Empty<Vector3>(), headings = System.Array.Empty<Vector3>();
        private float[] speeds = System.Array.Empty<float>(), travelled = System.Array.Empty<float>();
        private bool[] hit = System.Array.Empty<bool>();

        protected override void Warn() => Sound("crowd_ambience", transform.position);

        protected override void Begin()
        {
            int n = actors.Length;
            if (feet.Length != n) { feet = new Vector3[n]; headings = new Vector3[n]; speeds = new float[n]; travelled = new float[n]; hit = new bool[n]; }
            var forward = Flat(transform.forward).normalized;
            var start = OnGround(transform.TransformPoint(mouth), 0.05f);
            for (int i = 0; i < n; i++)
            {
                float angle = n > 1 ? Mathf.Lerp(-spreadDegrees, spreadDegrees, (i * 7 % n) / (float)(n - 1)) * 0.5f : 0f;
                headings[i] = Quaternion.Euler(0f, angle + Random.Range(-6f, 6f), 0f) * forward;
                speeds[i] = Random.Range(speedRange.x, Mathf.Max(speedRange.x, speedRange.y));
                feet[i] = start;
                travelled[i] = 0f;
                hit[i] = false;
            }
        }

        protected override bool Step(float dt)
        {
            bool anyLeft = false;
            for (int i = 0; i < actors.Length; i++)
            {
                if (elapsed < i * releaseInterval) { anyLeft = true; continue; }
                if (travelled[i] >= travel) { if (actors[i].gameObject.activeSelf) Show(i, false); continue; }
                if (!actors[i].gameObject.activeSelf) Show(i, true);
                anyLeft = true;
                float move = speeds[i] * dt;
                travelled[i] += move;
                var from = feet[i];
                feet[i] = OnGround(from + headings[i] * move, 0.05f);
                float stride = (elapsed * 3f + i * 0.31f) * Mathf.PI;
                actors[i].SetPositionAndRotation(feet[i] + Vector3.up * (Mathf.Abs(Mathf.Sin(stride)) * 0.1f), Quaternion.LookRotation(headings[i]) * Quaternion.Euler(10f, 0f, 0f));
                if (!hit[i] && Touches(from, feet[i], radius, height))
                {
                    hit[i] = true;
                    if (Crash(actors[i], headings[i] * knock + Vector3.up * knockUp, recoverySeconds)) AudioManager.Instance?.PlaySFX("muscleman_hit");
                }
            }
            return anyLeft;
        }
    }
}
