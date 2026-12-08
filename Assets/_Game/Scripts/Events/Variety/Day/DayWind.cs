using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day (#89 강풍): one wind direction for the whole day. Riding with it is faster, against it slower
    // (use it); every so often a gust, announced by a burst of blown litter, shoves the rider along the wind; a rider
    // flying after an accident drifts with it. Runs after the motor (order 60) so the shove outlasts the rider's steering.
    [DefaultExecutionOrder(60)]
    public sealed class DayWind : MonoBehaviour, IDayEffectPart
    {
        [Header("Steady wind (test values)")]
        [Tooltip("Speed share gained riding straight downwind (and lost straight upwind).")]
        [SerializeField, Range(0f, 1f)] private float tailwindShare = 0.25f;
        [Tooltip("Push in m/s² on a rider flying after an accident.")]
        [SerializeField, Min(0f)] private float airPush = 5f;
        [Header("Gusts (test values)")]
        [SerializeField] private Vector2 gustInterval = new Vector2(9f, 14f);
        [SerializeField, Min(0f)] private float gustWarning = 0.9f;
        [SerializeField, Min(0.1f)] private float gustSeconds = 1.1f;
        [Tooltip("Push beyond the rider's own steering while a gust blows, m/s².")]
        [SerializeField, Min(0f)] private float gustPush = 9f;
        [Header("Look")]
        [Tooltip("Blown litter flying along the wind (child emitter).")]
        [SerializeField] private ParticleSystem litter;
        [SerializeField, Min(0)] private int gustBurst = 70;

        private RiderMotor rider;
        private DeliverySession session;
        private Rigidbody body;
        private System.Random random;
        private Vector3 direction = Vector3.forward;
        private float nextGustAt, gustFrom = float.NegativeInfinity;
        private bool warned;

        public Vector3 Direction => direction;

        public void Begin(DayContext context)
        {
            rider = context.Rider;
            session = context.Session;
            body = rider != null ? rider.GetComponent<Rigidbody>() : null;
            random = context.Random ?? new System.Random();
            float angle = (float)random.NextDouble() * Mathf.PI * 2f;
            direction = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            if (litter != null) litter.transform.rotation = Quaternion.LookRotation(direction);
            ScheduleGust();
        }

        private void ScheduleGust()
        {
            nextGustAt = Time.time + Mathf.Lerp(gustInterval.x, gustInterval.y, (float)random.NextDouble());
            warned = false;
        }

        private bool Active => rider != null && body != null && session != null && !session.IsPaused && !session.IsSettled && !session.IsMapOpen;

        private void Update()
        {
            if (!Active) return;
            if (!warned && Time.time >= nextGustAt - gustWarning)
            {
                warned = true;
                if (litter != null) litter.Emit(gustBurst);
            }
            if (Time.time >= nextGustAt) { gustFrom = Time.time; ScheduleGust(); }
        }

        private void FixedUpdate()
        {
            if (!Active || rider.IsDayHeld) return;
            float dt = Time.fixedDeltaTime;
            var flat = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            if (rider.IsAccidentAirborne) { body.AddForce(direction * airPush, ForceMode.Acceleration); return; }
            if (rider.ReactionState != RiderReactionState.Normal) return;
            // Tail or head wind by the way the rider is moving (standing still: no change).
            float along = flat.sqrMagnitude > 1f ? Vector3.Dot(flat.normalized, direction) : 0f;
            rider.SetVarietySpeed(this, 1f + tailwindShare * along, 0.25f);
            if (Time.time - gustFrom < gustSeconds && session.CanMove)
                body.AddForce(direction * ((rider.GroundAcceleration + gustPush) * dt), ForceMode.VelocityChange);
        }

        private void OnDisable()
        {
            if (rider != null) rider.ClearVarietySpeed(this);
        }
    }
}
