using UnityEngine;

namespace DeliveryRider
{
    public sealed partial class DinosaurEvent : MonoBehaviour
    {
        private enum Phase { Waiting, Running, Biting, Carrying, Leaving, Done }
        [SerializeField] private DeliverySession session;
        [SerializeField] private TrafficNetwork traffic;
        [SerializeField] private PedestrianNetwork pedestrians;
        [SerializeField] private RoadNetwork roads;
        [SerializeField] private DinosaurSettings settings;
        [SerializeField] private DinosaurModelVisual prefab;
        [SerializeField] private MeteorStrikeEvent meteor;
        private RiderMotor rider;
        private CapsuleCollider riderShape;
        private Camera lens;
        private DisasterDanger danger;
        private WetMudHazard.GroundMotion mudMotion;
        private DinosaurModelVisual model;
        private DinosaurRoute route;
        private DinosaurRouteGraph graph;
        private DinosaurSpace space;
        private Vector3? previousSpawn;
        private static Vector3? recentSpawn;
        private static string recentScene;
        private Coroutine search;
        private Phase phase;
        private const int FrontAttemptsBeforeSideSpawn = 2;
        private int day, failedFrontSearches;
        private float distance, startedAt, firstVisibleAt, biteAt, heldAt, nextAttempt, nextStepSound;
        private float nextVisibilityCheck;
        private Vector3 heading, previousMouth;
        private bool mouthReady;
        private string lastFailure = "";
        private readonly RaycastHit[] hitBuffer = new RaycastHit[24];
        public DinosaurSettings Settings => settings;
        public bool IsActive => model != null;
        public event System.Action<string> Announced;
        public string Status => search != null ? "지평선·건물 뒤 차도·인도 경로를 찾는 중" : IsActive ? $"진행: {phase} · {distance:0}m"
            : !string.IsNullOrEmpty(lastFailure) ? lastFailure : phase == Phase.Done ? "오늘 사건 종료"
            : $"{settings?.UnlockDay ?? 2}일차부터 · 하루 시작 {settings?.StartAfterSeconds ?? 75f:0}초 뒤 전방 도로 대기";
        private void Awake()
        {
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            if (rider == null || traffic == null || roads == null || settings == null || prefab == null)
            { enabled = false; return; }
            riderShape = rider.GetComponent<CapsuleCollider>(); lens = Camera.main;
            if (pedestrians == null) pedestrians = FindFirstObjectByType<PedestrianNetwork>();
            graph = new DinosaurRouteGraph(traffic, pedestrians);
            previousSpawn = recentScene == gameObject.scene.path ? recentSpawn : null;
            danger = gameObject.AddComponent<DisasterDanger>();
            day = session.Progress != null ? session.Progress.Day : 1;
            fx = IncidentFx.For(this);
        }
        private void Update()
        {
            if (session.Progress == null) return;
            if (session.Progress.Day != day)
            { Finish(true); day = session.Progress.Day; phase = Phase.Waiting; nextAttempt = 0f; failedFrontSearches = 0; lastFailure = ""; }
            if (session.IsSettled || session.IsDayClosed) { if (IsActive || search != null) Finish(true); return; }
            if (IsActive || phase == Phase.Done || Time.time < nextAttempt || !session.HasDayStarted || !session.CanMove
                || day < settings.UnlockDay || session.DayElapsedSeconds < settings.StartAfterSeconds) return;
            if (meteor != null && meteor.IsWarning) return;
            StartNow();
        }
        public bool StartNow()
            => BeginSearch(false);
        public bool SummonForDevelopment()
            => BeginSearch(true);
        private bool BeginSearch(bool development)
        {
            if (!enabled || !isActiveAndEnabled || rider == null || search != null) return false;
            if (session.IsSettled || session.IsDayClosed || session.IsPaused)
            { lastFailure = "일시정지·영업 마감·정산 중에는 소환할 수 없습니다."; return false; }
            if (!development && (IsActive || phase == Phase.Done)) return false;
            if (development && (IsActive || phase == Phase.Done)) { Finish(true); phase = Phase.Waiting; }
            nextAttempt = Time.time + 1f;
            if (lens == null) lens = Camera.main;
            if (lens == null) { lastFailure = "플레이 카메라가 없습니다."; return false; }
            lastFailure = "";
            bool allowSideSpawn = !development && failedFrontSearches >= FrontAttemptsBeforeSideSpawn;
            search = StartCoroutine(SearchRoute(development, allowSideSpawn));
            return true;
        }
        private System.Collections.IEnumerator SearchRoute(bool development, bool allowSideSpawn)
        {
            // Ensure the handle is stored even if a search finishes within its first work slice.
            yield return null;
            var playerAt = rider.transform.position;
            float searchHeight = settings.Height;
            space = new DinosaurSpace(prefab, searchHeight, roads, lens);
            yield return DinosaurRoute.Find(session, graph, roads, lens, settings, space, previousSpawn,
                (found, reason) => { route = found; lastFailure = reason; }, development, allowSideSpawn);
            search = null; nextAttempt = Time.time + 1f;
            if (session.IsSettled || session.IsPaused || session.IsMapOpen || session.IsDayClosed
                || !development && (!session.CanMove || meteor != null && meteor.IsWarning)) yield break;
            if (route == null) { CountFrontFailure(development, allowSideSpawn); yield break; }
            if (Vector3.Distance(playerAt, rider.transform.position) > settings.LaneReach)
            { lastFailure = "탐색 중 플레이어가 경로에서 멀어졌습니다. 다시 시도합니다."; CountFrontFailure(development, allowSideSpawn); yield break; }
            if (!Mathf.Approximately(searchHeight, settings.Height))
            { lastFailure = "탐색 중 공룡 크기가 바뀌었습니다. 다시 시도합니다."; yield break; }
            route.Sample(0f, out var point, out heading);
            var approach = Vector3.ProjectOnPlane(point - rider.transform.position, Vector3.up);
            var playerForward = Vector3.ProjectOnPlane(rider.transform.forward, Vector3.up).normalized;
            if (!development && !DinosaurRoute.InEntranceCone(approach, playerForward, settings.FrontAngle, allowSideSpawn))
            { lastFailure = "탐색 중 출현 위치가 허용 방향을 벗어났습니다. 다시 시도합니다."; CountFrontFailure(development, allowSideSpawn); yield break; }
            var concealment = space.Hidden(point, heading, development || allowSideSpawn);
            if (concealment == DinosaurSpace.Concealment.None || !space.Clear(point, heading))
            { lastFailure = "탐색 중 가림 상태나 통과 공간이 바뀌었습니다. 다시 시도합니다."; CountFrontFailure(development, allowSideSpawn); yield break; }
            bool beside = !DinosaurRoute.InEntranceCone(approach, playerForward, settings.FrontAngle, false);
            failedFrontSearches = 0;
            model = Instantiate(prefab, roads.OnGround(point, 0f), Quaternion.LookRotation(heading));
            model.transform.localScale = Vector3.one * (settings.Height / model.AuthoredHeight);
            mudMotion = default;
            distance = 0f; startedAt = Time.time; firstVisibleAt = -1f; mouthReady = false;
            nextVisibilityCheck = 0f; previousSpawn = point; ResetContacts();
            recentSpawn = point; recentScene = gameObject.scene.path;
            phase = Phase.Running;
            model.Pose(true, 0f, 0f, 0f);
            danger.SetCourse(point, route, distance, Mathf.Min(settings.EvacuationAhead, settings.RunSpeed * 1.5f), settings.EvacuationRadius);
            AudioManager.Instance?.PlaySFX3D("dinosaur_warning", point);
            string entrance = development ? "근처" : beside ? "옆길" : "정면";
            Announced?.Invoke($"{entrance}에서 공룡이 달려옵니다! 진행 경로를 벗어나세요.");
        }

        private void CountFrontFailure(bool development, bool allowSideSpawn)
        {
            if (!development && !allowSideSpawn) failedFrontSearches++;
        }

        private void FixedUpdate()
        {
            if (!IsActive || session.IsPaused) return;
            model.EndRoar();
            if (session.IsSettled || session.IsDayClosed || Time.time - startedAt > settings.MaximumSeconds)
            { Finish(true); return; }
            if (firstVisibleAt < 0f && Time.time >= nextVisibilityCheck)
            {
                nextVisibilityCheck = Time.time + 0.1f;
                if (space.Visible(model.transform.position, model.transform.forward)) firstVisibleAt = Time.time;
            }
            if (phase == Phase.Carrying)
            {
                if (!rider.IsDinosaurCarried) { phase = Phase.Leaving; model.Pose(true, 0f, 0f, 0f); return; }
                float held = Time.time - heldAt;
                float toss = Mathf.Clamp01((held - settings.CarrySeconds + 0.35f) / 0.35f);
                model.Pose(false, Mathf.Lerp(65f, -12f, toss), Mathf.Sin(held * 9f) * 12f * (1f - toss), 3f);
                danger.SetCourse(model.transform.position, route, distance, 0f, settings.EvacuationRadius);
                HitActors();
                if (held >= settings.CarrySeconds) Throw();
                return;
            }
            route.Sample(Mathf.Min(route.Length, distance + 5f), out _, out var ahead);
            float speed = Vector3.Dot(heading, ahead) < 0.97f ? Mathf.Min(settings.RunSpeed, settings.TurnSpeed) : settings.RunSpeed;
            if (phase == Phase.Running && !ReactionReady)
            {
                float grace = firstVisibleAt < 0f ? settings.MinimumReactionSeconds : Mathf.Max(0f, settings.MinimumReactionSeconds - (Time.time - firstVisibleAt));
                float mouth = Vector3.ProjectOnPlane(model.Mouth.position - model.transform.position, Vector3.up).magnitude;
                float remaining = Mathf.Min(route.EncounterDistance - distance,
                    Vector3.ProjectOnPlane(rider.transform.position - model.transform.position, Vector3.up).magnitude);
                speed = Mathf.Min(speed, Mathf.Max(0f, remaining - mouth - settings.BiteRadius - 3f) / Mathf.Max(0.2f, grace + settings.BiteWarningSeconds));
            }
            float axle = Mathf.Max(0.75f, settings.Height * 0.34f);
            route.Sample(Mathf.Min(route.Length, distance + axle), out var frontFeet, out _);
            route.Sample(Mathf.Max(0f, distance - axle), out var rearFeet, out _);
            speed *= mudMotion.AtAxles(roads.OnGround(frontFeet, 0f), roads.OnGround(rearFeet, 0f), Time.fixedDeltaTime);
            model.SetTravelSpeed(speed, settings.RunSpeed);
            distance += speed * Time.fixedDeltaTime;
            if (distance >= route.Length)
            { Finish(false); return; }
            route.Sample(distance, out var point, out heading);
            model.transform.SetPositionAndRotation(roads.OnGround(point, 0f), Quaternion.LookRotation(heading));
            danger.SetCourse(point, route, distance, Mathf.Min(settings.EvacuationAhead, settings.RunSpeed * 1.5f), settings.EvacuationRadius);
            if (speed > 0.5f && Time.time >= nextStepSound)
            { nextStepSound = Time.time + 0.42f; AudioManager.Instance?.PlaySFX3D("dinosaur_step", point); }
            var delta = Vector3.ProjectOnPlane(rider.transform.position - point, Vector3.up);
            float closingSpeed = speed + Mathf.Max(0f, -Vector3.Dot(rider.Velocity, heading));
            float mouthReach = Vector3.ProjectOnPlane(model.Mouth.position - point, Vector3.up).magnitude;
            float warningReach = Mathf.Max(18f, mouthReach + closingSpeed * settings.BiteWarningSeconds + settings.BiteRadius + 1f);
            if (phase == Phase.Running && ReactionReady
                && delta.magnitude < warningReach && Vector3.Dot(delta, heading) > 0f)
            { phase = Phase.Biting; biteAt = Time.time; mouthReady = false; }
            if (phase == Phase.Biting)
            {
                float elapsed = Time.time - biteAt;
                float prepare = Mathf.Clamp01(elapsed / settings.BiteWarningSeconds);
                model.Pose(true, prepare * 65f, 0f, Mathf.Sin(prepare * Mathf.PI * 0.5f) * 25f);
                if (elapsed >= settings.BiteWarningSeconds && elapsed <= settings.BiteWarningSeconds + 0.7f) TryGrab();
                if (phase == Phase.Biting && elapsed > settings.BiteWarningSeconds + 0.7f)
                { phase = Phase.Leaving; model.Pose(true, 0f, 0f, 0f); }
            }
            if (phase == Phase.Running || phase == Phase.Leaving) model.Pose(true, 0f, 0f, 0f);
            HitActors();
        }
        private bool ReactionReady => firstVisibleAt >= 0f && Time.time - firstVisibleAt >= settings.MinimumReactionSeconds;
        private void TryGrab()
        {
            var mouth = model.Mouth.position;
            var from = mouthReady ? previousMouth : mouth;
            previousMouth = mouth; mouthReady = true;
            int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(from, mouth) / (settings.BiteRadius * 0.5f)), 1, 32);
            for (int i = 0; i <= steps; i++)
            {
                var center = Vector3.Lerp(from, mouth, i / (float)steps);
                if ((riderShape.ClosestPoint(center) - center).sqrMagnitude > settings.BiteRadius * settings.BiteRadius) continue;
                var toward = riderShape.bounds.center - center;
                int count = Physics.RaycastNonAlloc(center, toward.normalized, hitBuffer, toward.magnitude, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
                if (count == hitBuffer.Length) return;
                for (int j = 0; j < count; j++) if (hitBuffer[j].rigidbody != null ? hitBuffer[j].rigidbody != riderShape.attachedRigidbody : true) return;
                if (!rider.TryBeginDinosaurCarry(this, model.Mouth, settings.CarrySeconds)) return;
                struckActors.Add(rider); // The captured rider must not be hit again by the feet after throwing.
                heldAt = Time.time; phase = Phase.Carrying;
                model.Pose(false, 65f, 0f, 3f);
                AudioManager.Instance?.PlaySFX3D("dinosaur_grab", mouth);
                return;
            }
        }
        private void Throw()
        {
            if (fx != null) fx.SpitOut(riderShape.bounds.center, heading);
            rider.EndDinosaurCarry(this, false);
            // 역이용 (growth tree) turns the throw toward the held keys before the wall check.
            var launch = rider.AimThrow(heading * settings.ThrowSpeed + Vector3.up * settings.ThrowLift);
            var throwDirection = Vector3.ProjectOnPlane(launch, Vector3.up).normalized;
            // Prefer a clear road direction, reducing the horizontal throw if a solid wall is close.
            int count = Physics.SphereCastNonAlloc(rider.transform.position + Vector3.up * 0.8f, 0.45f,
                throwDirection, hitBuffer, settings.ThrowSpeed, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            if (count == hitBuffer.Length) launch = Vector3.up * settings.ThrowLift;
            for (int i = 0; i < count; i++)
                if (hitBuffer[i].rigidbody == null && hitBuffer[i].normal.y < 0.6f) launch = Vector3.up * settings.ThrowLift;
            rider.TryHazardCrash(this, launch, 0.8f);
            phase = Phase.Leaving; model.Pose(true, 0f, 0f, 0f);
        }
        private void Finish(bool safeReturn)
        {
            if (activeContactTarget == this) activeContactTarget = null;
            if (search != null) StopCoroutine(search);
            search = null;
            if (rider != null) rider.EndDinosaurCarry(this, safeReturn);
            if (model != null) Destroy(model.gameObject);
            model = null; route = null; phase = Phase.Done;
            struckActors.Clear(); previousContactA = previousContactB = null;
            if (danger != null) danger.Clear();
        }
        private void OnDisable() => Finish(true);
    }
}
