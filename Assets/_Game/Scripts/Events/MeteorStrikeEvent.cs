using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Stages 1-5 of the meteor strikes (design doc 8.9): picks a three- or four-way junction, schedules a chain of strikes for the
    // day, warns by phone, then spawns the site, closes the junction to traffic and hits the rider. The phone map reads
    // the marked footprint; the developer tools can also start the warning at once. Every number here is a test value.
    public sealed class MeteorStrikeEvent : MonoBehaviour
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private TrafficNetwork traffic;
        [SerializeField] private RoadNetwork roads;
        [SerializeField] private MeteorStrikeSettings settings;

        // Two approaches this close in heading are the same arm.
        private const float ArmMergeAngle = 25f;

        [Serializable] private struct Edge { public int a, b; }

        [Serializable] private sealed class GraphData
        {
            public Vector2 worldMinimum, worldSize;
            public Vector2[] nodes;
            public Edge[] edges;
        }

        private struct Arm
        {
            public Vector2 centre;
            public Vector2 forward;
            public Vector2 side;
            public float halfWidth;
            public float sidewalk;
        }

        private struct Candidate
        {
            public int arms;
            public Vector3 centre;
            public Vector2[] footprint;
        }

        private RoadSurface[] roadList = Array.Empty<RoadSurface>();
        private GraphData graph;
        private bool graphLoaded;
        private bool graphWarning;
        private System.Random random;
        private int day;
        private bool rolled;
        private readonly List<double> scheduled = new List<double>(5);
        private int nextStrike;
        private double lastImpactElapsed = double.NegativeInfinity;
        private bool HasPendingStrike => nextStrike < scheduled.Count;
        private readonly List<LandedSite> landed = new List<LandedSite>(5);
        private struct LandedSite
        {
            public MeteorSite site;
            public MeteorCloudPuffs clouds;
            public MeteorImpactVisual impact;
            public MeteorAftermathVisual aftermath;
        }

        private double NextImpactTime => Math.Max(scheduled[nextStrike], lastImpactElapsed + settings.MinimumStrikeGap);
        private double impactAt;
        private float evacuationLingerUntil, warningEvacuationRadius;
        private bool urgentWarning;
        private double nextWarningSoundAt;
        private bool warningActive;
        private bool attemptedToday;
        private int strikesToday;
        private string lastFailure = "";
        private Vector3 siteCentre;
        private Vector2[] siteFootprint = Array.Empty<Vector2>();
        private Vector2[] siteMapFootprint = Array.Empty<Vector2>();
        private int siteArms;
        private MeteorSite siteObject;
        private MeteorSite preparedSite;
        private Coroutine sitePreparation;
        private MeteorWarningVisual warningVisual;
        private MeteorImpactVisual impactVisual;
        private MeteorAftermathVisual aftermathVisual;
        private MeteorCloudPuffs cloudVisual;
        private MeteorGround ground;
        private ThirdPersonCamera followCamera;
        private Bounds roadBounds;
        private bool roadBoundsBuilt;
        private DisasterDanger evacuation;

        public bool HasStruckToday => strikesToday > 0;
        public MeteorStrikeSettings Settings => settings;
        public Vector3 SiteCentre => siteCentre;
        public MeteorSite Site => siteObject;
        public IReadOnlyList<Vector2> SiteFootprint => siteFootprint;
        // The phone map marks the site as soon as the warning fixes it, and reads the site's tested blocked polygon after
        // impact. Both disappear when the day resets or the warning is cancelled.
        public bool IsWarning => warningActive;
        public bool HasMapMark => MapMarkCount > 0;
        public int MapMarkCount => landed.Count + (warningActive || siteObject != null ? 1 : 0);
        public int MapRevision { get; private set; }
        public Vector3 MapCentre => warningActive || siteObject != null || landed.Count == 0
            ? siteCentre : landed[landed.Count - 1].site.Centre;

        public Vector3 MapMarkCentre(int index) => index < landed.Count ? landed[index].site.Centre : siteCentre;
        public bool IsWarningMark(int index) => warningActive && index == landed.Count;
        private IReadOnlyList<Vector2> MapMarkFootprint(int index)
            => index < landed.Count ? landed[index].site.BlockedFootprint : MapFootprint;

        internal bool MapContains(Vector2 point)
        {
            for (int i = 0; i < MapMarkCount; i++)
                if (MeteorFootprint.Contains(point, MapMarkFootprint(i))) return true;
            return false;
        }

        internal bool MapCrosses(Vector2 from, Vector2 to)
        {
            for (int i = 0; i < MapMarkCount; i++)
                if (MeteorFootprint.Crosses(from, to, MapMarkFootprint(i))) return true;
            return false;
        }
        public IReadOnlyList<Vector2> MapFootprint
        {
            get
            {
                if (siteObject != null) return siteObject.BlockedFootprint;
                if (warningActive) return siteMapFootprint;
                return landed.Count > 0 ? landed[landed.Count - 1].site.BlockedFootprint : Array.Empty<Vector2>();
            }
        }
        public int ClosedTrafficPaths => traffic != null ? traffic.ClosedPathCount : 0;
        public float WarningSeconds => settings != null ? settings.WarningSeconds : 0f;
        public float WarningRemainingSeconds => warningActive
            ? Mathf.Max(0f, (float)(impactAt - Time.timeAsDouble)) : 0f;
        // The phone card repeats this each second while the warning runs.
        public string WarningText => warningActive
            ? BuildWarningText(Mathf.CeilToInt(WarningRemainingSeconds)) : "";
        public event Action<string> Announced;
        public event Action<string> Struck;

        public string Status
        {
            get
            {
                if (!enabled) return "꺼짐 (세션·교통·도로·설정 연결 확인)";
                if (session == null || session.Progress == null) return "진행 정보 없음";
                int today = session.Progress.Day;
                if (warningActive) return $"{today}일차 · 경고 {WarningRemainingSeconds:0.0}초 · {DescribeSite()}";
                if (today < settings.UnlockDay) return $"{today}일차 · {settings.UnlockDay}일차부터 등장";
                if (!session.HasDayStarted) return $"{today}일차 · 하루 시작 전";
                if (!rolled) return $"{today}일차 · 오늘 낙하 판정 전";
                float chance = settings.ChanceForDay(today);
                if (HasPendingStrike)
                {
                    double left = Math.Max(0d, NextImpactTime - session.DayElapsedSeconds);
                    return $"{today}일차 · 낙하 {strikesToday}회 · 다음 낙하 {left:0}초 뒤";
                }
                if (strikesToday > 0)
                {
                    string reason = string.IsNullOrEmpty(lastFailure) ? "" : $" · {lastFailure}";
                    return $"{today}일차 · 낙하 {strikesToday}회 · 통제 경로 {ClosedTrafficPaths}개{reason}";
                }
                if (attemptedToday) return $"{today}일차 · 오늘은 낙하 없음 ({lastFailure})";
                return $"{today}일차 · 오늘은 낙하 없음 ({chance * 100f:0}%)";
            }
        }

        private void Awake()
        {
            if (session == null || traffic == null || roads == null || settings == null)
            {
                Debug.LogWarning("Meteor strikes need the session, traffic network, road network and settings (Delivery Rider/Apply Meteor Strikes).", this);
                enabled = false;
                return;
            }
            roadList = new List<RoadSurface>(roads.Roads).ToArray();
            if (roadList.Length == 0)
            {
                Debug.LogWarning("Meteor strikes found no roads to measure junctions with.", this);
                enabled = false;
                return;
            }
            random = settings.RandomEachRun ? new System.Random() : new System.Random(settings.Seed);
            followCamera = Camera.main != null ? Camera.main.GetComponent<ThirdPersonCamera>() : FindFirstObjectByType<ThirdPersonCamera>();
            day = session.Progress != null ? session.Progress.Day : 1;
            evacuation = gameObject.AddComponent<DisasterDanger>();
        }

        private void Update()
        {
            if (evacuationLingerUntil > 0f && Time.time >= evacuationLingerUntil)
            { evacuationLingerUntil = 0f; evacuation?.Clear(); }
            if (session.Progress == null) return;
            if (session.Progress.Day != day) ResetDay(session.Progress.Day);
            if (warningActive)
            {
                if (session.IsDayClosed || session.IsSettled) { CancelWarning(); return; }
                if (Time.timeAsDouble >= impactAt) { Impact(); return; }
                if (!urgentWarning && WarningRemainingSeconds <= 3f)
                {
                    urgentWarning = true;
                    evacuation.Set(siteCentre, Vector3.zero, 0f, warningEvacuationRadius);
                }
                if (Time.timeAsDouble >= nextWarningSoundAt) PlayWarningSound();
                return;
            }
            if (!rolled)
            {
                if (session.HasDayStarted && !session.IsDayClosed && !session.IsSettled) Roll();
                return;
            }
            if (!HasPendingStrike || sitePreparation != null || strikesToday >= settings.MaxPerDay) return;
            if (session.IsDayClosed || session.IsSettled) { StopSchedule(); return; }
            double elapsed = session.DayElapsedSeconds;
            double when = NextImpactTime;
            double lateLimit = settings.StrikeWindow.y * session.DayLengthSeconds;
            if (Math.Max(when, elapsed + settings.WarningSeconds) > lateLimit)
            {
                StopSchedule("전반부에 남은 경고 시간이 부족합니다.");
                return;
            }
            if (elapsed >= when - settings.WarningSeconds)
            {
                nextStrike++;
                BeginWarning(when);
            }
        }

        private void ResetDay(int today)
        {
            evacuationLingerUntil = 0f;
            if (evacuation != null) evacuation.Clear();
            day = today;
            rolled = false;
            scheduled.Clear();
            nextStrike = 0;
            lastImpactElapsed = double.NegativeInfinity;
            attemptedToday = false;
            strikesToday = 0;
            warningActive = false;
            ClearWarningVisual();
            ClearImpactVisual();
            ClearCloudVisual();
            impactAt = 0d;
            lastFailure = "";
            ClearSite();
            ClearLandedSites();
            if (traffic != null) traffic.ClearMeteorClosure();
            siteFootprint = siteMapFootprint = Array.Empty<Vector2>();
            MapRevision++;
        }

        private void Roll()
        {
            rolled = true;
            var window = settings.StrikeWindow;
            double earliest = Math.Max(window.x * session.DayLengthSeconds, session.DayElapsedSeconds + settings.WarningSeconds);
            double latest = window.y * session.DayLengthSeconds;
            BuildSchedule(scheduled, random, settings.MaxPerDay, earliest, latest,
                Math.Max(settings.MinimumStrikeGap, settings.WarningSeconds), settings.ChanceForDay(day), settings.FollowUpChanceForDay(day));
        }

        internal static void BuildSchedule(List<double> times, System.Random rng, int maxCount,
            double earliest, double latest, double gap, double firstChance, double repeatChance)
        {
            times.Clear();
            if (maxCount < 1 || earliest > latest || firstChance <= 0d || rng.NextDouble() >= firstChance) return;
            int count = 1;
            while (count < maxCount && earliest + count * gap <= latest && repeatChance > 0d && rng.NextDouble() < repeatChance)
            {
                count++;
                repeatChance *= 0.5d;
            }
            // Sort random offsets inside the remaining slack, then insert the required gaps.
            double slack = Math.Max(0d, latest - earliest - (count - 1) * gap);
            for (int i = 0; i < count; i++) times.Add(rng.NextDouble() * slack);
            times.Sort();
            for (int i = 0; i < count; i++) times[i] += earliest + i * gap;
        }

        private void StopSchedule(string reason = "")
        {
            nextStrike = scheduled.Count;
            lastFailure = reason;
        }

        // Developer tools: start the warning now, whatever the day, time or delivery stage.
        public bool StrikeNow()
        {
            if (!enabled || !isActiveAndEnabled || session.Progress == null) return false;
            if (warningActive || sitePreparation != null) { lastFailure = "이미 경고 또는 지형 준비 중입니다."; return false; }
            if (strikesToday >= settings.MaxPerDay) { lastFailure = "오늘 최대 낙하 횟수에 도달했습니다."; return false; }
            StopSchedule();
            BeginWarning(session.DayElapsedSeconds + settings.WarningSeconds);
            if (!warningActive) return false;
            Debug.Log($"Meteor warning (dev tools): {DescribeSite()}.", this);
            return true;
        }

        // The site and its blocked footprint are fixed before the warning; the site itself appears at impact.
        private void BeginWarning(double when)
        {
            rolled = true;
            ArchiveCurrentSite();
            if (!TryFindCandidate(out var site, out string reason))
            {
                attemptedToday = true;
                StopSchedule(reason);
                Debug.Log("Meteor strike skipped: " + reason, this);
                return;
            }
            evacuationLingerUntil = 0f;
            attemptedToday = true;
            lastFailure = "";
            siteArms = site.arms;
            siteCentre = site.centre;
            siteFootprint = site.footprint;
            siteMapFootprint = MeteorSite.BlockedOutline(site.footprint, settings.FootprintMargin);
            ground = new MeteorGround(siteCentre, settings.GroundMask);
            var cloudObject = new GameObject("MeteorClouds");
            cloudVisual = cloudObject.AddComponent<MeteorCloudPuffs>();
            cloudVisual.Initialize(settings, ground, siteCentre, siteMapFootprint);
            // Natural strikes use the day schedule, but a developer warning can start before departure.
            // Share one scaled-time deadline with the visual, HUD and sound; pauses stop them together.
            impactAt = Time.timeAsDouble + Math.Max(settings.WarningSeconds, when - session.DayElapsedSeconds);
            warningActive = true;
            MapRevision++;
            warningEvacuationRadius = Mathf.Max(settings.EvacuationRadius, FootprintRadius() + 3f);
            urgentWarning = false;
            evacuation.Set(siteCentre, Vector3.zero, 0f, warningEvacuationRadius, urgent: false);
            CreateWarningVisual();
            var preparation = StartCoroutine(PrepareSite());
            if (!warningActive) return; // Preparation can fail before its first yield.
            sitePreparation = preparation;
            PlayWarningSound();
            Announced?.Invoke(BuildWarningText(Mathf.CeilToInt(WarningRemainingSeconds)));
            Debug.Log($"Meteor warning: {DescribeSite()} · impact in {WarningRemainingSeconds:0.0}s.", this);
        }

        // C: a low 3D pulse from the junction, reusing the explosion clip at a low pitch, once every interval.
        private void PlayWarningSound()
        {
            var audio = AudioManager.Instance;
            if (audio != null) audio.PlaySFX3D(settings.WarningSoundId, siteCentre);
            nextWarningSoundAt = Time.timeAsDouble + settings.WarningSoundIntervalSeconds;
        }

        private void Impact()
        {
            warningActive = false;
            ClearWarningVisual();
            strikesToday++;
            lastImpactElapsed = session.DayElapsedSeconds;
            MapRevision++;
            SpawnImpactEffects();
            int closedPaths = traffic != null ? traffic.CloseAt(siteCentre) : -1;
            if (closedPaths < 0) Debug.LogWarning("Meteor traffic closure: no traffic junction at the site.", this);
            SpawnSite();
            evacuation.Set(siteCentre, Vector3.zero, 0f, FootprintRadius() + 3f);
            evacuationLingerUntil = Time.time + DisasterDanger.SafeSeconds;
            HitRider();
            Struck?.Invoke(ImpactText());
            Debug.Log($"Meteor strike: {DescribeSite()} · traffic paths closed {Mathf.Max(0, closedPaths)}.", this);
        }

        // B: flash, shockwave, dust, explosion sound and the distance-scaled shake. The dust covers the site walls
        // switching on after RevealSeconds. The shake is added before the crash so the camera keeps the larger one.
        private float FootprintRadius()
        {
            float radius = 0f;
            var centre = new Vector2(siteCentre.x, siteCentre.z);
            foreach (var point in siteMapFootprint) radius = Mathf.Max(radius, Vector2.Distance(point, centre));
            return radius;
        }

        private void SpawnImpactEffects()
        {
            ClearImpactVisual();
            if (cloudVisual != null) cloudVisual.BeginImpact(preparedSite);
            var go = new GameObject("MeteorImpact");
            impactVisual = go.AddComponent<MeteorImpactVisual>();
            impactVisual.Begin(siteCentre, settings, ground);
            var aftermath = new GameObject("MeteorAftermath");
            aftermathVisual = aftermath.AddComponent<MeteorAftermathVisual>();
            aftermathVisual.Begin(siteCentre, settings, ground);
            var player = session.Player;
            if (player != null && FlatDistance(player.position, siteCentre) <= settings.ImpactEdgeFlashDistance)
                MeteorEdgeFlash.Spawn(settings.ImpactEdgeFlashSeconds, settings.ImpactEdgeFlashAlpha);
            var audio = AudioManager.Instance;
            if (audio != null) audio.PlaySFX3D(settings.ImpactSoundId, siteCentre);
            if (followCamera == null && Camera.main != null) followCamera = Camera.main.GetComponent<ThirdPersonCamera>();
            if (followCamera == null || session.Player == null) return;
            float impulse = settings.ImpactShakeAt(FlatDistance(session.Player.position, siteCentre));
            if (impulse > 0f) followCamera.Shake(impulse, settings.ImpactShakeSeconds);
        }

        private void ClearImpactVisual()
        {
            if (impactVisual != null) Destroy(impactVisual.gameObject);
            impactVisual = null;
            if (aftermathVisual != null) Destroy(aftermathVisual.gameObject);
            aftermathVisual = null;
        }

        private void ClearCloudVisual()
        {
            if (cloudVisual != null)
            {
                cloudVisual.gameObject.SetActive(false);
                Destroy(cloudVisual.gameObject);
            }
            cloudVisual = null;
        }

        // The existing accident flow: close the map first, then let TryHazardCrash launch the rider.
        private void HitRider()
        {
            var player = session.Player;
            if (player == null) return;
            var rider = player.GetComponent<RiderMotor>();
            if (rider == null) return;
            var offset = Flat(player.position - siteCentre);
            if (offset.sqrMagnitude > settings.DamageRadius * settings.DamageRadius) return;
            session.CloseMapForAccident();
            var direction = offset.sqrMagnitude > 0.01f ? offset.normalized : -Flat(player.forward);
            if (direction.sqrMagnitude < 0.01f) direction = Vector2.up;
            var impulse = new Vector3(direction.x, 0f, direction.y) * settings.HitSpeed + Vector3.up * settings.HitLift;
            rider.TryHazardCrash(this, impulse, settings.CrashRecoverySeconds);
        }

        private void CancelWarning(string reason = "하루가 끝나 경고를 취소했습니다.")
        {
            if (evacuation != null) evacuation.Clear();
            warningActive = false;
            ClearWarningVisual();
            ClearCloudVisual();
            ClearSite();
            impactAt = 0d;
            siteFootprint = siteMapFootprint = Array.Empty<Vector2>();
            StopSchedule(reason);
            MapRevision++;
            Debug.Log("Meteor warning cancelled: " + reason, this);
        }

        private string BuildWarningText(int seconds)
        {
            string name = SiteName();
            return string.IsNullOrEmpty(name) ? $"{seconds}초 뒤 낙하! 지금 교차로를 벗어나세요"
                : $"{seconds}초 뒤 낙하! {name} 교차로를 벗어나세요";
        }

        private string ImpactText()
        {
            string name = SiteName();
            return string.IsNullOrEmpty(name) ? "운석이 떨어졌어요! 이 교차로는 오늘 지나갈 수 없어요"
                : $"운석 낙하! {name} 교차로는 오늘 지나갈 수 없어요";
        }

        private string SiteName()
        {
            if (session == null) return null;
            string zone = session.ZoneMap != null ? session.ZoneMap.ZoneAt(siteCentre) : null;
            return session.RouteTable != null && !string.IsNullOrEmpty(zone) ? session.RouteTable.ZoneName(zone) : null;
        }

        private void CreateWarningVisual()
        {
            ClearWarningVisual();
            var go = new GameObject("MeteorWarning");
            warningVisual = go.AddComponent<MeteorWarningVisual>();
            warningVisual.Begin(siteCentre, siteMapFootprint, impactAt, settings, session, ground);
            if (cloudVisual != null) cloudVisual.SetWarning(warningVisual);
        }

        private void ClearWarningVisual()
        {
            if (warningVisual == null) return;
            warningVisual.gameObject.SetActive(false);
            Destroy(warningVisual.gameObject);
            warningVisual = null;
        }

        private IEnumerator PrepareSite()
        {
            var go = new GameObject("MeteorSite");
            preparedSite = go.AddComponent<MeteorSite>();
            go.SetActive(false);
            // Drive our nested iterators explicitly so a failure in copying, baking or fence construction reaches
            // the event. Otherwise Unity can abandon a child while leaving an inactive, never-ready site behind.
            var work = new Stack<IEnumerator>();
            var budget = new MeteorPreparationBudget(settings.PreparationFrameMilliseconds);
            work.Push(preparedSite.Prepare(siteCentre, siteFootprint, settings, session, ground, budget));
            // LIFO: the small visual pool is ready first, then terrain/fence work continues under the same budget.
            if (cloudVisual != null) work.Push(cloudVisual.Prepare(siteMapFootprint, budget));
            Exception failure = null;
            try
            {
                while (work.Count > 0)
                {
                    object next = null;
                    try
                    {
                        var current = work.Peek();
                        if (!current.MoveNext())
                        {
                            work.Pop();
                            (current as IDisposable)?.Dispose();
                            continue;
                        }
                        next = current.Current;
                    }
                    catch (Exception exception) { failure = exception; break; }
                    if (next is IEnumerator child) work.Push(child);
                    else yield return next;
                }
            }
            finally
            {
                while (work.Count > 0) (work.Pop() as IDisposable)?.Dispose();
            }
            sitePreparation = null;
            if (failure != null)
            {
                if (warningActive) CancelWarning("지형 준비에 실패해 경고를 취소했습니다.");
                else
                {
                    if (evacuation != null) evacuation.Clear();
                    ClearCloudVisual();
                    ClearSite();
                    siteFootprint = siteMapFootprint = Array.Empty<Vector2>();
                    StopSchedule("지형 준비에 실패해 남은 낙하를 취소했습니다.");
                    MapRevision++;
                    if (traffic != null)
                    {
                        traffic.ClearMeteorClosure();
                        foreach (var previous in landed) traffic.CloseAt(previous.site.Centre);
                    }
                }
                Debug.LogException(failure, this);
            }
        }

        private void SpawnSite()
        {
            // Do not block the impact frame if a short warning ends before preparation finishes.
            // The impact still happens now; the hidden site reveals itself as soon as it is ready.
            siteObject = preparedSite;
            preparedSite = null;
            if (siteObject != null) siteObject.Show();
        }

        private void ArchiveCurrentSite()
        {
            if (siteObject == null) return;
            landed.Add(new LandedSite { site = siteObject, clouds = cloudVisual, impact = impactVisual, aftermath = aftermathVisual });
            siteObject = null;
            cloudVisual = null;
            impactVisual = null;
            aftermathVisual = null;
        }

        private void ClearLandedSites()
        {
            // Later craters can snapshot another crater's edited road mesh. Restore newest to oldest.
            for (int i = landed.Count - 1; i >= 0; i--)
            {
                var saved = landed[i];
                if (saved.site != null)
                {
                    saved.site.Release();
                    Destroy(saved.site.gameObject);
                }
                if (saved.clouds != null) { saved.clouds.gameObject.SetActive(false); Destroy(saved.clouds.gameObject); }
                if (saved.impact != null) Destroy(saved.impact.gameObject);
                if (saved.aftermath != null) Destroy(saved.aftermath.gameObject);
            }
            landed.Clear();
        }

        private void ClearSite()
        {
            if (sitePreparation != null) StopCoroutine(sitePreparation);
            sitePreparation = null;
            if (preparedSite != null)
            {
                preparedSite.Release();
                Destroy(preparedSite.gameObject);
            }
            preparedSite = null;
            if (siteObject != null)
            {
                siteObject.Release();
                Destroy(siteObject.gameObject);
            }
            siteObject = null;
        }

        private void OnDisable() { if (evacuation != null) evacuation.Clear(); }
        private void OnDestroy()
        {
            if (evacuation != null) evacuation.Clear();
            ClearWarningVisual();
            ClearImpactVisual();
            ClearCloudVisual();
            ClearSite();
            ClearLandedSites();
            if (traffic != null) traffic.ClearMeteorClosure();
        }

        private bool TryFindCandidate(out Candidate site, out string reason)
        {
            var candidates = new List<Candidate>();
            var open = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
            for (int junction = 0; junction < traffic.JunctionCount; junction++)
            {
                var centre = traffic.JunctionCenter(junction);
                int arms = CountArms(junction);
                if (arms < 3) continue;
                if (!open.PointOpen(centre)) continue;
                if (!ClearOfOrder(centre)) continue;
                var footprint = BuildFootprint(junction);
                if (footprint == null) continue;
                var blockedFootprint = MeteorSite.BlockedOutline(footprint, settings.FootprintMargin);
                if (OverlapsLandedSite(blockedFootprint) || !KeepsPlacesReachable(centre, blockedFootprint)) continue;
                candidates.Add(new Candidate { arms = arms, centre = centre, footprint = footprint });
            }
            if (candidates.Count == 0)
            {
                site = default;
                reason = "조건을 만족하는 교차로가 없습니다 (3팔 이상·열린 구역·주문 지점 15m·도달성).";
                return false;
            }
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            }
            site = candidates[0];
            reason = "";
            return true;
        }

        private bool OverlapsLandedSite(IReadOnlyList<Vector2> polygon)
        {
            foreach (var saved in landed)
            {
                var previous = saved.site.BlockedFootprint;
                if (previous.Count > 0 && MeteorFootprint.Contains(previous[0], polygon)) return true;
                for (int i = 0; i < polygon.Count; i++)
                    if (MeteorFootprint.Crosses(polygon[i], polygon[(i + 1) % polygon.Count], previous)) return true;
            }
            return false;
        }

        private bool CrossesLandedSite(Vector2 a, Vector2 b)
        {
            foreach (var saved in landed)
                if (MeteorFootprint.Crosses(a, b, saved.site.BlockedFootprint)) return true;
            return false;
        }

        private bool ClearOfOrder(Vector3 centre)
        {
            var order = session.ActiveOrder;
            if (order == null) return true;
            float clearance = settings.OrderPointClearance;
            if (order.PickupPoint != null && FlatDistance(centre, order.PickupPoint.position) < clearance) return false;
            if (order.DestinationPoint != null && FlatDistance(centre, order.DestinationPoint.position) < clearance) return false;
            return true;
        }

        // The baked connector links identify approaches; nearby junctions must not contribute their arms.
        private bool Approaches(TrafficPath path, int junction)
        {
            if (path.IsConnector || path.points == null || path.points.Length < 2) return false;
            foreach (int next in path.next)
                if (next >= 0 && next < traffic.PathCount && traffic.Path(next).junction == junction) return true;
            return false;
        }

        // Headings of the actual approaches, merged by angle: a dead end has one arm, a T three and a crossing four.
        private int CountArms(int junction)
        {
            var headings = new List<Vector2>(6);
            float cos = Mathf.Cos(ArmMergeAngle * Mathf.Deg2Rad);
            for (int i = 0; i < traffic.PathCount; i++)
            {
                var path = traffic.Path(i);
                if (!Approaches(path, junction)) continue;
                var end = path.points[path.points.Length - 1];
                var forward = Flat(end) - Flat(path.points[path.points.Length - 2]);
                if (forward.sqrMagnitude < 0.01f) continue;
                forward.Normalize();
                bool seen = false;
                foreach (var other in headings)
                    if (Vector2.Dot(other, forward) >= cos) { seen = true; break; }
                if (!seen) headings.Add(forward);
            }
            return headings.Count;
        }

        // The whole junction: the stop line of every approach stretched to the outer sidewalk edge, and the outer
        // corner where two neighbouring approaches meet. Areas are in world xz.
        private Vector2[] BuildFootprint(int junction)
        {
            var centre = traffic.JunctionCenter(junction);
            var arms = new List<Arm>(6);
            for (int i = 0; i < traffic.PathCount; i++)
            {
                var path = traffic.Path(i);
                if (!Approaches(path, junction)) continue;
                var end = path.points[path.points.Length - 1];
                var forward = Flat(end) - Flat(path.points[path.points.Length - 2]);
                if (forward.sqrMagnitude < 0.01f) continue;
                forward.Normalize();
                var road = NearestRoad(end);
                if (road == null) continue;
                var side = new Vector2(-forward.y, forward.x);
                // The lane runs half a carriageway to one side of the road's centre line.
                float half = road.HalfWidth * 0.5f;
                var a = Flat(end) + side * half;
                var b = Flat(end) - side * half;
                var line = road.DistanceToCentre(Flat3(a)) <= road.DistanceToCentre(Flat3(b)) ? a : b;
                // Expanded-map route metadata has no sidewalk geometry, although the physical map has walkable edges.
                float sidewalk = Mathf.Max(road.SidewalkWidth, settings.MinimumSidewalkWidth);
                arms.Add(new Arm { centre = line, forward = forward, side = side, halfWidth = road.HalfWidth, sidewalk = sidewalk });
            }
            if (arms.Count < 3) return null;

            var points = new List<Vector2>(arms.Count * 3);
            foreach (var arm in arms)
            {
                float reach = arm.halfWidth + arm.sidewalk;
                points.Add(arm.centre + arm.side * reach);
                points.Add(arm.centre - arm.side * reach);
            }
            var centreFlat = Flat(centre);
            var order = new List<int>(arms.Count);
            for (int i = 0; i < arms.Count; i++) order.Add(i);
            order.Sort((x, y) => Mathf.Atan2(arms[x].centre.y - centreFlat.y, arms[x].centre.x - centreFlat.x)
                .CompareTo(Mathf.Atan2(arms[y].centre.y - centreFlat.y, arms[y].centre.x - centreFlat.x)));
            for (int i = 0; i < order.Count; i++)
            {
                int a = order[i], b = order[(i + 1) % order.Count];
                var first = OuterLine(arms[a], arms[b]);
                var second = OuterLine(arms[b], arms[a]);
                if (LineHit(first.point, first.direction, second.point, second.direction, out var corner)
                    && (corner - centreFlat).sqrMagnitude < 60f * 60f) points.Add(corner);
            }
            var hull = Hull(points);
            return hull.Count >= 3 ? hull.ToArray() : null;
        }

        private static (Vector2 point, Vector2 direction) OuterLine(Arm arm, Arm other)
        {
            float sign = Vector2.Dot(arm.side, other.centre - arm.centre) >= 0f ? 1f : -1f;
            return (arm.centre + arm.side * (arm.halfWidth + arm.sidewalk) * sign, arm.forward);
        }

        private static bool LineHit(Vector2 p1, Vector2 d1, Vector2 p2, Vector2 d2, out Vector2 hit)
        {
            float denominator = d1.x * d2.y - d1.y * d2.x;
            hit = default;
            if (Mathf.Abs(denominator) < 1e-4f) return false;
            var offset = p2 - p1;
            float t = (offset.x * d2.y - offset.y * d2.x) / denominator;
            hit = p1 + d1 * t;
            return true;
        }

        private static List<Vector2> Hull(List<Vector2> points)
        {
            points.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            var hull = new List<Vector2>(points.Count * 2);
            foreach (var point in points)
            {
                while (hull.Count >= 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], point) <= 0f) hull.RemoveAt(hull.Count - 1);
                hull.Add(point);
            }
            int lower = hull.Count + 1;
            for (int i = points.Count - 2; i >= 0; i--)
            {
                var point = points[i];
                while (hull.Count >= lower && Cross(hull[hull.Count - 2], hull[hull.Count - 1], point) <= 0f) hull.RemoveAt(hull.Count - 1);
                hull.Add(point);
            }
            if (hull.Count > 1) hull.RemoveAt(hull.Count - 1);
            return hull;
        }

        private static float Cross(Vector2 a, Vector2 b, Vector2 c)
            => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

        private RoadSurface NearestRoad(Vector3 point)
        {
            RoadSurface best = null;
            float closest = 20f;
            foreach (var road in roadList)
            {
                if (road == null || road.Kind != RoadKind.Main) continue;
                if (road.Footprint.size == Vector3.zero) road.UpdateFootprint();
                if (!road.FootprintContains(point, 24f)) continue;
                float distance = road.DistanceToCentre(point);
                if (distance < closest) { closest = distance; best = road; }
            }
            return best;
        }

        // This is the already-expanded outline used by the fence, wall, warning and map. Never add the margin twice.
        // Every open shop/door must stay outside it, even when this scene has no usable route graph.
        private bool KeepsPlacesReachable(Vector3 centre, Vector2[] footprint)
        {
            var map = LoadGraph();
            if (map == null) return landed.Count == 0 && AllPlacesReachable(null, null, null, footprint);
            if (!GraphCovers(map, centre) || !GraphMatchesRoads(map))
            {
                WarnGraphOnce();
                return landed.Count == 0 && AllPlacesReachable(null, null, null, footprint);
            }

            // Traffic closures stop cars entering a junction; they do not add walls along the approach roads.
            // The rider and phone route share only the physical footprint and today's closed zones.
            var blocked = new bool[map.edges.Length];
            for (int i = 0; i < blocked.Length; i++)
            {
                var edge = map.edges[i];
                blocked[i] = MeteorFootprint.Crosses(map.nodes[edge.a], map.nodes[edge.b], footprint)
                    || CrossesLandedSite(map.nodes[edge.a], map.nodes[edge.b])
                    || CrossesClosedZone(map.nodes[edge.a], map.nodes[edge.b]);
            }

            var player = session.Player != null ? session.Player.position : centre;
            var from = Flat(player);
            int start = NearestOpenEdge(map, blocked, from, out var entry);
            if (start < 0) return false;
            // A rider already in the warning area may leave it during the warning. Validate the remaining network
            // from its nearest open edge, rather than forbidding strikes that could actually hit the rider.
            bool escaping = MeteorFootprint.Contains(from, footprint);
            if (CrossesLandedSite(from, entry) || (!escaping && MeteorFootprint.Crosses(from, entry, footprint))) return false;
            var seen = new bool[map.nodes.Length];
            var queue = new Queue<int>();
            var startEdge = map.edges[start];
            seen[startEdge.a] = seen[startEdge.b] = true;
            queue.Enqueue(startEdge.a);
            queue.Enqueue(startEdge.b);
            while (queue.Count > 0)
            {
                int node = queue.Dequeue();
                for (int i = 0; i < map.edges.Length; i++)
                {
                    if (blocked[i]) continue;
                    var edge = map.edges[i];
                    int other = edge.a == node ? edge.b : edge.b == node ? edge.a : -1;
                    if (other < 0 || seen[other]) continue;
                    seen[other] = true;
                    queue.Enqueue(other);
                }
            }
            if (landed.Count > 0 && session.ActiveOrder != null && session.Target != null
                && !ReachesPoint(map, blocked, seen, session.Target.position, footprint)) return false;
            return AllPlacesReachable(map, blocked, seen, footprint);
        }

        private bool AllPlacesReachable(GraphData map, bool[] blocked, bool[] seen, Vector2[] footprint)
        {
            var table = session.RouteTable;
            var shops = session.ShopPoints;
            for (int i = 0; i < shops.Count; i++)
            {
                if (shops[i] == null) continue;
                string zone = table != null && table.IsValid && i < table.ShopCount ? table.ShopZone(i) : null;
                if (zone != null && !session.IsZoneOpen(zone)) continue;
                if (!ReachesPoint(map, blocked, seen, shops[i].position, footprint)) return false;
            }
            var doors = session.DoorPoints;
            for (int i = 0; i < doors.Count; i++)
            {
                if (doors[i] == null) continue;
                string zone = table != null && table.IsValid && i < table.DoorCount ? table.DoorZone(i) : null;
                if (zone != null && !session.IsZoneOpen(zone)) continue;
                if (!ReachesPoint(map, blocked, seen, doors[i].position, footprint)) return false;
            }
            return true;
        }

        private bool ReachesPoint(GraphData map, bool[] blocked, bool[] seen, Vector3 point, Vector2[] footprint)
        {
            var flat = Flat(point);
            if (MeteorFootprint.Contains(flat, footprint)) return false;
            if (map == null) return true;
            int bestEdge = NearestOpenEdge(map, blocked, flat, out var approach);
            if (bestEdge < 0) return false;
            var chosen = map.edges[bestEdge];
            return ConnectorOpen(flat, approach, footprint) && (seen[chosen.a] || seen[chosen.b]);
        }

        private bool ConnectorOpen(Vector2 from, Vector2 to, Vector2[] footprint)
            => !MeteorFootprint.Crosses(from, to, footprint) && !CrossesLandedSite(from, to);

        private static int NearestOpenEdge(GraphData map, bool[] blocked, Vector2 point, out Vector2 projected)
        {
            int result = -1;
            float best = float.PositiveInfinity;
            projected = point;
            for (int i = 0; i < map.edges.Length; i++)
            {
                if (blocked[i]) continue;
                var edge = map.edges[i];
                var a = map.nodes[edge.a];
                var delta = map.nodes[edge.b] - a;
                var nearest = a + delta * Mathf.Clamp01(Vector2.Dot(point - a, delta) / Mathf.Max(0.0001f, delta.sqrMagnitude));
                float distance = (point - nearest).sqrMagnitude;
                if (distance < best) { best = distance; result = i; projected = nearest; }
            }
            return result;
        }

        private GraphData LoadGraph()
        {
            if (graphLoaded) return graph;
            graphLoaded = true;
            var asset = Resources.Load<TextAsset>("DeliveryMapRoads");
            if (asset == null) return null;
            graph = JsonUtility.FromJson<GraphData>(asset.text);
            if (graph?.nodes == null || graph.edges == null || graph.nodes.Length < 2 || graph.edges.Length == 0) graph = null;
            return graph;
        }

        // Closed zones keep their walls today, so their road edges cannot be part of a detour either.
        private bool CrossesClosedZone(Vector2 a, Vector2 b)
        {
            if (session.ZoneMap == null) return false;
            for (int i = 0; i <= 4; i++)
            {
                var point = Vector2.Lerp(a, b, i * 0.25f);
                string zone = session.ZoneMap.ZoneAt(new Vector3(point.x, 0f, point.y));
                if (zone != null && !session.IsZoneOpen(zone)) return true;
            }
            return false;
        }

        // The graph is drawn for the wide neighbourhood. A much smaller road box is the small Myeongji map, whose
        // coordinates do not line up with the wide graph even though its centre falls inside the graph's bounds.
        private bool GraphMatchesRoads(GraphData map)
        {
            if (!roadBoundsBuilt)
            {
                roadBoundsBuilt = true;
                var min = new Vector3(float.PositiveInfinity, 0f, float.PositiveInfinity);
                var max = new Vector3(float.NegativeInfinity, 0f, float.NegativeInfinity);
                foreach (var road in roadList)
                {
                    if (road == null || road.Kind != RoadKind.Main) continue;
                    if (road.Footprint.size == Vector3.zero) road.UpdateFootprint();
                    var bounds = road.Footprint;
                    min = Vector3.Min(min, new Vector3(bounds.min.x, 0f, bounds.min.z));
                    max = Vector3.Max(max, new Vector3(bounds.max.x, 0f, bounds.max.z));
                }
                roadBounds = new Bounds((min + max) * 0.5f, max - min);
                if (float.IsInfinity(min.x) || float.IsInfinity(max.x)) roadBounds.size = Vector3.zero;
            }
            return roadBounds.size.x >= map.worldSize.x * 0.5f && roadBounds.size.z >= map.worldSize.y * 0.5f;
        }

        private static bool GraphCovers(GraphData map, Vector3 point)
        {
            var min = map.worldMinimum;
            var max = min + map.worldSize;
            var flat = Flat(point);
            const float margin = 20f;
            return flat.x >= min.x - margin && flat.x <= max.x + margin && flat.y >= min.y - margin && flat.y <= max.y + margin;
        }

        private void WarnGraphOnce()
        {
            if (graphWarning) return;
            graphWarning = true;
            Debug.LogWarning("Meteor strikes: the map road graph does not cover this scene, so the reachability check is skipped here.", this);
        }

        private static float FlatDistance(Vector3 a, Vector3 b) => (Flat(a) - Flat(b)).magnitude;
        private static Vector2 Flat(Vector3 value) => new Vector2(value.x, value.z);
        private static Vector3 Flat3(Vector2 value) => new Vector3(value.x, 0f, value.y);

        private string DescribeSite()
        {
            string zone = session.ZoneMap != null ? session.ZoneMap.ZoneAt(siteCentre) : null;
            string zoneName = session.RouteTable != null && !string.IsNullOrEmpty(zone) ? session.RouteTable.ZoneName(zone) : zone;
            string where = string.IsNullOrEmpty(zoneName) ? "" : $" · {zoneName}";
            return $"{siteCentre.x:0},{siteCentre.z:0} · 팔 {siteArms}개{where}";
        }

        private void OnDrawGizmosSelected()
        {
            var outline = siteObject != null ? siteObject.BlockedFootprint : siteMapFootprint;
            if (!Application.isPlaying || outline == null || outline.Count < 3) return;
            Gizmos.color = new Color(1f, 0.45f, 0.1f, 0.9f);
            for (int i = 0; i < outline.Count; i++)
            {
                var a = outline[i];
                var b = outline[(i + 1) % outline.Count];
                Gizmos.DrawLine(new Vector3(a.x, siteCentre.y + 0.3f, a.y), new Vector3(b.x, siteCentre.y + 0.3f, b.y));
            }
            Gizmos.DrawWireSphere(siteCentre, 1.5f);
        }
    }
}
