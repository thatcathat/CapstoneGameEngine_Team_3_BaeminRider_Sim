using UnityEngine;

namespace DeliveryRider
{
    // Rings, motes and dust drawn up the beam, and how the saucer leans, blinks and leaves. Reads the pose it was given.
    public sealed partial class UfoVisual
    {
        internal enum Stage { Arrival, Searching, Carrying, Releasing, Leaving }
        private const float LeanPerSpeed = 1.26f, MostLean = 16f;
        private IncidentFx fx;
        private Stage stage;
        private Transform[] lamps;
        private Vector3[] lampSizes;
        private Vector3 saucerSize, floor, lean, captive;
        private Quaternion saucerTurn = Quaternion.identity;
        private float radius, height, stagedAt, climb, nextMote, nextDust;
        private bool posed;

        private void PrepareEffects()
        {
            fx = IncidentFx.For(this);
            saucerSize = saucer.localScale;
            lamps = new Transform[ring.childCount];
            lampSizes = new Vector3[lamps.Length];
            for (int i = 0; i < lamps.Length; i++)
            {
                lamps[i] = ring.GetChild(i);
                lampSizes[i] = lamps[i].localScale;
            }
        }

        // Called with every pose, once per physics step.
        private void Follow(Vector3 ground, float beamRadius)
        {
            if (posed)
            {
                var speed = Vector3.ProjectOnPlane(ground - floor, Vector3.up) / Time.fixedDeltaTime;
                if (speed.sqrMagnitude < 1600f) lean = Vector3.Lerp(lean, speed, 1f - Mathf.Exp(-4f * Time.fixedDeltaTime));
            }
            posed = true;
            floor = ground;
            radius = beamRadius;
            height = beam.localScale.y;
            saucerTurn = saucer.rotation;
        }

        internal void Show(Stage next, Vector3 rider)
        {
            captive = rider;
            if (fx == null || next == stage) return;
            if (next == Stage.Searching) fx.TractorArrive(floor);
            else if (next == Stage.Carrying) fx.TractorCapture(captive, floor);
            else if (next == Stage.Leaving && stage == Stage.Releasing) fx.TractorRelease(captive, saucer.position);
            stage = next;
            stagedAt = Time.time;
        }

        // It flew off by itself; a visit that is cut short just disappears.
        internal void Vanish() { if (fx != null) fx.UfoVanish(saucer.position); }

        private void ShowEffects()
        {
            if (fx == null || !posed) return;
            float now = Time.time, pull = pullAmount;
            saucer.rotation = Quaternion.Euler(Mathf.Clamp(lean.z * LeanPerSpeed, -MostLean, MostLean), 0f, -Mathf.Clamp(lean.x * LeanPerSpeed, -MostLean, MostLean)) * saucerTurn;
            for (int i = 0; i < lamps.Length; i++)
                lamps[i].localScale = lampSizes[i] * (1f + .75f * Mathf.Max(0f, Mathf.Sin(now * 5f + climb * 2f * Mathf.PI - i * .628f)));

            if (stage == Stage.Leaving)
            {
                float gone = Mathf.Clamp01(now - stagedAt);
                saucer.localScale = Vector3.Scale(saucerSize, new Vector3(1f - .45f * gone, 1f + .7f * gone, 1f - .45f * gone));
                for (int i = IncidentFx.Due(ref nextMote, now, .016f); i > 0; i--) fx.UfoTrail(saucer.position);
                return;
            }
            if (stage == Stage.Arrival) return;
            climb = Mathf.Repeat(climb + Time.deltaTime * Mathf.Lerp(.12f, .5f, pull), 1f);
            fx.ShowTractorRings(floor, height, radius, climb, Mathf.Lerp(.25f, .95f, pull) * (stage == Stage.Releasing ? .5f : 1f));
            for (int i = IncidentFx.Due(ref nextMote, now, Mathf.Lerp(.03f, .012f, pull)); i > 0; i--) fx.TractorMote(floor, radius, pull);
            if (IncidentFx.Due(ref nextDust, now, .07f) > 0) fx.TractorDust(floor, radius, pull);
        }

        private void ResetEffects()
        {
            posed = false;
            stage = Stage.Arrival;
            lean = Vector3.zero;
            climb = 0f;
            if (lamps == null) return;
            saucer.localScale = saucerSize;
            for (int i = 0; i < lamps.Length; i++) if (lamps[i] != null) lamps[i].localScale = lampSizes[i];
        }
    }
}
