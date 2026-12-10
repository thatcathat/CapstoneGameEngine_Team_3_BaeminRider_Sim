using UnityEngine;

namespace DeliveryRider
{
    // How the monkey's phases look. Reads the phase and moves only the model; the hazard itself decides everything.
    public sealed partial class MonkeyHazard
    {
        private IncidentFx fx;
        private Footfalls footfalls;
        private Phase shown;
        private float jumpedAt = -9f, nextGust, shownTurn;

        private void LateUpdate()
        {
            FollowRider();
            ShowPhase();
        }

        private void ShowPhase()
        {
            if (fx == null || session.IsSettled) return;
            float now = Time.time;
            var feet = transform.position;
            if (shown != phase)
            {
                if (phase == Phase.Jumping)
                {
                    jumpedAt = now;
                    fx.DustBurst(jumpStart, 10, .95f);
                    fx.Ring(jumpStart, 1.5f, .28f);
                }
                else if (phase == Phase.Carrying)
                {
                    shownTurn = turnAt;
                    fx.Impact(riderShape != null ? riderShape.bounds.center : rider.transform.position, 2.5f, feet);
                }
                shown = phase;
            }

            var size = Vector3.one;
            var turn = Quaternion.identity;
            if (phase == Phase.Jumping || phase == Phase.Carrying) fx.ShowAlarm(feet + Vector3.up * 2f, now - jumpedAt, .55f, .85f);
            if (phase == Phase.Jumping)
            {
                float t = Mathf.Clamp01(elapsed / jumpSeconds), stretch = Mathf.Sin(t * Mathf.PI) * .16f;
                size = new Vector3(1f - stretch * .5f, 1f + stretch, 1f - stretch * .5f);
                turn = Quaternion.Euler(Mathf.Lerp(-14f, 29f, t), 0f, 0f);
                for (int i = IncidentFx.Due(ref nextGust, now, .025f); i > 0; i--) fx.Gust(feet, heading, 1.3f, .5f, 4f, .75f);
            }
            else if (phase == Phase.Carrying)
            {
                var forward = Flat(transform.forward).normalized;
                turn = Quaternion.Euler(0f, 0f, Mathf.Sin(now * 11f) * 4f);
                for (int i = IncidentFx.Due(ref nextGust, now, .07f); i > 0; i--) fx.Gust(feet, forward, 1.6f, .6f, 4f, .47f);
                if (shownTurn != turnAt)
                {
                    shownTurn = turnAt;
                    fx.DustBurst(feet + forward * .3f, 5, .7f);
                }
                for (int foot = 0; foot < 2; foot++)
                    if (footfalls.Landed(foot, feet.y, .5f, out var ground)) fx.Footstep(ground, .75f, 2, -forward);
            }
            model.localScale = size;
            model.localRotation = turn;
        }

        // The model is switched off the moment it lets go, so a cloud covers the spot.
        private void ShowVanish(Vector3 feet)
        {
            if (fx == null || session.IsSettled) return;
            fx.Poof(feet, 1.5f, 1.05f);
            fx.Ring(feet, 2.6f, .35f);
        }
    }
}
