using UnityEngine;

namespace DeliveryRider
{
    // How dropped cargo pops out, lands and goes away. Moves only the model until the colliders are off for good.
    public sealed partial class MovingTruckCargo
    {
        private const float AppearSeconds = .2f, SquashSeconds = .2f, LandingGap = .15f, LandingSpeed = 1.2f;
        private IncidentFx fx;
        private Transform look;
        private Vector3 lookSize, restPlace, restSize;
        private float size = 1f, appearedAt, landedAt = -9f, waitToGo;
        private bool dented, gone;

        private void PrepareVisual()
        {
            look = transform.Find("Model");
            if (look == null) return;
            lookSize = look.localScale;
            appearedAt = Time.time;
            foreach (var part in colliders)
            {
                var bounds = part.bounds.size;
                size = Mathf.Max(bounds.x, bounds.y, bounds.z);
            }
            size = Mathf.Clamp(size, .7f, 1.9f);
            fx = IncidentFx.For(this);
            if (fx != null) look.localScale = lookSize * .2f;
        }

        private void LateUpdate()
        {
            if (fx == null || sinkFrom >= 0f) return;
            float now = Time.time, squash = (now - landedAt) / SquashSeconds;
            float flat = squash < 1f ? 1f - .2f * Mathf.Sin(squash * Mathf.PI) : 1f;
            // Flatten along the world's up, however the piece is lying.
            look.localScale = Vector3.Scale(lookSize, IncidentFx.UpAxisScale(look.rotation, flat, 2f - flat))
                * Mathf.Max(.2f, IncidentFx.Pop((now - appearedAt) / AppearSeconds));
        }

        private void ShowLanding(Collision collision)
        {
            float speed = -lastVelocity.y, now = Time.time;
            if (fx == null || collision.rigidbody != null || collision.contactCount == 0 || speed < LandingSpeed || now - landedAt < LandingGap) return;
            var contact = collision.GetContact(0);
            if (contact.normal.y < .6f) return;
            landedAt = now;
            if (!fx.Sees(contact.point)) return;
            fx.CargoLanding(contact.point, Mathf.Clamp(speed / 6f, .45f, 1f) * size, !dented);
            dented = true;
        }

        private void ShowHit(Collision collision)
        {
            if (fx == null || collision.contactCount == 0) return;
            var contact = collision.GetContact(0).point;
            fx.Impact(contact, 2.8f, new Vector3(contact.x, collision.collider.bounds.min.y, contact.z));
        }

        private void PrepareVanish()
        {
            if (fx == null) return;
            restPlace = transform.position;
            restSize = transform.localScale;
            // A street full of boxes goes one after another, all within the old sinking time.
            waitToGo = fx.Wait(Mathf.Max(0f, sinkSeconds - .5f) * .6f);
        }

        // Instead of sinking into the road: tremble, swell, gone in a cloud. The object itself is still removed on time.
        private void ShowVanish()
        {
            if (gone || IncidentFx.ShrinkAway(transform, restPlace, restSize, Time.time - sinkFrom - waitToGo)) return;
            gone = true;
            if (fx.Sees(restPlace)) fx.Poof(restPlace, size * .7f, size * .8f);
            foreach (var part in GetComponentsInChildren<Renderer>()) part.enabled = false;
        }
    }
}
