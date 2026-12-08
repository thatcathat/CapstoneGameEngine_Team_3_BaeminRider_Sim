using UnityEngine;

namespace DeliveryRider
{
    // #54 roof snow: a snowy awning at the road edge trembles as the rider nears and dumps its snow on anyone passing
    // under it. The rider becomes a snowman that can only waddle; mashing (Space/F/click) chips the snow off.
    public sealed class RoofSnowHazard : FallHazard
    {
        [SerializeField] private Transform mound, snowball, snowman, shadow;
        [SerializeField] private FallDebris lumps;
        [Tooltip("Point on the ground under the awning's front edge, local.")]
        [SerializeField] private Vector3 dropPoint = new Vector3(0f, 0f, 1.2f);
        [Header("Test values")]
        [SerializeField, Min(0.5f)] private float warnRadius = 7f;
        [SerializeField, Min(0.1f)] private float fallSeconds = 0.35f;
        [SerializeField, Min(0.05f)] private float hitRadius = 0.6f;
        [SerializeField, Min(0.1f)] private float holdSeconds = 4f;
        [SerializeField, Min(0f)] private float secondsPerPress = 0.35f;
        [SerializeField, Range(0f, 1f)] private float waddleSpeedScale = 0.25f;
        [SerializeField] private string dumpSound = "cargo_throw", hitSound = "melon_hit", burstSound = "hydrant_spray";
        private MashEscape mash;
        private Vector3 moundHome, fallFrom;
        private float fallTime, wobble;
        private bool falling;

        protected override void Begin()
        {
            moundHome = mound.localPosition;
            snowball.gameObject.SetActive(false);
            snowman.gameObject.SetActive(false);
            shadow.gameObject.SetActive(false);
            mash = MashEscape.On(rider);
            mash.Pressed += OnPressed;
            mash.Released += OnReleased;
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
            var under = transform.TransformPoint(dropPoint);
            bool armed = CanStrike && !falling && mound.gameObject.activeSelf;
            mound.localPosition = moundHome + (armed && RiderWithin(under, warnRadius) ? Random.insideUnitSphere * 0.04f : Vector3.zero);
            if (armed && RiderWithin(under, triggerRadius)) Dump();
            if (falling) Fall(Time.deltaTime);
            if (!mound.gameObject.activeSelf && !falling && !snowman.gameObject.activeSelf && CanStrike) mound.gameObject.SetActive(true);
        }

        private void LateUpdate()
        {
            if (!snowman.gameObject.activeSelf) return;
            wobble = Mathf.MoveTowards(wobble, 0f, Time.deltaTime * 60f);
            snowman.position = RiderFeet;
            snowman.rotation = rider.transform.rotation * Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 30f) * wobble);
        }

        private void Dump()
        {
            Rearm();
            mound.gameObject.SetActive(false);
            fallFrom = mound.position;
            snowball.position = fallFrom;
            snowball.gameObject.SetActive(true);
            fallTime = 0f;
            falling = true;
            Sound(dumpSound, fallFrom);
        }

        private void Fall(float dt)
        {
            fallTime += dt;
            float t = Mathf.Clamp01(fallTime / fallSeconds);
            var target = PredictFeet(fallSeconds - fallTime, 2f) + Vector3.up * 1.4f;
            snowball.position = Vector3.Lerp(fallFrom, target, t * t);
            PlaceShadow(shadow, Ground(snowball.position), 1.4f, t);
            if (Touches(snowball.position, hitRadius)) { Land(true); return; }
            if (t >= 1f) Land(false);
        }

        private void Land(bool onRider)
        {
            falling = false;
            snowball.gameObject.SetActive(false);
            shadow.gameObject.SetActive(false);
            Sound(hitSound, snowball.position);
            if (onRider && rider.TryVarietyHit(this) && mash.Hold(this, holdSeconds, secondsPerPress, waddleSpeedScale))
            {
                snowman.localScale = Vector3.one;
                snowman.gameObject.SetActive(true);
                return;
            }
            if (lumps != null) lumps.Burst(snowball.position, Vector3.zero, Ground(snowball.position).y + 0.05f);
        }

        private void OnPressed(Object source)
        {
            if (source != this) return;
            wobble = 18f;
            snowman.localScale *= 0.94f;
            if (lumps != null) lumps.Burst(snowman.position + Vector3.up * 1.2f, Vector3.zero, RiderFeet.y);
        }

        private void OnReleased(Object source)
        {
            if (source != this || snowman == null || !snowman.gameObject.activeSelf) return;
            snowman.gameObject.SetActive(false);
            Sound(burstSound, snowman.position);
            if (lumps != null) lumps.Burst(snowman.position + Vector3.up * 1f, Vector3.zero, snowman.position.y);
        }
    }
}
