using UnityEngine;

namespace DeliveryRider
{
    // 배달 로봇 그랩 (패러디, 레퍼런스조사_패러디.md 5-2). A competitor's sidewalk robot trundles to and fro by its spot.
    // When it sees the rider in range it stops and paints a red line on the ground toward them (the warning), then fires
    // its arm straight along that line. The first person the claw touches is caught: the rider is pulled to the robot's
    // front with the monkey/dog carry (so breaking free works), held still (stunned), then thrown up as an ordinary
    // accident; a walker is thrown to the robot instead. Then the arm comes back and the robot rests. Test values.
    // The look is the "Visual" child only. Hits, the arm's start and the line come from the fields below, so another
    // model can be dropped under Visual (Assets/_Game/Art/ThirdParty/README_로봇모델교체.txt).
    public sealed class DeliveryRobotHazard : MonoBehaviour, IPlacedHazard
    {
        public const string Type = "robot";
        public enum State { Patrol, Aim, Fire, Pull, Stun, Retract }
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [Tooltip("The swappable model. Only shaken as a whole while aiming; never read for hits.")]
        [SerializeField] private Transform visual;
        [Tooltip("Optional wheels inside the model, spun while patrolling. Leave empty after a model swap.")]
        [SerializeField] private Transform[] wheels = System.Array.Empty<Transform>();
        [Tooltip("Where the arm leaves the body: an empty child outside Visual.")]
        [SerializeField] private Transform clawOrigin;
        [SerializeField] private Transform arm, claw;
        [SerializeField] private Renderer warningLine;
        [SerializeField] private Color warningColor = new Color(1f, 0.1f, 0.06f, 0.8f);
        [Header("Test values (레퍼런스조사_패러디.md 5-2)")]
        [SerializeField, Min(1f)] private float range = 18f;
        [SerializeField, Min(0.1f)] private float warningSeconds = 0.8f;
        [SerializeField, Min(0.1f)] private float lineWidth = 1.2f;
        [SerializeField, Min(1f)] private float clawSpeed = 30f;
        [SerializeField, Min(0.05f)] private float pullSeconds = 0.5f;
        [SerializeField, Min(0f)] private float stunSeconds = 0.65f;
        [SerializeField, Min(0f)] private float launchLift = 6f;
        [SerializeField, Min(0f)] private float restSeconds = 8f;
        [SerializeField, Min(0.1f)] private float riderRecoverySeconds = 0.8f;
        [Header("Body (hits never use the model)")]
        [Tooltip("Half size of the body box in metres: x side, y height, z front.")]
        [SerializeField] private Vector3 bodyHalfExtents = new Vector3(0.55f, 0.6f, 0.75f);
        [Tooltip("Gap between the body's front and a pulled rider.")]
        [SerializeField, Min(0f)] private float frontGap = 0.45f;
        [SerializeField, Min(0f)] private float patrolDistance = 3f, patrolSpeed = 1.2f, wheelRadius = 0.16f;

        private DeliverySession session;
        private RoadNetwork ground;
        private RiderMotor rider;
        private CapsuleCollider riderShape;
        private HazardSlot slot;
        private MaterialPropertyBlock lineBlock;
        private Vector3 home, patrolAxis, aim, clawTip, visualHome;
        private float timer, travel, pullSpeed, restUntil, patrolSign = 1f;
        private RaycastHit[] hits = new RaycastHit[32];
        private readonly Collider[] touching = new Collider[16];

        public State Current { get; private set; }
        // The rider or walker the claw caught last (checks and measurements read it).
        public Object LastCaught { get; private set; }
        public int Shots { get; private set; }
        public float WarningLength { get; private set; }
        public bool WarningShown => warningLine != null && warningLine.enabled;
        public Transform Visual => visual;
        public Vector3 FrontPoint => transform.position + Flat(transform.forward).normalized * (bodyHalfExtents.z + frontGap);
        public bool HasMechanism => clawOrigin != null && arm != null && claw != null && warningLine != null
            && (visual == null || !clawOrigin.IsChildOf(visual) && !arm.IsChildOf(visual) && !claw.IsChildOf(visual) && !warningLine.transform.IsChildOf(visual));

        public void Place(DeliverySession owner, RoadNetwork roads, HazardCandidate spot) { session = owner; ground = roads; }

        private void Awake()
        {
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            if (rider == null || !HasMechanism) { enabled = false; return; }
            riderShape = rider.GetComponent<CapsuleCollider>();
            slot = GetComponent<HazardSlot>();
            home = transform.position;
            patrolAxis = Flat(transform.right).normalized;
            if (visual != null) visualHome = visual.localPosition;
            lineBlock = new MaterialPropertyBlock();
            Stow();
        }

        private void OnDisable()
        {
            if (rider != null) rider.EndMonkeyCarry(this);
            if (HasMechanism) Stow();
        }

        private static Vector3 Flat(Vector3 value) => Vector3.ProjectOnPlane(value, Vector3.up);
        private Vector3 Ground(Vector3 point) => ground != null ? ground.OnGround(point, 0f) : new Vector3(point.x, home.y, point.z);

        private void FixedUpdate()
        {
            if (rider == null || session.IsPaused) return;
            if (session.IsSettled)
            {
                if (Current != State.Patrol) { rider.EndMonkeyCarry(this); Stow(); }
                return;
            }
            float dt = Time.fixedDeltaTime;
            switch (Current)
            {
                case State.Patrol:
                    Patrol(dt);
                    if (Time.time >= restUntil && SeesRider()) BeginAim();
                    break;
                case State.Aim:
                    timer -= dt;
                    if (timer <= 0f) { Current = State.Fire; travel = 0f; Shots++; arm.gameObject.SetActive(true); }
                    break;
                case State.Fire: Fire(dt); break;
                case State.Pull: Pull(dt); break;
                case State.Stun: Stun(dt); break;
                case State.Retract:
                    clawTip = Vector3.MoveTowards(clawTip, clawOrigin.position, clawSpeed * dt);
                    if ((clawTip - clawOrigin.position).sqrMagnitude < 0.0001f) Stow();
                    break;
            }
        }

        private bool SeesRider()
        {
            if (slot != null && !slot.StrikeAllowed || !session.CanMove || rider.IsRecovering || rider.IsCarried) return false;
            var from = clawOrigin.position;
            var delta = riderShape.bounds.center - from;
            float distance = Flat(delta).magnitude;
            return Mathf.Abs(delta.y) < 3f && distance <= range && distance > bodyHalfExtents.z
                && WallDistance(from, delta.normalized, delta.magnitude) >= delta.magnitude;
        }

        // Aimed once at the rider's spot (a skill shot: stepping out of the line dodges it), stopped at walls.
        private void BeginAim()
        {
            transform.rotation = Quaternion.LookRotation(Flat(riderShape.bounds.center - transform.position));
            aim = Flat(riderShape.bounds.center - clawOrigin.position).normalized;
            WarningLength = Mathf.Min(range, WallDistance(clawOrigin.position, aim, range));
            var line = warningLine.transform;
            float start = transform.InverseTransformPoint(clawOrigin.position).z;
            line.localPosition = new Vector3(0f, 0.04f, start + WarningLength * 0.5f);
            line.localRotation = Quaternion.Euler(90f, 0f, 0f);
            line.localScale = new Vector3(lineWidth, WarningLength, 1f);
            warningLine.enabled = true;
            timer = warningSeconds;
            Current = State.Aim;
        }

        private void Fire(float dt)
        {
            float before = travel, radius = lineWidth * 0.5f;
            travel = Mathf.Min(WarningLength, travel + clawSpeed * dt);
            var from = clawOrigin.position;
            int steps = Mathf.Max(1, Mathf.CeilToInt((travel - before) / (radius * 0.5f)));
            for (int i = 1; i <= steps; i++)
                if (TryCatch(from + aim * Mathf.Lerp(before, travel, (float)i / steps), radius)) return;
            clawTip = from + aim * travel;
            if (travel >= WarningLength - 0.001f) BeginRetract();
        }

        // The person nearest the robot inside the claw takes it; one who cannot be taken (★, already down) lets it pass.
        private bool TryCatch(Vector3 point, float radius)
        {
            bool riderInside = (riderShape.ClosestPoint(point) - point).sqrMagnitude <= radius * radius;
            TrafficPedestrian walker = null;
            float walkerDistance = float.PositiveInfinity;
            int count = Physics.OverlapSphereNonAlloc(point, radius, touching, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var person = touching[i].GetComponentInParent<TrafficPedestrian>();
                if (person == null || !person.isActiveAndEnabled || person.IsFlying) continue;
                float distance = Flat(person.transform.position - transform.position).sqrMagnitude;
                if (distance < walkerDistance) { walkerDistance = distance; walker = person; }
            }
            bool walkerFirst = walker != null && (!riderInside || walkerDistance <= Flat(rider.transform.position - transform.position).sqrMagnitude);
            if (walkerFirst && CatchWalker(walker)) return true;
            if (riderInside && CatchRider()) return true;
            return walker != null && !walkerFirst && CatchWalker(walker);
        }

        private bool CatchRider()
        {
            float distance = Flat(FrontPoint - rider.transform.position).magnitude;
            pullSpeed = Mathf.Max(1f, distance / pullSeconds);
            if (!rider.TryBeginMonkeyCarry(this, FrontPoint - rider.transform.position, pullSeconds + stunSeconds + 1f, pullSpeed)) return false;
            LastCaught = rider;
            warningLine.enabled = false;
            timer = pullSeconds + 0.25f;
            Current = State.Pull;
            return true;
        }

        // Thrown so that it comes down at the robot's front after pullSeconds; not the rider's doing, so no anger.
        private bool CatchWalker(TrafficPedestrian person)
        {
            var offset = FrontPoint - person.transform.position;
            float seconds = pullSeconds;
            var velocity = Flat(offset) / seconds + Vector3.up * (0.5f * -Physics.gravity.y * seconds + offset.y / seconds);
            if (!person.TryHazardKnock(velocity)) return false;
            LastCaught = person;
            BeginRetract();
            return true;
        }

        private void Pull(float dt)
        {
            if (!rider.IsMonkeyCarried) { BeginRetract(); return; }
            var toward = Flat(FrontPoint - rider.transform.position);
            float left = toward.magnitude;
            timer -= dt;
            if (left <= 0.15f || timer <= 0f)
            {
                rider.SetMonkeyCarrySpeed(this, 0f);
                timer = stunSeconds;
                Current = State.Stun;
                return;
            }
            rider.SteerMonkeyCarry(this, toward);
            rider.SetMonkeyCarrySpeed(this, Mathf.Min(pullSpeed, left / dt));
        }

        private void Stun(float dt)
        {
            if (!rider.IsMonkeyCarried) { BeginRetract(); return; }
            rider.SetMonkeyCarrySpeed(this, 0f);
            timer -= dt;
            if (timer > 0f) return;
            rider.CrashFromMonkeyCarry(this, Vector3.up * launchLift, riderRecoverySeconds);
            BeginRetract();
        }

        private void BeginRetract()
        {
            warningLine.enabled = false;
            restUntil = Time.time + restSeconds;
            Current = State.Retract;
        }

        // Back along the sidewalk; turns round at the end of its stretch or at a wall.
        private void Patrol(float dt)
        {
            if (patrolDistance <= 0f || patrolSpeed <= 0f) return;
            var delta = Flat(home + patrolAxis * (patrolDistance * patrolSign) - transform.position);
            if (delta.sqrMagnitude < 0.0025f) { patrolSign = -patrolSign; return; }
            var direction = delta.normalized;
            float step = Mathf.Min(delta.magnitude, patrolSpeed * WetMudHazard.SpeedScaleAt(transform.position) * dt);
            if (WallDistance(transform.position + Vector3.up * bodyHalfExtents.y, direction, step + bodyHalfExtents.z) < step + bodyHalfExtents.z)
            { patrolSign = -patrolSign; return; }
            transform.SetPositionAndRotation(Ground(transform.position + direction * step),
                Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), 240f * dt));
            float turn = step / Mathf.Max(0.01f, wheelRadius) * Mathf.Rad2Deg;
            foreach (var wheel in wheels) if (wheel != null) wheel.Rotate(turn, 0f, 0f, Space.Self);
        }

        private float WallDistance(Vector3 origin, Vector3 direction, float length)
        {
            if (length <= 0f) return 0f;
            int count = Physics.SphereCastNonAlloc(origin, 0.2f, direction, hits, length, ~0, QueryTriggerInteraction.Ignore);
            while (count == hits.Length)
            {
                System.Array.Resize(ref hits, hits.Length * 2);
                count = Physics.SphereCastNonAlloc(origin, 0.2f, direction, hits, length, ~0, QueryTriggerInteraction.Ignore);
            }
            float clear = length;
            for (int i = 0; i < count; i++)
            {
                var other = hits[i].collider;
                if (other.transform.IsChildOf(transform) || other.transform.IsChildOf(rider.transform) || !HazardPhysics.IsBuildingOrBarrier(other)) continue;
                clear = Mathf.Min(clear, Mathf.Max(0f, hits[i].distance - 0.05f));
            }
            return clear;
        }

        private void Stow()
        {
            Current = State.Patrol;
            warningLine.enabled = false;
            arm.gameObject.SetActive(false);
            clawTip = clawOrigin.position;
            claw.SetPositionAndRotation(clawOrigin.position, clawOrigin.rotation);
            if (visual != null) visual.localPosition = visualHome;
        }

        // The warning line pulses, the body shakes while it charges, and the arm spans from its origin to the claw.
        private void LateUpdate()
        {
            if (rider == null) return;
            if (visual != null) visual.localPosition = visualHome + (Current == State.Aim ? Vector3.right * (Mathf.Sin(Time.time * 70f) * 0.025f) : Vector3.zero);
            if (warningLine.enabled)
            {
                var color = warningColor;
                color.a *= Current == State.Aim ? Mathf.Lerp(0.6f, 1f, Mathf.PingPong(Time.time * 5f, 1f)) : 0.6f;
                lineBlock.SetColor(BaseColor, color);
                warningLine.SetPropertyBlock(lineBlock);
            }
            if (Current == State.Patrol || Current == State.Aim) return;
            if (Current == State.Pull || Current == State.Stun) clawTip = riderShape.bounds.center;
            var from = clawOrigin.position;
            var span = clawTip - from;
            var facing = span.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(span) : clawOrigin.rotation;
            claw.SetPositionAndRotation(clawTip, facing);
            arm.SetPositionAndRotation(from + span * 0.5f, facing);
            var size = arm.localScale;
            arm.localScale = new Vector3(size.x, size.y, Mathf.Max(0.01f, span.magnitude));
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = Color.green;
            Gizmos.DrawWireCube(Vector3.up * bodyHalfExtents.y, bodyHalfExtents * 2f);
            Gizmos.matrix = Matrix4x4.identity;
            if (clawOrigin == null) return;
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(clawOrigin.position, lineWidth * 0.5f);
            Gizmos.DrawLine(clawOrigin.position, clawOrigin.position + Flat(transform.forward).normalized * range);
        }
    }
}
