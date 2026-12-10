using System;
using UnityEngine;

namespace DeliveryRider
{
    [Serializable]
    public sealed class DistanceSimulationSettings
    {
        [SerializeField] private bool enabled = true;
        [SerializeField, Min(0f)] private float wakeDistance = 50f;
        [SerializeField, Min(0f)] private float sleepDistance = 60f;
        [SerializeField, Range(0.02f, 0.5f)] private float distantInterval = 0.2f;

        internal float Interval => Mathf.Max(Time.fixedDeltaTime, distantInterval);
        internal bool IsNear(Transform player, Vector3 position, bool wasNear = true)
        {
            if (!enabled || player == null) return true;
            var offset = player.position - position;
            float range = wasNear ? Mathf.Max(wakeDistance, sleepDistance) : wakeDistance;
            return offset.x * offset.x + offset.z * offset.z <= range * range;
        }
    }

    // A small per-owner clock: distant movement integrates all skipped time instead of slowing down.
    internal struct SimulationUpdateGate
    {
        private bool distant;
        private float fixedElapsed, visualElapsed, nextFixed, nextVisual;
        private bool physicsInitialized;
        private CollisionDetectionMode originalCollisionMode;

        internal bool IsNear(DeliverySession session, Vector3 position)
        {
            distant = session != null && !session.DistanceSimulation.IsNear(session.Player, position, !distant);
            return !distant;
        }

        internal bool FixedStep(DeliverySession session, Vector3 position, bool critical, out float dt)
        {
            fixedElapsed += Time.fixedDeltaTime;
            bool near = IsNear(session, position);
            bool due = critical || near || Due(ref nextFixed, session.DistanceSimulation.Interval, position);
            dt = due ? fixedElapsed : 0f;
            if (due) fixedElapsed = 0f;
            return due;
        }

        internal bool VisualStep(DeliverySession session, Vector3 position, bool critical, out float dt)
        {
            visualElapsed += Time.deltaTime;
            bool near = IsNear(session, position);
            bool due = critical || near || Due(ref nextVisual, session.DistanceSimulation.Interval, position);
            dt = due ? visualElapsed : 0f;
            if (due) visualElapsed = 0f;
            return due;
        }

        private static bool Due(ref float next, float interval, Vector3 position)
        {
            if (next == 0f)
                next = Time.time + Mathf.Repeat(position.x * 0.17f + position.z * 0.31f, 1f) * interval;
            if (Time.time < next) return false;
            next = Time.time + interval;
            return true;
        }

        internal void PhysicsDetail(Rigidbody body, bool fullRate)
        {
            // Dynamic accidents keep their collision mode and physics simulation untouched.
            if (body == null || !body.isKinematic) return;
            if (!physicsInitialized)
            {
                originalCollisionMode = body.collisionDetectionMode;
                physicsInitialized = true;
            }
            var mode = fullRate ? originalCollisionMode : CollisionDetectionMode.Discrete;
            if (body.collisionDetectionMode != mode) body.collisionDetectionMode = mode;
        }
    }

    internal interface ISimulationPriority
    {
        bool RequiresFullSimulation { get; }
    }
}
