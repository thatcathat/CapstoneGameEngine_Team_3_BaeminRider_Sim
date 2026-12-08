using UnityEngine;

namespace DeliveryRider
{
    // #60 barbecue smoke: a street grill pours smoke across the road. Inside the plume the screen goes grey until
    // the rider rides out of it (or fans it with mashing); the smoke lingers a moment after leaving.
    public sealed class GrillSmokeHazard : FallHazard
    {
        [SerializeField] private Transform vent;
        [SerializeField] private Transform[] puffs = System.Array.Empty<Transform>();
        [Header("Test values")]
        [Tooltip("How far across the road the plume reaches (local -X).")]
        [SerializeField, Min(1f)] private float plumeLength = 6f;
        [SerializeField, Min(0.5f)] private float plumeHalfWidth = 2.2f;
        [SerializeField, Min(0.1f)] private float puffSeconds = 3f;
        [SerializeField, Min(0.1f)] private float maximumSeconds = 3.5f;
        [SerializeField, Min(0f)] private float lingerSeconds = 0.6f;
        [SerializeField, Min(0f)] private float secondsPerPress = 0.3f;
        [SerializeField] private string sizzleSound = "hydrant_spray";
        private MashEscape mash;
        private SmokeCover cover;
        private Vector3[] sizes;
        private float outsideTime;

        protected override void Begin()
        {
            sizes = new Vector3[puffs.Length];
            for (int i = 0; i < puffs.Length; i++) sizes[i] = puffs[i].localScale;
            mash = MashEscape.On(rider);
            mash.Pressed += OnPressed;
            mash.Released += OnReleased;
            cover = CoverOverlay.Create<SmokeCover>(transform, session);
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
            Puff();
            bool inside = InPlume();
            if (mash.IsHeld(this))
            {
                outsideTime = inside ? 0f : outsideTime + Time.deltaTime;
                if (outsideTime >= lingerSeconds) mash.Release(this);
                return;
            }
            if (!inside || !CanStrike) return;
            if (!rider.TryVarietyHit(this) || !mash.Hold(this, maximumSeconds, secondsPerPress, 1f, false)) return;
            Rearm();
            outsideTime = 0f;
            cover.Show(maximumSeconds + 0.3f);
            Sound(sizzleSound, vent.position);
        }

        // Puffs rise from the grill, swell and roll across the road (local -X).
        private void Puff()
        {
            float now = Time.time;
            for (int i = 0; i < puffs.Length; i++)
            {
                float t = Mathf.Repeat(now / puffSeconds + i / (float)puffs.Length, 1f);
                var local = new Vector3(-t * plumeLength, 0.4f + t * 1.6f + Mathf.Sin(now + i) * 0.2f, Mathf.Sin(now * 0.7f + i * 2f) * 0.8f * t);
                puffs[i].position = vent.position + transform.rotation * local;
                puffs[i].localScale = sizes[i] * (0.4f + t * 1.4f) * Mathf.Clamp01((1f - t) * 5f);
            }
        }

        private bool InPlume()
        {
            var local = transform.InverseTransformPoint(RiderCenter) - transform.InverseTransformPoint(vent.position);
            return local.x < 0.5f && local.x > -plumeLength && Mathf.Abs(local.z) < plumeHalfWidth && local.y < 4f;
        }

        private void OnPressed(Object source) { if (source == this && cover != null) cover.Press(); }
        private void OnReleased(Object source) { if (source == this && cover != null) cover.Hide(); }
    }
}
