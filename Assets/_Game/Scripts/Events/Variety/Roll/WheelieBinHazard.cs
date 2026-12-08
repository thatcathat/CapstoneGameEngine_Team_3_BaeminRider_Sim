using UnityEngine;

namespace DeliveryRider
{
    // 18 Wheelie bin: a bin on wheels careers across the road. Hit, the rider ends up stuffed inside it and rolls on
    // with it, slowed, until it tips over and pops them out. Mash (Space / F / click, via the Fall pack's MashEscape)
    // to burst out sooner. A rider already flying is just knocked on (chain). Dodge it.
    public sealed class WheelieBinHazard : RollActorHazard
    {
        private enum Move { Roll, Trapped, Tipped }
        [Header("Wheelie bin (test values)")]
        [SerializeField] private Transform lid;
        [SerializeField, Min(0.05f)] private float radius = 0.45f;
        [SerializeField, Min(0.1f)] private float height = 1.15f;
        [SerializeField, Min(0f)] private float startOutside = 2f;
        [SerializeField, Min(0f)] private float rollPastKerb = 6f;
        [SerializeField, Min(0.1f)] private float speed = 7f;
        [SerializeField, Min(0.1f)] private float trapSeconds = 3f;
        [SerializeField, Min(0f)] private float secondsPerPress = 0.35f;
        [SerializeField, Range(0f, 1.5f)] private float trapSpeedScale = 0.75f;
        [SerializeField, Min(0f)] private float popPush = 4f;
        [SerializeField, Min(0f)] private float popUp = 6f;
        [SerializeField, Min(0f)] private float knockPush = 6f;
        [SerializeField, Min(0f)] private float knockUp = 3f;
        [SerializeField, Min(0.1f)] private float knockRecovery = 0.8f;
        private Move move;
        private MashEscape mash;
        private Vector3 position, direction;
        private float travelled, length, moveTime;
        private bool hit;

        protected override bool ShouldStart()
        {
            var r = RoadCoords(rider.transform.position);
            return Mathf.Abs(r.x) < triggerRadius && Mathf.Abs(r.y) < spot.halfWidth + 3f;
        }

        protected override void Warn()
        {
            Crossing(startOutside, rollPastKerb, out position, out direction, out length);
            travelled = 0f;
            hit = false;
            Show(0, true);
            Pose(0f);
            Sound("melon_roll", position);
        }

        protected override void WarnStep(float dt) => Pose(Mathf.Sin(elapsed * 30f) * 4f);

        protected override void Begin() => Set(Move.Roll);

        protected override bool Step(float dt)
        {
            moveTime += dt;
            switch (move)
            {
                case Move.Roll:
                    var from = position;
                    travelled += speed * dt;
                    position = OnGround(position + direction * (speed * dt), 0.05f);
                    Pose(Mathf.Sin(moveTime * 14f) * 6f);
                    if (!hit && Touches(from, position, radius, height)) Trap();
                    return move != Move.Roll || travelled < length;
                case Move.Trapped:
                    var feet = Feet;
                    position = OnGround(feet, 0.05f);
                    actors[0].SetPositionAndRotation(position, Quaternion.LookRotation(direction) * Quaternion.Euler(-12f, 0f, Mathf.Sin(moveTime * 18f) * 8f));
                    if (lid != null) lid.localRotation = Quaternion.Euler(-60f - Mathf.Sin(moveTime * 25f) * 25f, 0f, 0f);
                    if (mash == null || !mash.IsHeld(this) || !rider.IsRollDragged(this)) PopOut();
                    return true;
                default:
                    actors[0].rotation = Quaternion.Slerp(actors[0].rotation, Quaternion.LookRotation(direction) * Quaternion.Euler(85f, 0f, 0f), 10f * dt);
                    return moveTime < 1.2f;
            }
        }

        private void Trap()
        {
            hit = true;
            mash = MashEscape.On(rider);
            // A rider still shielded after an accident is not trapped; one already flying is knocked on below (chain).
            if (mash != null && rider.ReactionState == RiderReactionState.Normal && !rider.IsMonkeyCarried && rider.TryVarietyHit(this)
                && rider.RollDrag(this, direction, trapSeconds) && mash.Hold(this, trapSeconds, secondsPerPress, trapSpeedScale))
            {
                Trace("trapped");
                Set(Move.Trapped);
                AudioManager.Instance?.PlaySFX("monkey_grab");
                return;
            }
            rider.EndMonkeyCarry(this);
            if (Crash(this, direction * knockPush + Vector3.up * knockUp, knockRecovery)) AudioManager.Instance?.PlaySFX("tire_hit");
        }

        // Tips over and pops the rider out with a hop (no second accident).
        private void PopOut()
        {
            rider.EndMonkeyCarry(this);
            if (mash != null) mash.Release(this);
            rider.ClearVarietySpeed(this);
            rider.RollBounce(this, direction * popPush + Vector3.up * popUp);
            if (lid != null) lid.localRotation = Quaternion.Euler(-100f, 0f, 0f);
            Set(Move.Tipped);
            Trace("pop out");
            AudioManager.Instance?.PlaySFX("cargo_hit");
        }

        protected override void Release()
        {
            base.Release();
            if (mash != null) mash.Release(this);
        }

        private void Pose(float wobble)
            => actors[0].SetPositionAndRotation(position, Quaternion.LookRotation(direction) * Quaternion.Euler(-15f, 0f, wobble));

        protected override void OnReset() { if (lid != null) lid.localRotation = Quaternion.identity; }

        private void Set(Move value) { move = value; moveTime = 0f; }
    }
}
