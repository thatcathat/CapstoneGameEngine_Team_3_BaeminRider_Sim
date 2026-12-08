using UnityEngine;

namespace DeliveryRider
{
    // List 97 "떨어진 스케이트보드" (pickup): a skateboard lying by the road. Running over it puts the rider on it: faster
    // for a while, with the board under their feet. A crash knocks the board away early. A new one turns up later.
    public sealed class SkateboardPickup : GroundEvent
    {
        [SerializeField] private Transform board;
        [Header("Test values")]
        [SerializeField, Min(0.1f)] private float pickupRadius = 0.9f;
        [SerializeField, Min(1f)] private float speedScale = 1.45f;
        [Tooltip("The list says 10 seconds.")]
        [SerializeField, Min(0.1f)] private float boostSeconds = 10f;
        [SerializeField, Min(1f)] private float respawnSeconds = 20f;
        [SerializeField] private Vector3 underFeet = new Vector3(0f, 0.06f, 0f);

        private enum Phase { Lying, Riding, Gone }
        private Phase phase;
        private float phaseAt;
        private Vector3 restPosition;
        private Quaternion restRotation;

        protected override void Begin()
        {
            if (board == null) return;
            restPosition = board.localPosition;
            restRotation = board.localRotation;
        }

        private void LateUpdate()
        {
            if (!Ready || board == null) return;
            if (phase == Phase.Lying) board.localRotation = restRotation * Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 2f) * 2f);
            if (phase != Phase.Riding) return;
            board.position = RiderFeet + underFeet;
            board.rotation = Quaternion.LookRotation(RiderHeading, Vector3.up);
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            switch (phase)
            {
                case Phase.Lying:
                    if (!CanStrike || !RiderNear(board != null ? board.position : transform.position, pickupRadius, 1.2f)) break;
                    if (rider.ReactionState != RiderReactionState.Normal) break;
                    rider.SetVarietySpeed(this, speedScale, boostSeconds);
                    Enter(Phase.Riding);
                    Sound("food_recover", transform.position);
                    Note("skateboard boost");
                    break;
                case Phase.Riding:
                    if (rider.IsRecovering) rider.ClearVarietySpeed(this);
                    if (!rider.HasVarietySpeed(this)) { if (board != null) board.gameObject.SetActive(false); Enter(Phase.Gone); }
                    break;
                case Phase.Gone:
                    if (Time.time - phaseAt < respawnSeconds || RiderNear(transform.position, pickupRadius + 3f, 3f)) break;
                    if (board != null)
                    {
                        board.localPosition = restPosition;
                        board.localRotation = restRotation;
                        board.gameObject.SetActive(true);
                    }
                    Enter(Phase.Lying);
                    break;
            }
        }

        private void Enter(Phase value) { phase = value; phaseAt = Time.time; }

        private void OnDisable() { if (rider != null && phase == Phase.Riding) rider.ClearVarietySpeed(this); }
    }
}
