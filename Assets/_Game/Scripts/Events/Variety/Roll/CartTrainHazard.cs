using UnityEngine;

namespace DeliveryRider
{
    // 15 Shopping cart train: a long line of loose carts snakes down the rider's lane head-on. A hit scoops the rider
    // up and tosses them back over the train. Dodge sideways: change lane or take the sidewalk.
    public sealed class CartTrainHazard : RollActorHazard
    {
        [Header("Cart train (test values)")]
        [SerializeField, Min(1f)] private float minimumLead = 14f;
        [SerializeField, Min(1f)] private float maximumLead = 22f;
        [SerializeField, Min(0f)] private float laneMargin = 0.6f;
        [SerializeField, Min(0.1f)] private float speed = 8f;
        [SerializeField, Min(0.1f)] private float spacing = 1.25f;
        [SerializeField, Min(1f)] private float travel = 45f;
        [Tooltip("Side-to-side snaking of the line (m) and how fast it snakes.")]
        [SerializeField, Min(0f)] private float wobble = 0.35f;
        [SerializeField, Min(0f)] private float wobbleHz = 1.3f;
        [SerializeField, Min(0.1f)] private float cartRadius = 0.45f;
        [SerializeField, Min(0.1f)] private float cartHeight = 1.05f;
        [SerializeField, Min(0f)] private float tossBack = 6f;
        [SerializeField, Min(0f)] private float tossUp = 9f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 1f;
        private Vector3[] last = System.Array.Empty<Vector3>();
        private float startAlong, lane, sign, travelled;
        private bool hit;

        protected override bool ShouldStart()
            => RiderNear(transform.position, triggerRadius) && Mathf.Abs(RoadCoords(rider.transform.position).y) < spot.halfWidth + 2f
               && Approaching(transform.position);

        protected override void Warn()
        {
            HeadOn(minimumLead, maximumLead, laneMargin, out startAlong, out lane, out sign);
            travelled = 0f;
            hit = false;
            if (last.Length != actors.Length) last = new Vector3[actors.Length];
            ShowActors(true);
            Pose(false);
            Sound("melon_roll", actors[0].position);
        }

        protected override void Begin() { }

        protected override bool Step(float dt)
        {
            travelled += speed * dt;
            Pose(true);
            return travelled < travel + actors.Length * spacing;
        }

        private void Pose(bool moving)
        {
            var direction = RoadAxis * sign;
            for (int i = 0; i < actors.Length; i++)
            {
                float wave = (Time.time * wobbleHz - i * 0.15f) * Mathf.PI * 2f;
                var feet = RoadPoint(startAlong + sign * (travelled - i * spacing), lane + Mathf.Sin(wave) * wobble, 0.1f);
                actors[i].SetPositionAndRotation(feet, Quaternion.LookRotation(direction) * Quaternion.Euler(0f, Mathf.Cos(wave) * 14f, 0f));
                if (moving)
                {
                    KnockWalkers(feet + Vector3.up * 0.5f, cartRadius + 0.2f, direction * speed + Vector3.up * 4f);
                    if (!hit && Touches(last[i], feet, cartRadius, cartHeight))
                    {
                        hit = true;
                        if (Crash(this, direction * tossBack + Vector3.up * tossUp, recoverySeconds))
                            AudioManager.Instance?.PlaySFX("cargo_hit");
                    }
                }
                last[i] = feet;
            }
        }
    }
}
