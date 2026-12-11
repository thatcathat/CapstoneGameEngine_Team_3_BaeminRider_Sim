using UnityEngine;

namespace DeliveryRider
{
    // A separate carried item: food/order state continues even when the rider must return for the phone.
    [RequireComponent(typeof(RiderMotor))]
    public sealed class RiderPhoneRecovery : MonoBehaviour
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private RiderMotor rider;
        [SerializeField] private RiderPhone presentation;
        [SerializeField] private GameObject droppedPhonePrefab;
        [SerializeField] private LayerMask groundMask = 1;
        [SerializeField, Range(0f, 1f)] private float phoneDropChance = 0.1f;
        [SerializeField, Min(0.1f)] private float dropDistance = 1.8f;
        [SerializeField, Min(0.1f)] private float pickupRange = 0.9f;
        [SerializeField, Min(0.1f)] private float pickupHeight = 1.65f;
        [SerializeField, Min(0.1f)] private float minimumFlightSeconds = 0.6f;
        private readonly RaycastHit[] hits = new RaycastHit[32];
        private readonly Collider[] obstructions = new Collider[24];
        private RiderSafeRecovery safeRecovery;
        private HazardZoneFilter openGround;
        private Transform dropped;
        private Vector3 spawnStand, lastGround, lastStand, dropPoint, launchPoint;
        private Quaternion launchRotation, landedRotation;
        private float launchedAt, flightSeconds, nextGroundSample;
        private bool hasGround, requiresExit;
        public bool IsAvailable { get; private set; } = true;
        public Vector3 DroppedPosition => dropped != null ? dropped.position : dropPoint;
        public Transform DroppedPhone => dropped;
        public float BaseDropChance => phoneDropChance;
        // 폰 지킴 (growth tree) lowers the chance from its first rank; 폰 끈 stops the drop.
        public float DropChance => session != null ? session.Growth.PhoneDropChance(phoneDropChance) : phoneDropChance;

        // Meteor sites move a phone that fell inside the blocked footprint back to a standable point outside.
        public bool TryMoveDroppedPhone(Vector3 position)
        {
            if (IsAvailable || dropped == null) return false;
            dropPoint = position;
            launchedAt = Time.time - flightSeconds;
            dropped.position = position;
            return true;
        }

        private void Awake()
        {
            if (rider == null) rider = GetComponent<RiderMotor>();
            if (session == null) session = FindFirstObjectByType<DeliverySession>();
            safeRecovery = GetComponent<RiderSafeRecovery>(); spawnStand = transform.position; lastStand = spawnStand;
            if (session != null) openGround = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
        }
        private void OnEnable()
        {
            if (rider == null) rider = GetComponent<RiderMotor>();
            rider.HazardHit += OnHazard; rider.Mishap += OnHazard;
        }
        private void OnDisable()
        {
            if (rider == null) return;
            rider.HazardHit -= OnHazard; rider.Mishap -= OnHazard;
        }
        private void Start() => RememberGround();
        private void OnHazard(Object source)
        {
            if (GroundContactHazard.KeepsCarriedItems(source)) return;
            // Match the comic accident sources: ordinary contacts, recoil and bounce strength are not accidents.
            var target = source is Component component ? component.gameObject : source as GameObject;
            var slot = target != null ? target.GetComponentInParent<HazardSlot>() : null;
            if (slot != null && (slot.Type == "theft" || slot.Type == "pigeonflock")) return;
            Drop();
        }

        private void Update()
        {
            if (session == null || session.IsPaused || session.IsSettled) return;
            if (IsAvailable)
            {
                if (rider.IsGroundedForHazards && !rider.IsRecovering && Time.time >= nextGroundSample)
                { nextGroundSample = Time.time + 0.25f; RememberGround(); }
                return;
            }
            if (dropped == null) SpawnDroppedPhone();
            float t = Mathf.Clamp01((Time.time - launchedAt) / flightSeconds);
            dropped.position = Vector3.Lerp(launchPoint, dropPoint, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 0.6f);
            dropped.rotation = Quaternion.Slerp(launchRotation, landedRotation, t);
        }

        private void FixedUpdate()
        {
            if (IsAvailable || session == null || session.IsPaused || session.IsSettled || Time.time < launchedAt + flightSeconds + 0.15f) return;
            Vector3 delta = transform.position - dropPoint;
            bool near = delta.x * delta.x + delta.z * delta.z <= pickupRange * pickupRange && Mathf.Abs(delta.y) <= pickupHeight;
            if (!near) { requiresExit = false; return; }
            if (requiresExit || rider.IsRecovering || !rider.IsGroundedForHazards) return;
            IsAvailable = true;
            if (dropped != null) Destroy(dropped.gameObject);
            dropped = null;
            session.NotifyPhoneAvailabilityChanged();
        }

        private void Drop()
        {
            if (!IsAvailable || session == null || session.IsPaused || session.IsSettled || droppedPhonePrefab == null) return;
            if (!GrowthCallouts.Drops(phoneDropChance, DropChance, "폰 지킴!")) return;
            if (!FindDropPoint(out var floor, out var normal)) return;
            launchPoint = presentation != null ? presentation.PhoneDropOrigin : transform.position + Vector3.up * 0.3f;
            launchRotation = presentation != null ? presentation.PhoneDropRotation : transform.rotation;
            dropPoint = floor + normal * 0.02f;
            landedRotation = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(90f, Random.Range(0f, 360f), 0f);
            launchedAt = Time.time;
            flightSeconds = Mathf.Clamp(minimumFlightSeconds + Vector3.Distance(launchPoint, dropPoint) / 20f, minimumFlightSeconds, 1.5f);
            var delta = transform.position - dropPoint;
            requiresExit = delta.x * delta.x + delta.z * delta.z <= pickupRange * pickupRange;
            IsAvailable = false; SpawnDroppedPhone();
            session.NotifyPhoneAvailabilityChanged();
        }

        // Esc 「긴급 탈출」: a dropped phone comes straight back to the rider's hand (user request 2026-12-11).
        public bool ReturnToRider()
        {
            if (IsAvailable) return false;
            IsAvailable = true;
            requiresExit = false;
            if (dropped != null) Destroy(dropped.gameObject);
            dropped = null;
            if (session != null) session.NotifyPhoneAvailabilityChanged();
            return true;
        }

        private void SpawnDroppedPhone()
        {
            dropped = Instantiate(droppedPhonePrefab, launchPoint, launchRotation).transform;
            dropped.name = "DroppedPhone";
            if (Time.time >= launchedAt + flightSeconds) { dropped.position = dropPoint; dropped.rotation = landedRotation; }
        }

        private bool FindDropPoint(out Vector3 point, out Vector3 normal)
        {
            Vector3 backwards = Vector3.ProjectOnPlane(-transform.forward, Vector3.up).normalized;
            if (backwards.sqrMagnitude < 0.1f) backwards = Vector3.back;
            for (int i = 0; i < 8; i++)
            {
                var offset = Quaternion.Euler(0f, i * 45f, 0f) * backwards * dropDistance;
                if (FloorAt(transform.position + offset, true, out point, out normal) && ClearApproach(point)) return true;
            }
            if (safeRecovery != null)
            {
                var safeStand = safeRecovery.FindSafePosition(transform.position, lastStand, openGround);
                if (FloorAt(safeStand, false, out point, out normal)) return true;
            }
            if (hasGround) { point = lastGround; normal = Vector3.up; return true; }
            return FloorAt(spawnStand, false, out point, out normal);
        }

        private void RememberGround()
        {
            if (!FloorAt(transform.position, false, out var point, out _)) return;
            lastGround = point; lastStand = transform.position; hasGround = true;
        }

        private bool ClearApproach(Vector3 point)
        {
            var from = new Vector3(transform.position.x, point.y + 0.65f, transform.position.z);
            var path = point + Vector3.up * 0.65f - from;
            if (path.sqrMagnitude < 0.01f) return true;
            int count = Physics.SphereCastNonAlloc(from, 0.25f, path.normalized, hits, path.magnitude,
                groundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!hits[i].transform.IsChildOf(transform)) return false;
            return count < hits.Length;
        }

        private bool FloorAt(Vector3 from, bool requireSpace, out Vector3 point, out Vector3 normal)
        {
            point = default; normal = Vector3.up;
            int count = Physics.RaycastNonAlloc(from + Vector3.up * 0.2f, Vector3.down, hits, 40f, groundMask, QueryTriggerInteraction.Ignore);
            float closest = float.PositiveInfinity; RaycastHit best = default;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.rigidbody != null || hit.transform.IsChildOf(transform) || hit.normal.y < 0.7f || hit.distance >= closest) continue;
                if (hasGround && hit.point.y > lastGround.y + 0.8f || openGround != null && !openGround.PointOpen(hit.point)) continue;
                closest = hit.distance; best = hit;
            }
            if (float.IsInfinity(closest)) return false;
            if (requireSpace)
            {
                int overlaps = Physics.OverlapCapsuleNonAlloc(best.point + Vector3.up * 0.4f, best.point + Vector3.up * 1.35f,
                    0.3f, obstructions, groundMask, QueryTriggerInteraction.Ignore);
                if (overlaps == obstructions.Length) return false;
                for (int i = 0; i < overlaps; i++) if (!obstructions[i].transform.IsChildOf(transform)) return false;
            }
            point = best.point; normal = best.normal; return true;
        }

        private void OnDestroy() { if (dropped != null) Destroy(dropped.gameObject); }
    }
}
