using UnityEngine;

namespace DeliveryRider
{
    // 44 busking crowd: a busker plays inside a ring of clapping listeners. A rider who slips inside the ring is pulled
    // into the dance: steered round the busker for a moment (mashing punch or jump breaks free sooner). Listeners can
    // be punched out of the way; going round the ring avoids it.
    public sealed class CrowdCircle : CrowdHazard
    {
        [SerializeField] private CrowdFigure busker;
        [SerializeField] private CrowdFigure[] audience = System.Array.Empty<CrowdFigure>();
        [Header("Test values")]
        [SerializeField, Min(1f)] private float ringRadius = 3.3f;
        [Tooltip("Closer than this to the busker starts the dance.")]
        [SerializeField, Min(0.5f)] private float trapRadius = 2.3f;
        [SerializeField, Min(0.5f)] private float danceRadius = 1.5f;
        [SerializeField, Min(0.1f)] private float danceSeconds = 2.6f;
        [SerializeField, Range(0.1f, 1f)] private float danceSpeedScale = 0.5f;
        [Tooltip("Each mash press ends the dance this much sooner.")]
        [SerializeField, Min(0f)] private float mashShortens = 0.35f;
        [SerializeField, Min(0f)] private float cooldownSeconds = 6f;
        [SerializeField, Min(0.1f)] private float beat = 0.5f;
        [SerializeField, Min(3)] private int minimumListeners = 5;
        [SerializeField] private string cheerSound = "crowd_cheer";
        private Vector3 center;
        private Vector3[] seats;
        private Quaternion[] seatFacing;
        private bool dancing;
        private float danceEnds, cooldownUntil;
        private int presses;

        protected override bool Setup()
        {
            if (busker == null || audience.Length == 0) return false;
            center = CrowdKit.Ground(ground, transform.position);
            busker.Show(center, transform.rotation);
            busker.KnockOnPunch = false;
            seats = new Vector3[audience.Length];
            seatFacing = new Quaternion[audience.Length];
            int placed = 0;
            for (int i = 0; i < audience.Length; i++)
            {
                float angle = (i + 0.5f) * Mathf.PI * 2f / audience.Length;
                var feet = CrowdKit.Ground(ground, center + transform.rotation * new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * ringRadius);
                if (Mathf.Abs(feet.y - center.y) > 0.6f || !CrowdKit.Clear(feet)) { audience[i].Hide(); continue; }
                seats[i] = feet;
                seatFacing[i] = CrowdKit.Facing(center - feet, transform.rotation);
                audience[i].Show(feet, seatFacing[i]);
                placed++;
            }
            return placed >= minimumListeners;
        }

        private void OnDisable() { if (dancing) EndDance(); }

        private void Update() { if (dancing) presses += CrowdInput.PressesThisFrame(); }

        private void FixedUpdate()
        {
            if (!Live) { if (dancing && session.IsSettled) EndDance(); return; }
            float now = Time.time;
            float pulse = Mathf.Abs(Mathf.Sin(now * Mathf.PI / beat));
            busker.Pose(0f, Mathf.Sin(now * Mathf.PI / beat) * (dancing ? 14f : 6f));
            for (int i = 0; i < audience.Length; i++)
            {
                var listener = audience[i];
                if (!listener.Standing) continue;
                if (CrowdKit.FlatDistance(listener.Feet, seats[i]) > 0.2f) { listener.StepToward(seats[i], 2f, ground); continue; }
                listener.MoveTo(seats[i], seatFacing[i]);
                listener.Pose(pulse * (dancing ? 0.25f : 0.06f), 0f);
            }
            if (dancing) { Dance(now); return; }
            if (now >= cooldownUntil && MayStart && RiderDistance(center) < trapRadius && RiderLevel(center, 1.5f)
                && rider.TryBeginCrowdSteer(this, Tangent(), danceSeconds))
            {
                dancing = true;
                danceEnds = now + danceSeconds;
                presses = 0;
                Note("dance starts");
                Sound(cheerSound, center);
            }
        }

        private void Dance(float now)
        {
            danceEnds -= presses * mashShortens;
            presses = 0;
            if (now >= danceEnds || !rider.IsCrowdSteeredBy(this)) { EndDance(); return; }
            var radial = CrowdKit.Flat(RiderPosition - center);
            float distance = radial.magnitude;
            radial = distance > 0.01f ? radial / distance : transform.right;
            rider.SteerMonkeyCarry(this, Tangent() + radial * Mathf.Clamp(danceRadius - distance, -1f, 1f));
            rider.SetVarietySpeed(this, danceSpeedScale, 0.15f);
        }

        private Vector3 Tangent()
        {
            var radial = CrowdKit.Flat(RiderPosition - center);
            if (radial.sqrMagnitude < 0.0001f) radial = transform.right;
            return Vector3.Cross(Vector3.up, radial.normalized);
        }

        private void EndDance()
        {
            dancing = false;
            cooldownUntil = Time.time + cooldownSeconds;
            if (rider == null) return;
            rider.EndMonkeyCarry(this);
            rider.ClearVarietySpeed(this);
        }
    }
}
