using UnityEngine;

namespace DeliveryRider
{
    // How the dog's phases look. Reads the phase and moves only the model; the hazard itself decides everything.
    public sealed partial class DogHazard
    {
        private const float BarkEvery = .3f;
        private const int Barks = 3;
        private IncidentFx fx;
        private Phase shown;
        private float shownAt, nextTrail, nextGust;
        private int barked;

        private void ShowPhase()
        {
            if (fx == null || session.IsSettled) return;
            float now = Time.time;
            if (shown != phase)
            {
                if (phase == Phase.Charge)
                {
                    fx.DustBurst(transform.position, 12, 1.15f);
                    fx.Ring(transform.position, 1.8f, .3f);
                }
                else if (phase == Phase.Carry) fx.Impact(Ahead(.6f, .9f), 2.7f, transform.position);
                shown = phase;
                shownAt = now;
                barked = 0;
            }

            float age = now - shownAt, lift = 0f, pitch = 0f;
            var size = Vector3.one;
            switch (phase)
            {
                case Phase.Bark:
                    fx.ShowAlarm(transform.position + Vector3.up * (height + .7f), age, warningSeconds, .85f);
                    if (barked < Barks && age >= barked * BarkEvery)
                    {
                        barked++;
                        fx.Bark((head != null ? head.position : Ahead(0f, height)) + transform.forward * .4f, transform.forward, transform.position);
                    }
                    float beat = Mathf.Repeat(age, BarkEvery) / BarkEvery;
                    lift = Mathf.Sin(beat * Mathf.PI) * .17f;
                    pitch = Mathf.Sin(beat * Mathf.PI) * -15f;
                    size = new Vector3(1f + .06f * (1f - beat), 1f - .08f * (1f - beat), 1f + .06f * (1f - beat));
                    break;
                case Phase.Charge:
                case Phase.Carry:
                    for (int i = IncidentFx.Due(ref nextTrail, now, .035f); i > 0; i--) fx.Footstep(Ahead(-.5f, 0f), .95f, 1, heading * 1.5f);
                    for (int i = IncidentFx.Due(ref nextGust, now, .03f); i > 0; i--) fx.Gust(transform.position, heading, .9f, .7f, 7f, .6f);
                    lift = Mathf.Abs(Mathf.Sin(now * 13f)) * .1f;
                    pitch = 5.7f + Mathf.Sin(now * 26f) * 5.2f;
                    break;
                case Phase.Dizzy:
                    float share = IncidentFx.Pop(age / .25f) * Mathf.Clamp01((dizzySeconds - age) / .2f);
                    fx.ShowDizzy((head != null ? head.position : Ahead(0f, height)) + Vector3.up * .38f, share, .48f, .34f);
                    break;
                case Phase.Retreat:
                    if (IncidentFx.Due(ref nextTrail, now, .2f) > 0) fx.Footstep(Ahead(-.4f, 0f), .55f, 1);
                    break;
            }
            model.transform.localPosition = Vector3.up * lift;
            model.transform.localScale = size * height;
            if (phase != Phase.Dizzy) model.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        private Vector3 Ahead(float forward, float up) => transform.position + transform.forward * forward + Vector3.up * up;

        private void ShowRelease()
        {
            if (fx == null || session.IsSettled) return;
            fx.Impact(Ahead(.7f, .8f), 2.2f, transform.position);
            fx.DustBurst(Ahead(.5f, 0f), 10, 1.1f);
        }
    }
}
