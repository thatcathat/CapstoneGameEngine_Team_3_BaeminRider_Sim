using UnityEngine;

namespace DeliveryRider
{
    // Hydrant behaves like a manhole (bursts on contact) with its own launch numbers set per instance.
    public enum GroundHazardKind { Manhole, Melon, Hydrant }

    [RequireComponent(typeof(BoxCollider))]
    public sealed class GroundContactHazard : MonoBehaviour, IPlacedHazard, IChainTriggerable
    {
        private enum Phase { Ready, Active, Spent }
        [SerializeField] private DeliverySession session;
        [SerializeField] private GroundHazardKind kind;
        [SerializeField] private Renderer warningLamp;
        [SerializeField] private GameObject effect;
        [Tooltip("How long the burst effect stays visible after contact.")]
        [SerializeField, Min(0.1f)] private float activeSeconds = 0.6f;
        [SerializeField, Min(0)] private float forwardImpulse = 6;
        [SerializeField, Min(0)] private float upwardImpulse = 4.5f;
        [Tooltip("Manhole only: rider speed share added to forwardImpulse, thrown along the rider's heading.")]
        [SerializeField, Min(0)] private float riderSpeedShare;
        [SerializeField, Min(0.1f)] private float slipSeconds = 2.2f;
        private BoxCollider volume;
        private CapsuleCollider playerShape;
        private RiderMotor rider;
        private Phase phase;
        private float elapsed;
        private bool contactConsumed;
        private HazardSlot slot;
        private bool CanStrike => slot == null || slot.StrikeAllowed;

        // Manhole/hydrant launches keep both carried items, including hazards without planner slot metadata.
        internal static bool KeepsCarriedItems(Object source)
            => source is UfoHazard || source is GroundContactHazard hazard
                && (hazard.kind == GroundHazardKind.Manhole || hazard.kind == GroundHazardKind.Hydrant);

        public void Place(DeliverySession owner, RoadNetwork ground, HazardCandidate spot) => session = owner;

        private void Awake()
        {
            volume = GetComponent<BoxCollider>();
            slot = GetComponent<HazardSlot>();
            if (session == null || session.Player == null)
            { Debug.LogError("Ground hazard requires a delivery session.", this); enabled = false; return; }
            rider = session.Player.GetComponent<RiderMotor>();
            playerShape = session.Player.GetComponent<CapsuleCollider>();
            if (rider == null || playerShape == null) { enabled = false; return; }
            volume.isTrigger = true;
            ClearEffects();
        }

        // Settlement stops FixedUpdate via timeScale; teardown must still run.
        private void Update()
        {
            if (session != null && (session.IsSettled || session.IsMapOpen && phase != Phase.Ready && phase != Phase.Spent)) Finish();
        }
        private void OnDisable() { ClearEffects(); if (rider != null) rider.CancelSlip(this); phase = Phase.Spent; elapsed = 0; }
        private void FixedUpdate()
        {
            if (session.IsPaused || session.IsSettled) return;
            elapsed += Time.fixedDeltaTime;
            switch (phase)
            {
                case Phase.Ready:
                    if (!CanStrike) break;
                    TryContact();
                    break;
                case Phase.Active:
                    if (elapsed >= activeSeconds) Finish();
                    break;
                case Phase.Spent:
                    // No cooldown: armed again as soon as the rider is off it, so standing on it cannot loop bursts.
                    if (!Touching()) Enter(Phase.Ready);
                    break;
            }
        }
        private bool Touching() => Physics.ComputePenetration(volume, transform.position, transform.rotation, playerShape,
            playerShape.transform.position, playerShape.transform.rotation, out _, out _);
        private void TryContact()
        {
            if (contactConsumed || session.IsMapOpen || kind == GroundHazardKind.Melon && !rider.IsGroundedForHazards) return;
            if (!Touching()) return;
            contactConsumed = true;
            // Consume even rejected contact: this activation cannot hit repeatedly later.
            if (kind == GroundHazardKind.Melon) { rider.TryHazardSlip(this, transform.forward, slipSeconds); Finish(); return; }
            // No warning: at running speed the rider would be past before a timed burst, so it erupts on touch.
            Burst();
            if (rider.TryHazardCrash(this, (AimedHorizontal() + transform.up * upwardImpulse) * LaunchScale, 0.6f)
                && kind == GroundHazardKind.Manhole && RiderIncidentVfx.PlayManholeBurst(rider, transform.position, transform.up)
                && effect != null) effect.SetActive(false);
        }

        private void Burst()
        {
            Enter(Phase.Active);
            AudioManager.Instance?.PlaySFX3D(kind == GroundHazardKind.Manhole ? "manhole_burst" : "hydrant_spray", transform.position);
            if (warningLamp != null) warningLamp.enabled = true;
            if (effect != null) effect.SetActive(true);
        }

        public bool IsBursting => phase == Phase.Active;
        public int ChainBursts { get; private set; }

        // ◆ 연쇄 펀치: a punched walker (or a thrown car) flying into it sets it off, and the burst throws the flier on
        // with whatever is left of the chain. The melon pile is not set off.
        public bool TryChainTrigger(Vector3 velocity, int onward, Component origin)
        {
            if (kind == GroundHazardKind.Melon || phase != Phase.Ready || !CanStrike || session == null
                || session.IsPaused || session.IsSettled || session.IsMapOpen) return false;
            Burst();
            ChainBursts++;
            var s = session.GrowthSettings;
            var along = Vector3.ProjectOnPlane(velocity, Vector3.up);
            along = along.sqrMagnitude > 0.0001f ? along.normalized : transform.forward;
            if (origin is IChainCarrier flier) flier.ContinueChain(along * s.ChainRelaunchForward + transform.up * s.ChainRelaunchLift, onward, this);
            return true;
        }

        // A manhole throws the rider onward the way they were heading (html-tuning); a hydrant pushes along its facing.
        private Vector3 LaunchHorizontal()
        {
            if (kind != GroundHazardKind.Manhole) return transform.forward * forwardImpulse;
            var heading = Vector3.ProjectOnPlane(rider.Velocity, Vector3.up);
            float speed = heading.magnitude;
            var direction = speed > 0.5f ? heading / speed : transform.forward;
            return direction * (forwardImpulse + speed * riderSpeedShare);
        }
        // 방향 꺾기 (growth tree) turns the throw toward the held movement keys, up to its angle; 인간 대포 throws harder.
        public float AimLimitDegrees => session != null ? session.Growth.RedirectDegrees : 0f;
        public float LaunchScale => session != null ? session.Growth.LaunchScale : 1f;
        private Vector3 AimedHorizontal() => Aim(LaunchHorizontal(), rider.SteerDirection, AimLimitDegrees);

        public static Vector3 Aim(Vector3 horizontal, Vector3 steer, float limitDegrees)
        {
            steer = Vector3.ProjectOnPlane(steer, Vector3.up);
            if (limitDegrees <= 0f || steer.sqrMagnitude < 0.01f || horizontal.sqrMagnitude < 0.0001f) return horizontal;
            float angle = Mathf.Clamp(Vector3.SignedAngle(horizontal, steer, Vector3.up), -limitDegrees, limitDegrees);
            return Quaternion.AngleAxis(angle, Vector3.up) * horizontal;
        }
        private void Enter(Phase value) { phase = value; elapsed = 0; if (value == Phase.Ready) contactConsumed = false; }
        private void Finish() { if (phase != Phase.Spent) Enter(Phase.Spent); ClearEffects(); }
        private void ClearEffects() { if (warningLamp != null) warningLamp.enabled = false; if (effect != null) effect.SetActive(false); }
    }
}
