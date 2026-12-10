using UnityEngine;

namespace DeliveryRider
{
    // The wind behind the flyers: the stand rattles, scraps fly and the sheet slaps. Reads the gust and moves only the stand.
    public sealed partial class FlyerHazard
    {
        private const float BlowSeconds = 2f;
        private IncidentFx fx;
        private Vector3 standPlace;
        private Quaternion standTurn;
        private float gustAt, nextWind, nextScrap;
        private bool shownActive, blowing, slapped;

        private void LateUpdate()
        {
            if (fx == null || stand == null || session.IsSettled) return;
            float now = Time.time;
            Vector3 wind = transform.right, along = transform.forward;
            if (shownActive != active)
            {
                shownActive = active;
                if (active)
                {
                    if (!blowing)
                    {
                        standPlace = stand.localPosition;
                        standTurn = stand.localRotation;
                    }
                    blowing = true;
                    slapped = false;
                    gustAt = now;
                    fx.DustBurst(stand.position - wind * .5f, 7, .7f);
                }
            }
            if (gustHit && !slapped)
            {
                slapped = true;
                fx.FlyerSlap(session.Player.position + Vector3.up * .55f + session.Player.forward * .35f, wind);
            }
            if (!blowing) return;

            float age = now - gustAt;
            blowing = age < BlowSeconds;
            float blow = IncidentFx.Smooth(0f, .25f, age) * (1f - IncidentFx.Smooth(1.4f, BlowSeconds, age));
            // blow is 0 on the last pass, which leaves the stand exactly where it was placed.
            stand.localPosition = standPlace + Vector3.right * (Mathf.Sin(now * 27f) * .025f * blow);
            stand.localRotation = Quaternion.Euler(Mathf.Sin(now * 34f) * 2.9f * blow, 0f, -(5.7f + Mathf.Sin(now * 21f) * 2.9f) * blow) * standTurn;
            if (blow > .1f)
                for (int i = IncidentFx.Due(ref nextWind, now, .022f); i > 0; i--) fx.FlyerWind(stand.position, wind, along);
            if (age > .45f && age < .9f)
                for (int i = IncidentFx.Due(ref nextScrap, now, .045f); i > 0; i--) fx.FlyerScrap(stand.position, wind, along);
        }
    }
}
