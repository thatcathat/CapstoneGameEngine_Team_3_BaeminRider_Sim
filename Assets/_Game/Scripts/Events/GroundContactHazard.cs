using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // Hydrant behaves like a manhole (bursts on contact) with its own launch numbers set per instance.
    public enum GroundHazardKind { Manhole, Melon, Hydrant }

    [RequireComponent(typeof(BoxCollider))]
    public sealed class GroundContactHazard : MonoBehaviour, IPlacedHazard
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
        private HydrantSprayVisual hydrantVisual;
        private Transform lid;
        private Vector3 lidStart;
        private Quaternion lidRotation;
        private float nextSeepAt;
        private MeshRenderer opening;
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
            if (kind == GroundHazardKind.Manhole)
            {
                lid = transform.Find("Model") ?? transform.Find("Lid");
                if (lid != null) { lidStart = lid.localPosition; lidRotation = lid.localRotation; }
            }
            ClearEffects();
        }

        // Settlement stops FixedUpdate via timeScale; teardown must still run.
        private void Update()
        {
            if (session != null && (session.IsSettled || session.IsMapOpen && phase != Phase.Ready && phase != Phase.Spent)) Finish();
        }
        private void LateUpdate()
        {
            if (lid == null || session.IsPaused || session.IsSettled || session.IsMapOpen) return;
            if (phase == Phase.Active)
            {
                float t = Mathf.Clamp01((elapsed + Time.time - Time.fixedTime) / activeSeconds);
                float lift = 4f * t * (1f - t);
                lid.localPosition = lidStart + new Vector3(.18f * t * lift, 1.25f * lift, .13f * lift);
                lid.localRotation = lidRotation * Quaternion.Euler(-52f * lift, 20f * lift, 18f * lift);
                return;
            }
            if (phase != Phase.Ready || !CanStrike || (rider.transform.position - transform.position).sqrMagnitude > 12f * 12f) return;
            float wobble = Mathf.Max(0f, Mathf.Sin(Time.time * 3.4f)) * Mathf.Sin(Time.time * 25f);
            lid.localPosition = lidStart + Vector3.up * (.014f * Mathf.Abs(wobble));
            lid.localRotation = lidRotation * Quaternion.Euler(wobble * 1.4f, 0f, 0f);
            if (Time.time < nextSeepAt) return;
            nextSeepAt = Time.time + .33f;
            RiderIncidentVfx.PlayManholeSeep(rider, transform.position, transform.up);
        }
        private void OnDisable() { ClearEffects(); if (rider != null) rider.CancelSlip(this); phase = Phase.Spent; elapsed = 0; }
        private void OnDestroy() => hydrantVisual?.Dispose();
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
                    else hydrantVisual?.Advance(elapsed, activeSeconds);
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
            Enter(Phase.Active);
            AudioManager.Instance?.PlaySFX3D(kind == GroundHazardKind.Manhole ? "manhole_burst" : "hydrant_spray", transform.position);
            rider.TryHazardCrash(this, LaunchHorizontal() + transform.up * upwardImpulse, 0.6f);
            PlayBurst();
        }

        private void PlayBurst()
        {
            bool shown;
            if (kind == GroundHazardKind.Manhole)
            {
                ShowOpening();
                shown = RiderIncidentVfx.PlayManholeBurst(rider, transform.position, transform.up);
            }
            else
            {
                hydrantVisual ??= new HydrantSprayVisual(transform, effect != null ? effect.GetComponent<Renderer>() : null);
                shown = hydrantVisual.Begin(activeSeconds);
            }
            if (effect != null) effect.SetActive(!shown);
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
        private void Enter(Phase value) { phase = value; elapsed = 0; if (value == Phase.Ready) contactConsumed = false; }
        private void Finish() { if (phase != Phase.Spent) Enter(Phase.Spent); ClearEffects(); }
        private void ClearEffects()
        {
            if (warningLamp != null) warningLamp.enabled = false;
            if (effect != null) effect.SetActive(false);
            if (opening != null) opening.enabled = false;
            if (lid != null) { lid.localPosition = lidStart; lid.localRotation = lidRotation; }
            hydrantVisual?.Clear();
        }
    }

    // Mesh droplets give the burst real highlights and thickness from the chase camera.
    internal sealed class HydrantSprayVisual
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int Smoothness = Shader.PropertyToID("_Smoothness");
        private static Mesh dropletMesh;
        private readonly Transform hydrant;
        private readonly ParticleSystem droplets;
        private readonly Material material;
        private readonly Vector3 nozzle;
        private float emittedThrough;

        internal HydrantSprayVisual(Transform hydrant, Renderer previousBurst)
        {
            this.hydrant = hydrant;
            if (previousBurst == null || previousBurst.sharedMaterial == null) return;
            if (dropletMesh == null)
            {
                var primitive = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                primitive.SetActive(false);
                dropletMesh = primitive.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(primitive);
            }

            var modelRenderer = hydrant.Find("Model")?.GetComponentInChildren<Renderer>();
            float top = modelRenderer != null ? modelRenderer.bounds.max.y - hydrant.position.y : 1f;
            nozzle = Vector3.up * Mathf.Max(.4f, top - .08f);
            material = new Material(previousBurst.sharedMaterial) { name = "Hydrant water droplets", hideFlags = HideFlags.DontSave };
            var curved = Shader.Find("DeliveryRider/Curved Lit");
            if (curved != null) material.shader = curved;
            material.SetColor(BaseColor, new Color(.16f, .76f, .93f));
            material.SetFloat(Smoothness, .74f);

            var visual = new GameObject("Hydrant water droplets");
            visual.SetActive(false);
            visual.transform.SetParent(hydrant, false);
            droplets = visual.AddComponent<ParticleSystem>();
            var main = droplets.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = 112;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.gravityModifier = 2.15f;
            main.startSize3D = true;
            var emission = droplets.emission;
            emission.enabled = false;
            var shape = droplets.shape;
            shape.enabled = false;
            var size = droplets.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, .77f), new Keyframe(.13f, 1f), new Keyframe(.57f, .76f), new Keyframe(1f, 0f)));
            var renderer = visual.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = dropletMesh;
            renderer.alignment = ParticleSystemRenderSpace.Velocity;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            visual.SetActive(true);
        }

        internal bool Begin(float seconds)
        {
            if (droplets == null) return false;
            droplets.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            droplets.Play(false);
            emittedThrough = 0f;
            EmitWave(0f, seconds, 31);
            return true;
        }

        internal void Advance(float elapsed, float seconds)
        {
            if (droplets == null) return;
            float progress = elapsed / seconds;
            if (progress < emittedThrough + .09f || progress > .54f) return;
            emittedThrough = progress;
            EmitWave(progress, seconds, 12);
        }

        private void EmitWave(float progress, float seconds, int count)
        {
            var origin = hydrant.TransformPoint(nozzle);
            for (int i = 0; i < count; i++)
            {
                float rhythm = ((i * 13 + Mathf.RoundToInt(progress * 43f)) % 31) / 30f;
                float angle = i * 2.399963f + progress * 7f;
                var radial = hydrant.right * Mathf.Cos(angle) + hydrant.forward * Mathf.Sin(angle);
                bool glob = i % 3 == 0;
                float width = glob ? Mathf.Lerp(.27f, .53f, rhythm) : Mathf.Lerp(.075f, .23f, rhythm);
                droplets.Emit(new ParticleSystem.EmitParams
                {
                    position = origin + radial * .11f,
                    velocity = hydrant.up * Mathf.Lerp(4f, 9.2f, rhythm) + hydrant.forward * 1.35f
                        + radial * Mathf.Lerp(.55f, glob ? 2.7f : 4.1f, 1f - rhythm),
                    startSize3D = new Vector3(width * .86f, width, width * (glob ? 1.55f : 1.28f)),
                    startLifetime = Mathf.Min(Mathf.Lerp(.37f, .66f, rhythm), seconds * (1f - progress))
                }, 1);
            }
        }

        internal void Clear()
        {
            if (droplets != null) droplets.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        internal void Dispose()
        {
            if (material != null) Object.Destroy(material);
        }
    }
}
