using UnityEngine;

namespace DeliveryRider
{
    // Unattached birds expire after activation; attached birds use the rider's independent effect timer.
    public sealed partial class ChaseFlockHazard : MonoBehaviour, IPlacedHazard, ISimulationPriority
    {
        private SimulationUpdateGate simulation;
        bool ISimulationPriority.RequiresFullSimulation => phase == Phase.Chasing;
        private enum Phase { Idle, Chasing, Spent }
        [SerializeField] private DeliverySession session;
        [SerializeField] private Transform[] birds = System.Array.Empty<Transform>();
        [Header("Test values")]
        [SerializeField, Min(0.1f)] private float activationDistance = 20f;
        [SerializeField, Min(0.1f)] private float despawnDistance = 40f;
        [SerializeField, Min(0.1f)] private float roamingSeconds = 9f;
        [SerializeField, Min(0.01f)] private float fadeSeconds = 2f;
        [Tooltip("Attachment duration when the first chicken attaches.")]
        [SerializeField, Min(0.1f)] private float attachmentSeconds = 3f;
        [Tooltip("Time added for each additional chicken while attached.")]
        [SerializeField, Min(0.1f)] private float extraAttachmentSeconds = 1.5f;
        [SerializeField, Min(0.1f)] private float chaseSpeed = 5.2f;
        [SerializeField, Min(0f)] private float riderSpeedShare = 1.15f;
        [SerializeField, Min(0.1f)] private float maximumChaseSpeed = 20f;
        [Header("Independent wandering")]
        [SerializeField] private Vector2 turnInterval = new Vector2(0.35f, 0.8f);
        [SerializeField, Min(0f)] private float wanderRadius = 2.5f;
        [SerializeField, Range(0f, 180f)] private float wanderAngle = 65f;
        [SerializeField, Min(0.1f)] private float separationDistance = 0.8f;
        [SerializeField, Min(0.1f)] private float contactRadius = 0.65f;
        private RiderMotor rider;
        private CapsuleCollider playerShape;
        private RoadNetwork ground;
        private HazardSlot slot;
        private Vector3[] homes, headings;
        private Quaternion[] facings;
        private float[] turnAt;
        private bool[] attached;
        private Phase phase;
        private float elapsed;
        private bool hasAttachedBirds;
        // 먼저 치기 (growth tree): birds punched away cannot land on the rider before this.
        private float knockedUntil;
        private AnimalModelVisual[] models;
        private AnimalModelFade[] fades;

        public void Place(DeliverySession owner, RoadNetwork roadGround, HazardCandidate spot)
        {
            session = owner;
            ground = roadGround;
        }

        private void Awake()
        {
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            if (rider == null || birds.Length == 0) { enabled = false; return; }
            playerShape = rider.GetComponent<CapsuleCollider>();
            slot = GetComponent<HazardSlot>();
            homes = new Vector3[birds.Length];
            birdMud = new WetMudHazard.GroundMotion[birds.Length];
            facings = new Quaternion[birds.Length];
            headings = new Vector3[birds.Length];
            turnAt = new float[birds.Length];
            attached = new bool[birds.Length];
            models = new AnimalModelVisual[birds.Length];
            fades = new AnimalModelFade[birds.Length];
            for (int i = 0; i < birds.Length; i++)
            {
                if (birds[i] == null) { enabled = false; return; }
                homes[i] = birds[i].localPosition;
                facings[i] = birds[i].localRotation;
                models[i] = birds[i].GetComponentInChildren<AnimalModelVisual>(true);
                if (models[i] != null) models[i].SetPhase(i * 0.137f);
                fades[i] = new AnimalModelFade(birds[i]);
            }
            PrepareVisual();
        }

        private void OnEnable()
        {
            if (homes == null || rider == null) return;
            rider.ReactionChanged += OnReaction;
            rider.SafePositionRestored += OnSafePositionRestored;
            ResetBirds();
            phase = Phase.Idle;
        }

        private void OnDisable()
        {
            if (rider != null)
            {
                rider.ReactionChanged -= OnReaction;
                rider.SafePositionRestored -= OnSafePositionRestored;
            }
            Finish();
        }

        private void OnReaction(RiderReactionState state)
        {
            if (hasAttachedBirds && state != RiderReactionState.Normal) Finish();
        }

        private void OnSafePositionRestored()
        {
            if (hasAttachedBirds) Finish();
        }

        private void Update()
        {
            if (rider != null && session.IsSettled && phase == Phase.Chasing) Finish();
        }

        private void FixedUpdate()
        {
            if (rider == null || session.IsPaused || session.IsSettled) return;
            if (phase != Phase.Chasing && !simulation.IsNear(session, transform.position)) return;
            switch (phase)
            {
                case Phase.Idle:
                    if (!session.IsMapOpen && !rider.IsRecovering && Near(transform.position, activationDistance))
                    {
                        elapsed = 0f;
                        System.Array.Clear(birdMud, 0, birdMud.Length);
                        for (int i = 0; i < birds.Length; i++)
                        {
                            turnAt[i] = 0f;
                            birds[i].gameObject.SetActive(true);
                        }
                        phase = Phase.Chasing;
                        AudioManager.Instance?.PlaySFX3D("chicken_chase", transform.position);
                    }
                    break;
                case Phase.Chasing:
                    Chase();
                    break;
                case Phase.Spent:
                    if (!Near(transform.position, activationDistance * 3f))
                    {
                        ResetBirds();
                        phase = Phase.Idle;
                    }
                    break;
            }
        }

        private WetMudHazard.GroundMotion[] birdMud;
        private float NextTurnDelay() => Random.Range(Mathf.Max(0.1f, turnInterval.x), Mathf.Max(0.1f, Mathf.Max(turnInterval.x, turnInterval.y)));

        private void Chase()
        {
            elapsed += Time.fixedDeltaTime;
            if (session.IsMapOpen) { Finish(); return; }
            if (hasAttachedBirds)
            {
                if (!rider.HasChickenAttachment(this))
                {
                    EndAttachedBirds();

                }
            }
            var feet = rider.transform.position;
            feet.y = playerShape != null ? playerShape.bounds.min.y : feet.y - 1f;
            float speed = Mathf.Clamp(rider.HorizontalSpeed * riderSpeedShare, chaseSpeed, Mathf.Max(chaseSpeed, maximumChaseSpeed));
            for (int i = 0; i < birds.Length; i++)
            {
                if (attached[i] || !birds[i].gameObject.activeSelf) continue;
                if (elapsed >= roamingSeconds)
                {
                    birds[i].gameObject.SetActive(false);
                    continue;
                }
                fades[i].SetOpacity(Mathf.Clamp01((roamingSeconds - elapsed) / Mathf.Min(fadeSeconds, roamingSeconds)));
                var before = birds[i].position;
                if ((before - rider.transform.position).sqrMagnitude > despawnDistance * despawnDistance)
                {
                    birds[i].gameObject.SetActive(false);
                    continue;
                }
                if (elapsed >= turnAt[i])
                {
                    float angle = i * Mathf.PI * 2f / birds.Length + Random.Range(-0.6f, 0.6f);
                    var target = feet + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * wanderRadius;
                    var seek = Vector3.ProjectOnPlane(target - before, Vector3.up).normalized;
                    headings[i] = Quaternion.Euler(0f, Random.Range(-wanderAngle, wanderAngle), 0f) * seek;
                    turnAt[i] = elapsed + NextTurnDelay();
                }
                var separation = Vector3.zero;
                for (int j = 0; j < birds.Length; j++)
                {
                    if (j == i || attached[j] || !birds[j].gameObject.activeSelf) continue;
                    var away = Vector3.ProjectOnPlane(before - birds[j].position, Vector3.up);
                    float distance = away.magnitude;
                    if (distance > 0.001f && distance < separationDistance)
                        separation += away / distance * (1f - distance / separationDistance);
                }
                if (DisasterDanger.TryGet(before, out var escape))
                {
                    var retreat = before + escape * (speed * birdMud[i].AtFeet(before, Time.fixedDeltaTime) * Time.fixedDeltaTime);
                    birds[i].position = ground != null ? ground.OnGround(retreat, 0f) : retreat;
                    birds[i].rotation = Quaternion.LookRotation(escape);
                    continue;
                }
                float travel = speed * birdMud[i].AtFeet(before, Time.fixedDeltaTime) * Time.fixedDeltaTime;
                var step = (headings[i] + separation * 1.5f).normalized * travel;
                var position = before + step;
                if (ground != null) position = ground.OnGround(position, 0f);
                else position.y = feet.y;
                birds[i].position = position;
                if (step.sqrMagnitude > 0.0001f) birds[i].rotation = Quaternion.LookRotation(step);
                // Sweep the travelled segment so fast birds can touch the rider between fixed frames.
                var flatStep = Vector3.ProjectOnPlane(position - before, Vector3.up);
                float t = flatStep.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector3.Dot(feet - before, flatStep) / flatStep.sqrMagnitude) : 0f;
                if (Near(Vector3.Lerp(before, position, t), contactRadius) && !rider.IsRecovering && Time.time >= knockedUntil)
                {
                    if (rider.TryAttachChicken(this, attachmentSeconds, extraAttachmentSeconds))
                    {
                        fades[i].SetOpacity(1f);
                        attached[i] = true; hasAttachedBirds = true;
                        AudioManager.Instance?.PlaySFX("chicken_attach");
                    }
                }
            }
            bool anyBird = false;
            foreach (var bird in birds) if (bird.gameObject.activeSelf) { anyBird = true; break; }
            if (!anyBird && !hasAttachedBirds) Finish();
        }

        // 먼저 치기 (growth tree): a punch at the chasing birds keeps them off the rider for seconds; birds already
        // clinging stay until shaken off with Space.
        public bool TryFistKnock(float seconds)
        {
            if (phase != Phase.Chasing) return false;
            knockedUntil = Time.time + seconds;
            return true;
        }

        private void LateUpdate()
        {
            PlaceAttachedBirds();
            ShowBirds();
        }

        private void PlaceAttachedBirds()
        {
            if (!hasAttachedBirds || playerShape == null) return;
            var head = playerShape.bounds.center + Vector3.up * (playerShape.bounds.extents.y + 0.03f);
            int count = 0;
            for (int i = 0; i < birds.Length; i++) if (attached[i]) count++;
            int index = 0;
            for (int i = 0; i < birds.Length; i++)
            {
                if (!attached[i]) continue;
                float angle = index++ * Mathf.PI * 2f / count;
                var offset = count == 1 ? Vector3.zero : new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.25f;
                birds[i].SetPositionAndRotation(head + offset, rider.transform.rotation);
                if (models[i] != null) models[i].SetMoving(true);
            }
        }

        private bool Near(Vector3 point, float radius)
        {
            var offset = rider.transform.position - point;
            return Mathf.Abs(offset.y) < 2.5f && new Vector2(offset.x, offset.z).sqrMagnitude < radius * radius;
        }

        private void ResetBirds()
        {
            for (int i = 0; i < birds.Length; i++)
            {
                attached[i] = false;
                fades[i].SetOpacity(1f);
                if (models != null && models[i] != null) models[i].UseAutomaticMovement();
                birds[i].localPosition = homes[i];
                birds[i].localRotation = facings[i];
                birds[i].gameObject.SetActive(false);
            }
        }

        private void EndAttachedBirds()
        {
            if (rider != null) rider.EndChickenAttachment(this);
            hasAttachedBirds = false;
            if (attached == null) return;
            for (int i = 0; i < birds.Length; i++)
            {
                if (!attached[i]) continue;
                attached[i] = false;
                if (birds[i] != null) birds[i].gameObject.SetActive(false);
            }
        }

        private void Finish()
        {
            GetComponent<HazardSlot>()?.CompleteEncounter();
            EndAttachedBirds();
            if (attached != null)
                for (int i = 0; i < birds.Length; i++)
                {
                    attached[i] = false;
                    if (birds[i] != null) birds[i].gameObject.SetActive(false);
                }
            phase = Phase.Spent;
        }

        private void OnDestroy()
        {
            if (fades == null) return;
            foreach (var fade in fades) fade?.Dispose();
        }
    }
}
