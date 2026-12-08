using UnityEngine;

namespace DeliveryRider
{
    // 35 Goose: honks, then chases the rider relentlessly and pecks: every peck is a small hop and a stumble (no fall,
    // no food drop), again and again while it keeps up. It speeds up to catch a rider who pulls away. Punch it: it
    // tumbles off and comes back angrier; a second punch sends it packing.
    public sealed class GooseHazard : RollActorHazard
    {
        private enum Move { Chase, Tumble, Gone }
        [Header("Goose (test values)")]
        [SerializeField] private Transform neck;
        [SerializeField, Min(0.1f)] private float baseSpeed = 6.5f;
        [Tooltip("Farther than farDistance it runs at this share of the rider's speed (if that is faster).")]
        [SerializeField, Min(0f)] private float catchUpShare = 0.9f;
        [SerializeField, Min(0f)] private float farDistance = 6f;
        [SerializeField, Min(0.1f)] private float chaseSeconds = 14f;
        [SerializeField, Min(0.05f)] private float radius = 0.4f;
        [SerializeField, Min(0.1f)] private float height = 0.9f;
        [SerializeField, Min(0.1f)] private float peckInterval = 0.7f;
        [SerializeField, Min(0f)] private float peckPush = 3f;
        [SerializeField, Min(0f)] private float peckHop = 2.5f;
        [SerializeField, Range(0f, 1f)] private float peckSlow = 0.7f;
        [SerializeField, Min(0.1f)] private float peckSlowSeconds = 0.8f;
        [SerializeField, Min(0f)] private float punchFlight = 7f;
        [SerializeField, Min(0f)] private float punchLift = 5f;
        [SerializeField, Min(0.1f)] private float tumbleSeconds = 1.2f;
        [SerializeField, Min(1f)] private float angerBoost = 1.25f;
        [SerializeField, Min(1)] private int lives = 2;
        private Move move;
        private Vector3 position, flight;
        private float moveTime, chaseTime, anger, nextPeckAt;
        private int livesLeft;
        private bool pecked;

        protected override bool ShouldStart() => RiderNear(actors[0].position, triggerRadius);

        protected override void Idle(float dt) => Neck(Mathf.Sin(Time.time * 3f) * 10f);

        protected override void Warn()
        {
            position = actors[0].position;
            actors[0].rotation = Quaternion.LookRotation(Toward(position, rider.transform.position, actors[0].forward));
            Sound("duck_cross", position);
        }

        // Neck up, honk.
        protected override void WarnStep(float dt) => Neck(-40f);

        protected override void Begin()
        {
            move = Move.Chase;
            moveTime = chaseTime = 0f;
            anger = 1f;
            livesLeft = lives;
            pecked = false;
            nextPeckAt = 0f;
        }

        protected override bool Step(float dt)
        {
            moveTime += dt;
            switch (move)
            {
                case Move.Chase: return Chase(dt);
                case Move.Tumble:
                    Fly(dt);
                    if (moveTime >= tumbleSeconds) { position = OnGround(position, 0.05f); anger *= angerBoost; Set(Move.Chase); }
                    return true;
                default:
                    Fly(dt);
                    if (moveTime < tumbleSeconds * 1.5f) return true;
                    Show(0, false);
                    return false;
            }
        }

        private bool Chase(float dt)
        {
            chaseTime += dt;
            if (chaseTime >= chaseSeconds) return false;
            var direction = Toward(position, rider.transform.position, Flat(actors[0].forward).normalized);
            bool far = !RiderNear(position, farDistance);
            float speed = (far ? Mathf.Max(baseSpeed, rider.HorizontalSpeed * catchUpShare) : baseSpeed) * anger;
            var from = position;
            position = OnGround(position + direction * (speed * dt), 0.05f);
            float waddle = Mathf.Sin(moveTime * 16f);
            actors[0].SetPositionAndRotation(position + Vector3.up * (Mathf.Abs(waddle) * 0.06f), Quaternion.LookRotation(direction) * Quaternion.Euler(0f, 0f, waddle * 10f));
            Neck(Time.time < nextPeckAt - peckInterval * 0.6f ? 50f : -10f);
            if (Time.time >= nextPeckAt && rider.ReactionState == RiderReactionState.Normal && Touches(from, position, radius, height)) Peck(direction);
            return true;
        }

        private void Peck(Vector3 direction)
        {
            nextPeckAt = Time.time + peckInterval;
            if (!pecked && !rider.TryVarietyHit(this)) return;
            pecked = true;
            rider.RollBounce(this, direction * peckPush + Vector3.up * peckHop);
            rider.SetVarietySpeed(this, peckSlow, peckSlowSeconds);
            AudioManager.Instance?.PlaySFX("chicken_attach");
        }

        private void Fly(float dt)
        {
            flight += Physics.gravity * dt;
            position += flight * dt;
            var floor = OnGround(position, 0.05f);
            if (position.y < floor.y) { position.y = floor.y; flight = Vector3.zero; }
            actors[0].SetPositionAndRotation(position, actors[0].rotation * Quaternion.Euler(720f * dt, 0f, 0f));
        }

        public override bool ReceiveActorPunch(int index, Vector3 punch)
        {
            if (move != Move.Chase && phase == Phase.Active) return false;
            if (phase == Phase.Spent) return false;
            // Punching a goose that has not started yet starts it, already flying.
            if (phase != Phase.Active) { SetLamp(false); position = actors[0].position; Enter(Phase.Active); Begin(); }
            livesLeft--;
            flight = Flat(punch).normalized * punchFlight * (livesLeft > 0 ? 1f : 1.6f) + Vector3.up * punchLift;
            Set(livesLeft > 0 ? Move.Tumble : Move.Gone);
            rider.ClearVarietySpeed(this);
            AudioManager.Instance?.PlaySFX("cat_punch");
            return true;
        }

        private void Neck(float pitch) { if (neck != null) neck.localRotation = Quaternion.Euler(pitch, 0f, 0f); }
        private void Set(Move value) { move = value; moveTime = 0f; }
    }
}
