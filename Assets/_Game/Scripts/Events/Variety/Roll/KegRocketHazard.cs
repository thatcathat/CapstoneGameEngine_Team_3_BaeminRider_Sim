using UnityEngine;

namespace DeliveryRider
{
    // 20 Beer keg: rolls off the kerb across the road, then its tap blows and it rockets off on a foaming, wobbling
    // arc in a new direction (often straight at the rider). Two dodges: the roll, then the rocket. The rocket hits
    // much harder than the roll.
    public sealed class KegRocketHazard : RollActorHazard
    {
        [Header("Keg (test values)")]
        [SerializeField] private GameObject foam;
        [SerializeField, Min(0.05f)] private float radius = 0.3f;
        [SerializeField, Min(0f)] private float startOutside = 2f;
        [SerializeField, Min(0f)] private float rollPastKerb = 4f;
        [SerializeField, Min(0.1f)] private float rollSpeed = 6f;
        [Tooltip("Seconds of rolling before the tap blows (random in this range).")]
        [SerializeField] private Vector2 popAfter = new Vector2(0.5f, 1.2f);
        [Header("Rocket")]
        [SerializeField, Min(0.1f)] private float rocketSpeed = 13f;
        [SerializeField, Min(0f)] private float rocketLift = 6f;
        [SerializeField, Min(0f)] private float rocketGravity = 9f;
        [SerializeField, Min(0.1f)] private float rocketSeconds = 1.8f;
        [Tooltip("Chance the rocket aims at the rider; otherwise it flies off within spreadDegrees of its roll.")]
        [SerializeField, Range(0f, 1f)] private float aimAtRider = 0.6f;
        [SerializeField, Range(0f, 180f)] private float spreadDegrees = 70f;
        [SerializeField, Min(0f)] private float wobbleDegrees = 22f;
        [Header("Hits")]
        [SerializeField, Min(0f)] private float rollHitPush = 5f;
        [SerializeField, Min(0f)] private float rollHitUp = 3f;
        [SerializeField, Min(0.1f)] private float rollRecovery = 0.8f;
        [SerializeField, Min(0f)] private float rocketHitPush = 11f;
        [SerializeField, Min(0f)] private float rocketHitUp = 8f;
        [SerializeField, Min(0.1f)] private float rocketRecovery = 1.2f;
        private Vector3 position, direction, velocity, aim;
        private float travelled, length, spin, popAt, rocketTime;
        private bool rocket, hit;

        protected override bool ShouldStart()
        {
            var r = RoadCoords(rider.transform.position);
            return Mathf.Abs(r.x) < triggerRadius && Mathf.Abs(r.y) < spot.halfWidth + 3f;
        }

        protected override void Warn()
        {
            Crossing(startOutside, rollPastKerb, out position, out direction, out length);
            position += Vector3.up * (radius + 0.1f);
            travelled = spin = rocketTime = 0f;
            popAt = Random.Range(popAfter.x, Mathf.Max(popAfter.x, popAfter.y));
            rocket = hit = false;
            if (foam != null) foam.SetActive(false);
            Show(0, true);
            RollPose();
        }

        protected override void Begin() => Sound("tire_roll", position);

        protected override bool Step(float dt) => rocket ? Fly(dt) : Roll(dt);

        private bool Roll(float dt)
        {
            float move = rollSpeed * dt;
            var from = position;
            travelled += move;
            position = OnGround(position + direction * move, radius + 0.1f);
            spin += move / radius * Mathf.Rad2Deg;
            RollPose();
            if (!hit && Touches(from - Vector3.up * radius, position - Vector3.up * radius, radius, radius * 2f))
            {
                hit = true;
                if (Crash(this, direction * rollHitPush + Vector3.up * rollHitUp, rollRecovery)) AudioManager.Instance?.PlaySFX("tire_hit");
            }
            if (elapsed >= popAt || travelled >= length) Pop();
            return true;
        }

        private void Pop()
        {
            rocket = true;
            hit = false;
            var toRider = Toward(position, rider.transform.position + Flat(rider.Velocity) * 0.4f, direction);
            aim = Random.value < aimAtRider ? toRider : Quaternion.Euler(0f, Random.Range(-spreadDegrees, spreadDegrees), 0f) * direction;
            velocity = aim * rocketSpeed + Vector3.up * rocketLift;
            if (foam != null) foam.SetActive(true);
            Sound("cargo_throw", position);
        }

        private bool Fly(float dt)
        {
            rocketTime += dt;
            var sway = Quaternion.Euler(0f, Mathf.Sin(rocketTime * 12f) * wobbleDegrees, 0f) * aim;
            velocity = sway * rocketSpeed + Vector3.up * (velocity.y - rocketGravity * dt);
            var from = position;
            position += velocity * dt;
            actors[0].SetPositionAndRotation(position, Quaternion.LookRotation(velocity) * Quaternion.Euler(0f, 0f, rocketTime * 720f));
            if (foam != null) foam.transform.localScale = Vector3.one * (0.8f + Mathf.PingPong(rocketTime * 6f, 0.5f));
            if (!hit && Touches(from - Vector3.up * radius, position - Vector3.up * radius, radius * 1.4f, radius * 2f))
            {
                hit = true;
                if (Crash(this, Flat(velocity).normalized * rocketHitPush + Vector3.up * rocketHitUp, rocketRecovery))
                    AudioManager.Instance?.PlaySFX("cargo_hit");
            }
            bool landed = velocity.y < 0f && position.y < OnGround(position, radius).y;
            return rocketTime < rocketSeconds && !landed;
        }

        // Rolls on its side: the keg's long axis (model Z) lies along the road.
        private void RollPose() => actors[0].SetPositionAndRotation(position, Quaternion.LookRotation(RoadAxis) * Quaternion.Euler(0f, 0f, spin));

        protected override void OnReset() { if (foam != null) foam.SetActive(false); }
    }
}
