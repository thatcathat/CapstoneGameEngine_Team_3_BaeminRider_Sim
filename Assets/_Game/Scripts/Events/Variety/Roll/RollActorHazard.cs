using UnityEngine;

namespace DeliveryRider
{
    // events-trial Roll pack: shared plumbing for pool events made of a few script-moved actors (rolling things,
    // runners, chasers). A subclass only says when to start, how its actors move and what a touch does.
    // Setup waits for Place() (the planner places before waking, the play check wakes first), so the prefab is safe
    // to drop anywhere. Every number is a serialized test value.
    public abstract class RollActorHazard : MonoBehaviour, IPlacedHazard
    {
        protected enum Phase { Ready, Warning, Active, Spent }

        [SerializeField] protected Transform[] actors = System.Array.Empty<Transform>();
        [SerializeField] protected Renderer warningLamp;
        [Header("Start and rearm (test values)")]
        [SerializeField, Min(0.1f)] protected float triggerRadius = 12f;
        [SerializeField, Min(0f)] protected float warningSeconds = 0.5f;
        [SerializeField, Min(0.1f)] protected float maximumActiveSeconds = 8f;
        [SerializeField, Min(0f)] protected float rearmSeconds = 12f;
        [SerializeField, Min(0f)] protected float rearmDistance = 30f;
        [Tooltip("Actors stay hidden until the event shows them (things that roll in from elsewhere).")]
        [SerializeField] protected bool hideWhenIdle;
        [Tooltip("A rider already flying from another hazard can set this off, so accidents chain.")]
        [SerializeField] protected bool startWhileRecovering = true;
        [Tooltip("The spot's forward faces the road (hydrant and monkey spots) instead of running along it.")]
        [SerializeField] protected bool spotFacesRoad;

        private static readonly Collider[] walkerHits = new Collider[16];
        protected DeliverySession session;
        protected RoadNetwork ground;
        protected HazardCandidate spot;
        protected RiderMotor rider;
        protected CapsuleCollider riderShape;
        protected HazardSlot slot;
        protected Phase phase = Phase.Spent;
        protected float elapsed;
        private Vector3[] homes;
        private Quaternion[] homeTurns;
        private bool ready;

        protected bool IsSetUp => ready;
        protected bool CanStrike => slot == null || slot.StrikeAllowed;

        public virtual void Place(DeliverySession owner, RoadNetwork roads, HazardCandidate at)
        {
            session = owner;
            ground = roads;
            spot = at;
        }

        protected virtual void OnEnable()
        {
            if (!ready && !Setup()) return;
            ResetActors();
            Enter(Phase.Ready);
            if (Application.isBatchMode) rider.HazardHit += TraceHit;
        }

        protected virtual void OnDisable()
        {
            if (!ready) return;
            rider.HazardHit -= TraceHit;
            Release();
            SetLamp(false);
            Enter(Phase.Spent);
        }

        private bool Setup()
        {
            if (session == null || session.Player == null) return false;
            rider = session.Player.GetComponent<RiderMotor>();
            riderShape = session.Player.GetComponent<CapsuleCollider>();
            if (rider == null || riderShape == null) return false;
            homes = new Vector3[actors.Length];
            homeTurns = new Quaternion[actors.Length];
            for (int i = 0; i < actors.Length; i++)
            {
                if (actors[i] == null) { Debug.LogWarning($"{name}: actor {i} is missing", this); enabled = false; return false; }
                homes[i] = actors[i].localPosition;
                homeTurns[i] = actors[i].localRotation;
            }
            slot = GetComponent<HazardSlot>();
            ready = true;
            Prepare();
            return true;
        }

        // Settlement stops FixedUpdate (timeScale 0), so teardown must also run here.
        private void Update()
        {
            if (ready && session.IsSettled && (phase == Phase.Warning || phase == Phase.Active)) Finish();
        }

        private void FixedUpdate()
        {
            if (!ready || session.IsPaused || session.IsSettled) return;
            if (session.IsMapOpen) { if (phase == Phase.Warning || phase == Phase.Active) Finish(); return; }
            float dt = Time.fixedDeltaTime;
            elapsed += dt;
            switch (phase)
            {
                case Phase.Ready:
                    if (CanStrike && (startWhileRecovering || !rider.IsRecovering) && ShouldStart()) { Enter(Phase.Warning); Trace($"start (rider {Vector3.Distance(rider.transform.position, transform.position):0.0} m away, {rider.ReactionState})"); Warn(); }
                    else Idle(dt);
                    break;
                case Phase.Warning:
                    SetLamp(Mathf.Repeat(elapsed, 0.2f) < 0.12f);
                    WarnStep(dt);
                    if (phase == Phase.Warning && elapsed >= warningSeconds) { SetLamp(false); Enter(Phase.Active); Begin(); }
                    break;
                case Phase.Active:
                    if (elapsed >= maximumActiveSeconds || !Step(dt)) Finish();
                    break;
                case Phase.Spent:
                    if (elapsed >= rearmSeconds && !RiderNear(transform.position, rearmDistance)) { ResetActors(); Enter(Phase.Ready); }
                    break;
            }
        }

        protected virtual void Prepare() { }
        protected virtual bool ShouldStart() => RiderNear(transform.position, triggerRadius);
        protected virtual void Idle(float dt) { }
        protected virtual void Warn() { }
        protected virtual void WarnStep(float dt) { }
        protected abstract void Begin();
        // False ends the event.
        protected abstract bool Step(float dt);
        protected virtual void OnReset() { }
        // Lets go of anything held on the rider; runs when the event ends or the object is switched off.
        protected virtual void Release()
        {
            if (rider == null) return;
            rider.ClearVarietySpeed(this);
            rider.EndMonkeyCarry(this);
        }
        // Called by RollPunchTarget on an actor. True = the punch did something.
        public virtual bool ReceiveActorPunch(int index, Vector3 direction) => false;

        protected void Finish()
        {
            if (phase == Phase.Spent) return;
            Release();
            SetLamp(false);
            Enter(Phase.Spent);
            if (hideWhenIdle) ShowActors(false);
        }

        protected void Enter(Phase value) { phase = value; elapsed = 0f; }
        protected void SetLamp(bool on) { if (warningLamp != null) warningLamp.enabled = on; }

        protected void ShowActors(bool on)
        {
            foreach (var actor in actors) if (actor != null) actor.gameObject.SetActive(on);
            if (on) IgnoreRider(transform);
        }

        protected void Show(int index, bool on)
        {
            actors[index].gameObject.SetActive(on);
            if (on) IgnoreRider(actors[index]);
        }

        protected void ResetActors()
        {
            for (int i = 0; i < actors.Length; i++)
            {
                actors[i].localPosition = homes[i];
                actors[i].localRotation = homeTurns[i];
                actors[i].gameObject.SetActive(!hideWhenIdle);
            }
            IgnoreRider(transform);
            OnReset();
        }

        // Punchable actors carry solid colliders; the rider passes through them (contact is handled by script).
        private void IgnoreRider(Transform root)
        {
            if (riderShape == null) return;
            foreach (var c in root.GetComponentsInChildren<Collider>(false))
                if (!c.isTrigger) Physics.IgnoreCollision(c, riderShape);
        }

        // ---- geometry ----
        protected static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
        protected Vector3 RoadAxis => Flat(spot.rotation * (spotFacesRoad ? Vector3.right : Vector3.forward)).normalized;
        protected Vector3 Across => Vector3.Cross(Vector3.up, RoadAxis);
        protected Vector3 OnGround(Vector3 p, float lift = 0f) => ground != null ? ground.OnGround(p, lift) : p;
        protected Vector3 Feet { get { var b = riderShape.bounds; return new Vector3(b.center.x, b.min.y, b.center.z); } }
        protected Vector3 Heading
        {
            get
            {
                var v = Flat(rider.Velocity);
                return v.sqrMagnitude > 1f ? v.normalized : Flat(rider.transform.forward).normalized;
            }
        }
        protected bool RiderAbove(float height) => riderShape.bounds.min.y > height;

        protected static Vector3 Toward(Vector3 from, Vector3 to, Vector3 fallback)
        {
            var d = Flat(to - from);
            return d.sqrMagnitude > 0.0001f ? d.normalized : fallback;
        }

        protected bool RiderNear(Vector3 point, float radius)
        {
            var d = rider.transform.position - point;
            return Mathf.Abs(d.y) < 3f && d.x * d.x + d.z * d.z < radius * radius;
        }

        // Standing still, or moving toward the point.
        protected bool Approaching(Vector3 point)
            => rider.HorizontalSpeed < 1f || Vector3.Dot(Flat(rider.Velocity), Flat(point - rider.transform.position)) > 0f;

        // An upright shape (or a bar) whose base runs from a to b, with the given radius and height, touches the
        // rider's capsule. Pass the previous and current base positions to sweep a moving actor.
        protected bool Touches(Vector3 a, Vector3 b, float radius, float height)
        {
            var bounds = riderShape.bounds;
            float low = Mathf.Min(a.y, b.y), high = Mathf.Max(a.y, b.y) + height;
            if (bounds.max.y < low || bounds.min.y > high) return false;
            float reach = radius + Mathf.Min(bounds.extents.x, bounds.extents.z);
            var c = new Vector2(bounds.center.x, bounds.center.z);
            var p = new Vector2(a.x, a.z);
            var ab = new Vector2(b.x, b.z) - p;
            float t = ab.sqrMagnitude > 0.000001f ? Mathf.Clamp01(Vector2.Dot(c - p, ab) / ab.sqrMagnitude) : 0f;
            return (p + ab * t - c).sqrMagnitude < reach * reach;
        }

        // Along / sideways coordinates of a point on this spot's road, and back.
        protected Vector2 RoadCoords(Vector3 world)
        {
            var o = Flat(world - spot.position);
            return new Vector2(Vector3.Dot(o, RoadAxis), Vector3.Dot(o, Across));
        }
        protected Vector3 RoadPoint(float along, float side, float lift = 0f) => OnGround(spot.position + RoadAxis * along + Across * side, lift);

        // Head-on: starts ahead of the rider on this road (at the spot when that is far enough) in the rider's lane;
        // sign is the travel direction along RoadAxis (back toward the rider).
        protected void HeadOn(float minLead, float maxLead, float laneMargin, out float startAlong, out float lane, out float sign)
        {
            var r = RoadCoords(rider.transform.position);
            float toSpot = Mathf.Abs(r.x) > 0.5f ? -Mathf.Sign(r.x) : (Vector3.Dot(rider.Velocity, RoadAxis) >= 0f ? 1f : -1f);
            startAlong = r.x + toSpot * Mathf.Clamp(Mathf.Abs(r.x), minLead, maxLead);
            float half = Mathf.Max(0.1f, spot.halfWidth - laneMargin);
            lane = Mathf.Clamp(r.y, -half, half);
            sign = -toSpot;
        }

        // Across the road from this spot's kerb side to past the far kerb (tire spots lie on the centre line).
        protected void Crossing(float outside, float beyond, out Vector3 start, out Vector3 direction, out float length)
        {
            float side = spot.side == 0 ? 1f : spot.side;
            start = RoadPoint(0f, side * (spot.halfWidth + outside));
            var end = RoadPoint(0f, -side * (spot.halfWidth + beyond));
            direction = Toward(start, end, -Across * side);
            length = Vector3.Distance(Flat(start), Flat(end));
        }

        // Bowls over walkers in the way (pins, crowds); the walker decides whether it can react.
        protected void KnockWalkers(Vector3 center, float radius, Vector3 velocity)
        {
            int count = Physics.OverlapSphereNonAlloc(center, radius, walkerHits, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var body = walkerHits[i].attachedRigidbody;
                if (body != null && body.TryGetComponent<TrafficPedestrian>(out var person)) person.TryHazardKnock(velocity);
            }
        }

        // Every crash goes through here so a refused contact shows up in the play check trace.
        protected bool Crash(Object source, Vector3 impulse, float recoverySeconds)
        {
            if (rider.TryHazardCrash(source, impulse, recoverySeconds)) return true;
            Trace($"touch refused ({rider.ReactionState}, recovering {rider.IsRecovering})");
            return false;
        }

        protected static void Sound(string id, Vector3 at) => AudioManager.Instance?.PlaySFX3D(id, at);

        // Batch runs only (the play check): a line per start and per outcome, so a test shows the event really fired.
        protected void Trace(string what)
        {
            if (Application.isBatchMode) Debug.Log($"[Roll] {name}: {what}");
        }

        private void TraceHit(Object source)
        {
            var part = source as Component;
            if (source == this || part != null && part.transform.IsChildOf(transform)) Trace("hit (" + source.name + ")");
        }
    }
}
