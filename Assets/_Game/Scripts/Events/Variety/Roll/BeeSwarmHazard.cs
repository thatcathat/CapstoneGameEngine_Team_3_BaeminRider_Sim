using UnityEngine;

namespace DeliveryRider
{
    // 36 Bees: a hive hangs over a flower stand. Brush past the stand (or punch the hive) and a swarm pours out and
    // chases faster than the rider. Once on the rider it slows them and stings them into little hops. It only lets go
    // when another hazard launches the rider (a hydrant's water column, a manhole...) or after a while, so the way out
    // is to ride into the next hazard on purpose.
    public sealed class BeeSwarmHazard : RollActorHazard
    {
        private enum Move { Chase, OnRider, Drop }
        [Header("Bees (test values)")]
        [Tooltip("The small bee shapes inside the swarm actor; they swirl around its centre.")]
        [SerializeField] private Transform[] bees = System.Array.Empty<Transform>();
        [SerializeField, Min(0.1f)] private float swarmShare = 1.1f;
        [SerializeField, Min(0.1f)] private float minimumSpeed = 8f;
        [SerializeField, Min(0.1f)] private float attachRadius = 1.1f;
        [SerializeField, Min(0.1f)] private float giveUpSeconds = 8f;
        [SerializeField, Min(0.1f)] private float holdSeconds = 6f;
        [SerializeField, Range(0f, 1f)] private float slowScale = 0.6f;
        [SerializeField, Min(0.1f)] private float stingInterval = 0.9f;
        [SerializeField, Min(0f)] private float stingHop = 3.5f;
        [SerializeField, Min(0f)] private float stingSide = 2f;
        [SerializeField, Min(0f)] private float swirl = 0.6f;
        private Move move;
        private Vector3 center;
        private float moveTime, nextStingAt;
        private bool subscribed;

        private Transform Swarm => actors[0];
        private Transform Hive => actors[1];

        protected override void OnEnable()
        {
            base.OnEnable();
            if (IsSetUp && !subscribed) { rider.HazardHit += OnRiderHit; subscribed = true; }
        }

        protected override void OnDisable()
        {
            if (subscribed && rider != null) rider.HazardHit -= OnRiderHit;
            subscribed = false;
            base.OnDisable();
        }

        protected override bool ShouldStart() => RiderNear(Hive.position, triggerRadius);

        protected override void Idle(float dt) => Hive.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 2f) * 3f);

        protected override void Warn() => Sound("bird_flock", Hive.position);

        protected override void WarnStep(float dt) => Hive.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(elapsed * 50f) * 12f);

        protected override void Begin()
        {
            center = Hive.position;
            Show(0, true);
            Set(Move.Chase);
        }

        protected override bool Step(float dt)
        {
            moveTime += dt;
            var chest = rider.transform.position + Vector3.up * 1.2f;
            switch (move)
            {
                case Move.Chase:
                    float speed = Mathf.Max(minimumSpeed, rider.HorizontalSpeed * swarmShare);
                    center = Vector3.MoveTowards(center, chest, speed * dt);
                    // A rider still shielded after an accident is buzzed but not settled on yet.
                    if ((center - chest).sqrMagnitude < attachRadius * attachRadius && rider.TryVarietyHit(this))
                    {
                        nextStingAt = Time.time + stingInterval * 0.5f;
                        Set(Move.OnRider);
                        AudioManager.Instance?.PlaySFX("chicken_attach");
                    }
                    else if (moveTime >= giveUpSeconds) Set(Move.Drop);
                    break;
                case Move.OnRider:
                    center = chest + Vector3.up * 0.2f;
                    rider.SetVarietySpeed(this, slowScale, 0.3f);
                    if (Time.time >= nextStingAt) Sting();
                    if (moveTime >= holdSeconds) Set(Move.Drop);
                    break;
                default:
                    center += Vector3.down * (3f * dt);
                    if (moveTime >= 0.8f) { Show(0, false); return false; }
                    break;
            }
            Swirl();
            return true;
        }

        private void Sting()
        {
            nextStingAt = Time.time + stingInterval;
            if (rider.ReactionState != RiderReactionState.Normal) return;
            float angle = Random.Range(0f, Mathf.PI * 2f);
            rider.RollBounce(this, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * stingSide + Vector3.up * stingHop);
        }

        private void Swirl()
        {
            Swarm.position = center;
            float spread = move == Move.Drop ? swirl * (1f + moveTime * 3f) : swirl;
            for (int i = 0; i < bees.Length; i++)
            {
                if (bees[i] == null) continue;
                float a = Time.time * (5f + i % 3) + i * 2.4f;
                bees[i].localPosition = new Vector3(Mathf.Cos(a), Mathf.Sin(a * 1.7f) * 0.6f, Mathf.Sin(a)) * spread;
            }
        }

        // Launched by anything else (hydrant water, manhole, a car...): the swarm is shaken off.
        private void OnRiderHit(Object source)
        {
            if (source == this || phase != Phase.Active || move != Move.OnRider) return;
            rider.ClearVarietySpeed(this);
            Set(Move.Drop);
        }

        public override bool ReceiveActorPunch(int index, Vector3 punch)
        {
            if (index != 1 || phase != Phase.Ready) return false;
            Enter(Phase.Warning);
            Warn();
            return true;
        }

        private void Set(Move value) { move = value; moveTime = 0f; }

        // The swarm only exists while the event runs; the hive stays.
        protected override void OnReset() => actors[0].gameObject.SetActive(false);

        protected override void Release()
        {
            base.Release();
            if (actors.Length > 0 && actors[0] != null) actors[0].gameObject.SetActive(false);
        }
    }
}
