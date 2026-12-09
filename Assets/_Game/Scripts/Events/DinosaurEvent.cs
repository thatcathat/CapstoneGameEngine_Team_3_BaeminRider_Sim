using UnityEngine;

namespace DeliveryRider
{
    public sealed class DinosaurEvent : MonoBehaviour
    {
        private enum Phase { Waiting, Running, Biting, Carrying, Leaving, Done }
        [SerializeField] private DeliverySession session;
        [SerializeField] private TrafficNetwork traffic;
        [SerializeField] private RoadNetwork roads;
        [SerializeField] private DinosaurSettings settings;
        [SerializeField] private DinosaurModelVisual prefab;
        [SerializeField] private MeteorStrikeEvent meteor;
        private RiderMotor rider;
        private CapsuleCollider riderShape;
        private Camera lens;
        private DisasterDanger danger;
        private DinosaurModelVisual model;
        private DinosaurRoute route;
        private Coroutine search;
        private Phase phase;
        private int day;
        private float distance, startedAt, firstVisibleAt, biteAt, heldAt, nextAttempt, nextStepSound;
        private Vector3 heading, previousMouth;
        private bool mouthReady;
        private string lastFailure = "";
        private readonly RaycastHit[] hitBuffer = new RaycastHit[24];
        public DinosaurSettings Settings => settings;
        public bool IsActive => model != null;
        public event System.Action<string> Announced;
        public string Status => search != null ? "지평선 출현 도로를 찾는 중" : IsActive ? $"진행: {phase} · {distance:0}m"
            : phase == Phase.Done ? "오늘 사건 종료" : !string.IsNullOrEmpty(lastFailure) ? lastFailure
            : $"{settings?.UnlockDay ?? 2}일차부터 · 하루 시작 {settings?.StartAfterSeconds ?? 120f:0}초 뒤 전방 도로 대기";
        private void Awake()
        {
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            if (rider == null || traffic == null || roads == null || settings == null || prefab == null)
            { enabled = false; return; }
            riderShape = rider.GetComponent<CapsuleCollider>(); lens = Camera.main;
            danger = gameObject.AddComponent<DisasterDanger>();
            day = session.Progress != null ? session.Progress.Day : 1;
        }
        private void Update()
        {
            if (session.Progress == null) return;
            if (session.Progress.Day != day)
            { Finish(true); day = session.Progress.Day; phase = Phase.Waiting; nextAttempt = 0f; lastFailure = ""; }
            if (session.IsSettled || session.IsDayClosed) { if (IsActive || search != null) Finish(true); return; }
            if (IsActive || phase == Phase.Done || Time.time < nextAttempt || !session.HasDayStarted || !session.CanMove
                || day < settings.UnlockDay || session.DayElapsedSeconds < settings.StartAfterSeconds) return;
            if (meteor != null && meteor.IsWarning) return;
            StartNow();
        }
        public bool StartNow()
        {
            if (!enabled || !isActiveAndEnabled || rider == null || IsActive || search != null || phase == Phase.Done || session.IsSettled || session.IsPaused) return false;
            nextAttempt = Time.time + 3f;
            if (lens == null) lens = Camera.main;
            if (lens == null) { lastFailure = "플레이 카메라가 없습니다."; return false; }
            search = StartCoroutine(SearchRoute());
            return true;
        }
        private System.Collections.IEnumerator SearchRoute()
        {
            // Ensure the handle is stored even if a search finishes within its first work slice.
            yield return null;
            var playerAt = rider.transform.position;
            var facingAt = rider.transform.forward;
            yield return DinosaurRoute.Find(session, traffic, roads, lens, settings, prefab.ClearanceRadius * settings.Height / prefab.AuthoredHeight,
                (found, reason) => { route = found; lastFailure = reason; });
            search = null; nextAttempt = Time.time + 3f;
            if (route == null || session.IsSettled || session.IsPaused || session.IsMapOpen || session.IsDayClosed) yield break;
            if (Vector3.Distance(playerAt, rider.transform.position) > settings.LaneReach || Vector3.Dot(facingAt, rider.transform.forward) < 0.8f)
            { lastFailure = "탐색 중 플레이어 방향이 바뀌었습니다. 다시 시도합니다."; yield break; }
            route.Sample(0f, out var point, out heading);
            model = Instantiate(prefab, roads.OnGround(point, 0f), Quaternion.LookRotation(heading));
            model.transform.localScale = Vector3.one * (settings.Height / model.AuthoredHeight);
            distance = 0f; startedAt = Time.time; firstVisibleAt = -1f; mouthReady = false;
            phase = Phase.Running;
            model.Pose(true, 0f, 0f, 0f);
            danger.Set(point, heading, settings.EvacuationAhead, settings.EvacuationRadius);
            AudioManager.Instance?.PlaySFX3D("dinosaur_warning", point);
            Announced?.Invoke("정면 도로에서 공룡이 달려옵니다! 인도나 골목으로 피하세요.");
        }
        private void FixedUpdate()
        {
            if (!IsActive || session.IsPaused) return;
            if (session.IsSettled || session.IsDayClosed || Time.time - startedAt > settings.MaximumSeconds)
            { Finish(true); return; }
            if (phase == Phase.Carrying)
            {
                if (!rider.IsDinosaurCarried) { phase = Phase.Leaving; model.Pose(true, 0f, 0f, 0f); return; }
                float held = Time.time - heldAt;
                float toss = Mathf.Clamp01((held - settings.CarrySeconds + 0.35f) / 0.35f);
                model.Pose(false, Mathf.Lerp(65f, -12f, toss), Mathf.Sin(held * 9f) * 12f * (1f - toss), 3f);
                if (held >= settings.CarrySeconds) Throw();
                return;
            }
            distance += settings.RunSpeed * Time.fixedDeltaTime;
            if (distance >= route.Length)
            { Finish(false); return; }
            route.Sample(distance, out var point, out heading);
            model.transform.SetPositionAndRotation(roads.OnGround(point, 0f), Quaternion.LookRotation(heading));
            danger.Set(point, heading, settings.EvacuationAhead, settings.EvacuationRadius);
            if (firstVisibleAt < 0f && !DinosaurRoute.HiddenByHorizon(lens, roads, point, settings.Height)) firstVisibleAt = Time.time;
            if (Time.time >= nextStepSound)
            { nextStepSound = Time.time + 0.42f; AudioManager.Instance?.PlaySFX3D("dinosaur_step", point); }
            var delta = Vector3.ProjectOnPlane(rider.transform.position - point, Vector3.up);
            float closingSpeed = settings.RunSpeed + Mathf.Max(0f, -Vector3.Dot(rider.Velocity, heading));
            float mouthReach = Vector3.ProjectOnPlane(model.Mouth.position - point, Vector3.up).magnitude;
            float warningReach = Mathf.Max(18f, mouthReach + closingSpeed * settings.BiteWarningSeconds + settings.BiteRadius + 1f);
            if (phase == Phase.Running && firstVisibleAt >= 0f && Time.time - firstVisibleAt >= settings.MinimumReactionSeconds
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
        }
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
                heldAt = Time.time; phase = Phase.Carrying;
                model.Pose(false, 65f, 0f, 3f);
                AudioManager.Instance?.PlaySFX3D("dinosaur_grab", mouth);
                return;
            }
        }
        private void Throw()
        {
            rider.EndDinosaurCarry(this, false);
            var launch = heading * settings.ThrowSpeed + Vector3.up * settings.ThrowLift;
            // Prefer a clear road direction, reducing the horizontal throw if a solid wall is close.
            int count = Physics.SphereCastNonAlloc(rider.transform.position + Vector3.up * 0.8f, 0.45f,
                heading, hitBuffer, settings.ThrowSpeed, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            if (count == hitBuffer.Length) launch = Vector3.up * settings.ThrowLift;
            for (int i = 0; i < count; i++)
                if (hitBuffer[i].rigidbody == null && hitBuffer[i].normal.y < 0.6f) launch = Vector3.up * settings.ThrowLift;
            rider.TryHazardCrash(this, launch, 0.8f);
            phase = Phase.Leaving; model.Pose(true, 0f, 0f, 0f);
        }
        private void Finish(bool safeReturn)
        {
            if (search != null) StopCoroutine(search);
            search = null;
            if (rider != null) rider.EndDinosaurCarry(this, safeReturn);
            if (model != null) Destroy(model.gameObject);
            model = null; route = null; phase = Phase.Done;
            if (danger != null) danger.Clear();
        }
        private void OnDisable() => Finish(true);
    }
}
