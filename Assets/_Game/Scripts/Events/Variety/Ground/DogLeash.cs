using UnityEngine;

namespace DeliveryRider
{
    // List 80 "강아지 산책줄" (jump): an owner stands at the road edge while their dog runs back and forth across the
    // road on a long leash, so the leash sweeps the lane at shin height. A rider whose feet meet the leash is yanked off
    // them sideways in the dog's direction; a jump at the right moment clears it.
    public sealed class DogLeash : GroundEvent
    {
        [SerializeField] private Transform owner;
        [SerializeField] private Transform dog;
        [SerializeField] private Transform leash;
        [Header("Test values")]
        [SerializeField, Min(0.1f)] private float dogSpeed = 3.6f;
        [SerializeField, Min(0f)] private float edgeInset = 0.6f;
        [SerializeField, Min(0f)] private float handHeight = 0.95f;
        [SerializeField, Min(0f)] private float collarHeight = 0.35f;
        [SerializeField, Min(0f)] private float leashClearance = 0.12f;
        [SerializeField, Min(0f)] private float yankSpeed = 9f;
        [SerializeField, Min(0f)] private float upwardSpeed = 6f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.8f;
        [SerializeField, Min(0.1f)] private float pauseSeconds = 0.5f;

        private bool armed = true;
        private float ownerX, farX, dogX, direction = 1f, pausedUntil;

        // The owner goes to one road edge; the dog runs to the other and back.
        protected override void Begin()
        {
            float half = placed && spot.halfWidth > 0.5f ? spot.halfWidth : 3f;
            float side = placed && spot.side != 0 ? spot.side : 1f;
            ownerX = side * Mathf.Max(0.5f, half - edgeInset);
            farX = -ownerX;
            dogX = Mathf.Lerp(ownerX, farX, Random.value);
            direction = Mathf.Sign(farX - dogX);
            if (owner != null) owner.localPosition = new Vector3(ownerX, 0f, 0f);
        }

        private Vector3 Hand => transform.TransformPoint(new Vector3(ownerX - Mathf.Sign(ownerX) * 0.3f, handHeight, 0f));
        private Vector3 Collar => transform.TransformPoint(new Vector3(dogX, collarHeight, 0f));

        private void Update()
        {
            if (!Ready) return;
            if (dog != null)
            {
                float bob = Time.time < pausedUntil ? 0f : Mathf.Abs(Mathf.Sin(Time.time * 18f)) * 0.08f;
                dog.localPosition = new Vector3(dogX, bob, 0f);
                dog.localRotation = Quaternion.LookRotation(new Vector3(direction, 0f, 0f), Vector3.up);
            }
            if (owner != null) owner.localRotation = Quaternion.LookRotation(new Vector3(-Mathf.Sign(ownerX), 0f, 0f), Vector3.up);
            if (leash != null)
            {
                var a = Hand; var b = Collar;
                leash.position = (a + b) * 0.5f;
                if ((b - a).sqrMagnitude > 0.0001f) leash.rotation = Quaternion.LookRotation((b - a).normalized, Vector3.up);
                leash.localScale = new Vector3(leash.localScale.x, leash.localScale.y, (b - a).magnitude);
            }
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            if (Time.time >= pausedUntil)
            {
                dogX += direction * dogSpeed * Time.fixedDeltaTime;
                float near = Mathf.Lerp(ownerX, farX, 0.15f);
                if ((direction > 0f && dogX >= Mathf.Max(near, farX)) || (direction < 0f && dogX <= Mathf.Min(near, farX)))
                {
                    dogX = direction > 0f ? Mathf.Max(near, farX) : Mathf.Min(near, farX);
                    direction = -direction;
                    pausedUntil = Time.time + pauseSeconds;
                }
            }
            var hand = Hand; var collar = Collar;
            var feet = RiderFeet;
            var segment = Flat(collar - hand);
            float t = segment.sqrMagnitude < 0.0001f ? 0f : Mathf.Clamp01(Vector3.Dot(Flat(feet - hand), segment) / segment.sqrMagnitude);
            var closest = hand + (collar - hand) * t;
            bool touching = Flat(feet - closest).magnitude <= RiderRadius + 0.1f && feet.y <= closest.y + leashClearance;
            if (!touching) { if (Flat(feet - closest).magnitude > RiderRadius + 1.5f) armed = true; return; }
            if (!armed || !CanStrike) return;
            var yank = transform.right * direction * yankSpeed + RiderHeading * 2f + Vector3.up * upwardSpeed;
            if (!rider.TryHazardCrash(this, yank, recoverySeconds)) return;
            armed = false;
            pausedUntil = Time.time + pauseSeconds * 2f;
            Sound("chicken_chase", dog != null ? dog.position : transform.position);
            Note("tripped on the leash");
        }
    }
}
