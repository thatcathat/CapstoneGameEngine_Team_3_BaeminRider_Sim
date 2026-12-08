using UnityEngine;

namespace DeliveryRider
{
    // #58 bubble machine: a shop's bubble machine blows a stream of bubbles across the road. Riding through the stream
    // fills the screen with bubbles for a couple of seconds; mashing (Space/F/click) pops them faster.
    public sealed class BubbleMachineHazard : FallHazard
    {
        [SerializeField] private Transform nozzle;
        [SerializeField] private Transform[] bubbles = System.Array.Empty<Transform>();
        [Header("Test values")]
        [Tooltip("How far across the road the stream reaches (local +Z).")]
        [SerializeField, Min(1f)] private float streamLength = 7f;
        [SerializeField, Min(0.1f)] private float streamSeconds = 4f;
        [SerializeField, Min(0.1f)] private float coverSeconds = 2.8f;
        [SerializeField, Min(0f)] private float secondsPerPress = 0.25f;
        [SerializeField, Min(1)] private int popsPerPress = 4;
        [SerializeField] private string blowSound = "hydrant_spray";
        private MashEscape mash;
        private BubbleCover cover;
        private float[] offsets;
        private Vector3[] sizes;

        protected override void Begin()
        {
            offsets = new float[bubbles.Length];
            sizes = new Vector3[bubbles.Length];
            for (int i = 0; i < bubbles.Length; i++) { offsets[i] = i / (float)bubbles.Length; sizes[i] = bubbles[i].localScale; }
            mash = MashEscape.On(rider);
            mash.Pressed += OnPressed;
            mash.Released += OnReleased;
            cover = CoverOverlay.Create<BubbleCover>(transform, session);
            cover.Configure(popsPerPress);
        }

        private void OnDestroy()
        {
            if (mash == null) return;
            mash.Pressed -= OnPressed;
            mash.Released -= OnReleased;
        }

        private void Update()
        {
            if (!Live) return;
            Blow();
            if (cover.Showing && cover.Cleared) mash.Release(this);
            if (!CanStrike || !InStream()) return;
            if (!rider.TryVarietyHit(this) || !mash.Hold(this, coverSeconds, secondsPerPress, 1f, false)) return;
            Rearm();
            cover.Show(coverSeconds + 0.3f);
            Sound(blowSound, RiderHead);
        }

        // Bubbles leave the nozzle, wobble across the road while rising, then start over.
        private void Blow()
        {
            float now = Time.time;
            for (int i = 0; i < bubbles.Length; i++)
            {
                float t = Mathf.Repeat(now / streamSeconds + offsets[i], 1f);
                var local = new Vector3(Mathf.Sin(now * 2f + i) * 0.6f * t, t * 2.2f + Mathf.Sin(now * 3f + i * 1.3f) * 0.2f, t * streamLength);
                bubbles[i].position = nozzle.TransformPoint(Vector3.zero) + transform.rotation * local;
                bubbles[i].localScale = sizes[i] * Mathf.Clamp01(t * 6f) * (t > 0.92f ? (1f - t) / 0.08f : 1f);
            }
        }

        private bool InStream()
        {
            var origin = nozzle.position;
            var along = Flat(transform.forward).normalized;
            var offset = RiderCenter - origin;
            float d = Vector3.Dot(offset, along);
            if (d < 0f || d > streamLength) return false;
            var side = Flat(offset - along * d);
            return side.magnitude < 1.6f && offset.y < 3.5f;
        }

        private void OnPressed(Object source) { if (source == this && cover != null) cover.Press(); }
        private void OnReleased(Object source) { if (source == this && cover != null) cover.Hide(); }
    }
}
