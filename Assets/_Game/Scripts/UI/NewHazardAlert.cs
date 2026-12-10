using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // 새 사건 알림: when a working day starts, one phone notice for each hazard type that first appears that day (its
    // unlock day, or the first later day the spawn settings place any). Day 1 is the street as it always was and gets
    // none. The robot has its own sentence; the rest read 「⚠ 오늘부터 {이름} 출몰 주의!」. Each sentence is split over the
    // card's title and body so it fits the card and still reads as one line.
    public static class NewHazardAlert
    {
        public const string RobotHead = "⚠ 경쟁사 배달 로봇이", RobotBody = "거리에 합류했습니다";
        private static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            { "manhole", "맨홀" }, { "hydrant", "소화전" }, { "melon", "거북이 등껍질" }, { "duck", "오리" }, { "chicken", "닭" },
            { "tire", "타이어" }, { "theft", "비둘기 도둑" }, { "muscleman", "근육맨" }, { "celebrity", "연예인 인파" },
            { "pigeonflock", "비둘기 떼" }, { "boxercat", "고양이 복서" }, { "monkey", "원숭이" }, { "skydancer", "스카이댄서" },
            { "runningcrew", "러닝크루" }, { "dog", "개" }, { "ufo", "UFO" }, { "creeper", "크리퍼" }, { "wetmud", "젖은 흙바닥" },
            { "flyer", "전단지 돌풍" }, { DeliveryRobotHazard.Type, "배달 로봇" },
        };

        // Raised with the whole sentence each time the phone shows one (the checks listen).
        public static event Action<string> Shown;

        public static string Name(string type) => Names.TryGetValue(type, out var name) ? name : type;

        public static (string head, string body) Line(string type) => type == DeliveryRobotHazard.Type
            ? (RobotHead, RobotBody) : ($"⚠ 오늘부터 {Name(type)}", "출몰 주의!");

        // The first day the planner places the type: the unlock day for triggers and the shops' sky dancers, otherwise the
        // first day from the unlock day with a count above zero. 0: never.
        public static int FirstDay(HazardSpawnSettings.Kind kind)
        {
            if (kind == null || kind.prefab == null) return 0;
            if (kind.role == HazardRole.Trigger) return kind.poolSize > 0 ? kind.unlockDay : 0;
            if (kind.type == SkyDancerHazard.Type) return kind.unlockDay;
            int last = Mathf.Max(kind.unlockDay, kind.countPerDay.Length);
            for (int day = kind.unlockDay; day <= last; day++) if (kind.Count(day) > 0) return day;
            return 0;
        }

        public static List<(string head, string body)> Lines(HazardSpawnSettings settings, int day)
        {
            var lines = new List<(string head, string body)>();
            if (settings == null || day <= 1) return lines;
            var seen = new HashSet<string>();
            foreach (var kind in settings.Kinds)
                if (FirstDay(kind) == day && seen.Add(kind.type)) lines.Add(Line(kind.type));
            return lines;
        }

        public static List<string> Messages(HazardSpawnSettings settings, int day)
            => Lines(settings, day).ConvertAll(line => line.head + " " + line.body);

        internal static void Report(string head, string body) => Shown?.Invoke(head + " " + body);
    }

    public sealed partial class RiderPhone
    {
        // Once when the working day starts, after the day's own notices (RiderPhone.Alerts.cs RefreshAlerts).
        private void NewHazardNotes()
        {
            var planner = FindFirstObjectByType<HazardPlanner>();
            if (planner == null || session == null) return;
            int day = session.Progress != null ? session.Progress.Day : 1;
            foreach (var (head, body) in NewHazardAlert.Lines(planner.Settings, day))
                if (Push(Tone.Warn, head, body, false) != null) NewHazardAlert.Report(head, body);
        }
    }
}
