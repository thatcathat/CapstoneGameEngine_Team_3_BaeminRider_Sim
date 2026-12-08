using UnityEngine;

namespace DeliveryRider
{
    // List 79 "젖은 시멘트" (avoid): freshly poured cement between cones. Wading through it is very slow and leaves
    // footprints, and the rider carries heavy cement shoes for a moment after stepping out. Going around costs nothing.
    public sealed class WetCement : GroundEvent
    {
        [Tooltip("Each child is one footprint, reused in turn.")]
        [SerializeField] private Transform footprints;
        [Header("Test values")]
        [SerializeField] private Vector3 slabCenter = new Vector3(0f, 0.3f, 0f);
        [SerializeField] private Vector3 slabSize = new Vector3(3.0f, 0.6f, 2.6f);
        [SerializeField, Range(0f, 1f)] private float wadeSpeedScale = 0.3f;
        [SerializeField, Range(0f, 1f)] private float shoeSpeedScale = 0.7f;
        [SerializeField, Min(0.1f)] private float shoeSeconds = 2.2f;
        [SerializeField, Min(0.1f)] private float footprintSpacing = 0.55f;
        [SerializeField, Min(0f)] private float footprintLift = 0.06f;

        private bool inside;
        private int nextPrint;
        private Vector3 lastPrint;

        protected override void Begin()
        {
            if (footprints == null) return;
            for (int i = 0; i < footprints.childCount; i++) footprints.GetChild(i).gameObject.SetActive(false);
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            bool now = RiderIn(slabCenter, slabSize) && rider.ReactionState == RiderReactionState.Normal && rider.IsGroundedForHazards;
            if (now)
            {
                if (!inside)
                {
                    if (!CanStrike) return;
                    // Counts as a hit for the chain and the accident counters; the slowdown applies either way.
                    rider.TryVarietyHit(this);
                    lastPrint = RiderFeet;
                    Sound("melon_roll", RiderFeet);
                    Note("wading in cement");
                }
                rider.SetVarietySpeed(this, wadeSpeedScale, 0.2f);
                if (Flat(RiderFeet - lastPrint).magnitude >= footprintSpacing) Print();
            }
            else if (inside) rider.SetVarietySpeed(this, shoeSpeedScale, shoeSeconds);
            inside = now;
        }

        private void Print()
        {
            lastPrint = RiderFeet;
            if (footprints == null || footprints.childCount == 0) return;
            var print = footprints.GetChild(nextPrint++ % footprints.childCount);
            print.gameObject.SetActive(true);
            print.position = new Vector3(lastPrint.x, transform.position.y + footprintLift, lastPrint.z);
            print.rotation = Quaternion.LookRotation(RiderHeading, Vector3.up) * Quaternion.Euler(0f, nextPrint % 2 == 0 ? 8f : -8f, 0f);
        }
    }
}
