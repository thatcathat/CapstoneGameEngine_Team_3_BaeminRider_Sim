using UnityEngine;

namespace DeliveryRider
{
    // #52 falling sign: a shop sign hanging over the road creaks and drops in front of an approaching rider. It lands
    // on its edge as a knee-high wall across the lane (jump it or go round); anyone under it is squashed and squirted
    // forward. After a while it sinks away and hangs again.
    public sealed class FallingSignHazard : FallHazard
    {
        private enum Phase { Hanging, Creaking, Falling, Blocking, Gone }
        [SerializeField] private Transform sign;
        [SerializeField] private BoxCollider wall;
        [Tooltip("Board centre relative to the sign pivot, and its half size (local).")]
        [SerializeField] private Vector3 boardCenter = new Vector3(0f, -0.65f, 0f), boardHalf = new Vector3(0.08f, 0.5f, 1.3f);
        [Header("Test values")]
        [SerializeField, Min(0f)] private float creakSeconds = 0.45f;
        [SerializeField, Min(1f)] private float gravity = 20f;
        [SerializeField, Min(0.5f)] private float blockSeconds = 6f;
        [SerializeField, Min(0f)] private float squirtSpeed = 8f;
        [SerializeField, Min(0f)] private float squirtLift = 4f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.8f;
        [SerializeField] private string creakSound = "truck_warning", landSound = "cargo_hit";
        private Phase phase;
        private float phaseTime, speed;
        private Vector3 hangPosition;
        private Quaternion hangRotation;

        protected override void Begin()
        {
            hangPosition = sign.localPosition;
            hangRotation = sign.localRotation;
            wall.enabled = false;
        }

        private void Update()
        {
            if (!Live) return;
            float dt = Time.deltaTime;
            phaseTime += dt;
            var landing = Ground(sign.TransformPoint(boardCenter));
            switch (phase)
            {
                case Phase.Hanging:
                    sign.localRotation = hangRotation * Quaternion.Euler(Mathf.Sin(Time.time * 1.3f) * 2f, 0f, 0f);
                    if (CanStrike && RiderWithin(landing, triggerRadius) && Vector3.Dot(RiderFlatVelocity, Flat(landing - RiderFeet)) > 0.5f)
                    {
                        Rearm();
                        Enter(Phase.Creaking);
                        Sound(creakSound, sign.position);
                    }
                    break;
                case Phase.Creaking:
                    sign.localRotation = hangRotation * Quaternion.Euler(Mathf.Sin(phaseTime * 40f) * 8f, 0f, 0f);
                    if (phaseTime >= creakSeconds) { sign.localRotation = hangRotation; speed = 0f; Enter(Phase.Falling); }
                    break;
                case Phase.Falling:
                    speed += gravity * dt;
                    sign.position += Vector3.down * (speed * dt);
                    if (Squashes()) { Squash(); }
                    float bottom = sign.TransformPoint(boardCenter - Vector3.up * boardHalf.y).y;
                    if (bottom <= landing.y) Land(landing.y - bottom);
                    break;
                case Phase.Blocking:
                    if (phaseTime >= blockSeconds) { wall.enabled = false; Enter(Phase.Gone); }
                    break;
                case Phase.Gone:
                    sign.position += Vector3.down * (dt * 1.5f);
                    if (phaseTime >= 1f && CanStrike && !RiderWithin(landing, triggerRadius + 3f)) Rehang();
                    break;
            }
        }

        private bool Squashes()
        {
            var local = sign.InverseTransformPoint(RiderCenter) - boardCenter;
            float r = riderShape.bounds.extents.x, h = riderShape.bounds.extents.y;
            return Mathf.Abs(local.x) < boardHalf.x + r && Mathf.Abs(local.z) < boardHalf.z + r && Mathf.Abs(local.y) < boardHalf.y + h;
        }

        private void Squash()
        {
            var forward = RiderFlatVelocity.sqrMagnitude > 0.5f ? RiderFlatVelocity.normalized : Flat(transform.right).normalized;
            if (rider.TryHazardCrash(this, forward * squirtSpeed + Vector3.up * squirtLift, recoverySeconds))
                Sound(landSound, RiderCenter);
        }

        private void Land(float lift)
        {
            sign.position += Vector3.up * lift;
            Sound(landSound, sign.position);
            // Only become solid once the rider is clear, so the wall never traps them inside it.
            wall.enabled = !Squashes();
            Enter(Phase.Blocking);
        }

        private void Rehang()
        {
            sign.localPosition = hangPosition;
            sign.localRotation = hangRotation;
            Enter(Phase.Hanging);
        }

        private void Enter(Phase value) { phase = value; phaseTime = 0f; }
    }
}
