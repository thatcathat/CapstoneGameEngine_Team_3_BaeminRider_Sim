using UnityEngine;

namespace DeliveryRider
{
    // 73 arm-wrestling champion: a champion at a pavement table pulls a passing rider into a match. Mash punch or jump
    // to push the locked arms over before the champion does; a win throws the champion over the table and pays a star.
    // A loss only costs the moment (no crash, no dropped phone or food): this one is a chance, not a hazard.
    public sealed class CrowdArmWrestle : CrowdHazard
    {
        private enum Phase { Ready, Match, Won, Lost, Spent }
        [SerializeField] private CrowdFigure champion;
        [Tooltip("Where the rider is held, facing the table.")]
        [SerializeField] private Transform seat;
        [Tooltip("Pivot of the locked arms on the table; tilts with the score (+Z toward the rider).")]
        [SerializeField] private Transform arms;
        [Header("Test values")]
        [SerializeField, Min(0.5f)] private float inviteRadius = 2f;
        [SerializeField, Min(0.5f)] private float matchSeconds = 4.5f;
        [SerializeField, Range(0f, 1f)] private float startScore = 0.5f;
        [Tooltip("Score added by each press (1 = win).")]
        [SerializeField, Min(0f)] private float pressGain = 0.085f;
        [Tooltip("Score the champion takes back per second, growing by pushGrowth every second.")]
        [SerializeField, Min(0f)] private float pushRate = 0.25f, pushGrowth = 0.06f;
        [SerializeField, Min(0)] private int starReward = 1;
        [SerializeField, Min(0f)] private float endHoldSeconds = 0.8f;
        [SerializeField, Min(0f)] private float winLaunch = 6f, winLift = 8f;
        [SerializeField, Range(0f, 90f)] private float armTilt = 75f;
        [SerializeField] private string startSound = "muscleman_notice", winSound = "cat_ko", loseSound = "muscleman_hit";
        private Phase phase;
        private float phaseAt, score;
        private int presses;
        private Vector3 home;
        private Quaternion homeFacing, armsRest;
        private Rigidbody riderBody;

        protected override bool Setup()
        {
            if (champion == null || seat == null || arms == null) return false;
            riderBody = rider.GetComponent<Rigidbody>();
            home = CrowdKit.Ground(ground, champion.transform.position);
            homeFacing = champion.transform.rotation;
            armsRest = arms.localRotation;
            champion.Show(home, homeFacing);
            champion.KnockOnPunch = false;
            return true;
        }

        private void OnDisable() { if (phase == Phase.Match) Release(); }

        private void Update() { if (phase == Phase.Match) presses += CrowdInput.PressesThisFrame(); }

        private void FixedUpdate()
        {
            if (!Live) { if (phase == Phase.Match && session.IsSettled) { Release(); Enter(Phase.Spent); } return; }
            float now = Time.time, age = now - phaseAt;
            switch (phase)
            {
                case Phase.Ready:
                    Idle(now);
                    if (MayStart && RiderDistance(seat.position) <= inviteRadius && RiderLevel(seat.position, 2f)) Begin();
                    break;
                case Phase.Match:
                    if (!rider.IsCrowdSteeredBy(this)) { Release(); Enter(Phase.Spent); break; }
                    score += presses * pressGain - (pushRate + pushGrowth * age) * Time.fixedDeltaTime;
                    presses = 0;
                    arms.localRotation = armsRest * Quaternion.Euler(Mathf.Lerp(armTilt, -armTilt, Mathf.Clamp01(score)), 0f, 0f);
                    champion.Pose(0f, -6f + Mathf.Sin(now * 30f) * 2f);
                    rider.SetVarietySpeed(this, 0f, 0.2f);
                    if (score >= 1f) Win();
                    else if (score <= 0f || age >= matchSeconds) Lose();
                    break;
                case Phase.Won:
                case Phase.Lost:
                    if (age >= endHoldSeconds) { Release(); arms.localRotation = armsRest; Enter(Phase.Spent); }
                    break;
                case Phase.Spent:
                    if (champion.Standing && CrowdKit.FlatDistance(champion.Feet, home) > 0.2f) champion.StepToward(home, 2f, ground);
                    else Idle(now);
                    if (TryRearm(seat.position)) Enter(Phase.Ready);
                    break;
            }
        }

        private void Idle(float now)
        {
            if (!champion.Standing) return;
            champion.MoveTo(home, homeFacing);
            champion.Pose(Mathf.Abs(Mathf.Sin(now * 2f)) * 0.03f, 0f);
        }

        private void Begin()
        {
            var facing = CrowdKit.Flat(transform.position - seat.position);
            if (!rider.TryBeginCrowdSteer(this, facing, matchSeconds + endHoldSeconds + 1f)) return;
            if (riderBody != null)
            {
                riderBody.position = new Vector3(seat.position.x, riderBody.position.y, seat.position.z);
                riderBody.linearVelocity = Vector3.zero;
            }
            rider.SetVarietySpeed(this, 0f, 0.2f);
            score = startScore;
            presses = 0;
            Enter(Phase.Match);
            Note("match starts");
            Sound(startSound, seat.position);
        }

        private void Win()
        {
            arms.localRotation = armsRest * Quaternion.Euler(-armTilt - 10f, 0f, 0f);
            champion.Knock(CrowdKit.Flat(home - seat.position).normalized * winLaunch + Vector3.up * winLift);
            if (starReward > 0 && session.Progress != null) session.Progress.AwardStars(starReward);
            Sound(winSound, home);
            Enter(Phase.Won);
            Note("rider won");
        }

        private void Lose()
        {
            arms.localRotation = armsRest * Quaternion.Euler(armTilt + 10f, 0f, 0f);
            Sound(loseSound, seat.position);
            Enter(Phase.Lost);
            Note("rider lost");
        }

        private void Release()
        {
            if (rider == null) return;
            rider.EndMonkeyCarry(this);
            rider.ClearVarietySpeed(this);
        }

        private void Enter(Phase value)
        {
            phase = value;
            phaseAt = Time.time;
            if (value == Phase.Spent) Spend();
        }
    }
}
