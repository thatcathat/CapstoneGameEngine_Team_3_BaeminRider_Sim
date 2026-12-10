using UnityEngine;

namespace DeliveryRider
{
    // Chickens bursting in, scurrying, pecking on the rider's head and scattering. Moves only their models.
    public sealed partial class ChaseFlockHazard
    {
        private const float AlarmSeconds = 1f, SquashSeconds = .28f;
        private IncidentFx fx;
        private FlockModel[] looks;
        private bool[] wasAttached;
        private bool wasChasing;
        private float chasedAt;
        private int lastFrame;

        private void PrepareVisual()
        {
            fx = IncidentFx.For(this);
            looks = new FlockModel[birds.Length];
            wasAttached = new bool[birds.Length];
            for (int i = 0; i < birds.Length; i++) looks[i] = new FlockModel(birds[i]);
        }

        private void ShowBirds()
        {
            if (fx == null || looks == null || rider == null || session.IsSettled) return;
            // After a pause in the visuals the old birds are forgotten instead of vanishing in a puff.
            bool fresh = Time.frameCount - lastFrame > 1;
            lastFrame = Time.frameCount;
            float now = Time.time;
            bool chasing = phase == Phase.Chasing;
            if (chasing && !wasChasing)
            {
                chasedAt = now;
                fx.Poof(transform.position, .9f, 1.1f);
            }
            wasChasing = chasing;

            bool lead = true;
            for (int i = 0; i < birds.Length; i++)
            {
                var bird = birds[i];
                var look = looks[i];
                bool visible = bird.gameObject.activeSelf, held = visible && attached[i];
                var at = bird.position;
                if (wasAttached[i] && !held && !fresh && !session.IsMapOpen) fx.ChickenGone(at + Vector3.up * .25f);
                if (visible && !look.shown)
                {
                    look.shownAt = now;
                    fx.LooseFeathers(at + Vector3.up * .6f, 5, 2.4f, IncidentFx.ChickenDown);
                }
                if (held && !wasAttached[i])
                {
                    look.shownAt = now;
                    fx.LooseFeathers(at + Vector3.up * .2f, 8, 2.6f, IncidentFx.ChickenDown);
                    fx.Star(at + Vector3.up * .2f, 1.25f);
                }
                look.shown = visible;
                wasAttached[i] = held;
                if (!visible) continue;

                float age = now - look.shownAt;
                if (held)
                {
                    float land = age < SquashSeconds ? Mathf.Sin(age / SquashSeconds * Mathf.PI) * .3f : 0f, beat = now * 9f + i * 2f;
                    float peck = Mathf.Max(0f, Mathf.Sin(now * 6f + i * 1.9f)) * 24f;
                    look.Pose(Vector3.up * (Mathf.Abs(Mathf.Sin(beat)) * .07f), peck, 0f, Mathf.Sin(beat) * 9f, new Vector3(1f + land * .6f, 1f - land, 1f + land * .6f));
                    if (fx.Chance(1.6f * Time.deltaTime)) fx.LooseFeathers(at + Vector3.up * .3f, 1, 1.3f, IncidentFx.ChickenDown);
                    continue;
                }
                if (lead)
                {
                    lead = false;
                    fx.ShowAlarm(at + Vector3.up * 1.35f, now - chasedAt, AlarmSeconds, .7f);
                }
                float run = now * 15f + i * 1.4f;
                look.Pose(Vector3.up * (Mathf.Abs(Mathf.Sin(run)) * .16f), 9.2f + Mathf.Sin(run * 2f) * 3.4f, 0f, Mathf.Sin(run) * 7.4f, Vector3.one * IncidentFx.Pop(age / .25f));
                if (IncidentFx.Due(ref look.nextDust, now, .09f) == 0 || !fx.Sees(at)) continue;
                fx.Footstep(at - bird.forward * .25f, .5f, 1, bird.forward * -1.2f);
                if (fx.Chance(.16f)) fx.LooseFeathers(at + Vector3.up * .5f, 1, 1.2f, IncidentFx.ChickenDown);
            }
        }
    }
}
