using UnityEngine;

namespace DeliveryRider
{
    // 38 Flyer handout: a part-timer jogs after the rider and pushes a flyer into their hand. With a flyer in hand the
    // rider cannot punch for a few seconds (every extra flyer adds more and the stack grows). Keep away from him, or
    // punch him first: he falls flat and gives up.
    public sealed class FlyerHazard : RollActorHazard
    {
        private enum Move { Follow, Fallen }
        [Header("Flyers (test values)")]
        [SerializeField] private Transform arm;
        [SerializeField, Min(0.1f)] private float speed = 6.2f;
        [SerializeField, Min(0.1f)] private float followSeconds = 6f;
        [SerializeField, Min(0.05f)] private float radius = 0.45f;
        [SerializeField, Min(0.1f)] private float height = 1.8f;
        [SerializeField, Min(0.1f)] private float holdSeconds = 3.5f;
        [SerializeField, Min(0f)] private float extraSeconds = 1.5f;
        [SerializeField, Min(1)] private int maxFlyers = 3;
        [SerializeField, Min(0.1f)] private float handCooldown = 1.2f;
        [Tooltip("Where the flyer in hand shows, relative to the rider (right, up, forward).")]
        [SerializeField] private Vector3 sheetOffset = new Vector3(0.15f, 1.1f, 0.5f);
        private Move move;
        private Vector3 position;
        private float moveTime, nextHandAt;
        private int flyers;

        private Transform Man => actors[0];
        private Transform Sheet => actors[1];

        protected override bool ShouldStart() => RiderNear(Man.position, triggerRadius);

        protected override void Warn()
        {
            position = Man.position;
            flyers = 0;
            Sound("muscleman_notice", position);
        }

        // Waves a flyer.
        protected override void WarnStep(float dt) => Arm(-120f + Mathf.Sin(elapsed * 20f) * 25f);

        protected override void Begin() { move = Move.Follow; moveTime = 0f; nextHandAt = 0f; }

        protected override bool Step(float dt)
        {
            moveTime += dt;
            if (move == Move.Fallen)
            {
                Man.rotation = Quaternion.Slerp(Man.rotation, Quaternion.LookRotation(Flat(Man.forward).normalized) * Quaternion.Euler(-90f, 0f, 0f), 8f * dt);
                return moveTime < 1.5f;
            }
            if (moveTime >= followSeconds || flyers >= maxFlyers) return false;
            var direction = Toward(position, rider.transform.position, Flat(Man.forward).normalized);
            var from = position;
            position = OnGround(position + direction * (speed * dt), 0.05f);
            Man.SetPositionAndRotation(position + Vector3.up * (Mathf.Abs(Mathf.Sin(moveTime * 11f)) * 0.08f), Quaternion.LookRotation(direction));
            Arm(-90f);
            if (Time.time >= nextHandAt && rider.ReactionState == RiderReactionState.Normal && Touches(from, position, radius, height)) Hand();
            return true;
        }

        private void Hand()
        {
            nextHandAt = Time.time + handCooldown;
            if (flyers == 0 && !rider.TryVarietyHit(this)) return;
            flyers++;
            rider.RollHoldPunch(flyers == 1 ? holdSeconds : extraSeconds);
            Sheet.localScale = new Vector3(1f, 1f + (flyers - 1) * 1.5f, 1f);
            Show(1, true);
            AudioManager.Instance?.PlaySFX("pigeon_swoop");
        }

        // The flyer stays in the rider's hand until the punch is free again, even after the event has ended.
        private void LateUpdate()
        {
            if (!IsSetUp || actors.Length < 2 || !Sheet.gameObject.activeSelf) return;
            if (rider.RollPunchFreeIn <= 0f) { Sheet.gameObject.SetActive(false); return; }
            var t = rider.transform;
            Sheet.SetPositionAndRotation(t.position + t.right * sheetOffset.x + Vector3.up * sheetOffset.y + t.forward * sheetOffset.z,
                Quaternion.LookRotation(t.forward) * Quaternion.Euler(-25f, 0f, Mathf.Sin(Time.time * 9f) * 6f));
        }

        public override bool ReceiveActorPunch(int index, Vector3 punch)
        {
            if (index != 0 || phase == Phase.Spent || move == Move.Fallen && phase == Phase.Active) return false;
            if (phase != Phase.Active) { SetLamp(false); Enter(Phase.Active); }
            move = Move.Fallen;
            moveTime = 0f;
            AudioManager.Instance?.PlaySFX("cat_punch");
            return true;
        }

        private void Arm(float pitch) { if (arm != null) arm.localRotation = Quaternion.Euler(pitch, 0f, 0f); }

        protected override void OnReset() => Sheet.gameObject.SetActive(false);
    }
}
