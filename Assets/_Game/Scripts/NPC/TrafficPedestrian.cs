using UnityEngine;

namespace DeliveryRider
{
    // Sidewalk walker spawned from the pedestrian prefab by PedestrianNetwork at start (like TrafficCar).
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
    public sealed partial class TrafficPedestrian : MonoBehaviour, IPunchable, IVehicleHittable, IWorldImpactReceiver, ISimulationPriority
    {
        [SerializeField] private Transform visual;
        [SerializeField] private Renderer coat;
        [SerializeField] private GameObject[] modelVariants;
        [SerializeField] private GameObject celebrityModel;
        private CharacterModelVisual modelVisual;
        private NpcEmotion emotion;
        private GameObject activeModel;
        private Vector3 lastModelPosition;
        public CharacterModelVisual ModelVisual => modelVisual;
        [Tooltip("Hit by the rider, the walker chases them and punches back (NpcAnger on the same object).")]
        [SerializeField] private NpcAnger anger;
        [Header("Walking (test values)")]
        [SerializeField] private Vector2 walkingSpeed = new Vector2(1.1f, 1.65f);
        [SerializeField, Min(0f)] private float laneOffset = 0.35f;
        [SerializeField, Min(0.1f)] private float turnSpeed = 8f;
        [SerializeField, Min(0.1f)] private float obstacleReach = 1.1f;
        [SerializeField] private LayerMask obstacleMask = ~0;
        [Header("Avoidance (test values)")]
        [Tooltip("How long to keep to the passing side before stepping back into the walking lane.")]
        [SerializeField, Min(0f)] private float avoidHoldSeconds = 1.2f;
        [Tooltip("Allowed time without forward progress, in addition to the time needed for a sidestep.")]
        [SerializeField, Min(0f)] private float turnBackSeconds = 1f;
        [Header("Punch response (test values)")]
        [SerializeField] private float punchSpeed = 5f;
        [SerializeField] private float punchLift = 3.5f;
        [SerializeField] private float minimumFlight = 0.5f;
        [SerializeField] private float returnTimeout = 6f;
        [SerializeField, Min(0f)] private float getUpSeconds = 0.6f;
        [Tooltip("Extra time allowed for walking back to the sidewalk before snapping there.")]
        [SerializeField, Min(0f)] private float returnWalkSlack = 4f;
        [Header("Body knock and chain (test values)")]
        [Tooltip("Rider speed needed to bowl a walker over by running into them.")]
        [SerializeField, Min(0f)] private float knockMinimumSpeed = 4f;
        [Tooltip("Share of the rider's speed the bowled walker flies off with.")]
        [SerializeField, Min(0f)] private float knockSpeedShare = 1.2f;
        [Tooltip("A flying pedestrian at least this fast knocks over the walkers it hits.")]
        [SerializeField, Min(0f)] private float chainMinimumSpeed = 4f;
        [SerializeField, Range(0f, 1f)] private float chainSpeedShare = 0.7f;
        [Tooltip("How many times one hit may be passed on from pedestrian to pedestrian.")]
        [SerializeField, Min(0)] private int chainLimit = 2;
        [Tooltip("A pedestrian sent flying by another one knocks the rider down when flying at them this fast.")]
        [SerializeField, Min(0f)] private float riderHitMinimumSpeed = 6f;
        private readonly RaycastHit[] hits = new RaycastHit[16];
        private readonly Collider[] overlaps = new Collider[16];
        private PedestrianNetwork network;
        private Rigidbody body;
        private System.Random random;
        private int path;
        private float distance, speed, waitUntil, hitAt, nextReturnAt, nextObstacleAt;
        private bool flying, blocked;
        private float floorAt = float.NegativeInfinity;
        // The visual turns about the middle of the body, not the feet, and its centre is raised
        // whenever needed so the turned body never sinks below the feet plane.
        private const float BodyCenter = 0.9f;
        private const float BodyTop = 1.85f;
        private const float BodyThickness = 0.25f;
        private Quaternion restVisual;
        private Vector3 restVisualPosition;
        private Quaternion pose = Quaternion.identity;
        private float poseHeight = BodyCenter;
        private float visualSpin, lieAngle;
        private bool lying;
        // Signed sideways offset from the path centre; positive keeps right. Avoidance moves it across the sidewalk.
        private float sideOffset, avoidUntil, progressDeadline, avoidStartDistance;
        private Vector3 progressPosition;
        private enum AvoidPhase { None, Passing, ReturningToLane }
        private AvoidPhase avoidPhase;
        private int triedSides;
        private int chainDepth;
        // The rider started this flight (punch, body knock or a chain from one): landing walkers it hits get angry.
        private bool playerFlight;
        // Chasing the rider in anger on a dynamic body; needsSidewalk: calmed where no sidewalk was found yet.
        private bool chasing, needsSidewalk;
        private Vector3 flightVelocity;
        // After landing: get up where the flight ended, then walk to this sidewalk spot and join its path.
        private bool returning;
        private Vector3 returnFeet;
        private int returnPath;
        private float returnDistance, returnGiveUpAt, getUpStartedAt;
        private Quaternion getUpFrom;
        private SimulationUpdateGate simulation;
        private DistanceAnimation visualSimulation;
        private float simulationStep;
        bool ISimulationPriority.RequiresFullSimulation => flying || returning || chasing || needsSidewalk || evacuating
            || entranceLength > 0f || walkLink != null
            || anger != null && anger.IsAngry || crowdMember && (arriving || walkingHome)
            || crowdFan && body != null && !body.isKinematic && body.linearVelocity.sqrMagnitude > 0.01f;

        private bool CanReact => network != null && !flying && simulation.IsNear(network.Session, body.position)
            && (network.Session == null || !network.Session.IsPaused && !network.Session.IsSettled);

        public NpcAnger Anger => anger;
        internal NpcEmotion Emotion => emotion;
        // An undisturbed sidewalk walker: may show an everyday mood or react to what happens nearby.
        internal bool IsStrolling => emotion != null && !crowdMember && !flying && !returning && !chasing && !needsSidewalk && !evacuating
            && walkStatus == WalkStatus.Walking && Time.time - lastForwardAt < 0.4f;

        // Editor-time wiring for the prefab.
        public void SetAppearance(Transform appearance, Renderer coatRenderer) { visual = appearance; coat = coatRenderer; }
        public void SetAnger(NpcAnger component) => anger = component;
        public void ConfigureModels(GameObject[] variants, GameObject celebrity)
        { modelVariants = variants; celebrityModel = celebrity; }

        private void CreateModel(int seed, bool celebrity, bool fan)
        {
            var source = celebrity ? celebrityModel : modelVariants != null && modelVariants.Length > 0
                ? modelVariants[(int)((uint)seed % (uint)modelVariants.Length)] : null;
            if (source == null || visual == null)
            { visualSimulation = DistanceAnimation.Configure(gameObject, network.Session); return; }
            if (activeModel != null) Destroy(activeModel);
            var instance = Instantiate(source, visual, false);
            activeModel = instance;
            modelVisual = instance.GetComponentInChildren<CharacterModelVisual>();
            if (modelVisual == null)
            { visualSimulation = DistanceAnimation.Configure(gameObject, network.Session); return; }
            modelVisual.SetFan(fan);
            if (anger != null) anger.SetModelVisual(modelVisual);
            emotion = NpcEmotion.Attach(this, modelVisual, anger, network.Session);
            lastModelPosition = transform.position;
            visualSimulation = DistanceAnimation.Configure(gameObject, network.Session);
        }

        private void Update()
        {
            if (modelVisual == null || network == null) return;
            bool paused = network.Session != null && network.Session.IsStreetStopped;
            bool hidden = visualSimulation != null && visualSimulation.VisualsSuspended;
            if (!hidden) modelVisual.SetPaused(paused);
            if (!simulation.VisualStep(network.Session, transform.position,
                ((ISimulationPriority)this).RequiresFullSimulation || visualSimulation != null && visualSimulation.JustWoke, out float visualDt)) return;
            var step = Vector3.ProjectOnPlane(transform.position - lastModelPosition, Vector3.up);
            lastModelPosition = transform.position;
            if (paused || hidden) return;
            bool reacting = flying || returning && Time.time < getUpStartedAt + getUpSeconds;
            modelVisual.SetReaction(reacting);
            float velocity = reacting ? 0f : Mathf.Min(12f, step.magnitude / Mathf.Max(0.001f, visualDt));
            bool dance = IsCelebrity && !evacuating && !reacting && (anger == null || !anger.IsAngry);
            float entranceSpeed = UpdateCelebrityEntrance(visualDt, !dance);
            modelVisual.SetLocomotion(Mathf.Max(velocity, entranceSpeed), dance);
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            if (visual != null) { restVisual = visual.localRotation; restVisualPosition = visual.localPosition; }
        }

        private void OnEnable() { if (anger != null) anger.Calmed += OnCalmed; }
        private void OnDisable()
        { SeparatePair(); CancelWalkLink(); if (anger != null) anger.Calmed -= OnCalmed; if (modelVisual != null) modelVisual.EndRagdoll(true); }

        // Called right after spawning; the walker stays still until then.
        public void Initialize(PedestrianNetwork owner, int route, float along, int randomSeed, Material coatMaterial)
        {
            InitializeState(owner, route, along, randomSeed, coatMaterial);
            InitializeEverydayProfile(randomSeed);
            CreateModel(randomSeed, false, false);
            SetupAnger(NpcAnger.Kind.Pedestrian);
            network.Sample(path, distance, out var feet, out var forward);
            transform.SetPositionAndRotation(feet + Vector3.Cross(Vector3.up, forward) * Lane(network.Path(path)), Quaternion.LookRotation(forward));
            lastModelPosition = transform.position;
        }

        private void InitializeState(PedestrianNetwork owner, int route, float along, int randomSeed, Material coatMaterial)
        {
            network = owner;
            random = new System.Random(randomSeed);
            speed = Mathf.Lerp(walkingSpeed.x, walkingSpeed.y, (float)random.NextDouble());
            path = route; distance = along;
            ResetAvoidance();
            blockedWalkSeconds = 0f; plannedExit = -1; lastForwardAt = Time.time;
            if (coat != null && coatMaterial != null) coat.sharedMaterial = coatMaterial;
            SetWalking();
        }

        private void SetupAnger(NpcAnger.Kind kind)
        {
            if (anger == null || network.Session == null || network.Session.Player == null) return;
            anger.Setup(kind, network.Session.Player.GetComponent<RiderMotor>(), network.Session, body);
        }

        private void SetWalking()
        {
            if (modelVisual != null && modelVisual.IsRagdollActive)
            {
                modelVisual.SyncRagdollRoot();
                body.position = new Vector3(body.position.x, GroundHeight(body.position, body.position.y), body.position.z);
                modelVisual.EndRagdoll();
            }
            flying = false;
            body.isKinematic = true;
            body.useGravity = false;
            body.constraints = RigidbodyConstraints.FreezeRotation;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        }

        private WetMudHazard.GroundMotion mudMotion;
        private bool distantRoute;
        private void FixedUpdate()
        {
            if (network == null || path < 0 || path >= network.PathCount) return;
            if (network.Session != null && network.Session.IsStreetStopped)
            {
                if (network.Session.IsSettled && flying && !body.isKinematic) { body.linearVelocity = body.angularVelocity = Vector3.zero; }
                return;
            }
            bool detailed = simulation.IsNear(network.Session, body.position);
            if (!detailed)
            {
                simulation.PhysicsDetail(body, false);
                if (simulation.FixedStep(network.Session, body.position, false, out float dt)) DistantStep(dt);
                return;
            }
            if (distantRoute)
            {
                distantRoute = false;
                if (crowdFan) SetCrowdWalking();
            }
            simulation.PhysicsDetail(body, true);
            if (flying)
            {
                SeparatePair();
                CancelWalkLink();
                walkStatus = WalkStatus.RoleAction;
                walkRepairPath = -1;
                if (modelVisual != null) modelVisual.SyncRagdollRoot();
                // Velocity before this physics step, so a contact sees the speed the flight hit with.
                flightVelocity = modelVisual != null && modelVisual.IsRagdollActive ? modelVisual.RagdollVelocity : body.linearVelocity;
                PassChainNearby();
                bool landed = Time.time - floorAt <= Time.fixedDeltaTime * 2f && flightVelocity.magnitude < 1.5f;
                bool lost = Time.time - hitAt >= returnTimeout || body.position.y < -8f;
                if (Time.time >= nextReturnAt && (Time.time - hitAt >= minimumFlight && landed || lost)) BeginReturn(lost);
                return;
            }
            if (walkLink != null && crossingMove == CrossingMove.Crossing && StepWalkLink()) return;
            if (PoliceStep(Time.fixedDeltaTime, true)) { CancelWalkLink(); walkStatus = WalkStatus.RoleAction; return; }
            UpdateEvacuation();
            if (returning) { CancelWalkLink(); walkStatus = WalkStatus.Recovering; WalkBack(); return; }
            if (chasing) { SeparatePair(); CancelWalkLink(); walkStatus = WalkStatus.RoleAction; anger.Tick(); return; }
            if (needsSidewalk) { CancelWalkLink(); walkStatus = WalkStatus.Recovering; if (Time.time >= nextReturnAt) WalkToSidewalk(); return; }
            if (evacuating) { SeparatePair(); CancelWalkLink(); }
            else if (walkLink != null && StepWalkLink()) return;
            bool critical = ((ISimulationPriority)this).RequiresFullSimulation;
            bool near = simulation.IsNear(network.Session, body.position);
            if (crowdMember && !evacuating)
            {
                if (!critical && !near)
                {
                    // Stationary distant fans may sleep naturally; never freeze a moving or reacting body.
                    if (crowdFan && !body.isKinematic && !body.IsSleeping()) body.Sleep();
                    return;
                }
                if (UpdateCrowdGoal()) { walkStatus = WalkStatus.RoleAction; return; }
            }
            simulation.PhysicsDetail(body, near || critical);
            if (!simulation.FixedStep(network.Session, body.position, false, out simulationStep)) return;
            if (Time.time < waitUntil) { walkStatus = WalkStatus.Turning; return; }
            walkRoute = path;
            if (plannedFrom != path) { plannedFrom = path; plannedExit = -1; }
            if (walkRepairPath >= 0 && !evacuating && StepWalkRepair()) return;
            if (!crowdMember && !evacuating && TryStartWalkLink()) { StepWalkLink(); return; }
            network.Sample(path, distance, out var currentFeet, out var forward);
            var currentRoute = network.Path(path);
            var right = Vector3.Cross(Vector3.up, forward);
            UpdatePair(currentRoute, currentFeet, forward, right);
            if (plannedExit >= 0 && currentRoute.length - distance <= 0.5f && !network.PassageFree(plannedExit, this))
            { YieldAtEntrance(currentRoute, currentFeet, right, forward); return; }
            bool follow = TryFollowWalker(forward, out float followSpace);
            if (!follow && !UpdateAvoidance(currentFeet, forward, right, currentRoute))
            { ResolveWalkBlock(currentRoute); return; }
            var currentTarget = WetMudHazard.FollowRoadHeight(currentFeet + right * Lane(currentRoute), gameObject.scene);
            float walkStep = PairWalkSpeed() * mudMotion.AtFeet(body.position, simulationStep) * simulationStep;
            walkStep = Mathf.Min(walkStep, DistanceToPairCrossing());
            walkStatus = WalkStatus.Walking;
            narrowWaitSeconds = 0f;
            if (follow)
            {
                walkStep = Mathf.Min(walkStep, followSpace);
                if (walkStep < 0.005f)
                { walkStatus = WalkStatus.Following; blockedWalkSeconds = 0f; return; }
            }
            if (walkStep < 0.005f)
            { walkStatus = WalkStatus.Following; blockedWalkSeconds = 0f; return; }
            // An outer corner or U-turn is longer than the centre line. Catch up before advancing
            // route distance, otherwise repeated turns leave the actor increasingly behind its path.
            // Sidesteps use the same catch-up, so the walker moves across before going on.
            if ((currentTarget - body.position).sqrMagnitude > 0.0144f)
            {
                var step = Vector3.MoveTowards(body.position, currentTarget, walkStep);
                if (!ClearMove(body.position, step)) { ResolveWalkBlock(currentRoute); return; }
                RecordWalkStep(step, forward);
                body.MovePosition(step);
                body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(forward), turnSpeed * simulationStep));
                return;
            }
            float nextDistance = distance + walkStep;
            int nextPath = path;
            var route = network.Path(path);
            bool turningBack = false;
            if (nextDistance >= route.length)
            {
                if (plannedExit < 0)
                {
                    plannedExit = FollowPairExit(route);
                    if (plannedExit < 0 && !crowdMember && !evacuating && Time.time >= revisitAt && (GetInstanceID() & 3) == 0)
                        plannedExit = network.NextTowardsWalkLink(path, this);
                    if (plannedExit < 0) plannedExit = network.Next(path, random);
                }
                nextPath = plannedExit;
                if (nextPath < 0 || nextPath >= network.PathCount) { ResolveWalkBlock(currentRoute); return; }
                nextDistance -= route.length;
                turningBack = nextPath == route.reverse;
                route = network.Path(nextPath);
            }
            network.Sample(nextPath, nextDistance, out var feet, out forward);
            float nextOffset = nextPath == path ? Lane(route) : network.IsSingleFile(nextPath) ? 0f : Mathf.Clamp(laneOffset, -Limit(route), Limit(route));
            var target = WetMudHazard.FollowRoadHeight(feet + Vector3.Cross(Vector3.up, forward) * nextOffset, gameObject.scene);
            var nextPosition = Vector3.MoveTowards(body.position, target, walkStep);
            if (nextPath != path && !network.PassageFree(nextPath, this))
            { YieldAtEntrance(currentRoute, currentFeet, right, forward); return; }
            if (!ClearMove(body.position, nextPosition)) { ResolveWalkBlock(currentRoute); return; }
            if (nextPath != path && !network.TryEnterPassage(nextPath, this)) return;
            if (nextPath != path) { RecordPairTurn(path, nextPath); ResetAvoidance(); plannedExit = -1; }
            path = nextPath;
            distance = nextDistance;
            if (turningBack) waitUntil = Time.time + 0.3f;
            // Turn/side changes ease toward the new walking lane instead of teleporting sideways.
            RecordWalkStep(nextPosition, forward);
            body.MovePosition(nextPosition);
            body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(forward), turnSpeed * simulationStep));
        }

        private static float Limit(PedestrianPath route) => Mathf.Max(0f, route.halfWidth - 0.35f);

        // Off-screen walkers follow route coordinates only. No casts, avoidance, attacks or physical chains.
        private void DistantStep(float dt)
        {
            if (!distantRoute)
            {
                distantRoute = true;
                CancelWalkLink();
                ResetAvoidance();
                if (anger != null) anger.CalmQuietly();
                chasing = flying = returning = needsSidewalk = lying = false;
                if (modelVisual != null && modelVisual.IsRagdollActive) modelVisual.EndRagdoll(true);
                if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
                SetWalking();
                ApplyPose(Quaternion.identity, BodyCenter);
                if (crowdMember && !arriving) body.position = crowdHome;
            }
            simulation.PhysicsDetail(body, false);
            if (PoliceStep(dt, false)) { walkStatus = WalkStatus.RoleAction; return; }
            if (crowdMember)
            {
                if (arriving || walkingHome)
                {
                    body.MovePosition(Vector3.MoveTowards(body.position, crowdHome, speed * dt));
                    if ((body.position - crowdHome).sqrMagnitude < 0.1f) { EndCrowdArrival(); walkingHome = false; }
                }
                return;
            }
            returning = needsSidewalk = false;
            if (Time.time < waitUntil) return;
            float nextDistance = distance + speed * dt;
            int nextPath = path;
            for (int guard = 0; nextDistance >= network.Path(nextPath).length && guard < 4; guard++)
            {
                var route = network.Path(nextPath);
                int next = network.Next(nextPath, random);
                if (next < 0 || next >= network.PathCount || !network.TryEnterPassage(next, this))
                { nextDistance = route.length; break; }
                nextDistance -= route.length;
                nextPath = next;
            }
            if (nextPath != path) { RecordPairTurn(path, nextPath); plannedExit = -1; }
            path = nextPath;
            distance = nextDistance;
            network.Sample(path, distance, out var feet, out var forward);
            var position = feet + Vector3.Cross(Vector3.up, forward) * Lane(network.Path(path));
            RecordWalkStep(position, forward);
            body.MovePosition(position);
            body.MoveRotation(Quaternion.LookRotation(forward));
            walkStatus = WalkStatus.Walking;
        }
        private float Lane(PedestrianPath route)
        {
            if (avoidPhase == AvoidPhase.None && network.IsSingleFile(path)) return 0f;
            float offset = avoidPhase == AvoidPhase.None && pairWide ? (leadsPair ? 0.65f : -0.05f) : sideOffset;
            return Mathf.Clamp(offset, -Limit(route), Limit(route));
        }

        private void ResetAvoidance()
        {
            avoidPhase = AvoidPhase.None;
            triedSides = 0;
            sideOffset = laneOffset;
            avoidUntil = progressDeadline = 0f;
            blocked = false;
            nextObstacleAt = 0f;
        }

        private bool UpdateAvoidance(Vector3 feet, Vector3 forward, Vector3 right, PedestrianPath route)
        {
            if (avoidPhase != AvoidPhase.None)
            {
                // Sideways movement must not keep the no-progress watchdog alive.
                if (Vector3.Dot(body.position - progressPosition, forward) >= 0.2f)
                {
                    progressPosition = body.position;
                    progressDeadline = Time.time + Mathf.Max(0.1f, turnBackSeconds);
                }
                if (Time.time >= progressDeadline)
                {
                    if (avoidPhase != AvoidPhase.Passing || !TrySidestep(feet, forward, right, route))
                    { ResetAvoidance(); blocked = true; return false; }
                    blocked = false;
                    nextObstacleAt = 0f;
                }
            }
            if (Time.time < nextObstacleAt) return !blocked;
            nextObstacleAt = Time.time + 0.1f;
            var target = feet + right * Lane(route);
            bool movingSideways = (target - body.position).sqrMagnitude > 0.0144f;
            if (avoidPhase == AvoidPhase.None)
            {
                if (!blocked && !Blocked(body.position, forward)) return true;
                avoidPhase = AvoidPhase.Passing;
                triedSides = 0;
                avoidStartDistance = distance;
                progressPosition = body.position;
                progressDeadline = Time.time + Mathf.Max(0.1f, turnBackSeconds);
                blocked = !TrySidestep(feet, forward, right, route);
                return !blocked;
            }
            // Keep the selected lane while approaching it. Do not retest the old forward lane
            // and choose the opposite side on every obstacle scan.
            blocked = movingSideways ? !ClearMove(body.position, target) : Blocked(body.position, forward);
            if (avoidPhase == AvoidPhase.ReturningToLane && !movingSideways)
            {
                bool obstacle = blocked;
                ResetAvoidance();
                blocked = obstacle;
            }
            else if (avoidPhase == AvoidPhase.Passing && !blocked && !movingSideways && Time.time >= avoidUntil
                && distance - avoidStartDistance >= obstacleReach + 0.4f)
                TryReturnToLane(feet, forward, right, route);
            return !blocked;
        }

        // Each passing side can be selected at most once in one avoidance attempt.
        private bool TrySidestep(Vector3 feet, Vector3 forward, Vector3 right, PedestrianPath route)
        {
            float limit = Limit(route), current = Lane(route);
            for (int i = 0; i < 5; i++)
            {
                int mask = 1 << i;
                if ((triedSides & mask) != 0) continue;
                triedSides |= mask;
                float offset = i == 0 ? 0f : limit * (i < 3 ? 1f : -1f) * (i % 2 == 0 ? 1f : 0.55f);
                if (Mathf.Abs(offset - current) < 0.23f) continue;
                var spot = feet + right * offset;
                if (!HasRoom(spot) || Blocked(spot, forward) || !ClearMove(body.position, spot)
                    || !network.StaticClear(spot, spot + forward * 0.55f)) continue;
                sideOffset = offset;
                avoidUntil = Time.time + avoidHoldSeconds;
                progressPosition = body.position;
                progressDeadline = Time.time + Vector3.Distance(body.position, spot) / Mathf.Max(0.1f, speed)
                    + Mathf.Max(0.1f, turnBackSeconds);
                return true;
            }
            return false;
        }

        private void TryReturnToLane(Vector3 feet, Vector3 forward, Vector3 right, PedestrianPath route)
        {
            float preferred = network.IsSingleFile(path) ? 0f : Mathf.Clamp(laneOffset, -Limit(route), Limit(route));
            var spot = feet + right * preferred;
            if (HasRoom(spot) && !Blocked(spot, forward) && ClearMove(body.position, spot))
            {
                sideOffset = preferred;
                avoidPhase = AvoidPhase.ReturningToLane;
                progressPosition = body.position;
                progressDeadline = Time.time + Vector3.Distance(body.position, spot) / Mathf.Max(0.1f, speed)
                    + Mathf.Max(0.1f, turnBackSeconds);
            }
            else avoidUntil = Time.time + 0.3f;
        }

        // Both sides stayed blocked: walk the same sidewalk the other way instead of waiting forever.
        private void TurnBack(PedestrianPath route)
        {
            float previousOffset = Lane(route);
            if (route.connector)
            {
                // A connector's reverse points to its incoming lane, not a reversed connector.
                path = network.Path(route.reverse).reverse;
                distance = 0f;
            }
            else
            {
                distance = Mathf.Clamp(route.length - distance, 0f, route.length);
                path = route.reverse;
            }
            ResetAvoidance();
            waitUntil = Time.time + 0.3f;
            // Reverse forward motion where the walker stands instead of first cutting across
            // the same obstacle to reach the opposite walking lane.
            sideOffset = route.connector ? laneOffset : -previousOffset;
            avoidPhase = AvoidPhase.Passing;
            avoidStartDistance = distance;
            progressPosition = body.position;
            network.Sample(path, distance, out var feet, out var forward);
            var target = feet + Vector3.Cross(Vector3.up, forward) * Lane(network.Path(path));
            progressDeadline = waitUntil + Vector3.Distance(body.position, target) / Mathf.Max(0.1f, speed)
                + Mathf.Max(0.1f, turnBackSeconds);
            avoidUntil = waitUntil + avoidHoldSeconds;
        }

        private enum WalkStatus { Walking, Following, Yielding, Turning, Rechecking, Rerouting, Recovering, RoleAction, ToCrossing, SignalWait, Crossing, CrossingExit, Visiting, Browsing, CheckingPhone, Resting, WaitingForCompanion }
        [SerializeField] private WalkStatus walkStatus;
        [SerializeField] private float lastForwardAt;
        [SerializeField] private int plannedExit = -1;
        [SerializeField] private int walkRoute = -1;
        private float blockedWalkSeconds;
        private int plannedFrom = -1, walkRepairPath = -1;
        private float walkRepairAlong, narrowWaitSeconds;
        private Vector3 walkRepairFeet;
        [SerializeField] private Vector3 walkGoal;
        internal bool UsesPassage(int key) => isActiveAndEnabled && !flying && !returning && !chasing && !needsSidewalk
            && crossingMove != CrossingMove.Crossing && crossingMove != CrossingMove.Exit
            && network != null && network.PassageKey(path) == key;

        private void RecordWalkStep(Vector3 next, Vector3 forward)
        {
            walkGoal = next;
            if (Vector3.Dot(next - body.position, forward) <= 0.005f) return;
            lastForwardAt = Time.time;
            blockedWalkSeconds = 0f;
        }

        private void YieldAtEntrance(PedestrianPath route, Vector3 feet, Vector3 right, Vector3 forward)
        {
            walkStatus = WalkStatus.Yielding;
            blockedWalkSeconds = 0f;
            int currentPassage = network.PassageKey(path);
            if (currentPassage >= 0 && currentPassage != network.PassageKey(plannedExit) && network.IsSingleFile(path))
            {
                // Do not hold one narrow run while waiting indefinitely for the next.
                narrowWaitSeconds += simulationStep;
                if (narrowWaitSeconds >= 1.25f && route.reverse >= 0 && route.reverse < network.PathCount && !route.connector)
                {
                    plannedExit = -1;
                    narrowWaitSeconds = 0f;
                    TurnBack(route);
                    return;
                }
            }
            float limit = Limit(route);
            if (limit < 0.48f || network.IsSingleFile(path)) return;
            var bay = feet + right * limit;
            if (!network.StaticClear(body.position, bay) || !ClearMove(body.position, bay)) return;
            float step = speed * mudMotion.AtFeet(body.position, simulationStep) * simulationStep;
            walkGoal = bay;
            body.MovePosition(Vector3.MoveTowards(body.position, bay, step));
            body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(forward), turnSpeed * simulationStep));
        }

        private void OnDrawGizmosSelected()
        {
            if (!Application.isPlaying || network == null || path < 0 || path >= network.PathCount) return;
            var route = network.Path(path);
            Gizmos.color = walkStatus == WalkStatus.Walking ? Color.cyan : Color.yellow;
            for (int i = 1; i < route.points.Length; i++) Gizmos.DrawLine(route.points[i - 1], route.points[i]);
            Gizmos.DrawWireSphere(walkGoal + Vector3.up * 0.1f, 0.18f);
        }

        private bool TryFollowWalker(Vector3 heading, out float space)
        {
            space = float.PositiveInfinity;
            int count = Physics.CapsuleCastNonAlloc(body.position + Vector3.up * 0.35f,
                body.position + Vector3.up * 1.45f, 0.28f, heading, hits, obstacleReach,
                obstacleMask, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            TrafficPedestrian leader = null;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.rigidbody == body || hit.normal.y >= 0.7f || hit.distance >= space) continue;
                space = hit.distance;
                leader = hit.rigidbody != null ? hit.rigidbody.GetComponent<TrafficPedestrian>() : null;
            }
            if (leader == null || leader.flying || Vector3.Dot(leader.transform.forward, heading) < 0.6f) return false;
            space = Mathf.Max(0f, space - 0.18f);
            return true;
        }

        private void ResolveWalkBlock(PedestrianPath route)
        {
            blocked = true;
            nextObstacleAt = 0f;
            float before = blockedWalkSeconds;
            blockedWalkSeconds += simulationStep;
            walkStatus = WalkStatus.Rechecking;
            if (before < 1f && blockedWalkSeconds >= 1f) ResetAvoidance();
            if (blockedWalkSeconds < 2.5f) return;
            walkStatus = WalkStatus.Rerouting;
            blockedWalkSeconds = 0f;
            if (route.length - distance <= 0.45f)
                foreach (int option in route.next)
                {
                    if (option == plannedExit || option < 0 || option >= network.PathCount) continue;
                    network.Sample(option, Mathf.Min(0.8f, network.Path(option).length), out var step, out _);
                    if (!network.StaticClear(body.position, step)) continue;
                    plannedExit = option;
                    ResetAvoidance();
                    return;
                }

            if (route.reverse < 0 || route.reverse >= network.PathCount) return;
            int retreat = route.connector ? network.Path(route.reverse).reverse : route.reverse;
            if (retreat < 0 || retreat >= network.PathCount) return;
            float along = route.connector ? 0f : Mathf.Clamp(route.length - distance, 0f, network.Path(retreat).length);
            network.Sample(retreat, Mathf.Min(network.Path(retreat).length, along + 0.65f), out var retreatFeet, out _);
            if (network.StaticClear(body.position, retreatFeet) && network.TryEnterPassage(retreat, this))
            { plannedExit = -1; TurnBack(route); return; }

            walkStatus = WalkStatus.Recovering;
            if (network.FindReturn(body.position, this, out var found, out float at, out var feet)
                && network.StaticClear(body.position, feet) && ClearMove(body.position, feet))
            {
                walkRepairPath = found; walkRepairAlong = at; walkRepairFeet = feet;
                StepWalkRepair();
            }
        }

        private bool StepWalkRepair()
        {
            walkStatus = WalkStatus.Recovering;
            walkGoal = walkRepairFeet;
            if (!network.PassageFree(walkRepairPath, this)) return true;
            var delta = walkRepairFeet - body.position;
            if (delta.sqrMagnitude < 0.0144f)
            {
                if (!network.TryEnterPassage(walkRepairPath, this)) return true;
                path = walkRepairPath; distance = walkRepairAlong;
                walkRepairPath = plannedExit = -1;
                ResetAvoidance();
                return true;
            }
            float walkStep = speed * mudMotion.AtFeet(body.position, simulationStep) * simulationStep;
            var next = Vector3.MoveTowards(body.position, walkRepairFeet, walkStep);
            if (!ClearMove(body.position, next)) { walkRepairPath = -1; return false; }
            body.MovePosition(next);
            var heading = Vector3.ProjectOnPlane(delta, Vector3.up);
            if (heading.sqrMagnitude > 0.0025f)
                body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(heading), turnSpeed * simulationStep));
            lastForwardAt = Time.time;
            return true;
        }

        private bool Blocked(Vector3 feet, Vector3 direction)
            => SweepBlocked(feet, direction, obstacleReach);

        private bool ClearMove(Vector3 from, Vector3 to)
        {
            var delta = to - from;
            return delta.sqrMagnitude < 0.000001f || !SweepBlocked(from, delta.normalized, delta.magnitude);
        }

        private bool SweepBlocked(Vector3 feet, Vector3 direction, float reach)
        {
            int count = Physics.CapsuleCastNonAlloc(feet + Vector3.up * 0.35f, feet + Vector3.up * 1.45f,
                0.28f, direction, hits, reach, obstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (hits[i].rigidbody != body && hits[i].normal.y < 0.7f) return true;
            return count == hits.Length;
        }

        public bool HasRoom(Vector3 feet)
        {
            int count = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * 0.35f, feet + Vector3.up * 1.45f,
                0.27f, overlaps, obstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) if (overlaps[i].attachedRigidbody != body) return false;
            return count < overlaps.Length;
        }

        public bool ReceivePunch(Vector3 direction)
        {
            if (!CanReact || network.Session != null && network.Session.IsMapOpen) return false;
            var away = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            // The punch power node (growth tree) throws harder.
            float power = network.Session != null ? network.Session.Growth.PunchPower : 1f;
            Launch((away * punchSpeed + Vector3.up * punchLift) * power, 0, true);
            BeginChainFlight();
            Enrage();
            return true;
        }

        // Running into a walker at speed bowls them over. Never a delivery or food recovery; those need a punch.
        public bool TryBodyKnock(Vector3 riderVelocity)
        {
            var horizontal = Vector3.ProjectOnPlane(riderVelocity, Vector3.up);
            if (!CanReact || horizontal.magnitude < knockMinimumSpeed) return false;
            Launch(horizontal * (knockSpeedShare / BodyResistance) + Vector3.up * punchLift, 0, true);
            Enrage();
            return true;
        }

        // Hazards can trip a walker even when the hazard has slowed below the running-hit threshold. Not the rider's
        // doing, so no anger; an angry walker stays angry and chases on once up.
        public bool TryHazardKnock(Vector3 velocity, bool allowFanFall = false)
        {
            if (!CanReact || network.Session != null && (network.Session.IsMapOpen || network.Session.IsPaused || network.Session.IsSettled)) return false;
            Launch(velocity, 0, false, allowFanFall: allowFanFall);
            return true;
        }

        bool IWorldImpactReceiver.TryImpact(in WorldImpact impact)
        {
            if (impact.Kind == ImpactKind.Traffic) return TryVehicleHit(impact.Velocity);
            if (impact.Kind == ImpactKind.PlayerBody) return TryBodyKnock(impact.Velocity);
            if (impact.Kind != ImpactKind.Chain)
                return TryHazardKnock(impact.Velocity, allowFanFall: impact.Kind is ImpactKind.Shell or ImpactKind.CreeperBlast);
            if (!CanReact) return false;
            Launch(impact.Velocity, impact.ChainDepth, impact.PlayerResponsible);
            if (impact.PlayerResponsible) Enrage();
            return true;
        }

        private readonly ImpactAttack chainImpact = new ImpactAttack();

        // Cars keep driving with the map open and throw fans as well as other NPCs.
        // Entering flight also rejects further hits (and their sounds) while the car is still touching this person.
        // A crowd member's body resistance does not apply, as with hazards.
        public bool TryVehicleHit(Vector3 velocity)
        {
            if (!CanReact) return false;
            Launch(velocity, 0, false, vehicleHit: true);
            return true;
        }

        // Fans only join anger when the rider knocks down their celebrity.
        private void Enrage()
        {
            if (anger == null || crowdMember && crowdFan) return;
            anger.Provoke(true);
            if (crowd != null) crowd.SpreadAnger(this);
        }

        // Pulled into a crowd's anger without being hit: chase at once, or once back up.
        public void JoinAnger()
        {
            if (anger == null) return;
            bool down = flying || returning;
            if (!anger.Provoke(down)) return;
            if (!down && !chasing) StartChase();
        }

        private void StartChase()
        {
            chasing = true;
            needsSidewalk = false;
            returning = false;
            lying = false;
            ApplyPose(Quaternion.identity, BodyCenter);
            body.isKinematic = false;
            body.useGravity = true;
            body.constraints = RigidbodyConstraints.FreezeRotation;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            if (crowdFan) body.mass = crowdBaseMass * crowdMassMultiplier;
            body.WakeUp();
            anger.BeginChase();
        }

        // Anger is over: a walker heads for the nearest sidewalk, a fan stops here, the celebrity returns to the centre.
        // A walker still flying or getting up returns the usual way.
        private void OnCalmed()
        {
            if (!chasing) return;
            chasing = false;
            if (crowdFan) { SetCrowdWalking(); return; }
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            SetWalking();
            if (crowdMember) { WalkHomeToCentre(); return; }
            WalkToSidewalk();
        }

        private void WalkToSidewalk()
        {
            needsSidewalk = false;
            nextReturnAt = Time.time + 0.5f;
            if (!network.FindReturn(body.position, this, out var route, out var along, out var feet)) { needsSidewalk = true; return; }
            returnPath = route; returnDistance = along; returnFeet = feet;
            BeginWalk();
        }

        // Walks back standing: the get-up has already happened.
        private void BeginWalk()
        {
            returning = true;
            getUpStartedAt = Time.time - getUpSeconds;
            getUpFrom = Quaternion.identity;
            var toward = Vector3.ProjectOnPlane(returnFeet - body.position, Vector3.up);
            returnGiveUpAt = Time.time + toward.magnitude / speed + returnWalkSlack;
            blocked = false; nextObstacleAt = 0f;
        }

        private void Launch(Vector3 velocity, int depth, bool byPlayer, bool vehicleHit = false, bool allowFanFall = false)
        {
            if (crowdMember && crowdFan && !vehicleHit && !allowFanFall)
            {
                // Vehicles, direct turtle-shell hits and creeper blasts can knock fans down.
                if (body.isKinematic) SetCrowdWalking();
                body.linearVelocity = Vector3.ProjectOnPlane(velocity, Vector3.up)
                    + Vector3.up * body.linearVelocity.y;
                body.WakeUp();
                return;
            }
            if (chasing) { chasing = false; anger.Interrupt(); }
            needsSidewalk = false;
            playerFlight = byPlayer;
            // Only a punch (BeginChainFlight) or a chain carried on gives a flight links to pass.
            chainLinks = 0;
            chainImpact.Begin();
            flying = true; hitAt = Time.time; floorAt = float.NegativeInfinity;
            returning = false;
            chainDepth = depth;
            ResetAvoidance();
            // Hit again while down: tumble on from the lying pose instead of popping upright.
            visualSpin = lying ? lieAngle : 0f;
            lying = false;
            body.isKinematic = false;
            body.useGravity = true;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.WakeUp();
            body.linearVelocity = flightVelocity = velocity;
            if (modelVisual != null) modelVisual.BeginRagdoll(this, body);
            if (byPlayer) PoliceHit();
            if (emotion != null) emotion.Hurt(vehicleHit, crowdMember);
            if (depth == 0) network.StartleAround(this);
        }

        // A fast flier passes the hit on: walkers it reaches fall over, and a pedestrian sent flying
        // by another one can bowl the rider over. The rider's own victims never knock the rider down.
        private void OnCollisionEnter(Collision collision)
        {
            if (!flying || collision.rigidbody == null) return;
            var horizontal = Vector3.ProjectOnPlane(flightVelocity, Vector3.up);
            float flightSpeed = horizontal.magnitude;
            var other = collision.rigidbody.GetComponent<TrafficPedestrian>();
            if (other == null && collision.rigidbody.TryGetComponent<RagdollBody>(out var proxy)) other = proxy.Owner as TrafficPedestrian;
            if (other == this) return;
            if (other != null)
            {
                if (chainDepth < chainLimit && flightSpeed >= chainMinimumSpeed)
                    chainImpact.TryHit(this, other, ImpactKind.Chain, other.transform.position,
                        (horizontal + Vector3.up * punchLift) * chainSpeedShare, playerFlight, chainDepth + 1);
            }
            else if (chainDepth > 0 && flightSpeed >= riderHitMinimumSpeed && collision.rigidbody.TryGetComponent<RiderMotor>(out var rider)
                && Vector3.Dot(horizontal, rider.transform.position - body.position) > 0f)
                rider.TryContactCrash(horizontal / flightSpeed * Mathf.Min(flightSpeed, 4f) + Vector3.up * 2f, 1.1f, this);
        }

        private void OnCollisionStay(Collision collision)
        {
            if (!flying) return;
            for (int i = 0; i < collision.contactCount; i++)
                if (collision.GetContact(i).normal.y > 0.7f) { floorAt = Time.time; break; }
        }
        internal void RagdollCollisionEnter(Collision collision) => OnCollisionEnter(collision);
        internal void RagdollCollisionStay(Collision collision) => OnCollisionStay(collision);

        // A landed pedestrian gets up on the spot and walks back to the nearest free sidewalk spot.
        // Falling off the map or a flight that never settles still snaps straight back.
        private void BeginReturn(bool snap)
        {
            if (snap && modelVisual != null) modelVisual.EndRagdoll(true);
            nextReturnAt = Time.time + 0.5f;
            if (anger != null && anger.IsAngry)
            {
                // Fell off the map or never settled: no chase from there.
                if (snap) anger.CalmQuietly();
                else { GetUpToChase(); return; }
            }
            if (crowdMember) { BeginCrowdReturn(snap); return; }
            if (!network.FindReturn(body.position, this, out var route, out var along, out var feet)) return;
            if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
            SetWalking();
            returnPath = route; returnDistance = along; returnFeet = feet;
            if (snap)
            {
                body.position = feet;
                JoinPath();
                return;
            }
            returning = true;
            getUpStartedAt = Time.time;
            // Get up from the pose the fall ended in; the walk back turns the body toward the sidewalk.
            getUpFrom = pose;
            var toward = Vector3.ProjectOnPlane(feet - body.position, Vector3.up);
            returnGiveUpAt = Time.time + getUpSeconds + toward.magnitude / speed + returnWalkSlack;
            blocked = false; nextObstacleAt = 0f;
        }

        // An angry walker gets up where it landed and then chases.
        private void GetUpToChase()
        {
            if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
            SetWalking();
            body.position = new Vector3(body.position.x, GroundHeight(body.position, body.position.y), body.position.z);
            returning = true;
            getUpStartedAt = Time.time;
            getUpFrom = pose;
            blocked = false;
        }

        private void WalkBack()
        {
            if (Time.time < getUpStartedAt + getUpSeconds) return;
            if (anger != null && anger.IsAngry) { StartChase(); return; }
            if (crowdMember && !walkingHome)
            {
                returning = false;
                lying = false;
                ApplyPose(Quaternion.identity, BodyCenter);
                SetCrowdWalking();
                return;
            }
            var toward = Vector3.ProjectOnPlane(returnFeet - body.position, Vector3.up);
            if (toward.sqrMagnitude <= 0.0144f)
            {
                if (walkingHome) { rejoiningAfterDisaster = false; StandAtCentre(); SetCrowdWalking(); }
                else JoinPath();
                return;
            }
            float groundSpeedScale = mudMotion.AtFeet(body.position, Time.fixedDeltaTime);
            if (Time.time >= returnGiveUpAt)
            {
                if (walkingHome)
                {
                    if (!rejoiningAfterDisaster) TeleportCrowd(crowdHome);
                    rejoiningAfterDisaster = false;
                    StandAtCentre(); SetCrowdWalking(); return;
                }
                body.position = returnFeet;
                JoinPath();
                return;
            }
            var direction = toward.normalized;
            if (Time.time >= nextObstacleAt)
            {
                nextObstacleAt = Time.time + 0.1f;
                blocked = Blocked(body.position, direction);
            }
            // Wait for whatever stands in the way; a lasting block ends in the snap above.
            if (blocked) return;
            float walkStep = speed * groundSpeedScale * Time.fixedDeltaTime;
            var next = body.position + direction * Mathf.Min(walkStep, toward.magnitude);
            next.y = GroundHeight(next, body.position.y);
            body.MovePosition(next);
            body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(direction), turnSpeed * Time.fixedDeltaTime));
        }

        // Off the sidewalk path the walker follows the terrain itself.
        private float GroundHeight(Vector3 at, float fallback)
        {
            int count = Physics.RaycastNonAlloc(at + Vector3.up * 1.2f, Vector3.down, hits, 3f, obstacleMask, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity, height = fallback;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.rigidbody != null || hit.normal.y < 0.7f || hit.distance >= nearest) continue;
                nearest = hit.distance;
                height = hit.point.y;
            }
            return height;
        }

        private void JoinPath()
        {
            if (!network.TryEnterPassage(returnPath, this))
            { returning = false; needsSidewalk = true; nextReturnAt = Time.time + 0.5f; return; }
            returning = false;
            walkRepairPath = plannedExit = -1;
            path = returnPath; distance = returnDistance;
            network.Sample(path, distance, out _, out var forward);
            body.rotation = Quaternion.LookRotation(forward);
            lying = false;
            ApplyPose(Quaternion.identity, BodyCenter);
            waitUntil = Time.time + 0.3f;
            ResetAvoidance();
        }

        private void LateUpdate()
        {
            if (visual == null || network == null || network.Session != null && network.Session.IsStreetStopped) return;
            if (visualSimulation != null && visualSimulation.VisualsSuspended) return;
            if (!((ISimulationPriority)this).RequiresFullSimulation && !simulation.IsNear(network.Session, transform.position)) return;
            if (modelVisual != null && modelVisual.HasRagdoll)
            {
                // Physical bones and the get-up blend replace the old whole-model spinning pose.
                ApplyPose(Quaternion.identity, BodyCenter); return;
            }
            if (flying)
            {
                // The first floor contact ends the tumble: settle face down or face up, whichever is nearer.
                if (!lying && Time.time - hitAt >= 0.15f && Time.time - floorAt <= 0.1f)
                {
                    lying = true;
                    lieAngle = Mathf.Repeat(visualSpin, 360f) < 180f ? 90f : 270f;
                }
                if (lying)
                {
                    var rotation = Quaternion.RotateTowards(pose, Quaternion.Euler(lieAngle, 0f, 0f), 540f * Time.deltaTime);
                    float resting = RestingHeight(rotation);
                    ApplyPose(rotation, Mathf.Max(resting, Mathf.MoveTowards(poseHeight, resting, 6f * Time.deltaTime)));
                }
                else
                {
                    visualSpin += 260f * Time.deltaTime;
                    ApplyPose(Quaternion.Euler(visualSpin, 0f, 12f), BodyCenter);
                }
            }
            else if (returning && Time.time < getUpStartedAt + getUpSeconds)
            {
                var rotation = Quaternion.Slerp(getUpFrom, Quaternion.identity, (Time.time - getUpStartedAt) / Mathf.Max(0.01f, getUpSeconds));
                ApplyPose(rotation, RestingHeight(rotation));
            }
            else
            {
                if (poseHeight != BodyCenter || pose != Quaternion.identity) ApplyPose(Quaternion.identity, BodyCenter);
                visual.localRotation = modelVisual != null ? restVisual : restVisual * Quaternion.Euler(0f, 0f, !blocked && Time.time >= waitUntil ? Mathf.Sin(Time.time * speed * 5f) * 3f : 0f);
                if (crowdMember && modelVisual == null)
                    visual.localPosition = restVisualPosition + Vector3.up * ((Mathf.Sin(Time.time * 9f + crowdPhase) + 1f) * 0.09f);
            }
        }

        private void ApplyPose(Quaternion rotation, float centerHeight)
        {
            pose = rotation;
            poseHeight = centerHeight;
            if (visual == null) return;
            visual.localRotation = rotation * restVisual;
            visual.localPosition = restVisualPosition + Vector3.up * centerHeight - rotation * (Vector3.up * BodyCenter);
        }

        // Lowest body-centre height that keeps the turned body (feet to head top) above the feet plane.
        private static float RestingHeight(Quaternion rotation)
        {
            float up = (rotation * Vector3.up).y;
            return Mathf.Max(0f, BodyCenter * up, (BodyCenter - BodyTop) * up) + BodyThickness * Mathf.Sqrt(Mathf.Max(0f, 1f - up * up));
        }
    }
}
