using UnityEngine;

namespace DeliveryRider
{
    // 72 umbrella grandma: a grandmother on the pavement notices a rider rushing past and shuffles after them, winding up
    // and swinging her umbrella like a golf club whenever they are in reach. A hit sends the rider far; keep away, or jump
    // the low swing. Punching her is the worst idea: the umbrella pops open as a shield and she swings straight back.
    public sealed class CrowdUmbrella : CrowdHazard
    {
        private enum Phase { Idle, Follow, Windup, Swing, Return, Spent }
        [SerializeField] private CrowdFigure granny;
        [Tooltip("Pivot at the hand; the closed umbrella hangs from it along local -Y.")]
        [SerializeField] private Transform umbrella;
        [Tooltip("Opened canopy, shown briefly when she is punched.")]
        [SerializeField] private GameObject canopy;
        [Header("Test values")]
        [SerializeField, Min(0.5f)] private float noticeRadius = 4.5f;
        [SerializeField, Min(0.1f)] private float walkSpeed = 1.3f;
        [SerializeField, Min(0.5f)] private float followSeconds = 6f;
        [SerializeField, Min(0.5f)] private float swingReach = 2.4f;
        [SerializeField, Min(0.05f)] private float windupSeconds = 0.55f;
        [SerializeField, Min(0.05f)] private float swingSeconds = 0.22f;
        [SerializeField, Min(0f)] private float swingCooldown = 1.3f;
        [Tooltip("Feet higher than this above her feet clear the swing.")]
        [SerializeField, Min(0f)] private float swingHeight = 0.6f;
        [SerializeField, Min(0f)] private float launchSide = 12f, launchLift = 7f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.7f;
        [SerializeField, Min(0.05f)] private float shieldSeconds = 0.8f;
        [SerializeField] private string noticeSound = "cat_ready", windupSound = "cat_warning", hitSound = "cat_punch";
        private Phase phase;
        private float phaseAt, followUntil, nextSwingAt, shieldUntil, swingSign = 1f;
        private bool struck;
        private Vector3 home;
        private Quaternion homeFacing, umbrellaRest;

        protected override bool Setup()
        {
            if (granny == null || umbrella == null) return false;
            home = CrowdKit.Ground(ground, transform.position);
            homeFacing = transform.rotation;
            umbrellaRest = umbrella.localRotation;
            granny.Show(home, homeFacing);
            granny.KnockOnPunch = false;
            granny.Punched += OnPunched;
            if (canopy != null) canopy.SetActive(false);
            return true;
        }

        private void OnDestroy() { if (granny != null) granny.Punched -= OnPunched; }

        private void FixedUpdate()
        {
            if (!Live || !granny.Standing) return;
            float now = Time.time, age = now - phaseAt;
            if (canopy != null && canopy.activeSelf && now >= shieldUntil) canopy.SetActive(false);
            switch (phase)
            {
                case Phase.Idle:
                    granny.MoveTo(home, homeFacing);
                    granny.Pose(0f, Mathf.Sin(now * 1.3f) * 3f);
                    if (MayStart && RiderDistance(home) <= noticeRadius && RiderLevel(home))
                    {
                        followUntil = now + followSeconds;
                        nextSwingAt = now + 0.3f;
                        Enter(Phase.Follow, now);
                        Note("notices the rider");
                        Sound(noticeSound, home);
                    }
                    break;
                case Phase.Follow:
                    if (now >= followUntil) { Enter(Phase.Return, now); break; }
                    if (RiderDistance(granny.Feet) > swingReach * 0.8f) granny.StepToward(RiderPosition, walkSpeed, ground);
                    else FaceRider();
                    granny.Pose(Mathf.Abs(Mathf.Sin(now * 7f)) * 0.04f, 8f);
                    if (now >= nextSwingAt && RiderDistance(granny.Feet) <= swingReach && RiderLevel(granny.Feet)) StartWindup(now);
                    break;
                case Phase.Windup:
                    FaceRider();
                    umbrella.localRotation = umbrellaRest * Quaternion.Euler(-60f * Mathf.Clamp01(age / windupSeconds), -110f * swingSign * Mathf.Clamp01(age / windupSeconds), 0f);
                    if (age >= windupSeconds) { struck = false; Enter(Phase.Swing, now); Note("swing"); }
                    break;
                case Phase.Swing:
                    float k = Mathf.Clamp01(age / swingSeconds);
                    umbrella.localRotation = umbrellaRest * Quaternion.Euler(-60f, Mathf.Lerp(-110f, 110f, k) * swingSign, 0f);
                    if (!struck && k >= 0.3f && InSwing()) { struck = true; Strike(); }
                    if (age >= swingSeconds)
                    {
                        umbrella.localRotation = umbrellaRest;
                        nextSwingAt = now + swingCooldown;
                        swingSign = -swingSign;
                        Enter(now < followUntil ? Phase.Follow : Phase.Return, now);
                    }
                    break;
                case Phase.Return:
                    if (granny.StepToward(home, walkSpeed, ground)) { Spend(); Enter(Phase.Spent, now); }
                    granny.Pose(Mathf.Abs(Mathf.Sin(now * 7f)) * 0.04f, 0f);
                    break;
                case Phase.Spent:
                    granny.MoveTo(home, homeFacing);
                    if (TryRearm(home)) Enter(Phase.Idle, now);
                    break;
            }
        }

        private void StartWindup(float now)
        {
            Enter(Phase.Windup, now);
            Sound(windupSound, granny.Feet);
        }

        private bool InSwing()
            => RiderDistance(granny.Feet) <= swingReach && RiderLevel(granny.Feet)
            && Vector3.Dot(granny.transform.forward, CrowdKit.Flat(RiderPosition - granny.Feet).normalized) > -0.2f
            && CrowdKit.FeetAbove(riderShape, granny.Feet) < swingHeight;

        private void Strike()
        {
            var toward = CrowdKit.Flat(RiderPosition - granny.Feet).normalized;
            var side = Vector3.Cross(Vector3.up, toward) * swingSign;
            // Like a golf swing: mostly sideways along the swing, a little away, high.
            var from = granny.Feet - side * 2f - toward * 0.5f;
            HitRider(from, toward, launchSide, launchLift, recoverySeconds, hitSound);
        }

        private void FaceRider() => granny.MoveTo(granny.Feet, CrowdKit.Facing(RiderPosition - granny.Feet, granny.transform.rotation));

        // The umbrella pops open as a shield and she answers at once.
        private void OnPunched(CrowdFigure who, Vector3 direction)
        {
            if (canopy != null) canopy.SetActive(true);
            shieldUntil = Time.time + shieldSeconds;
            if (phase == Phase.Swing || phase == Phase.Windup) return;
            followUntil = Mathf.Max(followUntil, Time.time + followSeconds * 0.5f);
            struck = false;
            Enter(Phase.Swing, Time.time);
        }

        private void Enter(Phase value, float now) { phase = value; phaseAt = now; }
    }
}
