using UnityEngine;

namespace DeliveryRider
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed partial class BananaPeelHazard : MonoBehaviour, IPlacedHazard
    {
        public const string Type = "banana";
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.6f;
        [SerializeField, Range(0f, 1f)] private float horizontalSpeedRetention = 0.6f;
        private DeliverySession session;
        private RiderMotor rider;
        private CapsuleCollider playerShape;
        private BoxCollider volume;
        private HazardSlot slot;
        private bool contactConsumed;
        private SimulationUpdateGate simulation;

        public void Place(DeliverySession owner, RoadNetwork ground, HazardCandidate spot)
        {
            session = owner;
            var centre = ground.OnGround(spot.position, 0f);
            var across = ground.OnGround(centre + Vector3.right * 0.25f, 0f)
                - ground.OnGround(centre - Vector3.right * 0.25f, 0f);
            var along = ground.OnGround(centre + Vector3.forward * 0.25f, 0f)
                - ground.OnGround(centre - Vector3.forward * 0.25f, 0f);
            var normal = Vector3.Cross(along, across).normalized;
            var forward = Vector3.ProjectOnPlane(spot.rotation * Vector3.forward, normal);
            transform.SetPositionAndRotation(centre, Quaternion.LookRotation(forward, normal));
        }

        private void Awake()
        {
            volume = GetComponent<BoxCollider>();
            volume.isTrigger = true;
            slot = GetComponent<HazardSlot>();
            if (session == null || session.Player == null) { enabled = false; return; }
            rider = session.Player.GetComponent<RiderMotor>();
            playerShape = session.Player.GetComponent<CapsuleCollider>();
            if (rider == null || playerShape == null) { enabled = false; return; }
            fx = IncidentFx.For(this);
        }

        private void FixedUpdate()
        {
            if (contactConsumed || session.IsPaused || session.IsSettled) return;
            if (!simulation.IsNear(session, transform.position)) return;
            bool touching = Physics.ComputePenetration(volume, transform.position, transform.rotation,
                playerShape, playerShape.transform.position, playerShape.transform.rotation, out _, out _);
            if (!touching || session.IsMapOpen || !rider.IsGroundedForHazards || slot != null && !slot.StrikeAllowed) return;
            // A grounded step consumes the peel, even when accident protection rejects the hit.
            contactConsumed = true;
            var slideVelocity = Vector3.ProjectOnPlane(rider.Velocity, Vector3.up) * horizontalSpeedRetention;
            if (rider.TryHazardCrash(this, slideVelocity, recoverySeconds))
                AudioManager.Instance?.PlaySFX("banana_slip");
            if (fx != null) fx.SlipPeel(transform, slideVelocity);
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
