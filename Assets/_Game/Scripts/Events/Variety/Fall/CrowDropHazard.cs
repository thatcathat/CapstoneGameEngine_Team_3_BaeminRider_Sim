using UnityEngine;

namespace DeliveryRider
{
    // #49 crow drop: a crow circles above the road; when the rider comes near it caws, flies ahead of them and drops
    // a walnut (twice per pass). The growing shadow marks the spot. A hit knocks the rider flat with circling stars.
    public sealed class CrowDropHazard : FallHazard
    {
        private enum Phase { Circling, Diving, Climbing }
        [SerializeField] private Transform crow, leftWing, rightWing, nut, shadow, stars;
        [SerializeField] private FallDebris shell;
        [Header("Test values")]
        [SerializeField, Min(1f)] private float circleHeight = 9f;
        [SerializeField, Min(0f)] private float circleRadius = 3f;
        [SerializeField, Min(1f)] private float dropHeight = 6.5f;
        [SerializeField, Min(1f)] private float flySpeed = 13f;
        [SerializeField, Min(1f)] private float nutGravity = 18f;
        [SerializeField, Min(0.05f)] private float nutRadius = 0.3f;
        [SerializeField, Min(1)] private int dropsPerPass = 2;
        [SerializeField, Min(0.1f)] private float stunSeconds = 2.6f;
        [SerializeField, Min(0f)] private float knockLift = 2.5f;
        [SerializeField] private string cawSound = "pigeon_swoop", hitSound = "melon_hit", stunSound = "monkey_grab";
        private Phase phase;
        private float angle, phaseTime, nutSpeed, nutStartY, starsUntil;
        private int dropsLeft;
        private bool nutFalling;
        private Vector3 target;

        protected override void Begin()
        {
            nut.gameObject.SetActive(false);
            shadow.gameObject.SetActive(false);
            stars.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!Live) return;
            float dt = Time.deltaTime;
            phaseTime += dt;
            Flap();
            switch (phase)
            {
                case Phase.Circling:
                    angle += dt * 0.8f;
                    var orbit = home + Vector3.up * circleHeight + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * circleRadius;
                    FlyTo(orbit, flySpeed * 0.5f, dt);
                    if (CanStrike && RiderWithin(home, triggerRadius))
                    {
                        Rearm();
                        dropsLeft = dropsPerPass;
                        Enter(Phase.Diving);
                        Sound(cawSound, crow.position);
                    }
                    break;
                case Phase.Diving:
                    float lead = Vector3.Distance(Flat(crow.position), Flat(RiderFeet)) / flySpeed + FallSeconds();
                    target = PredictFeet(lead);
                    FlyTo(target + Vector3.up * dropHeight, flySpeed, dt);
                    if (Vector3.Distance(Flat(crow.position), Flat(target)) < 0.6f || phaseTime > 3f) Drop();
                    break;
                case Phase.Climbing:
                    FlyTo(crow.position + crow.forward * 4f + Vector3.up * 2f, flySpeed * 0.8f, dt);
                    if (phaseTime > 1.2f) Enter(dropsLeft > 0 && RiderWithin(home, triggerRadius * 1.4f) ? Phase.Diving : Phase.Circling);
                    break;
            }
            if (nutFalling) FallNut(dt);
        }

        private void LateUpdate()
        {
            if (!stars.gameObject.activeSelf) return;
            if (Time.time >= starsUntil) { stars.gameObject.SetActive(false); return; }
            stars.position = RiderHead + Vector3.up * 0.25f;
            stars.Rotate(Vector3.up, 360f * Time.deltaTime, Space.World);
        }

        private float FallSeconds() => Mathf.Sqrt(2f * dropHeight / nutGravity);

        private void FlyTo(Vector3 point, float speed, float dt)
        {
            var step = point - crow.position;
            if (step.sqrMagnitude > 0.0004f) crow.rotation = Quaternion.Slerp(crow.rotation, Quaternion.LookRotation(Flat(step).sqrMagnitude > 0.01f ? Flat(step) : crow.forward), dt * 6f);
            crow.position = Vector3.MoveTowards(crow.position, point, speed * dt);
        }

        private void Flap()
        {
            float flap = Mathf.Sin(Time.time * (phase == Phase.Diving ? 22f : 10f)) * 40f;
            leftWing.localRotation = Quaternion.Euler(0f, 0f, flap);
            rightWing.localRotation = Quaternion.Euler(0f, 0f, -flap);
        }

        private void Drop()
        {
            dropsLeft--;
            nut.position = crow.position + Vector3.down * 0.3f;
            nut.gameObject.SetActive(true);
            nutStartY = nut.position.y;
            nutSpeed = 0f;
            nutFalling = true;
            Sound(cawSound, crow.position);
            Enter(Phase.Climbing);
        }

        private void FallNut(float dt)
        {
            nutSpeed += nutGravity * dt;
            nut.position += Vector3.down * (nutSpeed * dt);
            nut.Rotate(Vector3.right, 720f * dt, Space.Self);
            var floor = Ground(nut.position);
            PlaceShadow(shadow, floor, 0.9f, 1f - (nut.position.y - floor.y) / Mathf.Max(0.1f, nutStartY - floor.y));
            if (Touches(nut.position, nutRadius)) { Land(true); return; }
            if (nut.position.y <= floor.y + nutRadius) Land(false);
        }

        private void Land(bool onRider)
        {
            nutFalling = false;
            nut.gameObject.SetActive(false);
            shadow.gameObject.SetActive(false);
            if (shell != null) shell.Burst(nut.position, Vector3.zero, Ground(nut.position).y + 0.05f);
            Sound(hitSound, nut.position);
            if (!onRider) return;
            var knock = RiderFlatVelocity * 0.2f + Vector3.up * knockLift;
            if (!rider.TryHazardCrash(this, knock, stunSeconds)) return;
            Sound(stunSound, RiderHead);
            starsUntil = Time.time + stunSeconds;
            stars.gameObject.SetActive(true);
        }

        private void Enter(Phase value) { phase = value; phaseTime = 0f; }
    }
}
