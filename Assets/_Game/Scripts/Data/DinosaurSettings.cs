using UnityEngine;

namespace DeliveryRider
{
    [CreateAssetMenu(menuName = "Delivery Rider/Dinosaur Settings", fileName = "DinosaurSettings")]
    public sealed class DinosaurSettings : ScriptableObject
    {
        [SerializeField, Min(1)] private int unlockDay = 2;
        [SerializeField, Min(0f)] private float startAfterSeconds = 120f;
        [SerializeField] private Vector2 spawnDistance = new Vector2(80f, 210f);
        [SerializeField] private Vector2 buildingSpawnDistance = new Vector2(20f, 180f);
        [SerializeField, Min(1f)] private float laneReach = 30f;
        [SerializeField, Range(5f, 90f)] private float frontAngle = 85f;
        [SerializeField, Min(1f)] private float height = 8f;
        [SerializeField, Min(1f)] private float runSpeed = 13f;
        [SerializeField, Min(1f)] private float turnSpeed = 6f;
        [SerializeField, Min(1f)] private float turnRadius = 5f;
        [SerializeField, Range(0, 4)] private int maximumTurns = 4;
        [SerializeField, Min(0f)] private float personStompSpeed = 18f;
        [SerializeField, Min(0f)] private float personStompLift = 9f;
        [SerializeField, Min(0f)] private float carStompSpeed = 18f;
        [SerializeField, Min(0f)] private float carStompLift = 11f;
        [SerializeField, Min(1f)] private float minimumReactionSeconds = 4f;
        [SerializeField, Min(1f)] private float exitDistance = 20f;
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
        public Vector2 BuildingSpawnDistance => buildingSpawnDistance;
        public float LaneReach => laneReach;
        public float FrontAngle => frontAngle;
        public float Height => height;
        public float RunSpeed => runSpeed;
        public float TurnSpeed => turnSpeed;
        public float TurnRadius => turnRadius;
        public int MaximumTurns => maximumTurns;
        public float PersonStompSpeed => personStompSpeed;
        public float PersonStompLift => personStompLift;
        public float CarStompSpeed => carStompSpeed;
        public float CarStompLift => carStompLift;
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
