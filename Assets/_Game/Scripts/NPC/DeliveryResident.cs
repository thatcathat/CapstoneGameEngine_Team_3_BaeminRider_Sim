using UnityEngine;

namespace DeliveryRider
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class DeliveryResident : MonoBehaviour, IPunchable, IVehicleHittable, IWorldImpactReceiver, ISimulationPriority
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private float recoveryRadius = 12f;
        [Tooltip("Hit by the rider without a delivery, the recipient chases them and punches back (NpcAnger on the same object).")]
        [SerializeField] private NpcAnger anger;
        [SerializeField] private GameObject[] modelVariants = System.Array.Empty<GameObject>();
        [SerializeField] private Transform modelAnchor;
        [SerializeField] private CharacterModelVisual modelVisual;
        private int modelIndex;
        private NpcEmotion emotion;
        [Header("Punch reaction (test values)")]
        [SerializeField, Min(0f)] private float deliveredLaunchSpeed = 14f;
        [SerializeField, Min(0f)] private float deliveredLaunchLift = 9f;
        [SerializeField, Min(0.1f)] private float flightSeconds = 3f;
        [SerializeField, Min(0f)] private float shoveSpeed = 2.5f;
        [Header("Anger (test values)")]
        [Tooltip("Rider speed needed to anger the recipient by running into them (same as a walker's knock).")]
        [SerializeField, Min(0f)] private float knockMinimumSpeed = 4f;
        [Tooltip("An angry recipient gives up this far from the door.")]
        [SerializeField, Min(1f)] private float angerLeash = 20f;
        [SerializeField, Min(0.1f)] private float walkHomeSpeed = 1.6f;
        [Tooltip("Extra time for walking back to the door before snapping there.")]
        [SerializeField, Min(0f)] private float walkHomeSlack = 4f;
        private Rigidbody body;
        private Vector3 home;
        private Quaternion facing;
        private float flyingUntil = float.NegativeInfinity, walkGiveUpAt;
        private bool flying, walkingHome, evacuating;
        private readonly GroundEvacuation evacuation = new GroundEvacuation();
        private WetMudHazard.GroundMotion mudMotion;
        private CapsuleCollider capsule;
        private SimulationUpdateGate simulation;
        private DistanceAnimation visualSimulation;
        bool ISimulationPriority.RequiresFullSimulation => flying || walkingHome || evacuating || anger != null && anger.IsAngry;

        public NpcAnger Anger => anger;
        public void SetAnger(NpcAnger component) => anger = component;
        public void ConfigureModels(GameObject[] variants, Transform anchor, CharacterModelVisual initial)
        { modelVariants = variants; modelAnchor = anchor; modelVisual = initial; modelIndex = 0; }

        private void Awake()
        {
            body = GetComponent<Rigidbody>(); capsule = GetComponent<CapsuleCollider>(); home = transform.position; facing = transform.rotation;
            ConnectModel();
        }

        private void ConnectModel()
        {
            if (anger != null) anger.SetModelVisual(modelVisual);
            emotion = NpcEmotion.Attach(this, modelVisual, anger, session);
            visualSimulation = DistanceAnimation.Configure(gameObject, session);
        }

        private void ChangeModel()
        {
            if (modelAnchor == null || modelVariants == null || modelVariants.Length == 0) return;
            int next = modelVariants.Length > 1 ? (modelIndex + 1 + Random.Range(0, modelVariants.Length - 1)) % modelVariants.Length : 0;
            var prefab = modelVariants[next];
            if (prefab == null || next == modelIndex && modelVisual != null) return;
            if (modelVisual != null)
            {
                var previous = modelVisual.Root;
                previous.SetActive(false); Destroy(previous);
            }
            var model = Instantiate(prefab, modelAnchor, false);
            modelVisual = model.GetComponentInChildren<CharacterModelVisual>();
            modelIndex = next; ConnectModel();
        }

        private void Update()
        {
            if (modelVisual == null || body == null) return;
            bool paused = session != null && (session.IsPaused || session.IsStreetStopped);
            bool hidden = visualSimulation != null && visualSimulation.VisualsSuspended;
            if (!hidden) modelVisual.SetPaused(paused);
            if (paused) return;
            if (!simulation.VisualStep(session, transform.position,
                ((ISimulationPriority)this).RequiresFullSimulation || visualSimulation != null && visualSimulation.JustWoke, out _)) return;
            if (hidden) return;
            modelVisual.SetReaction(flying);
            modelVisual.SetLocomotion(flying ? 0f : Flat(body.linearVelocity).magnitude);
        }

        private void Start()
        {
            if (anger != null && session != null && session.Player != null)
                anger.Setup(NpcAnger.Kind.Recipient, session.Player.GetComponent<RiderMotor>(), session, body);
        }

        private void OnEnable() { if (anger != null) anger.Calmed += OnCalmed; }
        private void OnDisable()
        { if (anger != null) anger.Calmed -= OnCalmed; if (modelVisual != null) modelVisual.EndRagdoll(true); }

        private bool distantBody;
        private void FixedUpdate()
        {
            if (session != null && (session.IsPaused || session.IsStreetStopped)) return;
            bool detailed = simulation.IsNear(session, body.position);
            if (!detailed)
            {
                simulation.PhysicsDetail(body, false);
                if (!simulation.FixedStep(session, body.position, false, out _)) return;
                if (!distantBody)
                {
                    if (anger != null) anger.CalmQuietly();
                    if (flying || walkingHome || evacuating) ReturnHome();
                    if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
                    body.isKinematic = true;
                    body.useGravity = false;
                    distantBody = true;
                }
                simulation.PhysicsDetail(body, false);
                return; // Keep the same assigned recipient and order; only its physical presentation sleeps.
            }
            if (distantBody)
            {
                distantBody = false;
                body.isKinematic = false;
                body.useGravity = true;
            }
            simulation.PhysicsDetail(body, true);
            // A delivered (or car-thrown) recipient may leave the recovery radius until the flight ends.
            if (flying)
            {
                if (modelVisual != null) modelVisual.SyncRagdollRoot();
                if (Time.time < flyingUntil) return;
                flying = false;
                // Recheck danger after flight before resuming a chase or returning to the door.
                if (DisasterDanger.IsUrgent(body.position))
                {
                    if (modelVisual != null) modelVisual.EndRagdoll();
                    if (anger != null) anger.CalmQuietly();
                    OnCalmed();
                }
                else if (anger != null && anger.IsAngry)
                { if (modelVisual != null) modelVisual.EndRagdoll(); anger.BeginChase(); }
                else ReturnHome();
                return;
            }
            if (body.position.y < -3f) { if (anger != null) anger.CalmQuietly(); ReturnHome(); return; }
            var feet = Feet;
            if (evacuation.TryMove(this, session, feet, home, recoveryRadius, out var goal, out bool started))
            {
                evacuating = true;
                if (started && anger != null) anger.CalmQuietly();
                MoveGround(Flat(goal - feet), 4.2f);
                return;
            }
            if (evacuating)
            {
                // The order's recipient remains this object, even while walking back to the assigned door.
                evacuating = false;
                OnCalmed();
            }
            if (!simulation.FixedStep(session, body.position, ((ISimulationPriority)this).RequiresFullSimulation, out _)) return;
            if (anger != null && anger.IsChasing)
            {
                if (Flat(body.position - home).magnitude > angerLeash) anger.Calm();
                else anger.Tick();
                return;
            }
            if (walkingHome) { WalkHome(); return; }
            if (Vector3.Distance(body.position, home) > recoveryRadius) ReturnHome();
        }

        private static Vector3 Flat(Vector3 value) => Vector3.ProjectOnPlane(value, Vector3.up);

        // A punch with the food completes delivery, angry or not; other hits roll the recipient's anger chance.
        public bool ReceivePunch(Vector3 direction)
        {
            var horizontal = Flat(direction).normalized;
            // The punch power node (growth tree) throws harder.
            float power = session != null ? session.Growth.PunchPower : 1f;
            if (session != null && session.TryDeliver(this))
            {
                if (modelVisual != null) modelVisual.EndRagdoll(true);
                if (anger != null) anger.CalmQuietly();
                walkingHome = false;
                flying = true;
                flyingUntil = Time.time + flightSeconds;
                body.linearVelocity = (horizontal * deliveredLaunchSpeed + Vector3.up * deliveredLaunchLift) * power;
                body.angularVelocity = Random.onUnitSphere * 8f;
                if (modelVisual != null) modelVisual.BeginRagdoll(this, body);
                return true;
            }
            if (flying) return false;
            body.AddForce(horizontal * (shoveSpeed * power), ForceMode.VelocityChange);
            Enrage();
            return true; // Contact was accepted; delivery success is tracked separately by the session.
        }

        // Running into the recipient angers them like a walker; never a delivery.
        public bool TryBodyKnock(Vector3 riderVelocity)
        {
            var horizontal = Flat(riderVelocity);
            if (evacuating || flying || horizontal.magnitude < knockMinimumSpeed || anger == null || !anger.CanProvoke) return false;
            if (session != null && (session.IsPaused || session.IsSettled)) return false;
            body.AddForce(horizontal.normalized * shoveSpeed, ForceMode.VelocityChange);
            Enrage();
            return true;
        }

        // Only pushed, not thrown: the chase starts at once.
        private void Enrage()
        {
            if (anger == null || session != null && (session.IsPaused || session.IsSettled)) return;
            if (evacuating || !anger.Provoke(false)) { if (emotion != null) emotion.Hurt(false, false); return; }
            walkingHome = false;
            anger.BeginChase();
        }

        bool IWorldImpactReceiver.TryImpact(in WorldImpact impact)
            => impact.Kind == ImpactKind.PlayerBody ? TryBodyKnock(impact.Velocity) : TryVehicleHit(impact.Velocity);

        public bool TryVehicleHit(Vector3 velocity)
        {
            if (flying || !simulation.IsNear(session, body.position)
                || session != null && (session.IsPaused || session.IsSettled)) return false;
            if (anger != null) anger.Interrupt();
            walkingHome = false;
            flying = true;
            flyingUntil = Time.time + flightSeconds;
            body.linearVelocity = velocity;
            if (modelVisual != null) modelVisual.BeginRagdoll(this, body);
            if (emotion != null) emotion.Hurt(true, false);
            return true;
        }

        // 불도저: thrown like a car hit.
        public bool TryBulldozerKnock(Vector3 velocity)
        {
            // Thrown, not angered (growth tree v2: the bulldozer angers no one).
            return TryVehicleHit(velocity);
        }

        private void OnCalmed()
        {
            if (flying) return;
            walkingHome = true;
            walkGiveUpAt = Time.time + Flat(home - body.position).magnitude / walkHomeSpeed + walkHomeSlack;
        }

        // Back to the door on foot; a block or a long way ends in a snap, so the recipient is always reachable.
        private void WalkHome()
        {
            var toward = Flat(home - body.position);
            if (DisasterDanger.Risk(home) > 0.05f) { MoveGround(Vector3.zero, 0f); return; }
            if (toward.sqrMagnitude <= 0.09f || Time.time >= walkGiveUpAt) { ReturnHome(); return; }
            MoveGround(toward, walkHomeSpeed);
        }

        private Vector3 Feet => capsule != null
            ? new Vector3(body.position.x, capsule.bounds.min.y, body.position.z) : body.position;

        private void MoveGround(Vector3 toward, float speed)
        {
            float dt = Time.fixedDeltaTime;
            var direction = toward.normalized;
            var current = Flat(body.linearVelocity);
            var target = direction * Mathf.Min(toward.magnitude / dt, speed * mudMotion.AtFeet(Feet, dt));
            body.AddForce(Vector3.ClampMagnitude((target - current) / dt, 20f), ForceMode.Acceleration);
            if (direction.sqrMagnitude > 0.01f)
                body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(direction), 1f - Mathf.Exp(-10f * dt)));
        }

        // Generated calls reuse one recipient and move it to the chosen door.
        public void AssignHome(Vector3 position, Quaternion rotation)
        {
            home = position;
            facing = rotation;
            if (emotion != null) emotion.Clear();
            if (anger != null) anger.CalmQuietly();
            ChangeModel();
            ReturnHome();
        }

        public void ReturnHome()
        {
            if (modelVisual != null) modelVisual.EndRagdoll(true);
            flying = false;
            walkingHome = false;
            evacuating = false;
            evacuation.Reset();
            mudMotion = default;
            body.position = home;
            body.rotation = facing;
            if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
        }
    }
}
