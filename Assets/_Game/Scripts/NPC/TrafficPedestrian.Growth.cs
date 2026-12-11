using UnityEngine;

namespace DeliveryRider
{
    // Growth tree on walkers: 인간 볼링 (a punched walker's flight sets off cars and manholes it touches) and the
    // bulldozer's knock (thrown like a car hit, crowd fans included, never angered; with 도미노 the flight bowls over
    // other walkers and sets off a car or manhole it touches).
    public sealed partial class TrafficPedestrian : IChainCarrier
    {
        private int chainLinks;
        private Object chainLast;
        public int ChainLinksLeft => flying ? chainLinks : 0;
        public bool IsFlying => flying;
        public Vector3 FlightVelocity => flying ? flightVelocity : Vector3.zero;

        // A punch from a rider with 인간 볼링 lets this flight set things off.
        private void BeginChainFlight()
        {
            chainLinks = network.Session != null ? network.Session.Growth.HumanBowlingRank : 0;
            chainLast = null;
        }

        // While flying with links left and fast enough: whatever the body touches may go off. One link per flight;
        // what went off may give the rest back (a burst throwing this walker on).
        private void PassChainNearby()
        {
            if (chainLinks <= 0 || network.Session == null || flightVelocity.magnitude < network.Session.GrowthSettings.ChainMinimumSpeed) return;
            int onward = chainLinks - 1;
            chainLinks = 0;
            var feet = body.position;
            if (ChainLinks.PassCapsule(feet + Vector3.up * 0.35f, feet + Vector3.up * 1.5f, 0.45f, flightVelocity, onward, this, chainLast) == null)
                chainLinks = onward + 1;
        }

        public void ContinueChain(Vector3 velocity, int onward, Object from)
        {
            if (network == null || network.Session != null && (network.Session.IsPaused || network.Session.IsSettled)) return;
            if (flying && modelVisual != null && modelVisual.IsRagdollActive)
            {
                // A falling ragdoll carries the flight in its limbs (the owner body only follows them).
                modelVisual.ThrowRagdoll(velocity);
                flightVelocity = velocity;
                hitAt = Time.time;
                floorAt = float.NegativeInfinity;
            }
            else Launch(velocity, chainDepth, playerFlight);
            chainLinks = onward;
            chainLast = from;
        }

        // 불도저: thrown like a car hit (fans fall too) and not angered (spec 12/10). Without 도미노 the flight passes
        // nothing on; with it, it bowls over walkers and carries one link for a car or manhole.
        public bool TryBulldozerKnock(Vector3 velocity, bool domino)
        {
            if (!CanReact || network.Session != null && network.Session.IsMapOpen) return false;
            Launch(velocity, domino ? 0 : chainLimit, false, vehicleHit: true);
            chainLinks = domino ? 1 : 0;
            chainLast = null;
            // Not angered, but still the rider's hit: an officer thrown by the bulldozer raises the wanted stars, and an
            // ordinary walker is a misdeed (신고 출동).
            PoliceHit(true);
            return true;
        }
    }
}
