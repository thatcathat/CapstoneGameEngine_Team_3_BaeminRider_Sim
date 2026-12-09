using UnityEngine;

namespace DeliveryRider
{
    public sealed class SlidingShellHazard : MonoBehaviour, IPlacedHazard
    {
        private enum Phase { Ready, Sliding, Spent }

        public const int ShellCount = 8;
        private const float WallClearance = 0.01f;
        private const int MaximumReflectionsPerStep = 4;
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
        private DeliverySession session;
        private RiderMotor rider;
        private HazardSlot slot;
        private Phase phase;
        private float elapsed;

        public void Place(DeliverySession owner, RoadNetwork ground, HazardCandidate spot) => session = owner;

        private void Awake()
        {
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            slot = GetComponent<HazardSlot>();
            if (rider == null || shells.Length != ShellCount) enabled = false;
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

        private void FixedUpdate()
        {
            if (session.IsPaused || session.IsSettled || session.IsMapOpen) return;
            elapsed += Time.fixedDeltaTime;
            Vector3 riderPosition = rider.transform.position;
            Vector3 origin = transform.TransformPoint(pileOffset);
            Vector3 offset = riderPosition - origin;
            float horizontalDistanceSquared = offset.x * offset.x + offset.z * offset.z;
            switch (phase)
            {
                case Phase.Ready:
                    if ((slot == null || slot.StrikeAllowed) && Mathf.Abs(offset.y) < 3f &&
                        horizontalDistanceSquared < activationDistance * activationDistance)
                        BeginWave(origin);
                    break;
                case Phase.Sliding:
                    bool anyActive = false;
                    float limitSquared = despawnDistance * despawnDistance;
                    foreach (var shell in shells)
                    {
                        if (!shell.gameObject.activeSelf) continue;
                        if ((shell.position - riderPosition).sqrMagnitude < limitSquared)
                            Move(shell, slideSpeed * WetMudHazard.SpeedScaleAt(shell.position) * Time.fixedDeltaTime);
                        if ((shell.position - riderPosition).sqrMagnitude >= limitSquared)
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

        private void BeginWave(Vector3 origin)
        {
            phase = Phase.Sliding;
            elapsed = 0f;
            AudioManager.Instance?.PlaySFX3D("melon_roll", transform.position);
            float startAngle = Random.Range(0f, 360f);
            origin += Vector3.up * (radius + 0.03f);
            for (int i = 0; i < shells.Length; i++)
            {
                var shell = shells[i];
                shell.SetPositionAndRotation(origin, Quaternion.Euler(0f, startAngle + i * 360f / ShellCount, 0f));
                shell.gameObject.SetActive(true);
            }
        }

        private void Move(Transform shell, float remaining)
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

                position += direction * nearest + wallNormal * WallClearance;
                remaining -= nearest;
                direction = Vector3.Reflect(direction, wallNormal).normalized;
                shell.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
            }
        }

        private static bool IsContactTarget(Rigidbody body) => body != null &&
            (body.TryGetComponent<RiderMotor>(out _) || body.TryGetComponent<TrafficCar>(out _) ||
             body.TryGetComponent<TrafficPedestrian>(out _));

        private bool Contact(Transform shell, Rigidbody body, Vector3 direction)
        {
            if (body == null) return false;
            if (body.TryGetComponent<RiderMotor>(out var target) && target == rider)
            {
                var away = Vector3.ProjectOnPlane(rider.transform.position - shell.position, Vector3.up);
                if (away.sqrMagnitude < 0.0001f) away = -rider.transform.forward;
                if (rider.TryHazardCrash(shell, away.normalized * hitSpeed + Vector3.up * hitLift, tumbleSeconds))
                    AudioManager.Instance?.PlaySFX("melon_hit");
            }
            else if (body.TryGetComponent<TrafficPedestrian>(out var person))
                person.TryHazardKnock(direction * 3f + Vector3.up * 1.2f);
            else if (!body.TryGetComponent<TrafficCar>(out _)) return false;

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
