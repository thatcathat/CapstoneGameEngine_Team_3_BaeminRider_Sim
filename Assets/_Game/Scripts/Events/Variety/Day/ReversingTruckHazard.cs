using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day (#84 후진 트럭): a box truck parked at the curb. Come up behind it and it beeps, blinks its
    // reverse lights and backs up. Caught by the tail, the rider is scooped onto the cargo roof, carried off down the road
    // and thrown ahead when the truck brakes: a free lift the truck's way, or a detour (dodge sideways to stay clear).
    // Afterwards it reverses back to its spot, beeping again. Order 60: runs after RiderMotor, so the carried rider's
    // placement wins every physics step. Every number here is a test value.
    [RequireComponent(typeof(Rigidbody))]
    [DefaultExecutionOrder(60)]
    public sealed class ReversingTruckHazard : MonoBehaviour, IPlacedHazard
    {
        private enum Phase { Parked, Warning, Reversing, PullingIn, Carrying, Stopping, Returning }

        [SerializeField] private Renderer[] reverseLights = System.Array.Empty<Renderer>();
        [Tooltip("Top of the cargo box, where a scooped rider rides.")]
        [SerializeField] private Transform roof;
        [SerializeField, Min(0.3f)] private float halfWidth = 1.1f;
        [SerializeField, Min(0.5f)] private float halfLength = 2.5f;
        [SerializeField, Min(0f)] private float curbOverhang = 0.35f;
        [Header("Noticing the rider")]
        [SerializeField, Min(1f)] private float triggerDistance = 12f;
        [Tooltip("How far to either side of the truck's line a rider behind still counts.")]
        [SerializeField, Min(0f)] private float triggerSide = 2.5f;
        [SerializeField, Min(0f)] private float coolDown = 6f;
        [Header("Reversing")]
        [SerializeField, Min(0f)] private float warnSeconds = 1.1f;
        [SerializeField, Min(0.1f)] private float reverseSpeed = 6f;
        [SerializeField, Min(0.5f)] private float reverseDistance = 10f;
        [SerializeField, Min(0.1f)] private float returnSpeed = 3.5f;
        [SerializeField, Min(0.5f)] private float blinkRate = 5f;
        [Header("Carrying")]
        [SerializeField, Min(0.1f)] private float carrySpeed = 15f;
        [SerializeField, Min(0.1f)] private float carryAcceleration = 9f;
        [SerializeField, Min(0.1f)] private float carrySeconds = 2.4f;
        [SerializeField, Min(1f)] private float carryDistance = 40f;
        [SerializeField, Min(0.01f)] private float liftSeconds = 0.25f;
        [SerializeField, Min(0f)] private float riderHeight = 1.05f;
        [SerializeField, Min(0f)] private float throwForward = 14f;
        [SerializeField, Min(0f)] private float throwUp = 7f;
        [SerializeField, Min(0.1f)] private float throwRecovery = 1f;
        [SerializeField, Min(0f)] private float stopSeconds = 1.4f;
        [SerializeField] private string beepSound = "truck_warning";
        [SerializeField] private string scoopSound = "cargo_hit";
        [SerializeField] private string throwSound = "cargo_throw";

        private DeliverySession session;
        private RiderMotor rider;
        private Rigidbody riderBody;
        private Rigidbody body;
        private Collider[] own;
        private HazardSlot slot;
        private Vector3 home, liftFrom, velocity;
        private Phase phase;
        private float phaseAt, speed, travelled, limit, nextTriggerAt;

        private bool CanStrike => slot == null || slot.StrikeAllowed;
        private float Elapsed => Time.time - phaseAt;

        public void Place(DeliverySession owner, RoadNetwork ground, HazardCandidate spot)
        {
            session = owner;
            DayVehicleMotion.ParkAtCurb(transform, spot, halfWidth, curbOverhang);
        }

        private void Start()
        {
            body = GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            own = GetComponentsInChildren<Collider>();
            slot = GetComponent<HazardSlot>();
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            riderBody = rider != null ? rider.GetComponent<Rigidbody>() : null;
            if (rider == null || riderBody == null) { enabled = false; return; }
            var position = transform.position;
            position.y = DayVehicleMotion.Ground(position, own);
            transform.position = body.position = home = position;
            Enter(Phase.Parked);
        }

        private void Enter(Phase next)
        {
            phase = next;
            phaseAt = Time.time;
            travelled = 0f;
            if (next == Phase.Warning || next == Phase.Returning) AudioManager.Instance?.PlaySFX3D(beepSound, transform.position);
        }

        private void FixedUpdate()
        {
            if (rider == null || session.IsPaused || session.IsSettled) return;
            float dt = Time.fixedDeltaTime;
            velocity = Vector3.zero;
            var forward = transform.forward;
            switch (phase)
            {
                case Phase.Parked:
                    if (Time.time >= nextTriggerAt && CanStrike && session.CanMove && !rider.IsDayHeld && RiderBehind()) Enter(Phase.Warning);
                    break;
                case Phase.Warning:
                    if (Elapsed < warnSeconds) break;
                    limit = DayVehicleMotion.Clearance(Rear(0.2f), -forward, reverseDistance, halfWidth * 0.8f, own, riderBody);
                    Enter(Phase.Reversing);
                    break;
                case Phase.Reversing:
                    Drive(-forward, reverseSpeed * dt);
                    if (TryScoop()) break;
                    if (travelled >= limit) Enter(Phase.PullingIn);
                    break;
                case Phase.PullingIn:
                    if (Vector3.Dot(home - body.position, forward) <= 0.05f) { Park(); break; }
                    Drive(forward, Mathf.Min(returnSpeed * dt, Vector3.Dot(home - body.position, forward)));
                    break;
                case Phase.Carrying:
                    speed = Mathf.MoveTowards(speed, carrySpeed, carryAcceleration * dt);
                    float room = DayVehicleMotion.Clearance(Front(0.2f), forward, speed * dt + 3f, halfWidth * 0.8f, own, riderBody);
                    if (room < 3f || Elapsed >= carrySeconds || travelled >= carryDistance) { Throw(forward); break; }
                    Drive(forward, speed * dt);
                    float lift = Mathf.Clamp01(Elapsed / liftSeconds);
                    var seat = roof.position + Vector3.up * riderHeight;
                    var target = Vector3.Lerp(liftFrom, seat, lift) + Vector3.up * (Mathf.Sin(lift * Mathf.PI) * 1.2f);
                    if (!rider.MoveDayHold(this, target)) { speed = 0f; Enter(Phase.Stopping); }
                    break;
                case Phase.Stopping:
                    speed = Mathf.MoveTowards(speed, 0f, carryAcceleration * 3f * dt);
                    if (speed > 0f) Drive(forward, speed * dt);
                    else if (Elapsed >= stopSeconds) Enter(Phase.Returning);
                    break;
                case Phase.Returning:
                    float back = Vector3.Dot(body.position - home, forward);
                    if (back <= 0.05f) { Park(); break; }
                    Drive(-forward, Mathf.Min(returnSpeed * dt, back));
                    TryScoop();
                    break;
            }
        }

        private void Park()
        {
            body.MovePosition(home);
            speed = 0f;
            nextTriggerAt = Time.time + coolDown;
            Enter(Phase.Parked);
        }

        private void Drive(Vector3 direction, float distance)
        {
            if (distance <= 0f) return;
            var position = body.position + direction * distance;
            position.y = DayVehicleMotion.Ground(position, own);
            body.MovePosition(position);
            travelled += distance;
            velocity = direction * (distance / Time.fixedDeltaTime);
        }

        private Vector3 Rear(float height) => body.position - transform.forward * halfLength + Vector3.up * (1f + height);
        private Vector3 Front(float height) => body.position + transform.forward * halfLength + Vector3.up * (1f + height);

        private bool RiderBehind()
        {
            var local = transform.InverseTransformPoint(riderBody.position);
            return local.z < -halfLength && local.z > -halfLength - triggerDistance && Mathf.Abs(local.x) < halfWidth + triggerSide && Mathf.Abs(local.y) < 3f;
        }

        // The rider right at the tail (within a step of the bumper, across the truck's width, below the roof).
        private bool TryScoop()
        {
            if (!CanStrike || rider.IsDayHeld) return false;
            var local = transform.InverseTransformPoint(riderBody.position);
            if (local.z > -halfLength + 0.3f || local.z < -halfLength - 0.9f || Mathf.Abs(local.x) > halfWidth + 0.3f || local.y > 2.4f) return false;
            if (!rider.TryVarietyHit(this) || !rider.TryBeginDayHold(this)) return false;
            liftFrom = riderBody.position;
            speed = 0f;
            AudioManager.Instance?.PlaySFX3D(scoopSound, liftFrom);
            Enter(Phase.Carrying);
            return true;
        }

        // Off the roof and ahead; a rider not yet up there (the truck could not pull away) bounces back off the tail.
        private void Throw(Vector3 forward)
        {
            var launch = Elapsed >= liftSeconds ? forward * (throwForward + speed * 0.2f) + Vector3.up * throwUp
                : -forward * (throwForward * 0.5f) + Vector3.up * throwUp;
            rider.EndDayHold(this, launch, throwRecovery);
            AudioManager.Instance?.PlaySFX3D(throwSound, transform.position);
            Enter(Phase.Stopping);
        }

        private void Update()
        {
            bool blinking = phase == Phase.Warning || phase == Phase.Reversing || phase == Phase.Returning;
            bool on = blinking && Mathf.Repeat(Time.time * blinkRate, 1f) < 0.5f;
            foreach (var light in reverseLights) if (light != null && light.enabled != on) light.enabled = on;
        }

        private void OnDisable()
        {
            if (rider != null) rider.EndDayHold(this);
        }

        private void OnCollisionEnter(Collision collision) => DayVehicleMotion.Bowl(collision, velocity);
    }
}
