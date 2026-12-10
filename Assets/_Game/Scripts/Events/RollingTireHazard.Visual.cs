using UnityEngine;

namespace DeliveryRider
{
    // How the tire looks. Reads the wheel and moves only its model; the hazard itself decides everything.
    public sealed partial class RollingTireHazard
    {
        // The path runs this far above the road.
        private const float WheelHeight = .62f, TreadLength = .3f;
        private IncidentFx fx;
        private Phase shown;
        private Transform tire;
        private Vector3 tirePlace, lastTread, course;
        private Quaternion tireTurn;
        private float shownAt, nextDust;

        private void PrepareVisual()
        {
            tire = wheel.Find("Model");
            if (tire == null) return;
            tirePlace = tire.localPosition;
            tireTurn = tire.localRotation;
            fx = IncidentFx.For(this);
        }

        private void LateUpdate()
        {
            if (fx == null || session.IsSettled) return;
            float now = Time.time;
            var ground = wheel.position + Vector3.down * WheelHeight;
            if (shown != phase)
            {
                if (phase == Phase.Rolling)
                {
                    course = Course();
                    lastTread = ground;
                    fx.DustBurst(ground - course * .4f, 10, 1f);
                    fx.Ring(ground, 1.5f, .28f);
                }
                else if (shown == Phase.Rolling && tire.gameObject.activeSelf && !session.IsMapOpen) fx.Poof(ground, .9f, .85f);
                if (phase == Phase.Ready || phase == Phase.Warning) tire.gameObject.SetActive(true);
                shown = phase;
                shownAt = now;
            }

            tire.localPosition = tirePlace;
            tire.localRotation = tireTurn;
            float age = now - shownAt;
            if (phase == Phase.Warning)
            {
                float t = Mathf.Clamp01(age / warningSeconds), wobble = Mathf.Sin(t * 40f) * (2.3f + 5.7f * t);
                fx.ShowAlarm(ground + Vector3.up * 1.95f, age, warningSeconds, .85f);
                var foot = ground;
                tire.RotateAround(foot, wheel.forward, wobble);
                tire.RotateAround(foot, wheel.right, wobble * 1.6f);
                tire.position += Vector3.up * (Mathf.Abs(Mathf.Sin(t * 20f)) * .07f * (.4f + t));
                if (IncidentFx.Due(ref nextDust, now, .1f) > 0) fx.Footstep(ground, .7f, 2);
            }
            else if (phase == Phase.Rolling && tire.gameObject.activeSelf)
            {
                course = Course();
                tire.position += Vector3.up * (Mathf.Abs(Mathf.Sin(now * 8f)) * .08f * speed / maximumSpeed);
                for (int i = IncidentFx.Due(ref nextDust, now, .05f); i > 0; i--)
                {
                    fx.Footstep(ground - course * .5f, .8f, 1, course * -1.2f + Vector3.up * .6f);
                    fx.Gust(ground, course, 1.1f, .35f, 4f, .47f);
                }
                for (int guard = 0; guard < 8 && (ground - lastTread).magnitude >= TreadLength; guard++)
                {
                    var next = Vector3.MoveTowards(lastTread, ground, TreadLength);
                    fx.Tread((lastTread + next) * .5f, next - lastTread, TreadLength);
                    lastTread = next;
                }
            }
        }

        // The way the wheel is heading; the wheel itself spins, so its own axes do not tell.
        private Vector3 Course()
        {
            var ahead = Vector3.ProjectOnPlane(transform.TransformPoint(localPath[Mathf.Min(segment, localPath.Length - 1)]) - wheel.position, Vector3.up);
            return ahead.sqrMagnitude > .0001f ? ahead.normalized : course;
        }

        // The wheel rolls on unseen to the end of its path, where the hazard ends as always. Its look jumps off the rider.
        private void ShowHit(Vector3 at, Vector3 direction)
        {
            if (fx == null) return;
            var ground = at + Vector3.down * WheelHeight;
            var contact = Vector3.Lerp(at, rider.transform.position, .5f);
            contact.y = ground.y + .9f;
            fx.Impact(contact, 3f, ground);
            fx.BounceTire(tire, at, direction, ground.y);
            tire.gameObject.SetActive(false);
        }
    }
}
