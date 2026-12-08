using UnityEngine;

namespace DeliveryRider
{
    // #55 parcel drone: a delivery drone hovering over the road chases the rider and drops its parcel on them. A hit
    // traps the rider in the box, rooted; every mash press makes the box hop until it bursts open.
    public sealed class DroneBoxHazard : FallHazard
    {
        private enum Phase { Hovering, Chasing, Leaving }
        [SerializeField] private Transform drone, box, shadow;
        [SerializeField] private Transform[] rotors = System.Array.Empty<Transform>();
        [SerializeField] private FallDebris flaps;
        [Header("Test values")]
        [SerializeField, Min(1f)] private float hoverHeight = 6f;
        [SerializeField, Min(1f)] private float chaseHeight = 5f;
        [SerializeField, Min(1f)] private float chaseSpeed = 11f;
        [SerializeField, Min(0.5f)] private float chaseSeconds = 4f;
        [SerializeField, Min(1f)] private float boxGravity = 20f;
        [SerializeField, Min(0.1f)] private float boxHalfWidth = 0.8f;
        [SerializeField, Min(0.1f)] private float holdSeconds = 3.5f;
        [SerializeField, Min(0f)] private float secondsPerPress = 0.3f;
        [SerializeField, Min(0f)] private float landedSeconds = 2f;
        [SerializeField] private string dropSound = "cargo_throw", trapSound = "cargo_hit", burstSound = "cat_punch";
        private MashEscape mash;
        private Phase phase;
        private float phaseTime, boxSpeed, hop, landedUntil;
        private bool falling, trapped;
        private Vector3 boxHome, boxTilt;

        protected override void Begin()
        {
            boxHome = box.localPosition;
            drone.position = home + Vector3.up * hoverHeight;
            shadow.gameObject.SetActive(false);
            mash = MashEscape.On(rider);
            mash.Pressed += OnPressed;
            mash.Released += OnReleased;
        }

        private void OnDestroy()
        {
            if (mash == null) return;
            mash.Pressed -= OnPressed;
            mash.Released -= OnReleased;
        }

        private void Update()
        {
            if (!Live) return;
            float dt = Time.deltaTime;
            phaseTime += dt;
            foreach (var rotor in rotors) rotor.Rotate(Vector3.up, 1800f * dt, Space.Self);
            switch (phase)
            {
                case Phase.Hovering:
                    MoveDrone(home + Vector3.up * (hoverHeight + Mathf.Sin(Time.time * 2f) * 0.2f), chaseSpeed * 0.4f, dt);
                    if (CanStrike && RiderWithin(home, triggerRadius) && BoxReady) { Rearm(); Enter(Phase.Chasing); }
                    break;
                case Phase.Chasing:
                    var aim = PredictFeet(Mathf.Sqrt(2f * (chaseHeight - 1.6f) / boxGravity) + 0.15f, 4f);
                    MoveDrone(aim + Vector3.up * chaseHeight, chaseSpeed, dt);
                    if (Vector3.Distance(Flat(drone.position), Flat(aim)) < 0.7f) { DropBox(); Enter(Phase.Leaving); }
                    else if (phaseTime > chaseSeconds) Enter(Phase.Leaving);
                    break;
                case Phase.Leaving:
                    MoveDrone(drone.position + Vector3.up * 3f, chaseSpeed * 0.5f, dt);
                    if (phaseTime > 1.5f) Enter(Phase.Hovering);
                    break;
            }
            if (falling) FallBox(dt);
            if (landedUntil > 0f && Time.time >= landedUntil) BurstBox(Vector3.zero);
        }

        private void LateUpdate()
        {
            if (!trapped) return;
            hop = Mathf.MoveTowards(hop, 0f, Time.deltaTime * 1.6f);
            box.position = RiderFeet + Vector3.up * (Mathf.Sin(hop * Mathf.PI * 2.5f) * hop * 0.5f);
            box.rotation = rider.transform.rotation * Quaternion.Euler(boxTilt * hop);
        }

        private bool BoxReady => box.parent == drone && box.gameObject.activeSelf && !trapped && !falling;

        private void MoveDrone(Vector3 point, float speed, float dt)
        {
            var step = Flat(point - drone.position);
            drone.position = Vector3.MoveTowards(drone.position, point, speed * dt);
            // Face the way it flies and lean into it.
            var yaw = step.sqrMagnitude > 0.01f ? Quaternion.LookRotation(step) : Quaternion.Euler(0f, drone.eulerAngles.y, 0f);
            drone.rotation = Quaternion.Slerp(drone.rotation, yaw * Quaternion.Euler(Mathf.Clamp(step.magnitude * 4f, 0f, 20f), 0f, 0f), dt * 5f);
        }

        private void DropBox()
        {
            box.SetParent(transform, true);
            box.rotation = Quaternion.Euler(0f, drone.eulerAngles.y, 0f);
            boxSpeed = 0f;
            falling = true;
            Sound(dropSound, box.position);
        }

        // The box falls bottom-first; it traps the rider when its bottom reaches their head while over them.
        private void FallBox(float dt)
        {
            boxSpeed += boxGravity * dt;
            box.position += Vector3.down * (boxSpeed * dt);
            var floor = Ground(box.position);
            PlaceShadow(shadow, floor, boxHalfWidth * 2.2f, 1f - (box.position.y - floor.y) / chaseHeight);
            var flat = Flat(box.position - RiderCenter);
            bool over = Mathf.Abs(flat.x) < boxHalfWidth && Mathf.Abs(flat.z) < boxHalfWidth;
            if (over && box.position.y <= RiderHead.y && box.position.y >= RiderFeet.y - 0.2f) { Trap(); return; }
            if (box.position.y > floor.y) return;
            box.position = floor;
            falling = false;
            shadow.gameObject.SetActive(false);
            landedUntil = Time.time + landedSeconds;
            Sound(trapSound, floor);
        }

        private void Trap()
        {
            falling = false;
            shadow.gameObject.SetActive(false);
            if (!rider.TryVarietyHit(this) || !mash.Hold(this, holdSeconds, secondsPerPress, 0f)) { landedUntil = Time.time + 0.1f; return; }
            trapped = true;
            hop = 0f;
            Sound(trapSound, box.position);
        }

        private void OnPressed(Object source)
        {
            if (source != this || !trapped) return;
            hop = 1f;
            boxTilt = new Vector3(Random.Range(-14f, 14f), Random.Range(-25f, 25f), Random.Range(-14f, 14f));
        }

        private void OnReleased(Object source)
        {
            if (source != this || !trapped || box == null) return;
            trapped = false;
            BurstBox(Vector3.up * 2f);
        }

        private void BurstBox(Vector3 push)
        {
            landedUntil = 0f;
            if (flaps != null) flaps.Burst(box.position + Vector3.up * 0.8f, push, box.position.y);
            Sound(burstSound, box.position);
            box.SetParent(drone, false);
            box.localPosition = boxHome;
            box.localRotation = Quaternion.identity;
        }

        private void Enter(Phase value) { phase = value; phaseTime = 0f; }
    }
}
