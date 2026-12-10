using UnityEngine;

namespace DeliveryRider
{
    // How the rush looks. Reads the runner and leans only its model; the hazard itself decides everything.
    public sealed partial class MusclemanHazard
    {
        private const float Lean = 9f, CloudHeight = 2.6f;
        private IncidentFx fx;
        private Footfalls footfalls;
        private Transform leaning;
        private Quaternion upright;
        private float nextGust;

        private void PrepareVisual()
        {
            if (modelVisual == null) return;
            leaning = modelVisual.Root.transform;
            upright = leaning.localRotation;
            footfalls = new Footfalls(leaning, "LeftFoot", "RightFoot");
            fx = IncidentFx.For(this);
        }

        private void LateUpdate()
        {
            if (fx == null || session.IsSettled || phase != Phase.Running && phase != Phase.Turning) return;
            var feet = runner.position;
            var forward = runner.forward;
            leaning.localRotation = Quaternion.Euler(Lean, 0f, 0f) * upright;
            for (int i = IncidentFx.Due(ref nextGust, Time.time, .022f); i > 0; i--) fx.Gust(feet, forward, 2.9f, 1.15f, 8f, .67f);
            for (int foot = 0; foot < 2; foot++)
                if (footfalls.Landed(foot, feet.y, .75f, out var ground)) fx.Stomp(ground, forward);
        }

        private void ShowCloud(float scale)
        {
            if (fx != null) fx.Poof(runner.position, CloudHeight, scale);
        }

        private void ShowShove()
        {
            if (fx == null) return;
            var feet = runner.position;
            var contact = Vector3.Lerp(feet, rider.transform.position, .6f);
            contact.y = feet.y + 1.5f;
            fx.Impact(contact, 3.6f, feet, 3f);
            fx.DustBurst(new Vector3(contact.x, feet.y, contact.z), 14, 1.3f);
        }
    }
}
