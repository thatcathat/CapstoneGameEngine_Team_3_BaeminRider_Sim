using UnityEngine;

namespace DeliveryRider
{
    // 신고 출동 (user 12/11: "경찰 등장확률 감소 및 지금 그냥 랜덤사건으로 되어있는데, 걸릴만한짓 (시민때리기 등)하면 몇퍼확률로
    // 등장하게. (등장부터 별1개)"). The rider knocking an ordinary walker over (punch, body knock, bulldozer:
    // TrafficPedestrian.RiderKnocked) or striking an ordinary car (TrafficCar.RiderStruck) is a misdeed; each one brings the
    // police at reportChance. The car stops on a lane ahead of the camera, both officers get out already at ★1 and run at
    // the rider; from there the stars work as before (PoliceCrackdownEvent.Wanted.cs). Stars gone (escaped, or after the
    // WASTED): they leave, and misdeeds bring nobody for reportCooldown.
    public sealed partial class PoliceCrackdownEvent
    {
        // The body says what was reported (user 12/11), so the rule is learnt in play.
        public const string ReportHead = "🚨 신고 접수! 경찰 출동", ReportWalkerBody = "행인 폭행 신고! 멀리 도망치세요",
            ReportCarBody = "차량 파손 신고! 멀리 도망치세요";
        // One punch that throws several walkers, or a car chain, is one misdeed.
        private const float MisdeedGap = 1f;
        private bool reported, checkpointToday;
        private float reportReadyAt, nextMisdeedAt;

        public bool IsReported => IsActive && reported;
        public bool CheckpointToday => checkpointToday;
        public int MisdeedsToday { get; private set; }
        public int ReportsToday { get; private set; }
        // Checks: the roll used instead of a random one (0 always brings them while reportChance > 0, 1 never).
        public float? ForcedRoll { get; set; }

        private void OnWalkerKnocked(TrafficPedestrian walker) => Misdeed(ReportWalkerBody);

        private void Misdeed(string report)
        {
            if (!enabled || IsActive || session.Progress == null || session.IsSettled || session.IsDayClosed || session.IsPaused
                || !session.HasDayStarted || day < settings.UnlockDay || Time.time < nextMisdeedAt) return;
            nextMisdeedAt = Time.time + MisdeedGap;
            MisdeedsToday++;
            if (Time.time < reportReadyAt) return;
            if ((ForcedRoll ?? Random.value) < settings.ReportChance) BeginReport(report);
        }

        // Developer tools: as if a misdeed had just been reported.
        public bool ReportForDevelopment()
        {
            if (!enabled || rider == null || session.IsSettled || session.IsDayClosed || session.IsPaused)
            { lastFailure = "일시정지·영업 마감·정산 중에는 부를 수 없습니다."; return false; }
            return BeginReport(ReportWalkerBody);
        }

        private bool BeginReport(string report)
        {
            Finish();
            nextAttempt = Time.time + 2f;
            if (!FindLane(settings.ReportDistance, null, out var lane, out var distance, out var center, out var along))
            { lastFailure = "라이더 근처에 경찰차를 세울 차로를 못 찾았습니다."; return false; }
            lastFailure = "";
            cruiser = Instantiate(carPrefab, center, Quaternion.LookRotation(along));
            cruiser.name = "PoliceCar";
            cruiser.Car.Initialize(traffic, lane, distance, Random.Range(1, int.MaxValue));
            cruiser.Join(this);
            // Stopped on its lane with the siren on (the cars behind wait); from carChaseStars it rams as usual.
            cruiser.Park(Quaternion.LookRotation(along));
            var cross = Vector3.Cross(Vector3.up, along).normalized;
            var toward = Flat(rider.transform.position - center);
            toward = toward.sqrMagnitude > 0.01f ? toward.normalized : along;
            for (int i = 0; i < settings.OfficerCount; i++)
            {
                // Out of either door, a step clear of the car.
                var door = center + cross * ((i % 2 == 0 ? 1f : -1f) * 2.4f) + along * (i / 2 * 1.5f);
                var officer = SpawnOfficer(Ground(door), toward, i + 1);
                officer.Unpost();
                chasers.Add(officer);
            }
            reported = true;
            phase = Phase.Patrol;
            startedAt = Time.time;
            AppearancesToday++;
            ReportsToday++;
            Stars = Mathf.Clamp(settings.ReportStars, 1, settings.MaximumStars);
            StarsRaisedAt = Time.time;
            escapeTime = 0f;
            StarsChanged?.Invoke(Stars);
            Announced?.Invoke(ReportHead, report);
            return true;
        }
    }
}
