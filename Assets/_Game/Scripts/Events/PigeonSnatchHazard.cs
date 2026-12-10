using UnityEngine;

namespace DeliveryRider
{
    // Pigeon snatch: a perched pigeon swoops on a rider carrying food, grabs it and flies off along the road.
    // Recovery reuses FoodThief: punch the pigeon, or pick up the food it drops when the chase ends.
    public sealed partial class PigeonSnatchHazard : MonoBehaviour, IPlacedHazard, ISimulationPriority
    {
        private SimulationUpdateGate simulation;
        private SimulationUpdateGate wingSimulation;
        bool ISimulationPriority.RequiresFullSimulation => phase != Phase.Ready && phase != Phase.Spent;
        private enum Phase { Ready, Warning, Swoop, Flying, Returning, Spent }
        // Shorter than this (16 m) the rider has no real chase, so the place is not used.
        public const int MinimumEscapePoints = 5;
        private const float EscapeStart = 4f, EscapeSpacing = 3f;
        [SerializeField] private DeliverySession session;
        [SerializeField] private FoodThief pigeon;
        [SerializeField] private Transform perch;
        [SerializeField] private Transform[] escapeRoute = System.Array.Empty<Transform>();
        [SerializeField] private Renderer warningLamp;
        [SerializeField] private Transform leftWing;
        [SerializeField] private Transform rightWing;
        [Header("Test values")]
        [SerializeField, Min(0.1f)] private float triggerRadius = 8f;
        [SerializeField, Min(0.05f)] private float warningSeconds = 0.6f;
        [Tooltip("Predict this much of the rider's movement when locking the attack target.")]
        [SerializeField, Range(0f, 1f)] private float aimLeadSeconds = 0.3f;
        [Tooltip("Distance flown past the predicted contact point when the rider dodges.")]
        [SerializeField, Min(0.5f)] private float flyPastDistance = 2f;
        [SerializeField, Min(1f)] private float escapeSeconds = 35f;
        public float FlightSpeed => Mathf.Max(0.1f, rider != null ? rider.BaseSpeed : 7f) * (pigeon != null ? pigeon.SpeedMultiplier : 1.1f);
        // 동물 쳐내기 2 (growth tree) slows the swoop, so the incoming pigeon stays punchable for longer.
        public float BlockWindowScale => session != null ? Mathf.Max(1f, session.Growth.AnimalKnockWindowScale) : 1f;
        public float SwoopSpeed => FlightSpeed / BlockWindowScale;
        private RiderMotor rider;
        private RoadNetwork ground;
        private HazardSlot slot;
        private Phase phase;
        private float elapsed;
        private Vector3 swoopFrom;
        private Vector3 swoopEnd;
        private Rigidbody pigeonBody;
        private SphereCollider pigeonShape;
        private AnimalModelVisual modelVisual;
        private CapsuleCollider riderShape;
        private Collider foodShape;
        private Renderer foodVisual;
        private readonly RaycastHit[] attackHits = new RaycastHit[32];

        // Runtime spawn: the pole stands beside the road; the escape route runs along the road from the slot.
        public void Place(DeliverySession owner, RoadNetwork ground, HazardCandidate spot)
        {
            session = owner;
            this.ground = ground;
            perch.rotation = Quaternion.LookRotation(-transform.right * spot.side);
            if (pigeon != null) pigeon.transform.SetPositionAndRotation(perch.position, perch.rotation);
            // The flight ends before the first closed point: the rider could never follow it past the wall.
            int open = OpenEscapePoints(spot, new HazardZoneFilter(owner.ZoneMap, owner.IsZoneOpen), escapeRoute.Length);
            System.Array.Resize(ref escapeRoute, Mathf.Max(1, open));
            for (int i = 0; i < escapeRoute.Length; i++)
                escapeRoute[i].position = ground.OnGround(EscapePoint(spot, i), pigeon.FlightHeight);
        }

        public static Vector3 EscapePoint(HazardCandidate spot, int index)
        {
            var center = spot.position - spot.rotation * Vector3.right * (spot.side * (spot.halfWidth + 1f));
            var direction = spot.rotation * (spot.flip ? Vector3.back : Vector3.forward);
            return center + direction * (EscapeStart + index * EscapeSpacing);
        }

        // How many route points come before the first closed one, looking at no more than the given count.
        public static int OpenEscapePoints(HazardCandidate spot, HazardZoneFilter roads, int count)
        {
            for (int i = 0; i < count; i++)
                if (!roads.PointOpen(EscapePoint(spot, i))) return i;
            return count;
        }

        private void Awake()
        {
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            if (rider == null || pigeon == null || perch == null || escapeRoute.Length == 0) { enabled = false; return; }
            slot = GetComponent<HazardSlot>();
            pigeonBody = pigeon.GetComponent<Rigidbody>();
            pigeonShape = pigeon.GetComponent<SphereCollider>();
            modelVisual = pigeon.GetComponentInChildren<AnimalModelVisual>(true);
            riderShape = rider.GetComponent<CapsuleCollider>();
            if (ground == null) ground = FindFirstObjectByType<RoadNetwork>();
            PrepareVisual();
            Perch();
        }

        private void OnEnable() { if (rider != null) { Perch(); phase = Phase.Ready; } }
        private void OnDisable()
        {
            SetLamp(false);
            // A pigeon still carrying food is a live recovery target; it keeps flying on its own.
            if (phase != Phase.Flying && pigeon != null) pigeon.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (session.IsSettled && phase != Phase.Spent && phase != Phase.Flying) { SetLamp(false); Perch(); phase = Phase.Spent; }
            if (modelVisual != null) modelVisual.SetMoving(phase == Phase.Warning || phase == Phase.Swoop || phase == Phase.Flying || phase == Phase.Returning);
        }

        private void FixedUpdate()
        {
            if (session.IsPaused || session.IsSettled) return;
            if (!((ISimulationPriority)this).RequiresFullSimulation && !simulation.IsNear(session, transform.position)) return;
            elapsed += Time.fixedDeltaTime;
            switch (phase)
            {
                case Phase.Ready:
                    if ((slot == null || slot.StrikeAllowed) && !session.IsMapOpen && session.Stage == DeliveryStage.Carrying
                        && !rider.IsRecovering && Vector3.Distance(rider.transform.position, perch.position) <= triggerRadius)
                    {
                        pigeon.PrepareAttack(OnAttackBlocked);
                        var food = session.CarriedFood;
                        foodShape = food != null ? food.GetComponentInChildren<Collider>() : null;
                        foodVisual = food != null ? food.GetComponentInChildren<Renderer>() : null;
                        AudioManager.Instance?.PlaySFX3D("pigeon_swoop", transform.position);
                        Enter(Phase.Warning);
                    }
                    break;
                case Phase.Warning:
                    SetLamp(Mathf.Repeat(elapsed, 0.2f) < 0.12f);
                    if (session.IsMapOpen || session.Stage != DeliveryStage.Carrying) { SetLamp(false); Perch(); Enter(Phase.Spent); break; }
                    if (elapsed >= warningSeconds) BeginSwoop();
                    break;
                case Phase.Swoop:
                    if (!session.CanMove || session.Stage != DeliveryStage.Carrying) { BeginReturn(); break; }
                    var next = Vector3.MoveTowards(pigeon.transform.position, swoopEnd, SwoopSpeed * Time.fixedDeltaTime);
                    next.y = Mathf.Max(next.y, EyeLevel(next));
                    AdvanceSwoop(next);
                    if (phase == Phase.Swoop && Vector3.ProjectOnPlane(pigeon.transform.position - swoopEnd, Vector3.up).sqrMagnitude < 0.0001f) BeginReturn();
                    break;
                case Phase.Flying:
                    if (pigeon.Finished || !pigeon.gameObject.activeInHierarchy) { slot?.CompleteEncounter(); Enter(Phase.Spent); }
                    break;
                case Phase.Returning:
                    SetPigeonPosition(Vector3.MoveTowards(pigeon.transform.position, perch.position, FlightSpeed * Time.fixedDeltaTime));
                    if ((pigeon.transform.position - perch.position).sqrMagnitude < 0.0001f) { slot?.CompleteEncounter(); Enter(Phase.Spent); }
                    break;
                case Phase.Spent:
                    if (session.Stage == DeliveryStage.Carrying && Vector3.Distance(rider.transform.position, perch.position) > triggerRadius * 2f)
                    {
                        Perch();
                        Enter(Phase.Ready);
                    }
                    break;
            }
        }

        private void BeginSwoop()
        {
            SetLamp(false);
            swoopFrom = pigeon.transform.position;
            // Predict continued movement once, so changing direction after launch can dodge the attack.
            var aim = rider.transform.position + Vector3.ProjectOnPlane(rider.Velocity, Vector3.up) * aimLeadSeconds;
            var direction = Vector3.ProjectOnPlane(aim - swoopFrom, Vector3.up);
            direction = direction.sqrMagnitude > 0.001f ? direction.normalized : rider.transform.forward;
            swoopEnd = aim + direction * flyPastDistance;
            swoopEnd.y = EyeLevel(swoopEnd);
            pigeon.transform.rotation = Quaternion.LookRotation(direction);
            if (pigeonBody != null) pigeonBody.rotation = pigeon.transform.rotation;
            Enter(Phase.Swoop);
        }

        private float EyeLevel(Vector3 point)
        {
            float floor = riderShape != null ? riderShape.bounds.min.y : rider.transform.position.y - 1f;
            point.y = floor;
            return ground != null ? ground.OnGround(point, pigeon.FlightHeight).y : floor + pigeon.FlightHeight;
        }

        private void AdvanceSwoop(Vector3 next)
        {
            var from = pigeon.transform.position;
            var step = next - from;
            float distance = step.magnitude;
            var direction = distance > 0.0001f ? step / distance : Vector3.forward;
            var scale = pigeon.transform.lossyScale;
            float radius = pigeonShape != null ? pigeonShape.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z))) : 0.35f;
            var offset = pigeonShape != null ? pigeon.transform.TransformVector(pigeonShape.center) : Vector3.zero;
            var origin = from + offset;
            float contact = float.PositiveInfinity, obstruction = float.PositiveInfinity;
            if (riderShape != null && (riderShape.ClosestPoint(origin) - origin).sqrMagnitude <= radius * radius) contact = 0f;
            if (foodVisual != null && foodVisual.gameObject.activeInHierarchy)
            {
                var bounds = foodVisual.bounds;
                bounds.Expand(radius * 2f);
                if (bounds.Contains(origin)) contact = 0f;
                else if (bounds.IntersectRay(new Ray(origin, direction), out float hit) && hit <= distance) contact = Mathf.Min(contact, hit);
            }
            int count = distance > 0.0001f ? Physics.SphereCastNonAlloc(origin, radius, direction, attackHits, distance, ~0, QueryTriggerInteraction.Ignore) : 0;
            for (int i = 0; i < count; i++)
            {
                var hit = attackHits[i];
                if (hit.transform.IsChildOf(transform)) continue;
                if (hit.collider == riderShape || hit.collider == foodShape) contact = Mathf.Min(contact, hit.distance);
                else obstruction = Mathf.Min(obstruction, hit.distance);
            }
            // An overfull query must not steal through an obstacle omitted from its unordered hit buffer.
            if (count == attackHits.Length) { BeginReturn(); return; }
            if (contact <= distance && contact <= obstruction)
            {
                SetPigeonPosition(from + direction * contact);
                if (session.TryLoseFood(pigeon.transform))
                {
                    AudioManager.Instance?.PlaySFX("food_drop");
                    pigeon.Initialize(session, escapeRoute, FlightSpeed, escapeSeconds, groundNetwork: ground);
                    Enter(Phase.Flying);
                }
                else BeginReturn();
                return;
            }
            if (obstruction <= distance) { SetPigeonPosition(from + direction * Mathf.Max(0f, obstruction - 0.02f)); BeginReturn(); return; }
            SetPigeonPosition(next);
        }

        private void OnAttackBlocked()
        {
            if (phase == Phase.Warning || phase == Phase.Swoop) BeginReturn();
        }

        private void BeginReturn()
        {
            SetLamp(false);
            pigeon.Rest();
            var returnFrom = pigeon.transform.position;
            var heading = Vector3.ProjectOnPlane(perch.position - returnFrom, Vector3.up);
            if (heading.sqrMagnitude > 0.001f)
            {
                pigeon.transform.rotation = Quaternion.LookRotation(heading);
                if (pigeonBody != null) pigeonBody.rotation = pigeon.transform.rotation;
            }
            Enter(Phase.Returning);
        }

        private void SetPigeonPosition(Vector3 position)
        {
            pigeon.transform.position = position;
            if (pigeonBody != null) pigeonBody.position = position;
        }

        private void LateUpdate()
        {
            ShowPhase();
            if (!wingSimulation.VisualStep(session, transform.position, ((ISimulationPriority)this).RequiresFullSimulation, out _)) return;
            float angle = phase == Phase.Warning ? 12f + Mathf.Sin(Time.time * 22f) * 8f
                : phase == Phase.Swoop || phase == Phase.Flying || phase == Phase.Returning ? Mathf.Sin(Time.time * 24f) * 30f : 65f;
            if (leftWing != null) leftWing.localRotation = Quaternion.Euler(0f, 0f, angle);
            if (rightWing != null) rightWing.localRotation = Quaternion.Euler(0f, 0f, -angle);
        }

        private void Perch()
        {
            if (pigeon == null || perch == null) return;
            pigeon.Rest();
            pigeon.gameObject.SetActive(true);
            pigeon.transform.SetPositionAndRotation(perch.position, perch.rotation);
            if (pigeonBody != null) { pigeonBody.position = perch.position; pigeonBody.rotation = perch.rotation; }
            var body = pigeon.GetComponent<Rigidbody>();
            if (body != null && !body.isKinematic) body.linearVelocity = Vector3.zero;
        }

        private void Enter(Phase value) { phase = value; elapsed = 0f; }
        private void SetLamp(bool on) { if (warningLamp != null) warningLamp.enabled = on && fx == null; }
    }
}
