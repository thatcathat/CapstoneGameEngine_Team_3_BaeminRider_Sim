using UnityEngine;

namespace DeliveryRider
{
    // 25 Boar: paws the ground, then charges in a straight line at where the rider was. If it misses it stops and
    // aims again, or rams a wall and sits stunned under spinning stars, when one punch sends it flying for good.
    // A hit gores the rider high along the charge. Bait it into a wall. Placed on sidewalk and alley-edge spots.
    public sealed class BoarHazard : RollActorHazard
    {
        private enum Move { Paw, Charge, Stunned, Flying }
        [Header("Boar (test values)")]
        [SerializeField] private Transform stars;
        [SerializeField, Min(0.1f)] private float pawSeconds = 0.8f;
        [SerializeField, Min(0.1f)] private float chargeSpeed = 13f;
        [SerializeField, Min(1f)] private float chargeDistance = 16f;
        [SerializeField, Min(0.1f)] private float stunSeconds = 2.5f;
        [SerializeField, Min(1)] private int maxCharges = 3;
        [SerializeField, Min(0.1f)] private float radius = 0.45f;
        [SerializeField, Min(0.1f)] private float height = 0.95f;
        [SerializeField, Min(0f)] private float hitPush = 9f;
        [SerializeField, Min(0f)] private float hitUp = 10f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 1.2f;
        [SerializeField, Min(0f)] private float punchFlight = 9f;
        [SerializeField, Min(0f)] private float punchLift = 7f;
        private readonly RaycastHit[] probe = new RaycastHit[16];
        private Move move;
        private Vector3 position, direction, flight;
        private float moveTime, charged;
        private int charges;
        private bool hitThisCharge;

        protected override bool ShouldStart() => RiderNear(actors[0].position, triggerRadius);

        protected override void Warn()
        {
            position = actors[0].position;
            direction = Toward(position, rider.transform.position, Flat(actors[0].forward).normalized);
            charges = 0;
            if (stars != null) stars.gameObject.SetActive(false);
            Sound("cat_warning", position);
        }

        protected override void WarnStep(float dt) => Paw();

        protected override void Begin() => StartCharge();

        protected override bool Step(float dt)
        {
            moveTime += dt;
            switch (move)
            {
                case Move.Paw:
                    Paw();
                    if (moveTime >= pawSeconds) StartCharge();
                    return true;
                case Move.Charge:
                    return Charge(dt);
                case Move.Stunned:
                    if (stars != null) stars.Rotate(Vector3.up, 360f * dt, Space.World);
                    actors[0].rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(0f, 0f, Mathf.Sin(moveTime * 9f) * 8f);
                    if (moveTime < stunSeconds) return true;
                    if (stars != null) stars.gameObject.SetActive(false);
                    if (charges >= maxCharges) return false;
                    Set(Move.Paw);
                    return true;
                default:
                    flight += Physics.gravity * dt;
                    position += flight * dt;
                    actors[0].SetPositionAndRotation(position, actors[0].rotation * Quaternion.Euler(720f * dt, 0f, 0f));
                    if (moveTime < 1.4f) return true;
                    Show(0, false);
                    return false;
            }
        }

        // Turns to face the rider and scrapes the ground.
        private void Paw()
        {
            direction = Toward(position, rider.transform.position, direction);
            actors[0].SetPositionAndRotation(position + Vector3.up * (Mathf.Abs(Mathf.Sin(Time.time * 18f)) * 0.08f), Quaternion.LookRotation(direction));
        }

        private void StartCharge()
        {
            direction = Toward(position, rider.transform.position, direction);
            charged = 0f;
            hitThisCharge = false;
            charges++;
            Set(Move.Charge);
            Sound("muscleman_step", position);
        }

        private bool Charge(float dt)
        {
            float step = chargeSpeed * dt;
            if (HitsWall(step)) { Set(Move.Stunned); if (stars != null) stars.gameObject.SetActive(true); Sound("cargo_hit", position); return true; }
            var from = position;
            position = OnGround(position + direction * step, 0.05f);
            charged += step;
            actors[0].SetPositionAndRotation(position, Quaternion.LookRotation(direction) * Quaternion.Euler(Mathf.Sin(moveTime * 30f) * 4f, 0f, 0f));
            KnockWalkers(position + Vector3.up * 0.5f, radius + 0.3f, direction * chargeSpeed + Vector3.up * 5f);
            if (!hitThisCharge && Touches(from, position, radius, height))
            {
                hitThisCharge = true;
                if (Crash(this, direction * hitPush + Vector3.up * hitUp, recoverySeconds)) AudioManager.Instance?.PlaySFX("muscleman_hit");
            }
            if (charged < chargeDistance) return true;
            if (charges >= maxCharges) return false;
            Set(Move.Paw);
            return true;
        }

        // A solid, non-floor surface ahead (not the rider, walkers or the boar itself) stops the charge.
        private bool HitsWall(float step)
        {
            int count = Physics.SphereCastNonAlloc(position + Vector3.up * 0.55f, 0.4f, direction, probe, step + 0.3f,
                HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var c = probe[i].collider;
                if (c.transform.IsChildOf(transform) || c.transform.IsChildOf(rider.transform) || c.attachedRigidbody != null) continue;
                if (probe[i].normal.y > 0.6f || probe[i].distance <= 0f) continue;
                return true;
            }
            return false;
        }

        public override bool ReceiveActorPunch(int index, Vector3 punch)
        {
            if (phase != Phase.Active || move != Move.Stunned) return false;
            flight = Flat(punch).normalized * punchFlight + Vector3.up * punchLift;
            if (stars != null) stars.gameObject.SetActive(false);
            Set(Move.Flying);
            AudioManager.Instance?.PlaySFX("cat_punch");
            return true;
        }

        private void Set(Move value) { move = value; moveTime = 0f; }

        protected override void OnReset() { if (stars != null) stars.gameObject.SetActive(false); }
    }
}
