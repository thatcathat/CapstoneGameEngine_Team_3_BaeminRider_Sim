using UnityEngine;

namespace DeliveryRider
{
    // List 5 "환풍기" (use): stepping on a floor fan throws the rider up into its updraft, which keeps lifting them for
    // a moment while they drift on (air steering works): a high, slow glide over whatever is ahead. Then the fan
    // sputters out and drops them, and needs a rest before it lifts again.
    public sealed class VentFan : GroundEvent
    {
        [SerializeField] private Transform blades;
        [SerializeField] private Transform streamers;
        [Header("Test values")]
        [SerializeField, Min(0.1f)] private float columnRadius = 1.1f;
        [SerializeField, Min(0.5f)] private float columnHeight = 9f;
        [SerializeField, Min(0f)] private float entryUpwardSpeed = 8f;
        [SerializeField, Min(0f)] private float entryDriftSpeed = 4f;
        [SerializeField, Range(0f, 1.5f)] private float keepSpeedShare = 0.6f;
        [Tooltip("The updraft fades out beyond this flat distance from the fan.")]
        [SerializeField, Min(0.1f)] private float plumeRadius = 8f;
        [Tooltip("Upward acceleration while inside; the accident fall is about 22, so more than that rises.")]
        [SerializeField, Min(0f)] private float liftAcceleration = 27f;
        [SerializeField, Min(0f)] private float maximumRise = 6f;
        [SerializeField, Min(0.1f)] private float liftSeconds = 1.6f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.5f;
        [SerializeField, Min(0f)] private float restSeconds = 2.5f;
        [SerializeField, Min(0f)] private float bladeDegrees = 900f;

        private enum Phase { Ready, Lifting, Resting }
        private Phase phase;
        private float phaseAt;

        private void Update()
        {
            if (!Ready) return;
            float power = phase == Phase.Resting ? Mathf.Clamp01((Time.time - phaseAt) / Mathf.Max(0.1f, restSeconds)) * 0.3f : phase == Phase.Lifting ? 1.6f : 1f;
            if (blades != null) blades.Rotate(0f, bladeDegrees * power * Time.deltaTime, 0f, Space.Self);
            if (streamers != null)
                for (int i = 0; i < streamers.childCount; i++)
                {
                    var s = streamers.GetChild(i);
                    float wave = Mathf.Sin(Time.time * 14f + i * 1.7f) * 25f * power;
                    s.localRotation = Quaternion.Euler(wave, i * 90f, wave * 0.5f);
                    s.localScale = new Vector3(s.localScale.x, Mathf.Lerp(0.15f, 1f, power), s.localScale.z);
                }
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            var feet = RiderFeet;
            float local = feet.y - transform.position.y;
            float dx = feet.x - transform.position.x, dz = feet.z - transform.position.z;
            bool inColumn = dx * dx + dz * dz <= columnRadius * columnRadius && local >= -0.5f && local <= columnHeight;
            switch (phase)
            {
                case Phase.Ready:
                    if (!inColumn || !CanStrike || local > 1.5f) break;
                    var drift = RiderHeading * Mathf.Max(entryDriftSpeed, RiderSpeed * keepSpeedShare);
                    if (!rider.TryGroundBoost(this, Vector3.up * entryUpwardSpeed + drift, recoverySeconds)) break;
                    phase = Phase.Lifting;
                    phaseAt = Time.time;
                    Sound("hydrant_spray", transform.position);
                    Note("lift");
                    break;
                case Phase.Lifting:
                    bool lifting = Time.time - phaseAt < liftSeconds;
                    bool inPlume = dx * dx + dz * dz <= plumeRadius * plumeRadius && local <= columnHeight;
                    if (lifting && inPlume && rider.IsAccidentAirborne) rider.GroundAccelerate(Vector3.up * liftAcceleration, maximumRise);
                    if (!lifting) { phase = Phase.Resting; phaseAt = Time.time; }
                    break;
                case Phase.Resting:
                    if (Time.time - phaseAt >= restSeconds && !inColumn) phase = Phase.Ready;
                    break;
            }
        }
    }
}
