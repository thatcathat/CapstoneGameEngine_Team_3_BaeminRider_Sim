using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // Hydrant behaves like a manhole (bursts on contact) with its own launch numbers set per instance.
    public enum GroundHazardKind { Manhole, Melon, Hydrant }

    [RequireComponent(typeof(BoxCollider))]
    public sealed class GroundContactHazard : MonoBehaviour, IPlacedHazard, IChainTriggerable, IWorldImpactReceiver
    {
        private SimulationUpdateGate simulation;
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
        private Transform lid, hydrantModel;
        private Vector3 lidStart, hydrantScale;
        private Quaternion lidRotation, hydrantRotation;
        private float nextSeepAt, hydrantTop = 1f;
        // The burst's visuals outlast the hazard's own phases, which keep their timing.
        private IncidentFx fx;
        private Coroutine hydrantWater;
        private Vector3 burstHeading;
        private float burstAt = -1f;
        private bool lidLanded;
        private const float LidFlight = 1.25f, LidGravity = 22f, LidWobble = .75f, LidFlips = 3f;
        private MeshRenderer opening;
        private bool CanStrike => slot == null || slot.StrikeAllowed;
        internal bool IsManholeOrHydrant => kind is GroundHazardKind.Manhole or GroundHazardKind.Hydrant;

        // Manhole/hydrant launches keep both carried items, including hazards without planner slot metadata.
        internal static bool KeepsCarriedItems(Object source)
            => source is UfoHazard || source is GroundContactHazard { IsManholeOrHydrant: true };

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
            if (kind == GroundHazardKind.Manhole)
            {
                lid = transform.Find("Model") ?? transform.Find("Lid");
                if (lid != null) { lidStart = lid.localPosition; lidRotation = lid.localRotation; }
            }
            if (kind == GroundHazardKind.Hydrant)
            {
                hydrantModel = transform.Find("Model");
                if (hydrantModel != null)
                {
                    hydrantRotation = hydrantModel.localRotation; hydrantScale = hydrantModel.localScale;
                    var look = hydrantModel.GetComponentInChildren<Renderer>();
                    if (look != null) hydrantTop = Mathf.Max(.4f, look.bounds.max.y - transform.position.y);
                }
            }
            if (kind != GroundHazardKind.Melon) fx = IncidentFx.For(this);
            ClearEffects();
        }

        // Settlement stops FixedUpdate via timeScale; teardown must still run.
        private void Update()
        {
            if (session != null && (session.IsSettled || session.IsMapOpen && phase != Phase.Ready && phase != Phase.Spent)) Finish();
            bool showing = burstAt >= 0f || hydrantWater != null;
            if (!showing || session == null || !session.IsSettled && !session.IsMapOpen) return;
            ClearEffects();
            // Time stands still behind the settlement screen, so nothing would ever fade there.
            if (session.IsSettled) IncidentFx.Clear();
        }
        private float shakeFrom = -100f;
        private bool wasShaking;
        bool IWorldImpactReceiver.TryImpact(in WorldImpact impact)
        {
            if (phase == Phase.Active || session == null || session.IsPaused || session.IsSettled || session.IsMapOpen
                || lid == null && hydrantModel == null || (impact.Point - transform.position).sqrMagnitude > 2.25f) return false;
            shakeFrom = Time.time;
            return true;
        }

        private void LateUpdate()
        {
            if (session == null || session.IsPaused || session.IsSettled || session.IsMapOpen) return;
            float shakeAge = Time.time - shakeFrom;
            if (phase != Phase.Active && shakeAge < 0.38f)
            {
                float angle = Mathf.Sin(shakeAge * 42f) * (1f - shakeAge / 0.38f) * 13f;
                if (lid != null) lid.localRotation = lidRotation * Quaternion.Euler(angle, 0f, -angle * 0.6f);
                if (hydrantModel != null) hydrantModel.localRotation = hydrantRotation * Quaternion.Euler(angle, 0f, -angle * 0.6f);
                wasShaking = true;
                return;
            }
            if (wasShaking)
            {
                if (lid != null) lid.localRotation = lidRotation;
                if (hydrantModel != null && phase != Phase.Active) hydrantModel.localRotation = hydrantRotation;
                wasShaking = false;
            }
            if (lid == null) return;
            if (burstAt >= 0f && MoveLid(Time.time - burstAt)) return;
            if (phase != Phase.Ready || !CanStrike || (rider.transform.position - transform.position).sqrMagnitude > 12f * 12f) return;
            float wobble = Mathf.Max(0f, Mathf.Sin(Time.time * 3.4f)) * Mathf.Sin(Time.time * 25f);
            lid.localPosition = lidStart + Vector3.up * (.035f * Mathf.Abs(wobble));
            lid.localRotation = lidRotation * Quaternion.Euler(wobble * 2.2f, 0f, 0f);
            if (fx == null || Time.time < nextSeepAt) return;
            nextSeepAt = Time.time + .12f;
            fx.PlayManholeSeep(transform.position, transform.up);
        }

        // Flips like a coin beside its hole, drops back on and rattles round its rim. False once it lies still.
        private bool MoveLid(float age)
        {
            if (age < LidFlight)
            {
                float t = age / LidFlight, start = IncidentFx.Smooth(-.15f, 1f, 0f);
                float turned = (IncidentFx.Smooth(-.15f, 1f, t) - start) / (1f - start) * 360f * LidFlips;
                float drift = Mathf.Sin(t * Mathf.PI);
                var across = Vector3.Cross(transform.up, burstHeading);
                var offset = (across * 1.7f - burstHeading * 1.1f) * drift + transform.up * (LidGravity * .5f * age * (LidFlight - age));
                SetLid(offset, Quaternion.AngleAxis(-turned, across));
                return true;
            }
            if (!lidLanded)
            {
                lidLanded = true;
                if (opening != null) opening.enabled = false;
                fx?.PlayLidLanding(transform.position, transform.up);
            }
            float k = (age - LidFlight) / LidWobble;
            if (k >= 1f)
            {
                burstAt = -1f;
                SetLid(Vector3.zero, Quaternion.identity);
                return false;
            }
            float tilt = 13f * Mathf.Pow(1f - k, 1.6f), phase = 9f * k + 16f * k * k;
            float hop = k < .25f ? .16f * Mathf.Sin(k / .25f * Mathf.PI) : 0f;
            SetLid(transform.up * (hop + Mathf.Sin(tilt * Mathf.Deg2Rad) * .4f),
                Quaternion.AngleAxis(tilt, transform.right * Mathf.Cos(phase) + transform.forward * Mathf.Sin(phase)));
            return true;
        }

        // Offset and turn in world space, applied over the lid's resting place.
        private void SetLid(Vector3 offset, Quaternion turn)
        {
            lid.localPosition = lidStart + transform.InverseTransformVector(offset);
            lid.localRotation = Quaternion.Inverse(transform.rotation) * turn * transform.rotation * lidRotation;
        }
        private void OnDisable() { ClearEffects(); if (rider != null) rider.CancelSlip(this); phase = Phase.Spent; elapsed = 0; }
        private void FixedUpdate()
        {
            if (session.IsPaused || session.IsSettled) return;
            if (phase != Phase.Active && !simulation.IsNear(session, transform.position)) return;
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
            var launch = AimedHorizontal();
            BeginBurst();
            rider.TryHazardCrash(this, (launch + transform.up * upwardImpulse) * LaunchScale, 0.6f);
            ShowBurst(launch);
        }

        private void BeginBurst()
        {
            Enter(Phase.Active);
            AudioManager.Instance?.PlaySFX3D(kind == GroundHazardKind.Manhole ? "manhole_burst" : "hydrant_spray", transform.position);
        }

        private void ShowBurst(Vector3 launch)
        {
            burstHeading = launch.sqrMagnitude > .01f ? Vector3.ProjectOnPlane(launch, transform.up).normalized : transform.forward;
            PlayBurst();
        }

        public bool IsBursting => phase == Phase.Active;
        public int ChainBursts { get; private set; }

        // ◆ 연쇄 펀치: a punched walker (or a thrown car) flying into it sets it off, and the burst throws the flier on
        // with whatever is left of the chain. The melon pile is not set off.
        public bool TryChainTrigger(Vector3 velocity, int onward, Component origin)
        {
            if (kind == GroundHazardKind.Melon || phase != Phase.Ready || !CanStrike || session == null
                || session.IsPaused || session.IsSettled || session.IsMapOpen) return false;
            var along = Vector3.ProjectOnPlane(velocity, Vector3.up);
            along = along.sqrMagnitude > 0.0001f ? along.normalized : transform.forward;
            BeginBurst();
            ShowBurst(along);
            ChainBursts++;
            var s = session.GrowthSettings;
            if (origin is IChainCarrier flier) flier.ContinueChain(along * s.ChainRelaunchForward + transform.up * s.ChainRelaunchLift, onward, this);
            return true;
        }

        private void PlayBurst()
        {
            ClearEffects();
            if (fx == null) { if (effect != null) effect.SetActive(true); return; }
            if (kind == GroundHazardKind.Manhole)
            {
                burstAt = Time.time;
                lidLanded = false;
                ShowOpening();
                fx.PlayManhole(transform.position, transform.up, rider);
            }
            else hydrantWater = fx.PlayHydrant(transform, hydrantModel, hydrantTop, rider);
        }

        private void ShowOpening()
        {
            if (opening == null)
            {
                var source = transform.Find("Lid");
                if (source == null || !source.TryGetComponent<MeshFilter>(out var filter)
                    || !source.TryGetComponent<MeshRenderer>(out var renderer)) return;
                var disc = new GameObject("Manhole opening");
                disc.transform.SetParent(transform, false);
                disc.transform.localPosition = Vector3.up * .016f;
                disc.transform.localScale = new Vector3(source.localScale.x * .92f, .012f, source.localScale.z * .92f);
                disc.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                opening = disc.AddComponent<MeshRenderer>();
                opening.sharedMaterial = renderer.sharedMaterial;
                opening.shadowCastingMode = ShadowCastingMode.Off;
                var block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", new Color(.055f, .061f, .065f));
                opening.SetPropertyBlock(block);
            }
            opening.enabled = true;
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
        private void Finish() { if (phase != Phase.Spent) Enter(Phase.Spent); if (effect != null) effect.SetActive(false); }
        private void ClearEffects()
        {
            if (warningLamp != null) warningLamp.enabled = false;
            if (effect != null) effect.SetActive(false);
            if (opening != null) opening.enabled = false;
            if (lid != null) { lid.localPosition = lidStart; lid.localRotation = lidRotation; }
            burstAt = -1f;
            if (hydrantWater != null && fx != null) fx.StopCoroutine(hydrantWater);
            hydrantWater = null;
            if (hydrantModel != null) { hydrantModel.localRotation = hydrantRotation; hydrantModel.localScale = hydrantScale; }
        }
    }
}
