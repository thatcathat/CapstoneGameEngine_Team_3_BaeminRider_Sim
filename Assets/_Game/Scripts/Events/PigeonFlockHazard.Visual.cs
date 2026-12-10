using UnityEngine;

namespace DeliveryRider
{
    // Banking birds that shed feathers and burst outward when they cover the rider. Moves only their models.
    public sealed partial class PigeonFlockHazard
    {
        private const float ScatterSeconds = 1.6f;
        private IncidentFx fx;
        private FlockModel[] models;
        private float rushedAt = -10f, nextFeather;

        private void PrepareVisual()
        {
            fx = IncidentFx.For(this);
            models = new FlockModel[birds.Length];
            for (int i = 0; i < birds.Length; i++) models[i] = new FlockModel(birds[i]);
        }

        private void LateUpdate()
        {
            if (fx == null || models == null || session.IsSettled || !simulation.IsNear(session, body.position)) return;
            float now = Time.time;
            float spread = 1.3f * Mathf.Sin(Mathf.Clamp01((now - rushedAt) / ScatterSeconds) * Mathf.PI);
            for (int i = 0; i < birds.Length; i++)
            {
                float turn = OrbitPhase(i);
                var offset = Vector3.up * (Mathf.Sin(now * 7f + i) * .06f) + (birds[i].localPosition - volume.center) * spread;
                float climb = (OrbitPlane(i) * new Vector3(-Mathf.Sin(turn), Mathf.Cos(turn), 0f)).y;
                models[i].Pose(Quaternion.Inverse(birds[i].localRotation) * offset, climb * -28.6f, 0f, Mathf.Sin(turn * 1.3f + i) * 20f, Vector3.one);
            }
            if (birds.Length > 0 && IncidentFx.Due(ref nextFeather, now, .16f) > 0) fx.Feathers(birds[fx.Pick(birds.Length)].position, 1, .8f);
        }

        private void ShowRush()
        {
            if (fx == null) return;
            rushedAt = Time.time;
            fx.PigeonRush(session.Player.position, session.Player.position + Vector3.down);
        }
    }
}
