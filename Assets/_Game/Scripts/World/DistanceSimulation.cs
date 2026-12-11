using System;
using UnityEngine;

namespace DeliveryRider
{
    [Serializable]
    public sealed class DistanceSimulationSettings
    {
        [SerializeField] private bool enabled = true;
        // New policy fields deliberately replace the former 50/60 m and 100/120 m thresholds.
        [SerializeField, Min(0f)] private float fadeStartDistance = 60f;
        [SerializeField, Min(0f)] private float detailDistance = 70f;
        [SerializeField, Range(0.02f, 0.5f)] private float distantInterval = 0.2f;
        [SerializeField] private bool suspendHiddenVisuals = true;

        private Transform cachedPlayer;
        private Vector3 cachedPlayerPosition;
        private int playerFrame = -1;
        private float playerFixedTime;
        private bool playerInFixedStep;

        internal float Interval => Mathf.Max(Time.fixedDeltaTime, distantInterval);
        internal bool SuspendHiddenVisuals => enabled && suspendHiddenVisuals;
        internal float FadeStartDistance => Mathf.Max(0f, fadeStartDistance);
        internal float DetailDistance => Mathf.Max(FadeStartDistance + 0.01f, detailDistance);

        internal float FadeOut(Transform player, Vector3 position)
        {
            if (!SuspendHiddenVisuals || player == null) return 0f;
            var offset = PlayerPosition(player) - position;
            float squared = offset.x * offset.x + offset.z * offset.z;
            if (squared <= FadeStartDistance * FadeStartDistance) return 0f;
            if (squared >= DetailDistance * DetailDistance) return 1f;
            return Mathf.InverseLerp(FadeStartDistance, DetailDistance, Mathf.Sqrt(squared));
        }

        // All actors share the player's position for one rendered frame / physics tick.
        internal Vector3 PlayerPosition(Transform player)
        {
            if (cachedPlayer != player || playerFrame != Time.frameCount || playerFixedTime != Time.fixedTime
                || playerInFixedStep != Time.inFixedTimeStep)
            {
                cachedPlayer = player;
                cachedPlayerPosition = player.position;
                playerFrame = Time.frameCount;
                playerFixedTime = Time.fixedTime;
                playerInFixedStep = Time.inFixedTimeStep;
            }
            return cachedPlayerPosition;
        }

        internal bool IsNear(Transform player, Vector3 position)
        {
            if (!enabled || player == null) return true;
            var offset = PlayerPosition(player) - position;
            float range = DetailDistance;
            return offset.x * offset.x + offset.z * offset.z <= range * range;
        }
    }

    // A small per-owner clock: distant movement integrates all skipped time instead of slowing down.
    internal struct SimulationUpdateGate
    {
        private bool distant;
        private float fixedElapsed, visualElapsed, nextFixed, nextVisual;
        private bool physicsInitialized;
        private bool originalDetectCollisions;
        private CollisionDetectionMode originalCollisionMode;
        private bool nearChecked, checkedInFixedStep;
        private int checkedFrame;
        private float checkedFixedTime;
        private Vector3 checkedPosition;
        private DeliverySession checkedSession;

        internal bool IsNear(DeliverySession session, Vector3 position)
        {
            if (nearChecked && checkedSession == session && checkedFrame == Time.frameCount
                && checkedFixedTime == Time.fixedTime && checkedInFixedStep == Time.inFixedTimeStep
                && checkedPosition == position) return !distant;
            distant = session != null && !session.DistanceSimulation.IsNear(session.Player, position);
            nearChecked = true;
            checkedSession = session;
            checkedFrame = Time.frameCount;
            checkedFixedTime = Time.fixedTime;
            checkedInFixedStep = Time.inFixedTimeStep;
            checkedPosition = position;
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
            if (body == null) return;
            if (!physicsInitialized)
            {
                originalCollisionMode = body.collisionDetectionMode;
                originalDetectCollisions = body.detectCollisions;
                physicsInitialized = true;
            }
            var mode = fullRate ? originalCollisionMode : CollisionDetectionMode.Discrete;
            if (body.isKinematic && mode == CollisionDetectionMode.ContinuousDynamic) mode = CollisionDetectionMode.ContinuousSpeculative;
            if (body.collisionDetectionMode != mode) body.collisionDetectionMode = mode;
            bool collisions = fullRate && originalDetectCollisions;
            if (body.detectCollisions != collisions) body.detectCollisions = collisions;
        }
    }

    internal interface ISimulationPriority
    {
        bool RequiresFullSimulation { get; }
    }
}
