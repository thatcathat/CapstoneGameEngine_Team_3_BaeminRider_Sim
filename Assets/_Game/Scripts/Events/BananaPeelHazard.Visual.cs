using UnityEngine;

namespace DeliveryRider
{
    // A small glint now and then, so the peel is noticed in time.
    public sealed partial class BananaPeelHazard
    {
        private IncidentFx fx;
        private float nextGlint;

        private void LateUpdate()
        {
            if (fx == null || session.IsSettled || !simulation.IsNear(session, transform.position)) return;
            if (IncidentFx.Due(ref nextGlint, Time.time, .75f) > 0) fx.PeelGlint(transform.position);
        }
    }
}
