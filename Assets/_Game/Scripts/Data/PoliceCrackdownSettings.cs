using UnityEngine;

namespace DeliveryRider
{
    // 경찰 단속 (패러디, 패러디_경찰단속_시안.md). Every number is a test value; the user's own decision is only the shape:
    // police and a siren car, stars only for hitting them, caught → thrown very far with a grey slow WASTED, as an event.
    // 12/11: they come for a misdeed at a chance, already at ★1 (report); the daily random checkpoint is off.
    [CreateAssetMenu(menuName = "Delivery Rider/Police Crackdown Settings", fileName = "PoliceCrackdownSettings")]
    public sealed class PoliceCrackdownSettings : ScriptableObject
    {
        [Header("When (user 12/10: from day 1, early in the day)")]
        [SerializeField, Min(1)] private int unlockDay = 1;
        [Tooltip("Seconds after the working day starts; a random moment in this range, once a day.")]
        [SerializeField] private Vector2 startWindow = new Vector2(10f, 30f);
        [Header("Who")]
        [SerializeField, Min(1)] private int officerCount = 2;
        [Tooltip("Officers and the car appear this far from the rider (nearest, farthest).")]
        [SerializeField] private Vector2 spawnDistance = new Vector2(15f, 60f);
        [Tooltip("Seconds on patrol before they leave; a chase goes on for up to chaseExtraSeconds more.")]
        [SerializeField, Min(1f)] private float patrolSeconds = 45f;
        [SerializeField, Min(0f)] private float chaseExtraSeconds = 20f;
        [Tooltip("Leaving officers and car vanish once this far from the rider, or after leaveSeconds, but only off screen (user 12/11).")]
        [SerializeField, Min(1f)] private float leaveDistance = 35f;
        [SerializeField, Min(1f)] private float leaveSeconds = 12f;
        [Tooltip("Still on screen this long after leaving began: they vanish anyway.")]
        [SerializeField, Min(1f)] private float leaveMaxSeconds = 60f;
        [Header("Checkpoint (user 12/10: on the rider's way, so they have to deal with it)")]
        [Tooltip("The checkpoint line crosses the street this far ahead of the rider, toward the delivery target.")]
        [SerializeField] private Vector2 checkpointDistance = new Vector2(25f, 40f);
        [Tooltip("Slower than this share of the rider's running speed within inspectReach of an officer: held for inspection.")]
        [SerializeField, Range(0.1f, 1f)] private float inspectSpeedShare = 0.5f;
        [SerializeField, Min(0.3f)] private float inspectReach = 1.5f;
        [SerializeField, Min(0.1f)] private float inspectSeconds = 2.5f;
        [Tooltip("After an inspection the officer stands this long a step back, letting the rider through.")]
        [SerializeField, Min(0f)] private float asideSeconds = 5f;
        [Tooltip("A rider thrown by something else ending this close to an officer counts as a hit (억울한 수배).")]
        [SerializeField, Min(0.3f)] private float launchedReach = 1f;
        [SerializeField, Min(0.3f)] private float barrierHeight = 1f;
        [Header("Report (user 12/11: not a random event any more; a misdeed brings them at a chance, already at ★1)")]
        [Tooltip("Chance one misdeed brings the police: the rider knocking a walker over (punch, body knock, bulldozer) or striking a car. Test value.")]
        [SerializeField, Range(0f, 1f)] private float reportChance = 0.1f;
        [Tooltip("Wanted stars they arrive with (user 12/11: 등장부터 별1개).")]
        [SerializeField, Range(1, 5)] private int reportStars = 1;
        [Tooltip("The police car stops on a lane this far from the rider (nearest, farthest), ahead of the camera; the officers get out and run.")]
        [SerializeField] private Vector2 reportDistance = new Vector2(15f, 23f);
        [Tooltip("After the police leave, misdeeds bring nobody for this many seconds. Test value.")]
        [SerializeField, Min(0f)] private float reportCooldown = 60f;
        [Tooltip("The once-a-day checkpoint at a random moment in startWindow: chance per day (user 12/11: the random event off, 0).")]
        [SerializeField, Range(0f, 1f)] private float checkpointChance = 0f;
        [Header("Wanted stars")]
        [SerializeField, Range(1, 5)] private int maximumStars = 5;
        [Tooltip("From this many stars the car joins the chase and rams.")]
        [SerializeField, Range(1, 5)] private int carChaseStars = 3;
        [Tooltip("One officer or the car counts once per this many seconds (a punch that also throws a car is one hit).")]
        [SerializeField, Min(0f)] private float hitCooldown = 0.6f;
        [Tooltip("No police within escapeRadius for escapeSeconds clears the stars (수배 해제).")]
        [SerializeField, Min(1f)] private float escapeRadius = 40f;
        [SerializeField, Min(0.5f)] private float escapeSeconds = 8f;
        [Header("Chase")]
        [Tooltip("Officer run speed as a share of the rider's base running speed.")]
        [SerializeField, Range(0.3f, 2f)] private float officerRunShare = 0.9f;
        [SerializeField, Min(1f)] private float carChaseSpeed = 13f;
        [SerializeField, Min(10f)] private float carTurnDegrees = 110f;
        [Header("Caught (about twice an ordinary car accident)")]
        [SerializeField, Min(0.3f)] private float catchReach = 1.2f;
        [Tooltip("From the car's front bumper.")]
        [SerializeField, Min(0.3f)] private float carCatchReach = 1.4f;
        [SerializeField, Min(0f)] private float catchForward = 18f;
        [SerializeField, Min(0f)] private float catchLift = 15f;
        [SerializeField, Min(0.1f)] private float catchRecovery = 1.2f;
        [Header("WASTED")]
        [Tooltip("Real seconds of slow motion, grey screen and the WASTED word.")]
        [SerializeField, Min(0.1f)] private float wastedSeconds = 1.5f;
        [SerializeField, Range(0.05f, 1f)] private float slowTimeScale = 0.3f;

        public float ReportChance => reportChance;
        public int ReportStars => reportStars;
        public Vector2 ReportDistance => reportDistance;
        public float ReportCooldown => reportCooldown;
        public float CheckpointChance => checkpointChance;
        public Vector2 CheckpointDistance => checkpointDistance;
        public float InspectSpeedShare => inspectSpeedShare;
        public float InspectReach => inspectReach;
        public float InspectSeconds => inspectSeconds;
        public float AsideSeconds => asideSeconds;
        public float LaunchedReach => launchedReach;
        public float BarrierHeight => barrierHeight;
        public int UnlockDay => unlockDay;
        public Vector2 StartWindow => startWindow;
        public int OfficerCount => officerCount;
        public Vector2 SpawnDistance => spawnDistance;
        public float PatrolSeconds => patrolSeconds;
        public float ChaseExtraSeconds => chaseExtraSeconds;
        public float LeaveDistance => leaveDistance;
        public float LeaveSeconds => leaveSeconds;
        public float LeaveMaxSeconds => leaveMaxSeconds;
        public int MaximumStars => maximumStars;
        public int CarChaseStars => carChaseStars;
        public float HitCooldown => hitCooldown;
        public float EscapeRadius => escapeRadius;
        public float EscapeSeconds => escapeSeconds;
        public float OfficerRunShare => officerRunShare;
        public float CarChaseSpeed => carChaseSpeed;
        public float CarTurnDegrees => carTurnDegrees;
        public float CatchReach => catchReach;
        public float CarCatchReach => carCatchReach;
        public float CatchForward => catchForward;
        public float CatchLift => catchLift;
        public float CatchRecovery => catchRecovery;
        public float WastedSeconds => wastedSeconds;
        public float SlowTimeScale => slowTimeScale;
    }
}
