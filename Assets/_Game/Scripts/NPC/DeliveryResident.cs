using UnityEngine;

namespace DeliveryRider
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class DeliveryResident : MonoBehaviour, IPunchable, IVehicleHittable, ISimulationPriority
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
        private bool flying, walkingHome;
        private SimulationUpdateGate simulation;
        private DistanceAnimation visualSimulation;
        bool ISimulationPriority.RequiresFullSimulation => flying || walkingHome || anger != null && anger.IsAngry;

        public NpcAnger Anger => anger;
        public void SetAnger(NpcAnger component) => anger = component;
        public void ConfigureModels(GameObject[] variants, Transform anchor, CharacterModelVisual initial)
        { modelVariants = variants; modelAnchor = anchor; modelVisual = initial; modelIndex = 0; }

        private void Awake()
        {
            body = GetComponent<Rigidbody>(); home = transform.position; facing = transform.rotation;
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
            bool paused = session != null && (session.IsPaused || session.IsSettled);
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

        private void FixedUpdate()
        {
            // A delivered (or car-thrown) recipient may leave the recovery radius until the flight ends.
            if (flying)
            {
                if (modelVisual != null) modelVisual.SyncRagdollRoot();
                if (Time.time < flyingUntil) return;
                flying = false;
                // Thrown by a car while angry: up again and on with the chase, its time limit still running.
                if (anger != null && anger.IsAngry)
                { if (modelVisual != null) modelVisual.EndRagdoll(); anger.BeginChase(); }
                else ReturnHome();
                return;
            }
            if (!simulation.FixedStep(session, body.position, ((ISimulationPriority)this).RequiresFullSimulation, out _)) return;
            if (body.position.y < -3f) { if (anger != null) anger.CalmQuietly(); ReturnHome(); return; }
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
        public void TryBodyKnock(Vector3 riderVelocity)
        {
            var horizontal = Flat(riderVelocity);
            if (flying || horizontal.magnitude < knockMinimumSpeed || anger == null || !anger.CanProvoke) return;
            if (session != null && (session.IsPaused || session.IsSettled)) return;
            body.AddForce(horizontal.normalized * shoveSpeed, ForceMode.VelocityChange);
            Enrage();
        }

        // Only pushed, not thrown: the chase starts at once.
        private void Enrage()
        {
            if (anger == null || session != null && (session.IsPaused || session.IsSettled)) return;
            if (!anger.Provoke(false)) { if (emotion != null) emotion.Hurt(false, false); return; }
            walkingHome = false;
            anger.BeginChase();
        }

        public bool TryVehicleHit(Vector3 velocity)
        {
            if (flying || session != null && (session.IsPaused || session.IsSettled)) return false;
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
            if (toward.sqrMagnitude <= 0.09f || Time.time >= walkGiveUpAt) { ReturnHome(); return; }
            var direction = toward.normalized;
            var current = Flat(body.linearVelocity);
            body.AddForce(Vector3.ClampMagnitude((direction * walkHomeSpeed - current) / Time.fixedDeltaTime, 20f), ForceMode.Acceleration);
            body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(direction), 1f - Mathf.Exp(-10f * Time.fixedDeltaTime)));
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
            body.position = home;
            body.rotation = facing;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
    }
}
