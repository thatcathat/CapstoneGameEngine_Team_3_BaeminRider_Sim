using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider
{
    public sealed partial class DinosaurEvent
    {
        private static DinosaurEvent activeContactTarget;
        private float staggerVisualFrom = -100f;

        internal static void TryBlastContact(Component source, GameObject inScene, Vector3 centre, float radius,
            System.Func<Vector3, Vector3, bool> visible)
        {
            var target = activeContactTarget;
            if (target == null || !target.isActiveAndEnabled || target.gameObject.scene != inScene.scene
                || !target.IsActive || target == source || target.session.IsPaused || target.session.IsSettled) return;
            for (int i = 0; i < target.model.VolumeCount; i++)
            {
                target.model.LiveCapsule(i, out var a, out var b, out float halfWidth);
                var edge = b - a;
                var closest = a + edge * Mathf.Clamp01(Vector3.Dot(centre - a, edge) / Mathf.Max(0.0001f, edge.sqrMagnitude));
                var toward = closest - centre;
                if (toward.magnitude > radius + halfWidth) continue;
                var surface = closest - toward.normalized * Mathf.Min(toward.magnitude, halfWidth);
                if (toward.sqrMagnitude > 0.001f && !visible(centre, surface)) continue;
                // Weight class: a brief visual flinch only. Keep all movement, bite and carry timings.
                target.staggerVisualFrom = Time.time;
                return;
            }
        }

        private readonly ImpactAttack stompImpact = new ImpactAttack();
        private readonly HashSet<Component> struckActors = new HashSet<Component>();
        private readonly Collider[] actorHits = new Collider[128];
        private Vector3[] previousContactA, previousContactB;
        private void ResetContacts()
        {
            struckActors.Clear();
            stompImpact.Begin();
            activeContactTarget = this;
            staggerVisualFrom = -100f;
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
            if (body == null)
            {
                var stationary = ImpactAttack.Owner(collider);
                if (stationary != null)
                    stompImpact.TryHit(this, stationary, ImpactKind.Disaster, collider.bounds.ClosestPoint(model.transform.position), heading * settings.PersonStompSpeed);
                return;
            }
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
                hit = stompImpact.TryHit(this, owner, ImpactKind.Disaster, collider.bounds.ClosestPoint(model.transform.position),
                    push * settings.PersonStompSpeed + Vector3.up * settings.PersonStompLift);
            }
            if (hit) AudioManager.Instance?.PlaySFX3D("vehicle_hit", body.position);
        }
    }
}
