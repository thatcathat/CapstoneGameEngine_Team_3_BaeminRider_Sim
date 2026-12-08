using UnityEngine;

namespace DeliveryRider
{
    // 30 Dog that doesn't bite: a friendly dog bounds after the rider for a while. If it catches up it grabs a trouser
    // leg and sprints off, dragging the rider about 30 m along the road, one way or the other, then lets go and sits.
    // Sometimes that is even the right way. Outrun it or dodge it.
    public sealed class GrabbyDogHazard : RollActorHazard
    {
        private enum Move { Chase, Drag }
        [Header("Dog (test values)")]
        [SerializeField] private Transform tail;
        [SerializeField, Min(0.1f)] private float chaseSeconds = 9f;
        [SerializeField, Min(0f)] private float speedShare = 0.95f;
        [SerializeField, Min(0.1f)] private float minimumSpeed = 6.5f;
        [SerializeField, Min(0.1f)] private float maximumSpeed = 14f;
        [SerializeField, Min(0.05f)] private float radius = 0.35f;
        [SerializeField, Min(0.1f)] private float height = 0.8f;
        [SerializeField, Min(1f)] private float sprintDistance = 30f;
        [SerializeField, Min(0.1f)] private float sprintScale = 1.35f;
        [Tooltip("The drag ends early when the rider is stuck against something this long.")]
        [SerializeField, Min(0.1f)] private float stuckSeconds = 0.5f;
        private Move move;
        private Vector3 position, sprint;
        private float stuck;

        protected override bool ShouldStart() => RiderNear(actors[0].position, triggerRadius);

        protected override void Idle(float dt) => Wag(6f);

        protected override void Warn()
        {
            position = actors[0].position;
            Sound("chicken_chase", position);
        }

        // A happy bark-hop toward the rider.
        protected override void WarnStep(float dt)
        {
            Wag(14f);
            actors[0].SetPositionAndRotation(position + Vector3.up * (Mathf.Abs(Mathf.Sin(elapsed * 12f)) * 0.25f),
                Quaternion.LookRotation(Toward(position, rider.transform.position, actors[0].forward)));
        }

        protected override void Begin() { move = Move.Chase; stuck = 0f; }

        protected override bool Step(float dt)
        {
            Wag(18f);
            if (move == Move.Drag) return Drag(dt);
            if (elapsed >= chaseSeconds) return false;
            float speed = Mathf.Clamp(rider.HorizontalSpeed * speedShare, minimumSpeed, maximumSpeed);
            var direction = Toward(position, rider.transform.position, Flat(actors[0].forward).normalized);
            var from = position;
            position = OnGround(position + direction * (speed * dt), 0.05f);
            actors[0].SetPositionAndRotation(position + Vector3.up * (Mathf.Abs(Mathf.Sin(elapsed * 14f)) * 0.12f), Quaternion.LookRotation(direction));
            if (rider.ReactionState == RiderReactionState.Normal && Touches(from, position, radius, height)) Grab();
            return true;
        }

        private void Grab()
        {
            sprint = RoadAxis * (Random.value < 0.5f ? -1f : 1f);
            float seconds = sprintDistance / Mathf.Max(1f, rider.Speed * sprintScale);
            // The hit goes first: a rider still shielded after an accident is not grabbed (the dog keeps trying).
            if (rider.IsMonkeyCarried || !rider.TryVarietyHit(this)) return;
            if (!rider.RollDrag(this, sprint, seconds)) return;
            rider.SetVarietySpeed(this, sprintScale, seconds);
            Trace("grab");
            move = Move.Drag;
            stuck = 0f;
            AudioManager.Instance?.PlaySFX("monkey_grab");
        }

        private bool Drag(float dt)
        {
            if (!rider.IsRollDragged(this)) return false;
            stuck = rider.HorizontalSpeed < 1f ? stuck + dt : 0f;
            if (stuck >= stuckSeconds) return false;
            var feet = Feet;
            position = OnGround(feet - sprint * 0.55f + Vector3.Cross(Vector3.up, sprint) * 0.35f, 0.05f);
            actors[0].SetPositionAndRotation(position + Vector3.up * (Mathf.Abs(Mathf.Sin(Time.time * 16f)) * 0.1f), Quaternion.LookRotation(sprint));
            return true;
        }

        private void Wag(float rate)
        {
            if (tail != null) tail.localRotation = Quaternion.Euler(-35f, Mathf.Sin(Time.time * rate) * 35f, 0f);
        }
    }
}
