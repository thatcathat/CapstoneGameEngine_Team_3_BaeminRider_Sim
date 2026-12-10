using UnityEngine;

namespace DeliveryRider
{
    // How the dinosaur's run looks. Reads the phase and positions; the event itself decides everything.
    public sealed partial class DinosaurEvent
    {
        // Effects were drawn for a dinosaur this tall.
        private const float DrawnHeight = 8f, RoarDistance = 34f, RoarSeconds = .7f;
        private IncidentFx fx;
        private DinosaurModelVisual shownModel;
        private Footfalls footfalls;
        private Phase shown;
        private float roaredAt, nextRoarLine, nextTrail, nextShake;

        private void LateUpdate()
        {
            if (fx == null || model == null || session.IsSettled) return;
            float now = Time.time;
            if (shownModel != model)
            {
                shownModel = model;
                footfalls = new Footfalls(model.transform, "LegLFoot", "LegRFoot");
                shown = phase;
                roaredAt = -1f;
            }
            float scale = settings.Height / DrawnHeight;
            Vector3 feet = model.transform.position, forward = model.transform.forward;
            if (shown != phase)
            {
                if (phase == Phase.Carrying)
                {
                    var caught = riderShape.bounds;
                    var ground = new Vector3(caught.center.x, caught.min.y, caught.center.z);
                    fx.Impact(caught.center, 4.6f, ground, 3.4f);
                    fx.DustBurst(ground, 14, 1.5f);
                }
                shown = phase;
            }

            fx.ShowGiantShade(feet, forward, scale);
            for (int foot = 0; foot < 2; foot++)
                if (footfalls.Landed(foot, feet.y, 2.6f * scale, out var ground) && phase != Phase.Carrying) fx.GiantStep(ground, scale);
            if (phase == Phase.Carrying)
            {
                for (int i = IncidentFx.Due(ref nextShake, now, .05f); i > 0; i--)
                    fx.ShakeCaptive(riderShape.bounds.center, model.transform.right, Mathf.Sin((now - heldAt) * 9f) < 0f ? -1f : 1f);
            }
            else for (int i = IncidentFx.Due(ref nextTrail, now, .05f); i > 0; i--) fx.GiantTrail(feet, forward, scale);
            ShowRoar(now, forward);
        }

        // Once on the way in: the head goes back, the jaw opens and the air in front of it shakes.
        private void ShowRoar(float now, Vector3 forward)
        {
            if (roaredAt < 0f && phase == Phase.Running
                && Vector3.ProjectOnPlane(rider.transform.position - model.transform.position, Vector3.up).sqrMagnitude < RoarDistance * RoarDistance) roaredAt = now;
            float age = now - roaredAt;
            bool roaring = roaredAt >= 0f && phase == Phase.Running && age < RoarSeconds;
            float flinch = Mathf.Clamp01(1f - (now - staggerVisualFrom) / 0.35f) * 0.26f;
            model.ShowRoar(Mathf.Max(flinch, roaring ? Mathf.Sin(age / RoarSeconds * Mathf.PI) : 0f));
            if (!roaring) return;
            for (int i = IncidentFx.Due(ref nextRoarLine, now, .045f); i > 0; i--) fx.Roar(model.Mouth.position + forward * .5f, forward);
        }
    }
}
