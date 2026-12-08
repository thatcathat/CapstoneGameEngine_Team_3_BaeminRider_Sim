using UnityEngine;

namespace DeliveryRider
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class DeliveryResident : MonoBehaviour, IPunchable, IVehicleHittable
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private float recoveryRadius = 12f;
        [Tooltip("Hit by the rider without a delivery, the recipient chases them and punches back (NpcAnger on the same object).")]
        [SerializeField] private NpcAnger anger;
        [Header("Punch reaction (test values)")]
        [SerializeField, Min(0f)] private float deliveredLaunchSpeed = 14f;
        [SerializeField, Min(0f)] private float deliveredLaunchLift = 9f;
        [SerializeField, Min(0.1f)] private float flightSeconds = 3f;
        [SerializeField, Min(0f)] private float shoveSpeed = 2.5f;
        [Header("Anger (test values)")]
        [Tooltip("Rider speed needed to anger the recipient by running into them (same as a walker's knock).")]
        [SerializeField, Min(0f)] private float knockMinimumSpeed = 4f;
        [Tooltip("An angry recipient gives up this far from the door.")]
        [SerializeField, Min(1f)] private float angerLeash = 20f;
        [SerializeField, Min(0.1f)] private float walkHomeSpeed = 1.6f;
        [Tooltip("Extra time for walking back to the door before snapping there.")]
        [SerializeField, Min(0f)] private float walkHomeSlack = 4f;
        private Rigidbody body;
        private Vector3 home;
        private Quaternion facing;
        private float flyingUntil = float.NegativeInfinity, walkGiveUpAt;
        private bool flying, walkingHome;

        public NpcAnger Anger => anger;
        public void SetAnger(NpcAnger component) => anger = component;

        private void Awake() { body = GetComponent<Rigidbody>(); home = transform.position; facing = transform.rotation; }

        private void Start()
        {
            if (anger != null && session != null && session.Player != null)
                anger.Setup(NpcAnger.Kind.Recipient, session.Player.GetComponent<RiderMotor>(), session, body);
        }

        private void OnEnable() { if (anger != null) anger.Calmed += OnCalmed; }
        private void OnDisable() { if (anger != null) anger.Calmed -= OnCalmed; }

        private void FixedUpdate()
        {
            // A delivered (or car-thrown) recipient may leave the recovery radius until the flight ends.
            if (flying)
            {
                if (Time.time < flyingUntil) return;
                flying = false;
                // Thrown by a car while angry: up again and on with the chase, its time limit still running.
                if (anger != null && anger.IsAngry) anger.BeginChase();
                else ReturnHome();
                return;
            }
            if (body.position.y < -3f) { if (anger != null) anger.CalmQuietly(); ReturnHome(); return; }
            if (anger != null && anger.IsChasing)
            {
                if (Flat(body.position - home).magnitude > angerLeash) anger.Calm();
                else anger.Tick();
                return;
            }
            if (walkingHome) { WalkHome(); return; }
            if (Vector3.Distance(body.position, home) > recoveryRadius) ReturnHome();
        }

        private static Vector3 Flat(Vector3 value) => Vector3.ProjectOnPlane(value, Vector3.up);

        // A punch with the food completes delivery, angry or not; other hits roll the recipient's anger chance.
        public bool ReceivePunch(Vector3 direction)
        {
            var horizontal = Flat(direction).normalized;
            if (session != null && session.TryDeliver(this))
            {
                if (anger != null) anger.CalmQuietly();
                walkingHome = false;
                flying = true;
                flyingUntil = Time.time + flightSeconds;
                body.linearVelocity = horizontal * deliveredLaunchSpeed + Vector3.up * deliveredLaunchLift;
                body.angularVelocity = Random.onUnitSphere * 8f;
                return true;
            }
            if (flying) return false;
            body.AddForce(horizontal * shoveSpeed, ForceMode.VelocityChange);
            Enrage();
            return false;
        }

        // Running into the recipient angers them like a walker; never a delivery.
        public void TryBodyKnock(Vector3 riderVelocity)
        {
            var horizontal = Flat(riderVelocity);
            if (flying || horizontal.magnitude < knockMinimumSpeed || anger == null || !anger.CanProvoke) return;
            if (session != null && (session.IsPaused || session.IsSettled)) return;
            body.AddForce(horizontal.normalized * shoveSpeed, ForceMode.VelocityChange);
            Enrage();
        }

        // Only pushed, not thrown: the chase starts at once.
        private void Enrage()
        {
            if (anger == null || session != null && (session.IsPaused || session.IsSettled)) return;
            if (!anger.Provoke(false)) return;
            walkingHome = false;
            anger.BeginChase();
        }

        public bool TryVehicleHit(Vector3 velocity)
        {
            if (flying || session != null && (session.IsPaused || session.IsSettled)) return false;
            if (anger != null) anger.Interrupt();
            walkingHome = false;
            flying = true;
            flyingUntil = Time.time + flightSeconds;
            body.linearVelocity = velocity;
            return true;
        }

        private void OnCalmed()
        {
            if (flying) return;
            walkingHome = true;
            walkGiveUpAt = Time.time + Flat(home - body.position).magnitude / walkHomeSpeed + walkHomeSlack;
        }

        // Back to the door on foot; a block or a long way ends in a snap, so the recipient is always reachable.
        private void WalkHome()
        {
            var toward = Flat(home - body.position);
            if (toward.sqrMagnitude <= 0.09f || Time.time >= walkGiveUpAt) { ReturnHome(); return; }
            var direction = toward.normalized;
            var current = Flat(body.linearVelocity);
            body.AddForce(Vector3.ClampMagnitude((direction * walkHomeSpeed - current) / Time.fixedDeltaTime, 20f), ForceMode.Acceleration);
            body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(direction), 1f - Mathf.Exp(-10f * Time.fixedDeltaTime)));
        }

        // Generated calls reuse one recipient and move it to the chosen door.
        public void AssignHome(Vector3 position, Quaternion rotation)
        {
            home = position;
            facing = rotation;
            if (anger != null) anger.CalmQuietly();
            ReturnHome();
        }

        public void ReturnHome()
        {
            flying = false;
            walkingHome = false;
            body.position = home;
            body.rotation = facing;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
    }
}
