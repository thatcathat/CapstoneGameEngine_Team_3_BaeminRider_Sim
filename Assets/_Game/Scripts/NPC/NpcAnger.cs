using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Anger shared by sidewalk walkers, crowd fans, the celebrity and the delivery recipient (user choice 2026-12-05).
    // A qualifying rider hit starts anger with the configured chance: they go red, show their fists and chase;
    // one landed punch, the time limit, the distance or a lasting block calms them. The owner decides when the chase
    // starts (after getting up) and where it goes afterwards (Calmed); this component runs the chase on the owner's
    // dynamic Rigidbody, the punch, the colour and the hands.
    [DisallowMultipleComponent]
    public sealed class NpcAnger : MonoBehaviour
    {
        public enum Kind { Pedestrian, Fan, Celebrity, Recipient }

        [SerializeField] private Renderer bodyRenderer;
        [SerializeField] private Renderer headRenderer;
        [SerializeField] private Transform leftHand;
        [SerializeField] private Transform rightHand;
        [Tooltip("Height of the Rigidbody's position above the feet (0 for a feet pivot).")]
        [SerializeField, Min(0f)] private float pivotHeight;
        [Header("Provocation")]
        [Tooltip("Chance on each eligible provocation, except fans who always become angry when their celebrity is knocked down. Already-angry NPCs keep their existing reaction.")]
        [SerializeField, Range(0f, 1f)] private float angerChance = 0.1f;
        [Header("Chase (test values)")]
        [Tooltip("Chase speed as a share of the rider's base running speed (inline and chickens not counted).")]
        [SerializeField, Range(0.1f, 2f)] private float chaseSpeedShare = 0.8f;
        [SerializeField, Min(1f)] private float chaseAcceleration = 30f;
        [SerializeField, Min(0.5f)] private float chaseSeconds = 12f;
        [SerializeField, Min(1f)] private float giveUpDistance = 25f;
        [Tooltip("Gives up after this long without getting this much closer.")]
        [SerializeField, Min(0.5f)] private float stuckSeconds = 3f;
        [SerializeField, Min(0.05f)] private float stuckProgress = 0.5f;
        [SerializeField, Min(0f)] private float stepHeight = 0.3f;
        [Header("Punch (test values)")]
        [SerializeField, Min(0.1f)] private float attackRange = 1.3f;
        [SerializeField, Min(0.01f)] private float windupSeconds = 0.45f;
        [SerializeField, Min(0.01f)] private float strikeSeconds = 0.15f;
        [SerializeField, Min(0f)] private float missRecoverySeconds = 0.8f;
        [Tooltip("The rider is thrown this fast forward and up (the HTML cat boxer's jab, flight C).")]
        [SerializeField, Min(0f)] private float punchForward = 11f;
        [SerializeField, Min(0f)] private float punchUp = 5.5f;
        [SerializeField, Min(0.1f)] private float punchRecovery = 0.6f;
        [SerializeField, Min(0.1f)] private float punchHeightLimit = 2f;
        [Header("Look (test values)")]
        [SerializeField] private Color angryBody = new Color(0.85f, 0.12f, 0.08f);
        [SerializeField] private Color angryHead = new Color(0.95f, 0.42f, 0.36f);
        [SerializeField, Range(0f, 1f)] private float tintAmount = 0.75f;

        private enum Phase { None, Waiting, Chase, Windup, Strike, Recover }
        private const float ProvokeCooldown = 0.5f;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private readonly RaycastHit[] hits = new RaycastHit[16];
        private readonly List<GameObject> hiddenWhileAngry = new List<GameObject>(2);
        private Kind kind;
        private RiderMotor rider;
        private DeliverySession session;
        private Rigidbody body;
        private Phase phase;
        private bool restartTimer, struck, subscribed;
        private float chaseUntil, phaseUntil, lastProvokedAt = float.NegativeInfinity, stuckSince, stuckDistance;
        private Vector3 strikeDirection, leftRest, rightRest;
        private MaterialPropertyBlock block;
        private CharacterModelVisual modelVisual;

        public void SetModelVisual(CharacterModelVisual visual)
        {
            modelVisual = visual;
            if (modelVisual != null) modelVisual.SetAnger(IsAngry, angryBody, angryHead, tintAmount);
        }

        public bool IsAngry => phase != Phase.None;
        public bool IsChasing => phase >= Phase.Chase;
        public bool CanProvoke => Time.time - lastProvokedAt >= ProvokeCooldown;
        public float AngerChance => kind == Kind.Fan ? 1f : Mathf.Clamp01(angerChance);
        public string Cause => kind switch
        {
            Kind.Fan => "angry_fan",
            Kind.Celebrity => "angry_celebrity",
            Kind.Recipient => "angry_recipient",
            _ => "angry_pedestrian",
        };

        // The owner goes back to its usual behaviour (sidewalk, crowd ring, centre, door).
        public event Action Calmed;

        // Editor-time wiring by the installer.
        public void SetParts(Renderer body, Renderer head, Transform left, Transform right, float pivot)
        {
            bodyRenderer = body; headRenderer = head; leftHand = left; rightHand = right; pivotHeight = pivot;
        }

        public void Setup(Kind role, RiderMotor target, DeliverySession owner, Rigidbody ownBody)
        {
            kind = role;
            if (target != rider) { Unsubscribe(); rider = target; }
            session = owner;
            body = ownBody;
            if (leftHand != null) leftRest = leftHand.localPosition;
            if (rightHand != null) rightRest = rightHand.localPosition;
            if (isActiveAndEnabled) Subscribe();
        }

        // Things that would clash with the fists (a fan's glow stick) hide while angry.
        public void HideWhileAngry(GameObject part) { if (part != null) hiddenWhileAngry.Add(part); }

        private void OnEnable() => Subscribe();
        private void OnDisable() => Unsubscribe();

        private void Subscribe()
        {
            if (subscribed || rider == null) return;
            rider.SafePositionRestored += Calm;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            if (rider != null) rider.SafePositionRestored -= Calm;
            subscribed = false;
        }

        // Hit by the rider. knocked: the owner is flying or lying and starts the chase itself once it is up.
        // Another hit restarts the time limit.
        public bool Provoke(bool knocked)
        {
            if (rider == null) return false;
            // Count a failed roll too, so continuous body contact cannot reroll every physics step.
            lastProvokedAt = Time.time;
            if (!IsAngry)
            {
                float chance = AngerChance;
                if (chance <= 0f || chance < 1f && UnityEngine.Random.value >= chance) return false;
                ShowAnger(true);
            }
            if (!knocked && IsChasing) { chaseUntil = Time.time + chaseSeconds; return true; }
            restartTimer = true;
            phase = Phase.Waiting;
            return true;
        }

        // The owner is on its feet with a dynamic body: run at the rider.
        public void BeginChase()
        {
            if (!IsAngry || rider == null) return;
            if (restartTimer)
            {
                restartTimer = false;
                chaseUntil = Time.time + chaseSeconds;
                AudioManager.Instance?.PlaySFX3D("npc_angry", transform.position);
            }
            phase = Phase.Chase;
            stuckSince = Time.time;
            stuckDistance = float.PositiveInfinity;
        }

        // Knocked down mid-chase (a car, a hazard): stays angry and chases on once up; the time limit keeps running.
        public void Interrupt()
        {
            if (IsAngry) phase = Phase.Waiting;
        }

        public void Calm()
        {
            if (!IsAngry) return;
            CalmQuietly();
            Calmed?.Invoke();
        }

        // For owners that reset themselves (a delivery, a new call, falling off the map).
        public void CalmQuietly()
        {
            if (!IsAngry) return;
            phase = Phase.None;
            restartTimer = false;
            ShowAnger(false);
        }

        private void Update()
        {
            // Settlement stops time, so it is noticed here rather than in the physics step.
            if (IsAngry && session != null && session.IsSettled) Calm();
            if (modelVisual != null)
            {
                float extension = phase == Phase.Strike ? 0.6f : phase == Phase.Windup
                    ? -0.25f * (1f - Mathf.Clamp01((phaseUntil - Time.time) / Mathf.Max(0.01f, windupSeconds))) : 0f;
                modelVisual.SetFightPose(IsChasing, extension);
            }
        }

        // Called by the owner every physics step while it is chasing.
        public void Tick()
        {
            if (!IsChasing || body == null) return;
            float dt = Time.fixedDeltaTime;
            var feet = body.position - Vector3.up * pivotHeight;
            var offset = rider.transform.position - feet;
            var toward = Vector3.ProjectOnPlane(offset, Vector3.up);
            float distance = toward.magnitude;
            if (Time.time >= chaseUntil || distance > giveUpDistance) { Calm(); return; }
            if (distance <= attackRange || phase != Phase.Chase || distance < stuckDistance - stuckProgress)
            {
                stuckDistance = distance;
                stuckSince = Time.time;
            }
            else if (Time.time - stuckSince >= stuckSeconds) { Calm(); return; }

            var direction = distance > 0.001f ? toward / distance : transform.forward;
            body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(direction), 1f - Mathf.Exp(-12f * dt)));
            switch (phase)
            {
                case Phase.Chase:
                    Run(direction * (rider.BaseSpeed * chaseSpeedShare), dt);
                    if (distance <= attackRange && Mathf.Abs(offset.y) < punchHeightLimit)
                    {
                        phase = Phase.Windup;
                        phaseUntil = Time.time + windupSeconds;
                    }
                    break;
                case Phase.Windup:
                    Run(Vector3.zero, dt);
                    if (Time.time >= phaseUntil)
                    {
                        phase = Phase.Strike;
                        phaseUntil = Time.time + strikeSeconds;
                        strikeDirection = direction;
                        struck = false;
                    }
                    break;
                case Phase.Strike:
                    Run(Vector3.zero, dt);
                    // Checked again at the strike, so stepping out of reach during the wind-up dodges it.
                    if (!struck && distance <= attackRange && Mathf.Abs(offset.y) < punchHeightLimit
                        && Vector3.Dot(strikeDirection, direction) > 0.6f && Clear(feet, direction, distance)
                        && rider.TryAngryPunch(this, strikeDirection * punchForward + Vector3.up * punchUp, punchRecovery))
                    {
                        struck = true;
                        AudioManager.Instance?.PlaySFX("npc_punch");
                    }
                    if (Time.time >= phaseUntil)
                    {
                        // One landed punch settles it.
                        if (struck) { Calm(); return; }
                        phase = Phase.Recover;
                        phaseUntil = Time.time + missRecoverySeconds;
                    }
                    break;
                case Phase.Recover:
                    Run(Vector3.zero, dt);
                    if (Time.time >= phaseUntil) phase = Phase.Chase;
                    break;
            }
        }

        // The crowd's push: steer the velocity toward the goal; walls and people block it through physics.
        private WetMudHazard.GroundMotion mudMotion;
        private void Run(Vector3 desired, float dt)
        {
            var feet = body.position - Vector3.up * pivotHeight;
            float groundY = GroundHeight(feet, feet.y - 2f);
            if (Mathf.Abs(feet.y - groundY) <= 0.35f && body.linearVelocity.y < 0.6f)
                desired *= mudMotion.AtFeet(new Vector3(feet.x, groundY, feet.z), dt);
            var current = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            body.AddForce(Vector3.ClampMagnitude((desired - current) / dt, chaseAcceleration), ForceMode.Acceleration);
            StepUp(desired * dt);
        }

        // Up a low kerb only, never through a wall.
        private void StepUp(Vector3 step)
        {
            if (step.sqrMagnitude < 0.000001f || body.linearVelocity.y > 1f) return;
            var feet = body.position - Vector3.up * pivotHeight;
            var next = feet + step;
            float height = GroundHeight(next, feet.y);
            float rise = height - feet.y;
            if (rise <= 0.02f || rise > stepHeight) return;
            int count = Physics.CapsuleCastNonAlloc(feet + Vector3.up * 0.65f, feet + Vector3.up * 1.45f,
                0.28f, step.normalized, hits, step.magnitude + 0.02f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (hits[i].rigidbody == null && hits[i].normal.y < 0.7f) return;
            if (count < hits.Length) body.position = new Vector3(body.position.x, height + 0.01f + pivotHeight, body.position.z);
        }

        private float GroundHeight(Vector3 at, float fallback)
        {
            int count = Physics.RaycastNonAlloc(at + Vector3.up * 1.2f, Vector3.down, hits, 3f, ~0, QueryTriggerInteraction.Ignore);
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

        // No wall between fist and rider; people and cars in between do not block it.
        private bool Clear(Vector3 feet, Vector3 direction, float distance)
        {
            int count = Physics.SphereCastNonAlloc(feet + Vector3.up * 1.1f, 0.2f, direction, hits, distance,
                ~0, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.rigidbody != null || hit.transform.IsChildOf(transform)) continue;
                if (hit.normal.y < 0.7f) return false;
            }
            return true;
        }

        private void ShowAnger(bool angry)
        {
            if (modelVisual != null) modelVisual.SetAnger(angry, angryBody, angryHead, tintAmount);
            if (leftHand != null) leftHand.gameObject.SetActive(angry);
            if (rightHand != null) rightHand.gameObject.SetActive(angry);
            foreach (var part in hiddenWhileAngry) if (part != null) part.SetActive(!angry);
            Tint(bodyRenderer, angryBody, angry);
            Tint(headRenderer, angryHead, angry);
            if (!angry)
            {
                if (leftHand != null) leftHand.localPosition = leftRest;
                if (rightHand != null) rightHand.localPosition = rightRest;
            }
        }

        // A property block keeps the shared material (and the walker's own coat colour) untouched.
        private void Tint(Renderer target, Color angry, bool on)
        {
            if (target == null) return;
            if (!on) { target.SetPropertyBlock(null); return; }
            block ??= new MaterialPropertyBlock();
            var material = target.sharedMaterial;
            var own = material != null && material.HasProperty(BaseColor) ? material.GetColor(BaseColor) : Color.white;
            target.GetPropertyBlock(block);
            block.SetColor(BaseColor, Color.Lerp(own, angry, tintAmount));
            target.SetPropertyBlock(block);
        }

        // Fists up while angry; the right hand draws back in the wind-up and shoots out in the strike.
        private void LateUpdate()
        {
            if (!IsAngry || rightHand == null || leftHand == null) return;
            float bob = phase == Phase.Chase ? Mathf.Sin(Time.time * 14f) * 0.05f : 0f;
            leftHand.localPosition = leftRest + new Vector3(0f, bob, -bob);
            var right = rightRest + new Vector3(0f, -bob, bob);
            if (phase == Phase.Windup)
            {
                float t = 1f - Mathf.Clamp01((phaseUntil - Time.time) / Mathf.Max(0.01f, windupSeconds));
                right = rightRest + new Vector3(0.05f, 0.08f, -0.4f) * t;
            }
            else if (phase == Phase.Strike) right = rightRest + new Vector3(-0.12f, 0.12f, 0.6f);
            rightHand.localPosition = right;
        }
    }
}
