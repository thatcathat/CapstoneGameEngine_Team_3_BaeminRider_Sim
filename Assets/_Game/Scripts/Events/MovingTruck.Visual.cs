using UnityEngine;

namespace DeliveryRider
{
    // Rattling body, exhaust and wheel dust. Reads the drive and moves only the model.
    public sealed partial class MovingTruck
    {
        private const float JoltSeconds = .35f;
        private IncidentFx fx;
        private Transform look;
        private Vector3 lookPlace;
        private Quaternion lookTurn;
        private float joltedAt = -9f, nextSmoke;

        private void PrepareVisual()
        {
            look = transform.Find("Model");
            if (look == null || box == null) return;
            lookPlace = look.localPosition;
            lookTurn = look.localRotation;
            fx = IncidentFx.For(this);
        }

        // A piece of cargo just left the back.
        public void Jolt()
        {
            joltedAt = Time.time;
            if (fx != null) fx.Footstep(rear.position + Vector3.down * .2f, .8f, 3, Velocity * .5f);
        }

        private void LateUpdate()
        {
            if (fx == null) return;
            float now = Time.time, age = now - joltedAt, share = Mathf.Clamp01(speed / 5f);
            float kick = age < JoltSeconds ? Mathf.Sin(age / JoltSeconds * Mathf.PI) : 0f;
            look.localPosition = lookPlace + Vector3.up * (Mathf.Abs(Mathf.Sin(now * 11f)) * .035f * share + kick * .12f);
            look.localRotation = Quaternion.Euler(kick * -1.5f, 0f, Mathf.Sin(now * 6.3f) * .8f * share) * lookTurn;

            int due = IncidentFx.Due(ref nextSmoke, now, .05f);
            if (speed < 1f || !fx.Sees(transform.position)) return;
            Vector3 forward = transform.forward, right = transform.right, up = transform.up;
            var back = transform.position + forward * (box.center.z - box.size.z * .5f);
            float side = box.size.x * .42f;
            for (; due > 0; due--)
            {
                fx.ExhaustPuff(back + right * side + up * .45f, forward * 2f + right * .5f + Vector3.up * .8f);
                for (int edge = -1; edge <= 1; edge += 2)
                    fx.WheelDust(back + right * (side * edge) + forward * .6f + up * .15f, forward * 1.5f + right * (.8f * edge) + Vector3.up * .6f);
            }
        }
    }
}
