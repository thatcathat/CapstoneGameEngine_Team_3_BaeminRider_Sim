using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider
{
    public sealed partial class DinosaurEvent
    {
        private readonly HashSet<Component> struckActors = new HashSet<Component>();
        private readonly Collider[] actorHits = new Collider[128];
        private Vector3[] previousContactA, previousContactB;
        private void ResetContacts()
        {
            struckActors.Clear();
            previousContactA = new Vector3[model.VolumeCount]; previousContactB = new Vector3[model.VolumeCount];
            for (int i = 0; i < model.VolumeCount; i++) model.LiveCapsule(i, out previousContactA[i], out previousContactB[i], out _);
        }
        private void HitActors()
        {
            var physics = gameObject.scene.GetPhysicsScene();
            for (int i = 0; i < model.VolumeCount; i++)
            {
                model.LiveCapsule(i, out var a, out var b, out float radius);
                float travel = Mathf.Max(Vector3.Distance(previousContactA[i], a), Vector3.Distance(previousContactB[i], b));
                int samples = Mathf.Clamp(Mathf.CeilToInt(travel / Mathf.Max(0.2f, radius)), 1, 16);
                for (int sample = 1; sample <= samples; sample++)
                {
                    float t = sample / (float)samples;
                    int count = physics.OverlapCapsule(Vector3.Lerp(previousContactA[i], a, t), Vector3.Lerp(previousContactB[i], b, t),
                        radius, actorHits, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
                    for (int hit = 0; hit < count; hit++) Stomp(actorHits[hit]);
                }
                previousContactA[i] = a; previousContactB[i] = b;
            }
        }
        private void Stomp(Collider collider)
        {
            var body = collider.attachedRigidbody;
            if (body == null) return;
            var away = Vector3.ProjectOnPlane(body.position - model.transform.position, Vector3.up);
            var push = (heading * 0.75f + away.normalized * 0.5f).normalized;
            bool hit = false;
            if (body.TryGetComponent<TrafficCar>(out var car))
            {
                if (!struckActors.Add(car)) return;
                hit = car.TryThrow(push * settings.CarStompSpeed + Vector3.up * settings.CarStompLift, Random.onUnitSphere * 6f);
            }
            else if (body.TryGetComponent<RiderMotor>(out var player))
            {
                // Mouth capture gets first priority; the discovery grace also protects against feet.
                if (player != rider || !ReactionReady || rider.IsDinosaurCarried || !struckActors.Add(player)) return;
                hit = rider.TryHazardCrash(this, push * settings.PersonStompSpeed + Vector3.up * settings.PersonStompLift, 1.1f);
                if (hit) phase = Phase.Leaving;
            }
            else
            {
                Component owner = body;
                if (body.TryGetComponent<RagdollBody>(out var proxy)) owner = proxy.Owner;
                var target = owner != null ? owner.GetComponent<IVehicleHittable>() : null;
                if (target == null || !struckActors.Add(target as Component)) return;
                hit = target.TryVehicleHit(push * settings.PersonStompSpeed + Vector3.up * settings.PersonStompLift);
            }
            if (hit) AudioManager.Instance?.PlaySFX3D("vehicle_hit", body.position);
        }
    }
}
