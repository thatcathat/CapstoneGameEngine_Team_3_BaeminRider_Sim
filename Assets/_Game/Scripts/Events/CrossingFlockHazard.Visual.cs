using UnityEngine;

namespace DeliveryRider
{
    // Waddling ducks that panic when the rider comes close. Moves only their models.
    public sealed partial class CrossingFlockHazard
    {
        private const float NoticeDistance = 7f, PanicDistance = 2.6f, PanicSeconds = 1.3f, AlarmSeconds = .8f;
        private IncidentFx fx;
        private FlockModel[] models;
        private float hitAt = -10f, noticedAt = -1f;
        private int lastFrame;

        private void PrepareVisual()
        {
            fx = IncidentFx.For(this);
            models = new FlockModel[birds.Length];
            for (int i = 0; i < birds.Length; i++) models[i] = new FlockModel(birds[i]);
        }

        private void LateUpdate()
        {
            if (fx == null || models == null || session.IsSettled) return;
            // After a pause in the visuals the old birds are forgotten instead of vanishing in a puff.
            bool fresh = Time.frameCount - lastFrame > 1;
            lastFrame = Time.frameCount;
            if (phase != Phase.Crossing) noticedAt = -1f;

            float now = Time.time, dt = Time.deltaTime;
            var player = rider.transform.position;
            bool lead = true;
            for (int i = 0; i < birds.Length; i++)
            {
                var bird = birds[i];
                var model = models[i];
                bool visible = bird.gameObject.activeSelf;
                if (visible != model.shown)
                {
                    model.shown = visible;
                    if (visible)
                    {
                        model.shownAt = now;
                        model.flap = 0f;
                    }
                    if (!fresh && !session.IsMapOpen && fx.Sees(bird.position)) fx.Footstep(bird.position, .6f, 3);
                }
                if (!visible) continue;

                var at = bird.position;
                float gap = Vector3.ProjectOnPlane(at - player, Vector3.up).magnitude;
                if (lead)
                {
                    lead = false;
                    if (noticedAt < 0f && gap < NoticeDistance) noticedAt = now;
                    if (noticedAt >= 0f) fx.ShowAlarm(at + Vector3.up * 1.15f, now - noticedAt, AlarmSeconds, .62f);
                }
                bool panic = gap < PanicDistance && !rider.IsRecovering || now - hitAt < PanicSeconds;
                model.flap = Mathf.Lerp(model.flap, panic ? 1f : 0f, 1f - Mathf.Exp(-10f * dt));
                float walk = now * 13f + i * .9f, sway = Mathf.Sin(walk);
                float lift = Mathf.Abs(sway) * .035f + model.flap * Mathf.Abs(Mathf.Sin(now * 11f + i * 1.7f)) * .34f;
                model.Pose(Vector3.up * lift, -14f * model.flap, sway * 5.7f, sway * 7.4f, Vector3.one * IncidentFx.Pop((now - model.shownAt) / .25f));

                int step = Mathf.FloorToInt(walk / Mathf.PI);
                if (step == model.step) continue;
                model.step = step;
                if (!fx.Sees(at)) continue;
                if ((step & 1) == 0 && jumpHeight <= 0f) fx.Footstep(at - bird.forward * .1f, .34f, 1);
                if (model.flap > .5f && fx.Chance(.25f)) fx.LooseFeathers(at + Vector3.up * .5f, 1, 1.4f, IncidentFx.DuckDown);
            }
        }

        private void ShowHit(Transform bird)
        {
            if (fx == null) return;
            hitAt = Time.time;
            var player = rider.transform.position;
            fx.Impact(player + Vector3.down * .25f, 2.4f, player + Vector3.down);
            fx.LooseFeathers(bird.position + Vector3.up * .5f, 20, 3.2f, IncidentFx.DuckDown);
        }
    }
}
