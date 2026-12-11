using UnityEngine;

namespace DeliveryRider
{
    public sealed class SlidingShellHazard : MonoBehaviour, IPlacedHazard
    {
        private SimulationUpdateGate simulation;
        private enum Phase { Ready, Sliding, Spent }

        public const int ShellCount = 8;
        private const float WallClearance = 0.01f;
        private const int MaximumReflectionsPerStep = 4;
        private const int MaximumBounces = 10;
        [SerializeField] private Transform[] shells = System.Array.Empty<Transform>();
        [SerializeField] private Vector3 pileOffset;
        [SerializeField, Min(0.01f)] private float radius = 0.6f;
        [SerializeField, Min(0.1f)] private float activationDistance = 25f;
        [SerializeField, Min(0.1f)] private float despawnDistance = 35f;
        [SerializeField, Min(0.1f)] private float slideSpeed = 12f;
        [SerializeField, Min(0.1f)] private float tumbleSeconds = 0.1f;
        [SerializeField, Min(0f)] private float hitSpeed = 7f;
        [SerializeField, Min(0f)] private float hitLift = 6.75f;
        [SerializeField, Min(0f)] private float rearmSeconds = 10f;
        [SerializeField, Min(0f)] private float rearmDistance = 8f;

        private RaycastHit[] sweepHits = new RaycastHit[32];
        private Collider[] overlaps = new Collider[16];
        private readonly int[] bounces = new int[ShellCount];
        private readonly ImpactAttack shellImpact = new ImpactAttack();
        private readonly WetMudHazard.GroundMotion[] mudMotions = new WetMudHazard.GroundMotion[ShellCount];
        private DeliverySession session;
        private RiderMotor rider;
        private HazardSlot slot;
        private Phase phase;
        private float elapsed;
        private IncidentFx fx;
        private ShellLook[] looks;

        // The model inside each sliding body. Only this child spins; the body's own heading steers the slide.
        private sealed class ShellLook
        {
            public Transform model;
            public Vector3 position, scale, heading;
            public Quaternion rotation;
            public float spin, phase, headingAt, nextDust;
        }

        public void Place(DeliverySession owner, RoadNetwork ground, HazardCandidate spot) => session = owner;

        private void Awake()
        {
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            slot = GetComponent<HazardSlot>();
            if (rider == null || shells.Length != ShellCount) { enabled = false; return; }
            fx = IncidentFx.For(this);
            looks = new ShellLook[shells.Length];
            for (int i = 0; i < shells.Length; i++)
            {
                var model = shells[i].childCount > 0 ? shells[i].GetChild(0) : null;
                if (model == null) continue;
                looks[i] = new ShellLook
                {
                    model = model, position = model.localPosition, rotation = model.localRotation, scale = model.localScale,
                    spin = (i % 2 == 0 ? 1f : -1f) * (15f + i * 7 % ShellCount * .5f), phase = i * 2.4f
                };
            }
        }

        private void OnEnable()
        {
            phase = Phase.Ready;
            elapsed = 0f;
        }

        private void OnDisable() => Finish();

        private void Update()
        {
            if (session.IsSettled || session.IsMapOpen && phase == Phase.Sliding) Finish();
        }

        // Presentation only: pop out of the pile, spin like a top, bob and leave skid lines.
        private void LateUpdate()
        {
            if (phase != Phase.Sliding || session.IsPaused || session.IsSettled || session.IsMapOpen) return;
            float age = elapsed + Time.time - Time.fixedTime, pop = Mathf.Clamp01(age / .22f) - 1f;
            for (int i = 0; i < shells.Length; i++)
            {
                var shell = shells[i]; var look = looks[i];
                if (look == null || !shell.gameObject.activeSelf) continue;
                var heading = shell.forward;
                if (Vector3.Dot(look.heading, heading) < .99f) { look.heading = heading; look.headingAt = Time.time; }
                // The body moves in physics steps; carry the look on between them.
                var ahead = Vector3.forward * (slideSpeed * mudMotions[i].Scale
                    * Mathf.Min(Time.time - Time.fixedTime, Time.fixedDeltaTime));
                look.model.localPosition = look.position + ahead + Vector3.up * (Mathf.Abs(Mathf.Sin(Time.time * 9f + look.phase)) * .05f);
                look.model.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 13f + look.phase) * 4f, 0f, Mathf.Cos(Time.time * 11f + look.phase) * 4f)
                    * Quaternion.AngleAxis(age * look.spin * Mathf.Rad2Deg, Vector3.up) * look.rotation;
                look.model.localScale = look.scale * Mathf.Max(.01f, 1f + 2.7f * pop * pop * pop + 1.7f * pop * pop);
                if (fx == null) continue;
                var ground = shell.position + heading * ahead.z + Vector3.down * (radius + .03f);
                fx.ShowShellSlide(ground, heading, Mathf.Min(3.2f, (Time.time - look.headingAt) * slideSpeed * .8f), ref look.nextDust);
            }
        }

        private void FixedUpdate()
        {
            if (session.IsPaused || session.IsSettled || session.IsMapOpen) return;
            if (phase != Phase.Sliding && !simulation.IsNear(session, transform.position)) return;
            elapsed += Time.fixedDeltaTime;
            Vector3 riderPosition = rider.transform.position;
            Vector3 origin = transform.TransformPoint(pileOffset);
            float horizontalDistanceSquared = HorizontalDistanceSquared(riderPosition - origin);
            switch (phase)
            {
                case Phase.Ready:
                    if ((slot == null || slot.StrikeAllowed) && horizontalDistanceSquared < activationDistance * activationDistance)
                        BeginWave(origin);
                    break;
                case Phase.Sliding:
                    bool anyActive = false;
                    float limitSquared = despawnDistance * despawnDistance;
                    for (int i = 0; i < shells.Length; i++)
                    {
                        var shell = shells[i];
                        if (!shell.gameObject.activeSelf) continue;
                        if (HorizontalDistanceSquared(shell.position - riderPosition) < limitSquared)
                            Move(shell, slideSpeed * mudMotions[i].AtFeet(shell.position - Vector3.up * radius, Time.fixedDeltaTime) * Time.fixedDeltaTime, ref bounces[i]);
                        if (HorizontalDistanceSquared(shell.position - riderPosition) >= limitSquared)
                            shell.gameObject.SetActive(false);
                        anyActive |= shell.gameObject.activeSelf;
                    }
                    if (!anyActive) Finish();
                    break;
                case Phase.Spent:
                    if ((slot == null || !slot.Consumed) && elapsed >= rearmSeconds &&
                        horizontalDistanceSquared > rearmDistance * rearmDistance)
                        phase = Phase.Ready;
                    break;
            }
        }

        private static float HorizontalDistanceSquared(Vector3 offset) => offset.x * offset.x + offset.z * offset.z;

        private void BeginWave(Vector3 origin)
        {
            phase = Phase.Sliding;
            System.Array.Clear(mudMotions, 0, mudMotions.Length);
            elapsed = 0f;
            AudioManager.Instance?.PlaySFX3D("melon_roll", transform.position);
            fx?.PlayShellSpawn(origin);
            float startAngle = Random.Range(0f, 360f);
            origin += Vector3.up * (radius + 0.03f);
            for (int i = 0; i < shells.Length; i++)
            {
                var shell = shells[i];
                bounces[i] = 0;
                shell.SetPositionAndRotation(origin, Quaternion.Euler(0f, startAngle + i * 360f / ShellCount, 0f));
                shell.gameObject.SetActive(true);
                var look = looks[i];
                if (look == null) continue;
                look.heading = shell.forward;
                look.headingAt = Time.time;
                look.nextDust = Time.time + .1f + i * .01f;
                look.model.localScale = look.scale * .01f;
            }
        }

        private void Move(Transform shell, float remaining, ref int bounceCount)
        {
            Vector3 position = shell.position;
            Vector3 direction = shell.forward;
            // Unity's sweep omits colliders already overlapping its starting sphere.
            int overlapping = Physics.OverlapSphereNonAlloc(position, radius, overlaps, ~0, QueryTriggerInteraction.Ignore);
            while (overlapping == overlaps.Length)
            {
                System.Array.Resize(ref overlaps, overlaps.Length * 2);
                overlapping = Physics.OverlapSphereNonAlloc(position, radius, overlaps, ~0, QueryTriggerInteraction.Ignore);
            }
            for (int i = 0; i < overlapping; i++)
                if (Contact(shell, overlaps[i].attachedRigidbody, direction)) return;

            for (int reflection = 0; reflection < MaximumReflectionsPerStep && remaining > 0f; reflection++)
            {
                int count = Physics.SphereCastNonAlloc(position, radius, direction, sweepHits, remaining, ~0, QueryTriggerInteraction.Ignore);
                while (count == sweepHits.Length)
                {
                    System.Array.Resize(ref sweepHits, sweepHits.Length * 2);
                    count = Physics.SphereCastNonAlloc(position, radius, direction, sweepHits, remaining, ~0, QueryTriggerInteraction.Ignore);
                }

                float nearest = remaining;
                int contactIndex = -1;
                Vector3 wallNormal = Vector3.zero;
                for (int i = 0; i < count; i++)
                {
                    var hit = sweepHits[i];
                    if (hit.distance > nearest) continue;
                    Vector3 normal = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
                    bool wall = hit.normal.y < 0.6f && Vector3.Dot(direction, normal) < -0.001f &&
                        HazardPhysics.IsBuildingOrBarrier(hit.collider);
                    if (!wall && !IsContactTarget(hit.rigidbody)) continue;
                    if (!wall && hit.distance == nearest && wallNormal != Vector3.zero) continue;
                    nearest = hit.distance;
                    wallNormal = wall ? normal : Vector3.zero;
                    contactIndex = i;
                }

                if (wallNormal == Vector3.zero)
                {
                    shell.position = position + direction * nearest;
                    if (contactIndex >= 0) Contact(shell, sweepHits[contactIndex].rigidbody, direction);
                    return;
                }

                if (++bounceCount >= MaximumBounces)
                {
                    shell.gameObject.SetActive(false);
                    return;
                }

                position += direction * nearest + wallNormal * WallClearance;
                remaining -= nearest;
                direction = Vector3.Reflect(direction, wallNormal).normalized;
                shell.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
            }
        }

        private static bool IsContactTarget(Rigidbody body) => body != null &&
            (body.TryGetComponent<RiderMotor>(out _) || body.TryGetComponent<TrafficCar>(out _) ||
             ImpactAttack.CanReceive(body));

        private bool Contact(Transform shell, Rigidbody body, Vector3 direction)
        {
            if (body == null) return false;
            bool accepted;
            if (body.TryGetComponent<RiderMotor>(out var target) && target == rider)
            {
                var away = Vector3.ProjectOnPlane(rider.transform.position - shell.position, Vector3.up);
                if (away.sqrMagnitude < 0.0001f) away = -rider.transform.forward;
                accepted = rider.TryHazardCrash(shell, away.normalized * hitSpeed + Vector3.up * hitLift, tumbleSeconds);
                if (accepted) AudioManager.Instance?.PlaySFX("melon_hit");
            }
            else if (body.TryGetComponent<TrafficCar>(out _)) accepted = true;
            else if (ImpactAttack.CanReceive(body))
            {
                shellImpact.Begin();
                accepted = shellImpact.TryHit(shell, ImpactAttack.Owner(body), ImpactKind.Shell, shell.position, direction * 3f + Vector3.up * 1.2f);
            }
            else return false;

            if (accepted && fx != null)
            {
                var between = Vector3.Lerp(shell.position, body.worldCenterOfMass, .5f);
                fx.PlayShellHit(looks[System.Array.IndexOf(shells, shell)]?.model, shell.position + Vector3.down * (radius + .03f), between, direction);
            }
            shell.gameObject.SetActive(false);
            return true;
        }

        private void Finish()
        {
            if (phase == Phase.Sliding) slot?.CompleteEncounter();
            foreach (var shell in shells) if (shell != null) shell.gameObject.SetActive(false);
            if (phase != Phase.Spent) elapsed = 0f;
            phase = Phase.Spent;
        }
    }
}
