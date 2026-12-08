using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day (#87 견인차): a tow truck parked at the curb takes a rider standing still nearby for an
    // illegally parked bike. Its roof beacon blinks faster the longer the rider stays put; then it swings its tail round,
    // backs up, hooks the rider and drags them off down the road, dangling. Mashing (MashEscape: Space, F, click) slips
    // the hook early; keeping on the move near it avoids it. Then it drives back to its spot. Order 60: after RiderMotor,
    // so the hooked rider's placement wins every physics step. Every number here is a test value.
    [RequireComponent(typeof(Rigidbody))]
    [DefaultExecutionOrder(60)]
    public sealed class TowTruckHazard : MonoBehaviour, IPlacedHazard
    {
        private enum Phase { Parked, Backing, Towing, Returning }

        [SerializeField] private Renderer beacon;
        [Tooltip("The hook at the end of the boom; a towed rider hangs from it.")]
        [SerializeField] private Transform hook;
        [SerializeField, Min(0.3f)] private float halfWidth = 1.05f;
        [SerializeField, Min(0.5f)] private float halfLength = 2.6f;
        [SerializeField, Min(0f)] private float curbOverhang = 0.35f;
        [Header("Noticing a parked rider")]
        [SerializeField, Min(1f)] private float watchRadius = 10f;
        [SerializeField, Min(0f)] private float stillSpeed = 0.8f;
        [SerializeField, Min(0.1f)] private float stillSeconds = 1.8f;
        [SerializeField] private Vector2 beaconRate = new Vector2(1.2f, 8f);
        [SerializeField, Min(0f)] private float coolDown = 8f;
        [Header("Hooking")]
        [SerializeField, Min(1f)] private float turnRate = 220f;
        [SerializeField, Min(0.1f)] private float backSpeed = 7f;
        [SerializeField, Min(0.1f)] private float hookReach = 1.2f;
        [SerializeField, Min(0.5f)] private float giveUpSeconds = 3f;
        [Header("Towing")]
        [SerializeField, Min(0.1f)] private float towSeconds = 3.2f;
        [SerializeField, Min(0f)] private float secondsPerPress = 0.4f;
        [SerializeField, Min(0.1f)] private float towSpeed = 8f;
        [SerializeField, Min(0.1f)] private float towAcceleration = 6f;
        [SerializeField, Min(0f)] private float hangBelowHook = 0.35f;
        [SerializeField, Min(0f)] private float swing = 0.3f;
        [SerializeField, Min(0f)] private float dropBack = 2.5f;
        [SerializeField, Min(0f)] private float dropUp = 3f;
        [SerializeField, Min(0.1f)] private float dropRecovery = 0.5f;
        [SerializeField, Min(0.1f)] private float returnSpeed = 5f;
        [SerializeField] private string beepSound = "truck_warning";
        [SerializeField] private string hookSound = "cargo_hit";

        private DeliverySession session;
        private RiderMotor rider;
        private Rigidbody riderBody;
        private MashEscape mash;
        private Rigidbody body;
        private Collider[] own;
        private HazardSlot slot;
        private Vector3 home, velocity, towHeading;
        private Quaternion homeRotation;
        private Phase phase;
        private float phaseAt, still, speed, nextWatchAt, blink;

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
            if (rider == null || riderBody == null || hook == null) { enabled = false; return; }
            var position = transform.position;
            position.y = DayVehicleMotion.Ground(position, own);
            transform.position = body.position = home = position;
            homeRotation = transform.rotation;
            Enter(Phase.Parked);
        }

        private void Enter(Phase next)
        {
            phase = next;
            phaseAt = Time.time;
            speed = 0f;
        }

        private void FixedUpdate()
        {
            if (rider == null || session.IsPaused || session.IsSettled) return;
            float dt = Time.fixedDeltaTime;
            velocity = Vector3.zero;
            var toRider = Vector3.ProjectOnPlane(riderBody.position - body.position, Vector3.up);
            switch (phase)
            {
                case Phase.Parked:
                    bool parkedRider = Time.time >= nextWatchAt && CanStrike && session.CanMove && !rider.IsDayHeld
                        && rider.ReactionState == RiderReactionState.Normal && rider.HorizontalSpeed < stillSpeed
                        && toRider.sqrMagnitude < watchRadius * watchRadius && Mathf.Abs(riderBody.position.y - body.position.y) < 3f;
                    still = parkedRider ? still + dt : Mathf.Max(0f, still - dt * 2f);
                    if (still >= stillSeconds)
                    {
                        still = 0f;
                        AudioManager.Instance?.PlaySFX3D(beepSound, transform.position);
                        Enter(Phase.Backing);
                    }
                    break;
                case Phase.Backing:
                    // Tail toward the rider, then back up to them.
                    if (toRider.sqrMagnitude > 0.01f) Turn(Quaternion.LookRotation(-toRider.normalized), dt);
                    var hookOffset = Vector3.ProjectOnPlane(riderBody.position - hook.position, Vector3.up);
                    if (hookOffset.magnitude <= hookReach && TryHook()) break;
                    bool aimed = Vector3.Angle(-transform.forward, toRider) < 25f;
                    float room = DayVehicleMotion.Clearance(Rear(), -transform.forward, backSpeed * dt + 0.6f, halfWidth * 0.8f, own, riderBody);
                    if (aimed && room > 0.6f) Drive(-transform.forward, Mathf.Min(backSpeed * dt, hookOffset.magnitude));
                    if (Elapsed >= giveUpSeconds || toRider.magnitude > watchRadius + 5f) Enter(Phase.Returning);
                    break;
                case Phase.Towing:
                    if (mash == null || !mash.IsHeld(this)) { LetGo(); break; }
                    // Swing round onto the road (dragging the rider through the turn), then pull away along it.
                    Turn(Quaternion.LookRotation(towHeading), dt);
                    bool lined = Vector3.Angle(transform.forward, towHeading) < 50f;
                    speed = Mathf.MoveTowards(speed, lined ? towSpeed : 1.5f, towAcceleration * dt);
                    if (lined && DayVehicleMotion.Clearance(Front(), transform.forward, speed * dt + 2f, halfWidth * 0.8f, own, riderBody) < 2f) { LetGo(); break; }
                    if (lined) Drive(transform.forward, speed * dt);
                    var hang = hook.position + Vector3.down * hangBelowHook + transform.right * (Mathf.Sin(Elapsed * 7f) * swing);
                    if (!rider.MoveDayHold(this, hang)) { mash.Release(this); ParkHere(); }
                    break;
                case Phase.Returning:
                    var toHome = Vector3.ProjectOnPlane(home - body.position, Vector3.up);
                    if (toHome.magnitude > 0.1f)
                    {
                        Turn(Quaternion.LookRotation(toHome.normalized), dt);
                        if (Vector3.Angle(transform.forward, toHome) < 15f) Drive(transform.forward, Mathf.Min(returnSpeed * dt, toHome.magnitude));
                    }
                    else if (Quaternion.Angle(body.rotation, homeRotation) > 1f) Turn(homeRotation, dt);
                    else { nextWatchAt = Time.time + coolDown; Enter(Phase.Parked); }
                    break;
            }
        }

        private bool TryHook()
        {
            if (!CanStrike || rider.IsDayHeld) return false;
            if (!rider.TryVarietyHit(this) || !rider.TryBeginDayHold(this)) return false;
            // Tow along the road, whichever way is clearer.
            var road = homeRotation * Vector3.forward;
            var centre = body.position + Vector3.up * 1.1f;
            float ahead = DayVehicleMotion.Clearance(centre, road, 25f, halfWidth * 0.8f, own, riderBody);
            float behind = DayVehicleMotion.Clearance(centre, -road, 25f, halfWidth * 0.8f, own, riderBody);
            towHeading = ahead >= behind ? road : -road;
            mash = MashEscape.On(rider);
            mash.Hold(this, towSeconds, secondsPerPress, 0f, true);
            AudioManager.Instance?.PlaySFX3D(hookSound, hook.position);
            Enter(Phase.Towing);
            return true;
        }

        // Drops the rider and parks right there, facing along the road (driving back would plough the rider home again).
        private void LetGo()
        {
            if (mash != null) mash.Release(this);
            rider.EndDayHold(this, -transform.forward * dropBack + Vector3.up * dropUp, dropRecovery);
            ParkHere();
        }

        private void ParkHere()
        {
            home = body.position;
            homeRotation = Quaternion.LookRotation(towHeading, Vector3.up);
            Enter(Phase.Returning);
        }

        private void Turn(Quaternion target, float dt) => body.MoveRotation(Quaternion.RotateTowards(body.rotation, target, turnRate * dt));

        private void Drive(Vector3 direction, float distance)
        {
            if (distance <= 0f) return;
            var position = body.position + direction * distance;
            position.y = DayVehicleMotion.Ground(position, own);
            body.MovePosition(position);
            velocity = direction * (distance / Time.fixedDeltaTime);
        }

        private Vector3 Rear() => body.position - transform.forward * halfLength + Vector3.up * 1.1f;
        private Vector3 Front() => body.position + transform.forward * halfLength + Vector3.up * 1.1f;

        private void Update()
        {
            if (beacon == null) return;
            float rate = phase == Phase.Parked ? Mathf.Lerp(beaconRate.x, beaconRate.y, still / stillSeconds) : beaconRate.y;
            blink += Time.deltaTime * rate;
            bool on = Mathf.Repeat(blink, 1f) < 0.5f;
            if (beacon.enabled != on) beacon.enabled = on;
        }

        private void OnDisable()
        {
            if (mash != null) mash.Release(this);
            if (rider != null) rider.EndDayHold(this);
        }

        private void OnCollisionEnter(Collision collision) => DayVehicleMotion.Bowl(collision, velocity);
    }
}
