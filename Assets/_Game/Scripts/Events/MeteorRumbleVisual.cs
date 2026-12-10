using UnityEngine;

namespace DeliveryRider
{
    // The last seconds before a meteor lands: a growing shadow, heat on the road and pebbles trembling around the rider.
    // Lives on the warning visual and disappears with it. Reads only.
    internal sealed class MeteorRumbleVisual : MonoBehaviour
    {
        private const int Count = 46;
        private const float Reach = 13f, ShadeSeconds = 4.5f, HeatSeconds = 1.4f, ShakeSeconds = 3.4f, DustSeconds = 2.6f;
        private readonly Vector3[] spots = new Vector3[Count];
        private readonly float[] sizes = new float[Count], rates = new float[Count], offsets = new float[Count], born = new float[Count];
        private System.Random random;
        private IncidentFx fx;
        private DeliverySession session;
        private MeteorGround ground;
        private Vector3 target;
        private double impactAt;
        private float scale, rolled, nextDust;
        private bool scattered;

        internal void Begin(Vector3 centre, double impactTime, float craterRadius, MeteorGround surface, DeliverySession owner)
        {
            fx = IncidentFx.For(this);
            session = owner;
            ground = surface;
            target = centre;
            impactAt = impactTime;
            scale = craterRadius / 10f;
            random = new System.Random(4231);
            enabled = fx != null && session != null && session.Player != null && ground != null;
        }

        private float R(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

        private void LateUpdate()
        {
            float left = (float)(impactAt - Time.timeAsDouble);
            if (left <= 0f || left > ShadeSeconds || session.IsSettled) return;
            float share = IncidentFx.Smooth(ShadeSeconds, 0f, left);
            fx.ShowMeteorShade(target, share, IncidentFx.Smooth(HeatSeconds, 0f, left), scale);

            var feet = session.Player.position + Vector3.down;
            float near = 1f - IncidentFx.Smooth(45f, 70f, Vector3.ProjectOnPlane(feet - target, Vector3.up).magnitude);
            if (left > ShakeSeconds || near <= 0f) return;
            float shake = IncidentFx.Smooth(ShakeSeconds, 0f, left) * near, now = Time.time;
            rolled += Time.deltaTime * shake;
            for (int i = 0; i < Count; i++)
            {
                // Pebbles stay where they lie; the ones the rider leaves behind are laid out again further on.
                if (!scattered || Vector3.ProjectOnPlane(spots[i] - feet, Vector3.up).sqrMagnitude > (Reach + 3f) * (Reach + 3f)) Lay(i, feet, now);
                float size = sizes[i] * Mathf.Clamp01((now - born[i]) / .2f) * near;
                if (size <= 0f) continue;
                float hop = Mathf.Abs(Mathf.Sin(now * rates[i] + offsets[i])) * .26f * shake * shake;
                fx.ShowPebble(spots[i] + Vector3.up * (size * .4f + hop), rolled * rates[i] * .4f + offsets[i], size);
            }
            scattered = true;
            if (left < DustSeconds && IncidentFx.Due(ref nextDust, now, Mathf.Lerp(.22f, .05f, share)) > 0)
                fx.Footstep(spots[random.Next(Count)], Mathf.Lerp(.4f, .8f, share) * near, 1);
        }

        private void Lay(int i, Vector3 feet, float now)
        {
            var spot = feet + IncidentFx.Around(R(0f, 1f)) * (Reach * Mathf.Sqrt(R(0f, 1f)));
            spot.y = ground.Height(new Vector2(spot.x, spot.z), feet.y);
            spots[i] = spot;
            sizes[i] = R(.08f, .19f);
            rates[i] = R(13f, 21f);
            offsets[i] = R(0f, 6f);
            born[i] = now + R(0f, scattered ? .2f : .6f);
        }
    }
}
