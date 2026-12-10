using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Notifications from outside the delivery (user choice 2026-11-29, playful tone): accidents named by their cause,
    // the moving truck's messages (its own card stays hidden), the pigeon flock, the celebrity's arrival, meteor
    // warnings and impacts, the last minute and the end of the working day, and a short summary when the day starts
    // with the zones open today. Accidents come from the rider: HazardHit for authored hazards, Mishap for cars, the
    // truck, thrown people, chickens and the monkey, each with what caused it.
    public sealed partial class RiderPhone
    {
        [Header("Alerts (test values)")]
        [Tooltip("Seconds left in the working day when the last-minute notice shows.")]
        [SerializeField, Min(0f)] private float dayEndWarningSeconds = 60f;

        private MovingTruckEvent truckEvent;
        private MeteorStrikeEvent meteorEvent;
        private DinosaurEvent dinosaurEvent;
        // Causes already announced while the rider is down; cleared when the rider is back on their feet.
        private readonly HashSet<string> accidentCauses = new HashSet<string>();
        private bool dayStarted, warnedDayEnd;
        private WorkDayPhase lastPhase;
        // C: the warning card's seconds are refreshed in place until the impact.
        private NoteCard meteorNote;
        private int meteorShownSeconds = -1;

        private void SubscribeAlerts()
        {
            if (rider != null) { rider.HazardHit += OnAccident; rider.Mishap += OnAccident; }
            if (session != null)
            {
                session.PigeonFlockObscured += OnPigeonFlock;
                session.FoodTheftBlocked += OnFoodTheftBlocked;
            }
            CelebrityCrowdHazard.Appeared += OnCelebrity;
            PoliceCrackdownEvent.Announced += OnPoliceMessage;
            if (truckEvent == null) truckEvent = FindFirstObjectByType<MovingTruckEvent>();
            if (truckEvent != null) truckEvent.Announced += OnTruckMessage;
            if (dinosaurEvent == null) dinosaurEvent = FindFirstObjectByType<DinosaurEvent>();
            if (dinosaurEvent != null) dinosaurEvent.Announced += OnDinosaurMessage;
            if (meteorEvent == null) meteorEvent = FindFirstObjectByType<MeteorStrikeEvent>();
            if (meteorEvent != null)
            {
                meteorEvent.Announced += OnMeteorMessage;
                meteorEvent.Struck += OnMeteorStruck;
            }
        }

        private void UnsubscribeAlerts()
        {
            if (rider != null) { rider.HazardHit -= OnAccident; rider.Mishap -= OnAccident; }
            ClearComicEffects();
            if (session != null)
            {
                session.PigeonFlockObscured -= OnPigeonFlock;
                session.FoodTheftBlocked -= OnFoodTheftBlocked;
            }
            CelebrityCrowdHazard.Appeared -= OnCelebrity;
            PoliceCrackdownEvent.Announced -= OnPoliceMessage;
            if (truckEvent != null) truckEvent.Announced -= OnTruckMessage;
            if (dinosaurEvent != null) dinosaurEvent.Announced -= OnDinosaurMessage;
            if (meteorEvent != null)
            {
                meteorEvent.Announced -= OnMeteorMessage;
                meteorEvent.Struck -= OnMeteorStruck;
            }
        }

        // Called from RefreshNotes each frame.
        private void RefreshAlerts()
        {
            if (!dayStarted && session.HasDayStarted)
            {
                dayStarted = true;
                DayStartNotes();
            }
            if (session.HasDayStarted && session.DayPhase == WorkDayPhase.Working && !warnedDayEnd && session.DayRemainingSeconds <= dayEndWarningSeconds)
            {
                warnedDayEnd = true;
                Notify(Tone.Warn, "영업 종료 1분 전", session.ActiveOrder != null ? "지금 배달을 서둘러 마무리하세요" : "마지막 콜을 잡아 보세요");
            }
            if (session.DayPhase != lastPhase)
            {
                if (session.DayPhase == WorkDayPhase.Overtime) Notify(Tone.Warn, "영업 종료!", "지금 배달만 마치면 정산해요");
                lastPhase = session.DayPhase;
            }
            if (meteorNote != null && !noteStack.Contains(meteorNote) && !noteFading.Contains(meteorNote))
            {
                meteorNote = null;
                meteorShownSeconds = -1;
            }
            if (meteorEvent != null && meteorEvent.IsWarning && meteorNote != null)
            {
                int seconds = Mathf.CeilToInt(meteorEvent.WarningRemainingSeconds);
                if (seconds != meteorShownSeconds)
                {
                    meteorShownSeconds = seconds;
                    meteorNote.body.text = meteorEvent.WarningText;
                }
            }
            else if (meteorNote != null)
            {
                meteorNote = null;
                meteorShownSeconds = -1;
            }
        }

        private void DayStartNotes()
        {
            int day = session.Progress != null ? session.Progress.Day : 1;
            if (session.ZoneMap == null || session.OpenZones == null || session.OpenZones.Count == 0)
            {
                Notify(Tone.DayStart, $"{day}일차 시작!", "오늘도 안전 배달!");
                return;
            }
            Notify(Tone.DayStart, $"{day}일차 시작!", "오늘 열린 구역 " + string.Join("·", session.OpenZones));
            var economy = session.Economy;
            if (economy == null || day <= 1) return;
            var yesterday = economy.ZonesForDay(day - 1);
            foreach (string zone in session.OpenZones)
                if (!yesterday.Contains(zone)) Notify(Tone.Done, "새 구역이 열렸어요", ZoneLabel(zone) + "에도 배달해요");
        }

        private void OnAccident(Object source) => Accident(CauseOf(source));

        // Placed hazards (and the fans a celebrity gathers) carry their slot's type; the rest are known by component.
        // An angry person's punch comes first: its fans would otherwise read as the celebrity crowd's push.
        private static string CauseOf(Object source)
        {
            if (source is NpcAnger angry) return angry.Cause;
            if (source is MeteorStrikeEvent || source is MeteorSite) return "meteor";
            if (source is DinosaurEvent) return "dinosaur";
            if (source is PoliceCrackdownEvent) return "police";
            if (source is DeliveryRobotHazard) return DeliveryRobotHazard.Type;
            if (source is UfoHazard) return "ufo";
            var go = source is Component component ? component.gameObject : source as GameObject;
            if (go == null) return "other";
            var slot = go.GetComponentInParent<HazardSlot>();
            if (slot != null) return slot.Type;
            if (go.GetComponentInParent<MovingTruckBed>() != null) return "bed";
            if (go.GetComponentInParent<MovingTruckCargo>() != null) return "cargo";
            if (go.GetComponentInParent<MovingTruck>() != null) return "truck";
            var car = go.GetComponentInParent<TrafficCar>();
            if (car != null) return car.IsWrecked ? "wreck" : "car";
            if (go.GetComponentInParent<TrafficPedestrian>() != null) return "pedestrian";
            return "other";
        }

        // Every accident notifies, however soon after the same kind (user choice 2026-11-29). Only while the rider is
        // still down does the same cause again count as the same accident: several shells hitting them, or a car
        // shoving them along the road.
        private void Accident(string cause)
        {
            if (cause == "theft" || cause == "pigeonflock" || cause == "police") return; // their own notices (police: WASTED) say it better
            if (cause == DeliveryRobotHazard.Type) { if (rider != null && rider.IsMonkeyCarried) Notify(Tone.Robot, "로봇에게 끌려갔어요!", "빨간 선이 뜨면 옆으로 피하세요."); return; }
            if (cause == "ufo") { Notify(Tone.Warn, "UFO에 붙잡혔어요!", "다른 도로로 옮겨져요. 불빛을 피하세요."); return; }
            if (cause == "creeper") { Notify(Tone.Warn, "크리퍼가 폭발했어요!", "접촉하면 잠깐 뒤 폭발해요."); return; }
            if (cause == "dinosaur") { Notify(Tone.Warn, "공룡에게 던져졌어요!", "정면 도로에서는 입을 조심하세요."); return; }
            if (rider != null && rider.IsRecovering && !accidentCauses.Add(cause)) return;
            if (enableSituationHud) { ShowComic(ComicForCause(cause)); return; }
            var (head, body) = cause switch
            {
                "manhole" => ("맨홀 주의!", "쏙 빠졌다 튀어 올랐어요"),
                "hydrant" => ("물대포 맞았어요!", "소화전이 터졌어요, 시원하죠?"),
                "melon" => ("거북이 등껍질 조심!", "미끄러져 온 등껍질에 쾅"),
                "banana" => ("바나나 껍질을 밟았어요!", "인도 위의 껍질을 조심하세요"),
                "skydancer" => ("스카이댄서에 얻어맞았어요!", "흐느적거려도 힘은 세요"),
                "duck" => ("오리 떼 행진 중!", "꽥꽥… 길을 비켜 줬어야 했어요"),
                "chicken" => ("닭이 달려들어요!", "꼬꼬댁! 매달린 닭 때문에 느려져요"),
                "tire" => ("타이어 조심!", "굴러온 타이어에 쾅"),
                "muscleman" => ("근육맨과 정면충돌!", "단단하네요… 라이더님 괜찮으세요?"),
                "celebrity" => ("팬들에게 밀려났어요", "연예인 인파 속은 위험해요"),
                "boxercat" => ("고양이 복서의 원투!", "냥펀치는 생각보다 셉니다"),
                "monkey" => ("원숭이에게 잡혔어요!", "어디로 데려가는 거예요?!"),
                "bed" => ("침대가 굴러와요!", "집주인을 깨우면 멈춰요"),
                "cargo" => ("이삿짐이 날아왔어요!", "떨어지는 짐을 피하세요"),
                "truck" => ("이삿짐 트럭에 치였어요!", "트럭은 절대 멈추지 않아요"),
                "car" => ("쾅! 차에 부딪혔어요", "라이더님 괜찮으세요? 차도는 조심!"),
                "wreck" => ("날아온 차에 맞았어요!", "이삿짐 트럭이 날린 차예요"),
                "pedestrian" => ("날아온 행인과 쾅!", "펀치는 적당히 날려요"),
                "angry_pedestrian" => ("화난 행인의 반격!", "치고 지나가면 쫓아와요"),
                "angry_fan" => ("성난 팬들의 응징!", "팬을 건드리면 큰일 나요"),
                "angry_celebrity" => ("스타의 주먹!", "연예인도 화나면 무서워요"),
                "angry_recipient" => ("손님이 화났어요!", "음식 없이 때리면 안 되죠"),
                "meteor" => ("운석에 맞았어요!", "경고 안에 벗어나지 못했어요"),
                _ => ("으악! 사고가 났어요", "천천히 일어나요"),
            };
            Notify(Tone.Warn, head, body);
        }

        private void OnCelebrity()
        {
            // Appearance alone is not a hit; the crowd's actual impact arrives through OnAccident.
            if (!enableSituationHud) Notify(Tone.Warn, "연예인 등장!", "팬들이 몰려와요, 밀리지 않게 조심!");
        }

        private void OnPigeonFlock(float seconds)
        {
            if (enableSituationHud) ShowComic(ComicKind.Pigeon);
            else Notify(Tone.Warn, "비둘기 떼가 몰려와요!", $"{seconds:0}초 동안 앞이 잘 안 보여요");
        }

        private void OnFoodTheftBlocked()
            => Notify(Tone.Done, "도둑을 막아냈다!", "도둑 잡기로 음식 탈취를 막았어요");

        private void OnMeteorMessage(string text)
        {
            // The warning card must stay until the impact, not the usual five seconds. C refreshes its seconds.
            meteorNote = Push(Tone.Warn, "운석 경고", text, false, meteorEvent != null ? meteorEvent.WarningSeconds + 0.1f : 0f);
            meteorShownSeconds = -1;
        }

        private void OnDinosaurMessage(string text) => Notify(Tone.Warn, "공룡 출현!", text);

        private void OnMeteorStruck(string text)
        {
            meteorNote = null;
            meteorShownSeconds = -1;
            Notify(Tone.Warn, "운석 낙하!", text);
        }

        // The truck event's own lines, as they are.
        private void OnTruckMessage(string text)
        {
            if (enableSituationHud)
            {
                if (text.Contains("보상")) Notify(Tone.Money, "돌발 상황 보상", text);
                // Truck impacts arrive through OnAccident; announcements do not produce comic reactions.
                return;
            }
            var tone = text.Contains("보상") ? Tone.Money : text.Contains("떠났") ? Tone.Done : Tone.Warn;
            Notify(tone, "이삿짐 트럭 대참사", text);
        }
    }
}
