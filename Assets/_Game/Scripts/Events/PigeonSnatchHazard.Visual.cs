using UnityEngine;

namespace DeliveryRider
{
    // How the snatch looks. Reads the phase and moves only the model and the bag; the hazard itself decides everything.
    public sealed partial class PigeonSnatchHazard
    {
        private IncidentFx fx;
        private Phase shown;
        private Transform bird, stolenFood, bag;
        private Vector3 birdPlace, birdSize;
        private Quaternion birdTurn;
        private float shownAt, nextAir, nextCrumb;

        private void PrepareVisual()
        {
            fx = IncidentFx.For(this);
            if (fx == null || modelVisual == null) { fx = null; return; }
            bird = modelVisual.transform;
            birdPlace = bird.localPosition;
            birdTurn = bird.localRotation;
            birdSize = bird.localScale;
            // FoodThief still switches the old cube on and off; only its looks are replaced.
            stolenFood = pigeon.transform.Find("StolenFood");
            var cube = stolenFood != null ? stolenFood.GetComponent<MeshRenderer>() : null;
            if (cube == null) return;
            bag = fx.CreateFoodBag(pigeon.transform, cube.sharedMaterial);
            bag.gameObject.SetActive(false);
            cube.enabled = false;
        }

        private void ShowPhase()
        {
            if (fx == null || session.IsSettled) return;
            float now = Time.time;
            var body = pigeon.transform;
            if (shown != phase)
            {
                if (phase == Phase.Warning) fx.Feathers(body.position + Vector3.up * .25f, 5, 1.6f);
                else if (phase == Phase.Swoop)
                {
                    fx.Feathers(body.position, 6, 2f);
                    fx.DustBurst(body.position + Vector3.down * .3f, 6, .6f, IncidentFx.Cloud);
                }
                else if (phase == Phase.Flying)
                {
                    fx.Star(body.position, 2.2f);
                    fx.Feathers(body.position, 16, 3.2f);
                    fx.DustBurst(body.position + Vector3.down * .3f, 7, .6f, IncidentFx.Cloud);
                }
                shown = phase;
                shownAt = now;
            }

            float age = now - shownAt, lift = 0f, pitch = 0f, size = 1f;
            if (phase == Phase.Warning)
            {
                fx.ShowAlarm(perch.position + Vector3.up * 1.2f, age, warningSeconds, .75f);
                float t = Mathf.Clamp01(age / warningSeconds), bulge = Mathf.Sin(t * Mathf.PI);
                lift = Mathf.Abs(Mathf.Sin(t * Mathf.PI * 3f)) * .16f;
                pitch = -17f * bulge;
                size = 1f + .1f * bulge;
            }
            else if (phase == Phase.Swoop)
            {
                pitch = 28.6f;
                var dive = (swoopEnd - body.position).normalized;
                for (int i = IncidentFx.Due(ref nextAir, now, .012f); i > 0; i--) fx.SwoopAir(body.position, dive);
            }
            else if (phase == Phase.Flying)
            {
                pitch = Mathf.Lerp(28.6f, -7f, IncidentFx.Smooth(0f, .3f, age));
                lift = Mathf.Sin(now * 9f) * .06f;
                if (body.gameObject.activeInHierarchy && IncidentFx.Due(ref nextCrumb, now, .16f) > 0)
                    fx.Crumb(body.position + Vector3.down * .45f, body.forward, body.position.y - pigeon.FlightHeight + .04f);
            }
            bird.localPosition = birdPlace + Vector3.up * lift;
            bird.localRotation = Quaternion.Euler(pitch, 0f, 0f) * birdTurn;
            bird.localScale = birdSize * size;

            if (bag == null) return;
            bool held = stolenFood.gameObject.activeSelf;
            if (bag.gameObject.activeSelf != held) bag.gameObject.SetActive(held);
            if (!held) return;
            bag.localPosition = Vector3.up * (lift - .02f);
            bag.localScale = Vector3.one * (1.25f * IncidentFx.Pop(age / .22f));
            bag.localRotation = Quaternion.Euler(20f + Mathf.Sin(now * 7f) * 12.6f, 0f, Mathf.Sin(now * 5.2f) * 14.9f);
        }
    }
}
