using UnityEngine;

namespace DeliveryRider
{
    // List 99 "아이스크림 노점" (pickup): brushing past an ice cream cart hands the rider a cone: a few seconds in which
    // hazards and cars cannot knock them over (RiderMotor.GroundShield). The cone rides above their head and sprinkles
    // circle them while it lasts. One cone per visit; the cart serves again after a short wait.
    public sealed class IceCreamStall : GroundEvent
    {
        [SerializeField] private Transform cone;
        [Tooltip("Each child is one sprinkle circling the rider.")]
        [SerializeField] private Transform sprinkles;
        [Header("Test values")]
        [SerializeField] private Vector3 counterCenter = new Vector3(0f, 0.9f, 1.1f);
        [SerializeField] private Vector3 counterSize = new Vector3(2.2f, 1.8f, 1.6f);
        [SerializeField, Min(0.1f)] private float shieldSeconds = 4f;
        [SerializeField, Min(0f)] private float cooldownSeconds = 10f;
        [SerializeField] private Vector3 coneAboveRider = new Vector3(0f, 1.25f, 0f);
        [SerializeField, Min(0.1f)] private float sprinkleRadius = 0.75f;
        [SerializeField] private float sprinkleDegreesPerSecond = 300f;

        private float servedAt = float.NegativeInfinity;
        private bool armed = true;
        private Vector3 coneRest;
        private Quaternion coneRestRotation;

        private bool Shielding => Time.time - servedAt < shieldSeconds;

        protected override void Begin()
        {
            if (cone != null) { coneRest = cone.localPosition; coneRestRotation = cone.localRotation; }
            if (sprinkles != null) sprinkles.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (!Ready) return;
            bool on = Shielding;
            if (cone != null)
            {
                if (on)
                {
                    cone.position = RiderCenter + coneAboveRider + Vector3.up * (Mathf.Sin(Time.time * 6f) * 0.05f);
                    cone.rotation = Quaternion.Euler(0f, Time.time * 90f, 0f);
                }
                else { cone.localPosition = coneRest; cone.localRotation = coneRestRotation; }
            }
            if (sprinkles == null) return;
            if (sprinkles.gameObject.activeSelf != on) sprinkles.gameObject.SetActive(on);
            if (!on) return;
            sprinkles.position = RiderCenter;
            for (int i = 0; i < sprinkles.childCount; i++)
            {
                float a = (Time.time * sprinkleDegreesPerSecond + i * 360f / sprinkles.childCount) * Mathf.Deg2Rad;
                sprinkles.GetChild(i).position = RiderCenter + new Vector3(Mathf.Cos(a) * sprinkleRadius, Mathf.Sin(a * 2f + i) * 0.25f, Mathf.Sin(a) * sprinkleRadius);
            }
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            bool atCounter = RiderIn(counterCenter, counterSize);
            if (!atCounter) { armed = true; return; }
            if (!armed || !CanStrike || Time.time - servedAt < shieldSeconds + cooldownSeconds) return;
            if (rider.ReactionState != RiderReactionState.Normal) return;
            armed = false;
            servedAt = Time.time;
            rider.GroundShield(shieldSeconds);
            Sound("food_recover", transform.position);
            Note("ice cream shield");
        }
    }
}
