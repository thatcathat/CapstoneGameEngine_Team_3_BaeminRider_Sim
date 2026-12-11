using UnityEngine;

namespace DeliveryRider
{
    [DefaultExecutionOrder(-50)]
    public sealed class UfoHazard : MonoBehaviour, IPlacedHazard
    {
        private SimulationUpdateGate simulation;
        public const string Type = "ufo";
        private enum Phase { Waiting, Arrival, Searching, Lifting, Transporting, Releasing, Leaving, Spent }
        [SerializeField] private UfoVisual visual;
        [SerializeField, Min(1f)] private float detectionRadius = 18f;
        [SerializeField, Min(0.2f)] private float warningSeconds = 1f;
        [SerializeField, Min(1f)] private float searchSeconds = 9f;
        [SerializeField, Min(0.5f)] private float searchRadius = 24f;
        // Retained for older prefabs; missing/invalid ranges can still use their tuned radius.
        [SerializeField, HideInInspector] private float beamRadius = 2.3f;
        [SerializeField] private Vector2 beamRadiusRange = new Vector2(1.8f, 3.2f);
        [SerializeField, Min(0.1f)] private float pullSeconds = 1.3f;
        [SerializeField, Min(0.05f)] private float pullHeight = 0.8f;
        [SerializeField, Range(0f, 80f)] private float pullSlowPercent = 20f;
        [SerializeField, Min(0.1f)] private float pullReleaseSeconds = 0.5f;
        [SerializeField, Min(0.05f)] private float captureBlendSeconds = 0.25f;
        [SerializeField, Min(0.1f)] private float beamSpeed = 8.5f;
        [SerializeField, Min(0.1f)] private float beamAcceleration = 12f;
        [SerializeField, Min(0.1f)] private float retargetSeconds = 0.3f;
        [SerializeField, Min(0f)] private float predictionSeconds = 0.6f;
        [SerializeField, Min(0.1f)] private float contactFollowSpeed = 6.2f;
        [SerializeField, Min(0.05f)] private float contactRetargetSeconds = 0.15f;
        [SerializeField, Min(0f)] private float contactFollowSeconds = 0.8f;
        [SerializeField, Min(5f)] private float maximumPursuitDistance = 80f;
        [SerializeField, Min(1f)] private float shipHeight = 22f;
        [SerializeField, Min(0.1f)] private float liftSeconds = 3f;
        [SerializeField, Min(1f)] private float liftHeight = 11f;
        [SerializeField] private Vector2 transportDistance = new Vector2(15f, 30f);
        [SerializeField, Min(0.1f)] private float transportSeconds = 2f;
        [SerializeField, Min(0.1f)] private float releaseSeconds = 0.4f;
        [SerializeField, Min(1f)] private float cooldownSeconds = 60f;
        private static UfoHazard active;
        private static float nextAppearance;
        private static int sceneHandle;
        private DeliverySession session;
        private RoadNetwork ground;
        private RiderMotor rider;
        private CapsuleCollider shape;
        private HazardSlot slot;
        private UfoFlightSpace space;
        private Phase phase;
        private Vector3 home, beam, goal, beamVelocity, start, destination, held, captureVelocity, liftAnchor, captureBeam, goalVelocity;
        private float elapsed, retargetAt, altitude, searchElapsed, currentBeamRadius, pullProgress, captureAt, driftSeconds;
        private float pursuitDistance, lastContactAt;
        private bool pullRejected, followingContact, searchExhausted;
        public bool IsActive => phase != Phase.Waiting && phase != Phase.Spent;
        public string Status => phase == Phase.Searching && pullProgress > 0f ? "흡입 중 · 불빛 밖으로 이동하세요."
            : IsActive ? $"진행: {phase}" : "주변 접근 대기";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetShared() { active = null; nextAppearance = 0f; sceneHandle = 0; }
        public void Place(DeliverySession owner, RoadNetwork roads, HazardCandidate spot)
        { session = owner; ground = roads; }
        private void Awake()
        {
            if (sceneHandle != gameObject.scene.handle) { ResetShared(); sceneHandle = gameObject.scene.handle; }
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            if (rider == null || ground == null || visual == null) { enabled = false; return; }
            shape = rider.GetComponent<CapsuleCollider>(); slot = GetComponent<HazardSlot>(); home = transform.position;
            space = new UfoFlightSpace(session, ground, FindFirstObjectByType<PedestrianNetwork>(), shape);
            visual.gameObject.SetActive(false);
        }
        private void OnEnable() { if (rider != null) rider.SafePositionRestored += OnSafeReturn; }
        private void OnDisable()
        {
            if (rider != null) { rider.SafePositionRestored -= OnSafeReturn; rider.EndUfoPull(this); rider.EndUfoCarry(this, true); }
            if (active == this) { active = null; nextAppearance = Mathf.Max(nextAppearance, Time.time + cooldownSeconds); }
            phase = Phase.Spent;
            if (visual != null) visual.gameObject.SetActive(false);
        }
        private void OnSafeReturn() { if (IsActive) Finish(); }
        private void Update()
        {
            // Settlement pauses physics; teardown still releases a held player in Update.
            if (IsActive && (session.IsSettled || session.IsMapOpen || session.IsDayClosed))
            { rider.EndUfoPull(this); rider.EndUfoCarry(this, true); Finish(); }
        }
        public bool SummonForDevelopment()
        {
            if (!isActiveAndEnabled || rider == null || active != null || !rider.CanUfoTarget) return false;
            if (IsActive) return false;
            Begin(home); return true;
        }
        private void Begin(Vector3 centre)
        {
            active = this; phase = Phase.Arrival; elapsed = searchElapsed = 0f;
            home = ground.OnGround(centre, 0f);
            beam = home + Vector3.ProjectOnPlane(rider.transform.forward, Vector3.up).normalized * 6f;
            beamVelocity = Vector3.zero; retargetAt = pullProgress = 0f; pullRejected = false;
            pursuitDistance = 0f; lastContactAt = float.NegativeInfinity; followingContact = searchExhausted = false;
            goalVelocity = Vector3.zero;
            float smallest = Mathf.Min(beamRadiusRange.x, beamRadiusRange.y), largest = Mathf.Max(beamRadiusRange.x, beamRadiusRange.y);
            if (largest <= 0f) { smallest = beamRadius * 0.78f; largest = beamRadius * 1.39f; }
            currentBeamRadius = Random.Range(Mathf.Max(0.5f, smallest), Mathf.Max(0.5f, largest));
            visual.gameObject.SetActive(true);
            AudioManager.Instance?.PlaySFX3D("ufo_arrive", home);
            Draw();
        }
        private void FixedUpdate()
        {
            if (rider == null || session.IsStreetPaused || session.IsSettled || session.IsMapOpen || session.IsDayClosed) return;
            if (!IsActive && !simulation.IsNear(session, transform.position)) return;
            float dt = Time.fixedDeltaTime;
            if (phase == Phase.Waiting)
            {
                if (active == null && Time.time >= nextAppearance && session.HasDayStarted && rider.CanUfoTarget
                    && (slot == null || slot.StrikeAllowed)
                    && Vector3.ProjectOnPlane(rider.transform.position - home, Vector3.up).sqrMagnitude < detectionRadius * detectionRadius
                    && Mathf.Abs(rider.transform.position.y - home.y) < 3f) Begin(home);
                return;
            }
            if (phase == Phase.Spent) return;
            elapsed += dt;
            switch (phase)
            {
                case Phase.Arrival:
                    if (elapsed >= Mathf.Max(0.2f, warningSeconds)) { phase = Phase.Searching; elapsed = 0f; }
                    break;
                case Phase.Searching:
                    searchElapsed += dt;
                    searchExhausted |= searchElapsed >= searchSeconds || pursuitDistance >= maximumPursuitDistance;
                    if (!searchExhausted) MoveSearchBeam(dt);
                    UpdatePull(dt);
                    if (phase == Phase.Searching && searchExhausted && pullProgress <= 0f) Leave();
                    break;
                case Phase.Lifting:
                case Phase.Transporting:
                case Phase.Releasing:
                    if (!rider.IsUfoCarried) { Leave(); break; }
                    if (phase == Phase.Lifting)
                    {
                        held = LiftPosition(elapsed);
                        if (elapsed >= Mathf.Max(0.1f, liftSeconds)) { phase = Phase.Transporting; elapsed = 0f; }
                    }
                    else if (phase == Phase.Transporting)
                    {
                        float t = Mathf.SmoothStep(0f, 1f, elapsed / Mathf.Max(0.1f, transportSeconds));
                        held = Vector3.Lerp(new Vector3(liftAnchor.x, altitude, liftAnchor.z), new Vector3(destination.x, altitude, destination.z), t);
                        if (t >= 1f) { phase = Phase.Releasing; elapsed = 0f; }
                    }
                    // Recheck moving scenery/crater changes before moving a kinematic capsule through it.
                    if (!space.ClearSegment(rider.transform.position, held))
                    { rider.EndUfoCarry(this, true); Finish(); return; }
                    rider.MoveUfoCarry(this, held);
                    beam = Vector3.Lerp(captureBeam, held, Mathf.SmoothStep(0f, 1f, (Time.time - captureAt) / Mathf.Max(0.05f, captureBlendSeconds)));
                    if (phase == Phase.Releasing && elapsed >= releaseSeconds)
                    {
                        if (!space.Clear(destination, true) || !space.ClearSegment(held, destination))
                        { rider.EndUfoCarry(this, true); Finish(); return; }
                        rider.EndUfoCarry(this, false);
                        AudioManager.Instance?.PlaySFX3D("ufo_release", held);
                        Leave();
                    }
                    break;
                case Phase.Leaving:
                    if (elapsed >= 1f) { visual.Vanish(); Finish(); return; }
                    break;
            }
            Draw();
        }
        private void MoveSearchBeam(float dt)
        {
            if (!pullRejected && TouchesBeam()) lastContactAt = Time.time;
            bool following = !pullRejected && Time.time - lastContactAt <= contactFollowSeconds;
            if (following != followingContact) { followingContact = following; retargetAt = 0f; }
            float interval = Mathf.Max(0.05f, following ? contactRetargetSeconds : retargetSeconds);
            if (elapsed >= retargetAt)
            {
                var player = rider.transform.position;
                goalVelocity = Vector3.ProjectOnPlane(rider.Velocity, Vector3.up);
                float gap = Vector3.ProjectOnPlane(player - beam, Vector3.up).magnitude;
                // Reduce the lead near contact, otherwise the light can orbit perpetually ahead of the rider.
                float lead = following ? 0f : Mathf.Clamp01((gap - currentBeamRadius) / Mathf.Max(0.5f, currentBeamRadius * 2f));
                var target = player + goalVelocity * (Mathf.Max(0f, predictionSeconds) * lead);
                // The search window follows the UFO instead of staying at its original spawn.
                goal = beam + Vector3.ClampMagnitude(Vector3.ProjectOnPlane(target - beam, Vector3.up), Mathf.Max(0.5f, searchRadius));
                retargetAt = elapsed + interval;
            }
            float speed = Mathf.Max(0.1f, following ? contactFollowSpeed : beamSpeed);
            var correction = Vector3.ProjectOnPlane(goal - beam, Vector3.up) / Mathf.Max(0.1f, interval);
            // Matching the sampled rider velocity helps contact last long enough for the soft pull.
            // Acceleration remains limited so a sudden turn can still shake the beam off.
            var desired = Vector3.ClampMagnitude(goalVelocity + correction, speed);
            beamVelocity = Vector3.MoveTowards(beamVelocity, desired, Mathf.Max(0.1f, beamAcceleration) * dt);
            var step = Vector3.ClampMagnitude(beamVelocity * dt, Mathf.Max(0f, maximumPursuitDistance - pursuitDistance));
            beam += step; pursuitDistance += step.magnitude;
            searchExhausted |= pursuitDistance >= maximumPursuitDistance;
        }
        private bool TouchesBeam()
        {
            var floor = space.BeamGround(beam, Mathf.Max(shipHeight, liftHeight + 4f));
            var bounds = shape.bounds;
            return bounds.max.y >= floor.y && bounds.min.y <= floor.y + 3f
                && Vector3.ProjectOnPlane(bounds.center - floor, Vector3.up).sqrMagnitude <= currentBeamRadius * currentBeamRadius;
        }
        private void UpdatePull(float dt)
        {
            bool touching = TouchesBeam();
            if (!touching) pullRejected = false;
            if (touching && !pullRejected) lastContactAt = Time.time;
            bool pulling = touching && !pullRejected && !searchExhausted;
            pullProgress = Mathf.MoveTowards(pullProgress, pulling ? 1f : 0f,
                dt / Mathf.Max(0.1f, pulling ? pullSeconds : pullReleaseSeconds));
            if (pullProgress <= 0f) { rider.EndUfoPull(this); return; }
            float height = space.Stand(rider.transform.position).y + pullHeight * Mathf.SmoothStep(0f, 1f, pullProgress);
            float moveScale = Mathf.Lerp(1f, 1f - Mathf.Clamp(pullSlowPercent, 0f, 80f) * 0.01f, Mathf.SmoothStep(0f, 1f, pullProgress));
            if (!rider.PullFromUfo(this, height, pullReleaseSeconds, moveScale))
            { pullProgress = 0f; rider.EndUfoPull(this); return; }
            if (pulling && pullProgress >= 1f) TryCapture();
        }
        private void TryCapture()
        {
            // A rejected visit must exit the light before trying again, rather than bobbing forever.
            pullRejected = true;
            if (!rider.CanUfoTarget) return;
            start = rider.transform.position;
            captureVelocity = rider.Velocity;
            var horizontal = Vector3.ProjectOnPlane(captureVelocity, Vector3.up);
            driftSeconds = Mathf.Min(Mathf.Max(0.05f, captureBlendSeconds), 1.5f / Mathf.Max(0.01f, horizontal.magnitude));
            liftAnchor = start + horizontal * driftSeconds;
            if (!space.ClearSegment(start, liftAnchor)
                || !space.TryLanding(liftAnchor, transportDistance, Mathf.Max(1f, liftHeight), out destination, out altitude)) return;
            var first = LiftPosition(Time.fixedDeltaTime);
            if (!space.ClearSegment(start, first)) return;
            if (!rider.TryBeginUfoCarry(this, liftSeconds + transportSeconds + releaseSeconds)) return;
            held = first; captureBeam = beam; captureAt = Time.time; phase = Phase.Lifting; elapsed = Time.fixedDeltaTime;
            rider.MoveUfoCarry(this, held);
            AudioManager.Instance?.PlaySFX3D("ufo_capture", start);
        }
        private Vector3 LiftPosition(float seconds)
        {
            float duration = Mathf.Max(0.1f, liftSeconds), t = Mathf.Clamp01(seconds / duration);
            var position = Vector3.Lerp(start, liftAnchor, 1f - Mathf.Exp(-seconds / Mathf.Max(0.01f, driftSeconds)));
            // Match the soft pull's actual velocity at capture, and stop vertically at the top.
            position.y = (2f*t*t*t - 3f*t*t + 1f) * start.y + (t*t*t - 2f*t*t + t) * duration * captureVelocity.y
                + (-2f*t*t*t + 3f*t*t) * altitude;
            return position;
        }
        private void Leave() { rider.EndUfoPull(this); pullProgress = 0f; phase = Phase.Leaving; elapsed = 0f; nextAppearance = Time.time + cooldownSeconds; }
        private void Finish()
        {
            bool wasActive = IsActive;
            rider.EndUfoPull(this); pullProgress = 0f;
            phase = Phase.Spent;
            if (active == this) active = null;
            if (wasActive) nextAppearance = Mathf.Max(nextAppearance, Time.time + cooldownSeconds);
            visual.gameObject.SetActive(false);
            slot?.CompleteEncounter();
        }
        private void Draw()
        {
            float height = Mathf.Max(shipHeight, liftHeight + 4f);
            var floor = space.BeamGround(beam, height);
            var ship = ground.OnGround(beam, height);
            if (phase == Phase.Arrival) ship += Vector3.up * (1f - Mathf.Clamp01(elapsed / Mathf.Max(0.2f, warningSeconds))) * 15f;
            if (phase == Phase.Leaving) ship += (Vector3.up * 18f + Vector3.right * 30f) * elapsed * elapsed;
            float light = phase == Phase.Arrival ? 0.2f : phase == Phase.Leaving ? 0f : 1f;
            if (phase == Phase.Releasing) light *= 0.45f + 0.55f * Mathf.Sin(elapsed * 55f);
            float capture = phase == Phase.Searching ? pullProgress : phase == Phase.Lifting || phase == Phase.Transporting || phase == Phase.Releasing ? 1f : 0f;
            var audioPosition = phase is Phase.Lifting or Phase.Transporting or Phase.Releasing ? rider.transform.position : floor;
            visual.Pose(ship, floor, currentBeamRadius, Mathf.Clamp01(light), capture, audioPosition);
            visual.Show(phase switch
            {
                Phase.Searching => UfoVisual.Stage.Searching,
                Phase.Lifting or Phase.Transporting => UfoVisual.Stage.Carrying,
                Phase.Releasing => UfoVisual.Stage.Releasing,
                Phase.Leaving => UfoVisual.Stage.Leaving,
                _ => UfoVisual.Stage.Arrival
            }, rider.transform.position);
        }
    }
}
