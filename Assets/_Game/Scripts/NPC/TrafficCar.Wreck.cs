using UnityEngine;

namespace DeliveryRider
{
    // A thrown car: by the moving truck (design doc 9.1) or by a head-on crash (TrafficCar.Overtake.cs). It leaves its
    // lane and the junction queues, flies as a heavy physics body, and knocks over the rider and walkers it reaches
    // fast; a rider looking at the map has it closed first and flies like in any car accident. A car thrown head-on
    // trails a puff of smoke every so often until it sinks. Once it has lain still for a while (or has been flying too
    // long, say caught on a roof) it sinks into the ground like the truck's bed, and the network sends a fresh car of
    // the same kind somewhere away from the rider. Running cars hitting a wreck cause nothing further.
    public sealed partial class TrafficCar
    {
        [Header("Thrown by the moving truck (test values)")]
        [Tooltip("Heavy enough that the rider cannot shove the wreck around.")]
        [SerializeField, Min(1f)] private float wreckMass = 1500f;
        [Tooltip("Flying at least this fast, the car knocks over the rider and walkers it hits.")]
        [SerializeField, Min(0f)] private float wreckKnockSpeed = 4f;
        [Tooltip("Share of the flying car's ground speed the rider or walker is thrown with.")]
        [SerializeField, Range(0f, 2f)] private float wreckKnockShare = 0.8f;
        [SerializeField, Min(0f)] private float wreckKnockLift = 4f;
        [Tooltip("Seconds the wreck must lie still before it sinks.")]
        [SerializeField, Min(0f)] private float wreckRestSeconds = 5f;
        [Tooltip("A wreck still moving this long after the hit sinks anyway.")]
        [SerializeField, Min(1f)] private float wreckMaximumSeconds = 15f;
        [SerializeField, Min(0.1f)] private float wreckSinkSeconds = 1.5f;
        private const float RestSpeed = 0.5f, RestSpin = 1f, SinkDepth = 2.5f, LostHeight = -10f, PuffSeconds = 0.4f;
        private float wreckedAt, restSince = -1f, sinkFrom = -1f, sinkStartY, nextPuffAt;
        private bool headOnWreck;

        public bool IsWrecked { get; private set; }
        // Index into the network's vehicle kinds, so the replacement is the same kind.
        public int KindIndex { get; set; } = -1;

        public bool TryThrow(Vector3 velocity, Vector3 spin)
        {
            if (IsWrecked || network == null || body == null || !isActiveAndEnabled
                || !simulation.IsNear(network.Session, body.position)) return false;
            GetComponent<DistanceAnimation>()?.WakeForInteraction();
            IsWrecked = true;
            wreckImpact.Begin();
            ReleasePlaces();
            PathIndex = NextIndex = -1;
            speed = 0f;
            if (brakeLights != null) brakeLights.enabled = false;
            body.isKinematic = false;
            body.useGravity = true;
            body.mass = wreckMass;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.maxAngularVelocity = Mathf.Max(body.maxAngularVelocity, spin.magnitude + 1f);
            body.WakeUp();
            body.linearVelocity = velocity;
            body.angularVelocity = spin;
            wreckedAt = Time.time;
            wreckFx = IncidentFx.For(this);
            network.Wrecked(this);
            return true;
        }

        private void WreckStep()
        {
            if (sinkFrom >= 0f)
            {
                float t = (Time.time - sinkFrom) / wreckSinkSeconds;
                if (wreckFx != null) ShowWreckShrinking(Time.time - sinkFrom);
                else
                {
                    var position = body.position;
                    position.y = sinkStartY - Mathf.Clamp01(t) * SinkDepth;
                    body.MovePosition(position);
                }
                if (t >= 1f) Destroy(gameObject);
                return;
            }
            if (body.position.y < LostHeight)
            {
                if (network != null) network.WreckGone(this);
                Destroy(gameObject);
                return;
            }
            PassWreckChain();
            if (headOnWreck && wreckFx != null) ShowSmoulder();
            else if (headOnWreck && crashEffect != null && Time.time >= nextPuffAt)
            {
                nextPuffAt = Time.time + PuffSeconds;
                var at = body.position + Vector3.up;
                Instantiate(crashEffect, at, Quaternion.identity).Puff(at);
            }
            bool still = body.linearVelocity.sqrMagnitude < RestSpeed * RestSpeed && body.angularVelocity.sqrMagnitude < RestSpin * RestSpin;
            if (!still) restSince = -1f;
            else if (restSince < 0f) restSince = Time.time;
            if (restSince >= 0f && Time.time - restSince >= wreckRestSeconds || Time.time - wreckedAt >= wreckMaximumSeconds) Sink();
        }

        private void Sink()
        {
            sinkFrom = Time.time;
            sinkStartY = body.position.y;
            ShowWreckCloud();
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
            body.useGravity = false;
            shape.enabled = false;
            if (network != null) network.WreckGone(this);
        }

        // Only the wreck's own speed counts: running into a car lying still does nothing.
        private readonly ImpactAttack wreckImpact = new ImpactAttack();
        private void WreckContact(Collision collision)
        {
            if (sinkFrom >= 0f || body.isKinematic || !simulation.IsNear(network.Session, body.position)) return;
            ShowWreckLanding(collision);
            var velocity = body.linearVelocity;
            if (velocity.magnitude < wreckKnockSpeed) return;
            var thrown = Vector3.ProjectOnPlane(velocity, Vector3.up) * wreckKnockShare + Vector3.up * wreckKnockLift;
            var rider = collision.rigidbody != null ? collision.rigidbody.GetComponent<RiderMotor>() : null;
            if (rider != null)
            {
                if (network != null && network.Session != null) network.Session.CloseMapForAccident();
                if (rider.TryTrafficCrash(Vector3.ClampMagnitude(thrown, maximumLaunchSpeed), 1.1f, this))
                    RiderIncidentVfx.PlayVehicleHit(rider, collision, thrown);
                return;
            }
            wreckImpact.TryHit(this, ImpactAttack.Owner(collision.collider), ImpactKind.Traffic,
                collision.contactCount > 0 ? collision.GetContact(0).point : collision.collider.bounds.center, thrown);
        }
    }
}
