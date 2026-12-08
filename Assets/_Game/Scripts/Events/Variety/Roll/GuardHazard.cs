using UnityEngine;

namespace DeliveryRider
{
    // 37 Security guard: watches a patch of lawn beside the sidewalk. Ride across the lawn and he blows the whistle
    // and gives chase, a little slower than the rider. Caught, the rider is held still for a scolding, then let go,
    // and he walks back to his post. Keep off the grass, or outrun him.
    public sealed class GuardHazard : RollActorHazard
    {
        private enum Move { Chase, Scold, Return }
        [Header("Guard (test values)")]
        [SerializeField] private Transform arm;
        [Tooltip("Half size of the lawn around the spot (x across the road, y along it).")]
        [SerializeField] private Vector2 lawnHalf = new Vector2(0.8f, 1.7f);
        [SerializeField, Min(0.1f)] private float chaseSpeed = 8.2f;
        [SerializeField, Min(0.1f)] private float chaseSeconds = 7f;
        [SerializeField, Min(0.1f)] private float walkSpeed = 3f;
        [SerializeField, Min(0.05f)] private float radius = 0.4f;
        [SerializeField, Min(0.1f)] private float height = 1.8f;
        [SerializeField, Min(0.1f)] private float holdSeconds = 1.4f;
        private Move move;
        private Vector3 position, post;
        private float moveTime;

        protected override bool ShouldStart()
        {
            var local = transform.InverseTransformPoint(rider.transform.position);
            return Mathf.Abs(local.x) <= lawnHalf.x && Mathf.Abs(local.z) <= lawnHalf.y && Mathf.Abs(local.y) < 2.5f;
        }

        protected override void Idle(float dt) => Arm(Mathf.Sin(Time.time) * 5f);

        protected override void Warn()
        {
            position = post = actors[0].position;
            actors[0].rotation = Quaternion.LookRotation(Toward(position, rider.transform.position, actors[0].forward));
            Sound("truck_warning", position);
        }

        // Whistle up.
        protected override void WarnStep(float dt) => Arm(-150f);

        protected override void Begin() => Set(Move.Chase);

        protected override bool Step(float dt)
        {
            moveTime += dt;
            switch (move)
            {
                case Move.Chase:
                    Arm(-150f + Mathf.Sin(moveTime * 20f) * 15f);
                    if (moveTime >= chaseSeconds) { Set(Move.Return); return true; }
                    var from = position;
                    Walk(rider.transform.position, chaseSpeed, dt);
                    if (rider.ReactionState == RiderReactionState.Normal && Touches(from, position, radius, height) && rider.TryVarietyHit(this))
                    {
                        rider.SetVarietySpeed(this, 0f, holdSeconds);
                        Set(Move.Scold);
                        AudioManager.Instance?.PlaySFX("cat_warning");
                    }
                    return true;
                case Move.Scold:
                    // Wagging finger, facing the rider, standing at their side.
                    Arm(-100f + Mathf.Sin(moveTime * 25f) * 30f);
                    actors[0].rotation = Quaternion.LookRotation(Toward(position, rider.transform.position, actors[0].forward));
                    if (moveTime >= holdSeconds) { rider.ClearVarietySpeed(this); Set(Move.Return); }
                    return true;
                default:
                    Arm(0f);
                    Walk(post, walkSpeed, dt);
                    return Flat(post - position).sqrMagnitude > 0.09f;
            }
        }

        private void Walk(Vector3 target, float speed, float dt)
        {
            var direction = Toward(position, target, Flat(actors[0].forward).normalized);
            position = OnGround(Vector3.MoveTowards(position, target, speed * dt), 0.05f);
            actors[0].SetPositionAndRotation(position + Vector3.up * (Mathf.Abs(Mathf.Sin(moveTime * 10f)) * 0.06f), Quaternion.LookRotation(direction));
        }

        private void Arm(float pitch) { if (arm != null) arm.localRotation = Quaternion.Euler(pitch, 0f, 0f); }
        private void Set(Move value) { move = value; moveTime = 0f; }
    }
}
