using UnityEngine;

namespace DeliveryRider
{
    [CreateAssetMenu(menuName = "Delivery Rider/Dinosaur Settings", fileName = "DinosaurSettings")]
    public sealed class DinosaurSettings : ScriptableObject
    {
        [SerializeField, Min(1)] private int unlockDay = 2;
        [SerializeField, Min(0f)] private float startAfterSeconds = 120f;
        [SerializeField] private Vector2 spawnDistance = new Vector2(110f, 190f);
        [SerializeField, Min(1f)] private float laneReach = 18f;
        [SerializeField, Range(5f, 60f)] private float frontAngle = 35f;
        [SerializeField, Min(1f)] private float height = 6.5f;
        [SerializeField, Min(1f)] private float runSpeed = 13f;
        [SerializeField, Min(1f)] private float minimumReactionSeconds = 4f;
        [SerializeField, Min(1f)] private float exitDistance = 45f;
        [SerializeField, Min(5f)] private float maximumSeconds = 45f;
        [SerializeField, Min(0.1f)] private float biteWarningSeconds = 0.6f;
        [SerializeField, Min(0.1f)] private float biteRadius = 1.15f;
        [SerializeField, Min(0.1f)] private float carrySeconds = 2.5f;
        [SerializeField, Min(0f)] private float throwSpeed = 14f;
        [SerializeField, Min(0f)] private float throwLift = 9f;
        [SerializeField, Min(1f)] private float evacuationRadius = 40f;
        [SerializeField, Min(0f)] private float evacuationAhead = 25f;
        public int UnlockDay => unlockDay;
        public float StartAfterSeconds => startAfterSeconds;
        public Vector2 SpawnDistance => spawnDistance;
        public float LaneReach => laneReach;
        public float FrontAngle => frontAngle;
        public float Height => height;
        public float RunSpeed => runSpeed;
        public float MinimumReactionSeconds => minimumReactionSeconds;
        public float ExitDistance => exitDistance;
        public float MaximumSeconds => maximumSeconds;
        public float BiteWarningSeconds => biteWarningSeconds;
        public float BiteRadius => biteRadius;
        public float CarrySeconds => carrySeconds;
        public float ThrowSpeed => throwSpeed;
        public float ThrowLift => throwLift;
        public float EvacuationRadius => evacuationRadius;
        public float EvacuationAhead => evacuationAhead;
    }
}
