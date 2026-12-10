using UnityEngine;

namespace DeliveryRider
{
    // A sky dancer (the tall inflatable waving in front of a shop; user choice 2026-12-05): its blower stays put while
    // the jointed body sways hard, more toward the top, the long jointed arms flail through rider height and now and
    // then the body folds over and springs back. Every joint follows the one below a moment later, so bends travel up
    // the body and out along the arms like air through a tube. It does not aim at the rider (user choice 2026-12-05):
    // touching the body, an arm or the head just throws the rider like any hazard. It has no colliders: hits come from
    // overlap checks along its current pose, so it never wedges the rider and people walk through it. Nothing ever
    // reaches into its shop's pickup range plus a margin, and a rider standing there is never hit.
    public sealed partial class SkyDancerHazard : MonoBehaviour, IPlacedHazard
    {
        private SimulationUpdateGate simulation;
        public const string Type = "skydancer";

        [Tooltip("Body joints from the blower up; each segment's visual sits between its joint and the next.")]
        [SerializeField] private Transform[] segments = System.Array.Empty<Transform>();
        [SerializeField] private Transform head;
        [Tooltip("Arm joints from the shoulder out; each one's visual sits between it and the next.")]
        [SerializeField] private Transform[] leftArm = System.Array.Empty<Transform>(), rightArm = System.Array.Empty<Transform>();
        [Tooltip("Body, arms and head take one random colour each.")]
        [SerializeField] private Renderer[] tinted = System.Array.Empty<Renderer>();
        [SerializeField] private Color[] colours = { new Color(0.9f, 0.1f, 0.08f), new Color(1f, 0.82f, 0.05f), new Color(0.1f, 0.35f, 0.95f), new Color(0.1f, 0.75f, 0.2f) };
        [Header("Shape")]
        [SerializeField, Min(0.1f)] private float segmentLength = 0.6f;
        [SerializeField, Min(0.05f)] private float bodyRadius = 0.33f;
        [Tooltip("The arms hang from the joint of this body segment (about 1.7 m up), so they sweep through rider height.")]
        [SerializeField, Min(0)] private int armSegment = 2;
        [SerializeField, Min(0.05f)] private float armSegmentLength = 0.5f;
        [SerializeField, Min(0.02f)] private float armRadius = 0.1f;
        [SerializeField, Min(0.05f)] private float headRadius = 0.3f;
        [Tooltip("The body folds over at the joint of this segment (about 1.1 m up).")]
        [SerializeField, Min(0)] private int foldJoint = 1;
        [Header("Motion (test values)")]
        [Tooltip("Largest bend of the top joint in degrees; lower joints bend less.")]
        [SerializeField, Range(0f, 60f)] private float swayAngle = 32f;
        [SerializeField, Min(0.01f)] private float swaySpeed = 1.5f;
        [Tooltip("How far, in noise time, each joint trails the one below it: bends travel up the body and out along the arms.")]
        [SerializeField, Min(0f)] private float waveLag = 0.22f;
        [Tooltip("How far the arms swing up and down at the shoulder, around a little above level.")]
        [SerializeField, Range(0f, 120f)] private float armSwing = 70f;
        [Tooltip("How far each further arm joint bends on its own.")]
        [SerializeField, Range(0f, 90f)] private float armBend = 35f;
        [SerializeField, Min(0.01f)] private float armSpeed = 2.2f;
        [Tooltip("Chance per second of folding over and springing back, in a random direction away from the shop.")]
        [SerializeField, Range(0f, 2f)] private float foldChance = 0.2f;
        [SerializeField, Range(0f, 80f)] private float foldAngle = 40f;
        [SerializeField, Min(0.1f)] private float foldSeconds = 1.1f;
        [Tooltip("Speed differs per dancer by up to this share, so no two move together.")]
        [SerializeField, Range(0f, 0.9f)] private float speedSpread = 0.3f;
        [Header("Hit (test values)")]
        [Tooltip("Thrown away from the blower this fast, and up (flight C hazard values, no lift scaling).")]
        [SerializeField, Min(0f)] private float launchSpeed = 8f;
        [SerializeField, Min(0f)] private float launchLift = 6.5f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.6f;
        [Tooltip("After a hit it is ready again once the rider is this far from the blower.")]
        [SerializeField, Min(0f)] private float rearmDistance = 3f;
        [Tooltip("Nothing reaches into the shop's pickup range plus this margin, and a rider there is never hit.")]
        [SerializeField, Min(0f)] private float pickupClearance = 0.5f;

        private readonly Collider[] overlaps = new Collider[8];
        private DeliverySession session;
        private RiderMotor rider;
        private Rigidbody riderBody;
        private Vector3 pickupPoint, toPickup;
        private float pickupRange, pickupDistance;
        private bool hasShop, armed = true;
        private float clock, speedScale = 1f, foldStart = -1f, foldEnd = -1f, foldLimit = 1f;
        private Vector3 seeds, foldDirection;
        private MaterialPropertyBlock block;

        // Farthest any part reaches sideways from the blower with every joint at its sway peak and the fold joint bent by
        // fold degrees, all in one direction. Placement uses CalmReach: sway and arms reach every way.
        public float Reach(float fold)
        {
            int count = Mathf.Max(1, segments.Length);
            float angle = 0f, x = 0f, shoulder = 0f;
            for (int i = 0; i < count; i++)
            {
                if (i == armSegment) shoulder = x;
                angle += JointLimit(i, count) + (i == foldJoint ? fold : 0f);
                x += segmentLength * Mathf.Sin(Mathf.Min(angle, 90f) * Mathf.Deg2Rad);
            }
            float arm = armSegmentLength * Mathf.Max(leftArm.Length, rightArm.Length) + armRadius;
            return Mathf.Max(x + headRadius, shoulder + arm) + bodyRadius;
        }

        public float CalmReach => Reach(0f);

        // Both sway axes at their peak together.
        private float JointLimit(int index, int count) => swayAngle * (index + 1) / count * 1.4143f;

        public void Place(DeliverySession owner, RoadNetwork roads, HazardCandidate spot)
        {
            session = owner;
            rider = owner != null && owner.Player != null ? owner.Player.GetComponent<RiderMotor>() : null;
            riderBody = rider != null ? rider.GetComponent<Rigidbody>() : null;
            if (owner == null || owner.ShopPoints == null) return;
            // Its shop is the nearest pickup point (placement keeps every dancer near one shop only).
            float best = float.PositiveInfinity;
            foreach (var shop in owner.ShopPoints)
            {
                if (shop == null) continue;
                float squared = Flat(shop.position - transform.position).sqrMagnitude;
                if (squared < best) { best = squared; pickupPoint = shop.position; hasShop = true; }
            }
            pickupRange = owner.PickupRange;
            if (!hasShop) return;
            var offset = Flat(pickupPoint - transform.position);
            pickupDistance = offset.magnitude;
            toPickup = pickupDistance > 0.01f ? offset / pickupDistance : Vector3.forward;
            foldLimit = TowardPickupLimit(Reach(foldAngle));
        }

        // A fold reaching reach metres may lean toward the shop only so far that its tip stays outside the protected
        // pickup circle (law of cosines): the cosine to the shop's direction must stay at or below this.
        private float TowardPickupLimit(float reach)
        {
            float protect = pickupRange + pickupClearance;
            if (pickupDistance - reach >= protect || reach <= 0.01f) return 1f;
            return Mathf.Clamp((pickupDistance * pickupDistance + reach * reach - protect * protect) / (2f * pickupDistance * reach), -1f, 1f);
        }

        private void Awake()
        {
            seeds = new Vector3(Random.value, Random.value, Random.value) * 100f;
            speedScale = 1f + Random.Range(-speedSpread, speedSpread);
            clock = Random.value * 10f;
            if (colours.Length > 0)
            {
                block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", colours[Random.Range(0, colours.Length)]);
                foreach (var part in tinted) if (part != null) part.SetPropertyBlock(block);
            }
            PrepareVisual();
        }

        private static Vector3 Flat(Vector3 value) => Vector3.ProjectOnPlane(value, Vector3.up);

        // Time stops in a pause (deltaTime 0); the map lets it run. Settlement switches it off.
        private void Update()
        {
            if (session != null && session.IsSettled) return;
            if (!simulation.VisualStep(session, transform.position, false, out float dt)) return;
            clock += dt * speedScale;
            if (clock >= foldEnd && Random.value < foldChance * dt) Fold();
            Pose();
        }

        // A fold leans anywhere it cannot reach the pickup circle.
        private void Fold()
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                float around = Random.value * Mathf.PI * 2f;
                var direction = new Vector3(Mathf.Cos(around), 0f, Mathf.Sin(around));
                if (hasShop && Vector3.Dot(direction, toPickup) > foldLimit) continue;
                foldDirection = direction;
                foldStart = clock;
                foldEnd = clock + foldSeconds;
                return;
            }
        }

        private void Pose()
        {
            int count = segments.Length;
            float fold = clock < foldEnd ? Mathf.Sin(Mathf.Clamp01((clock - foldStart) / foldSeconds) * Mathf.PI) * foldAngle : 0f;
            for (int i = 0; i < count; i++)
            {
                if (segments[i] == null) continue;
                float limit = swayAngle * (i + 1) / count;
                // The same noise one lag later per joint: each bend rolls up the body.
                float t = clock * swaySpeed - i * waveLag;
                float x = (Mathf.PerlinNoise(seeds.x, t) * 2f - 1f) * limit;
                float z = (Mathf.PerlinNoise(seeds.y, t + 7.1f) * 2f - 1f) * limit;
                var rotation = Quaternion.Euler(x, 0f, z);
                if (i == foldJoint && fold > 0f)
                {
                    // Tilt toward the fold direction, expressed in this joint's parent space.
                    var parent = segments[i].parent;
                    var axis = Vector3.Cross(Vector3.up, foldDirection);
                    if (parent != null) axis = parent.InverseTransformDirection(axis);
                    rotation = Quaternion.AngleAxis(fold, axis) * rotation;
                }
                segments[i].localRotation = rotation;
            }
            Arm(leftArm, seeds.z, 1f);
            Arm(rightArm, seeds.z + 31.7f, -1f);
            Wobble();
            UpdateTubes();
        }

        // The shoulder flaps the arm up and down; each further joint bends after the one before, so the arm ripples.
        private void Arm(Transform[] joints, float seed, float side)
        {
            for (int j = 0; j < joints.Length; j++)
            {
                if (joints[j] == null) continue;
                float t = clock * armSpeed - j * waveLag;
                float a = Mathf.PerlinNoise(seed, t) * 2f - 1f;
                float b = Mathf.PerlinNoise(seed + 5.3f, t * 0.7f) * 2f - 1f;
                joints[j].localRotation = j == 0
                    ? Quaternion.Euler(b * armSwing * 0.5f, 0f, side * (80f + a * armSwing))
                    : Quaternion.Euler(b * armBend * 0.6f, 0f, side * a * armBend);
            }
        }

        private void FixedUpdate()
        {
            if (riderBody == null || session == null || session.IsSettled) return;
            if (!simulation.IsNear(session, transform.position)) return;
            var toRider = Flat(riderBody.position - transform.position);
            float distance = toRider.magnitude;
            if (!armed)
            {
                if (distance <= rearmDistance) return;
                armed = true;
                // Hits are checked against the plain pose again, not against the wobble.
                if (fx != null) Pose();
                return;
            }
            if (distance > MaxReachCached + 1.5f) return;
            // Inside the pickup range (plus margin) the rider is never hit, so a pickup always works.
            if (hasShop && Flat(riderBody.position - pickupPoint).magnitude < pickupRange + pickupClearance) return;
            if (!Touching()) return;
            var away = distance > 0.01f ? toRider / distance : transform.forward;
            if (rider.TryHazardCrash(this, away * launchSpeed + Vector3.up * launchLift, recoverySeconds))
            {
                armed = false;
                ShowHit();
                AudioManager.Instance?.PlaySFX3D("skydancer_hit", riderBody.position);
            }
        }

        private float reachCache = -1f;
        private float MaxReachCached => reachCache >= 0f ? reachCache : reachCache = Reach(foldAngle);

        // The current pose's body segments, arm segments and head against the rider's own colliders.
        private bool Touching()
        {
            for (int i = 0; i < segments.Length; i++)
                if (segments[i] != null && Overlaps(segments[i].position, segments[i].TransformPoint(Vector3.up * segmentLength), bodyRadius)) return true;
            if (ArmTouching(leftArm) || ArmTouching(rightArm)) return true;
            return head != null && Overlaps(head.position, head.position, headRadius);
        }

        private bool ArmTouching(Transform[] joints)
        {
            foreach (var joint in joints)
                if (joint != null && Overlaps(joint.position, joint.TransformPoint(Vector3.up * armSegmentLength), armRadius)) return true;
            return false;
        }

        private bool Overlaps(Vector3 from, Vector3 to, float radius)
        {
            int count = Physics.OverlapCapsuleNonAlloc(from, to, radius, overlaps, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) if (overlaps[i].attachedRigidbody == riderBody) return true;
            return false;
        }

        // Editor-time wiring by the installer.
        public void SetParts(Transform[] body, Transform top, Transform[] left, Transform[] right, Renderer[] coloured)
        {
            segments = body; head = top; leftArm = left; rightArm = right; tinted = coloured;
        }
    }
}
