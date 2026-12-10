using UnityEngine;

namespace DeliveryRider
{
    // How a thrown car lands, smoulders and goes away. Scales the car only once its collider is off.
    public sealed partial class TrafficCar
    {
        private const float SmoulderSeconds = .05f, FreshSeconds = 1.6f, LandingSpeed = 1.5f, LandingGap = .15f, ShrinkSeconds = .35f;
        private IncidentFx wreckFx;
        private Vector3 restSize;
        private float landedAt = -9f;
        private bool wreckHidden;

        private Vector3 WreckCentre => shape.bounds.center;

        private void ShowWreckLanding(Collision collision)
        {
            if (wreckFx == null || collision.rigidbody != null || collision.contactCount == 0 || Time.time - landedAt < LandingGap) return;
            var contact = collision.GetContact(0);
            float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            if (contact.normal.y < .6f || speed < LandingSpeed) return;
            landedAt = Time.time;
            var centre = WreckCentre;
            wreckFx.WreckLanding(new Vector3(centre.x, contact.point.y, centre.z), Mathf.Clamp(speed / 9f, .4f, 1f));
        }

        private void ShowSmoulder()
        {
            bool fresh = Time.time - wreckedAt < FreshSeconds;
            for (int i = IncidentFx.Due(ref nextPuffAt, Time.time, SmoulderSeconds); i > 0; i--)
                wreckFx.Smoulder(WreckCentre + transform.forward * (Length * .25f) + Vector3.up * .3f, fresh);
        }

        // Called while the collider still has its bounds.
        private void ShowWreckCloud()
        {
            if (wreckFx == null) return;
            restSize = transform.localScale;
            wreckFx.WreckCloud(WreckCentre, transform.forward);
        }

        // Instead of sinking into the road the car shrinks inside the cloud. It is still removed at the old moment.
        private void ShowWreckShrinking(float age)
        {
            if (wreckHidden) return;
            float left = 1f - IncidentFx.Smooth(.35f, 1f, age / ShrinkSeconds);
            transform.localScale = restSize * Mathf.Max(.01f, left);
            if (age < ShrinkSeconds) return;
            wreckHidden = true;
            foreach (var part in GetComponentsInChildren<Renderer>()) part.enabled = false;
        }
    }
}
