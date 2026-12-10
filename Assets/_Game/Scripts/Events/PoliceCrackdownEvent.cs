using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // 경찰 단속 (패러디: 수배 별 + WASTED, 패러디_경찰단속_시안.md). Once a day, a random moment early in the working day, two
    // officers and a siren car turn up near the rider and patrol for a while, then leave. Leaving them alone is safe; only
    // hitting them raises the wanted stars (PoliceCrackdownEvent.Wanted.cs). Timing and spawning live here.
    public sealed partial class PoliceCrackdownEvent : MonoBehaviour
    {
        public const string AlertHead = "🚨 경찰 단속 중", AlertBody = "경찰은 건드리지 마세요";
        private enum Phase { Waiting, Patrol, Leaving, Done }
        [SerializeField] private DeliverySession session;
        [SerializeField] private PedestrianNetwork pedestrians;
        [SerializeField] private TrafficNetwork traffic;
        [SerializeField] private PoliceCrackdownSettings settings;
        [SerializeField] private PoliceOfficer officerPrefab;
        [SerializeField] private PoliceCruiser carPrefab;
        [SerializeField] private WastedScreen wasted;
        private readonly List<PoliceOfficer> officers = new List<PoliceOfficer>();
        private PoliceCruiser cruiser;
        private RiderMotor rider;
        private Phase phase;
        private int day;
        private float startAt = -1f, startedAt, leaveStartedAt, nextAttempt;
        private string lastFailure = "";

        // The phone shows it (RiderPhone.Police.cs): head, body.
        public static event System.Action<string, string> Announced;
        public PoliceCrackdownSettings Settings => settings;
        public bool IsActive => phase == Phase.Patrol || phase == Phase.Leaving;
        public bool IsLeaving => phase == Phase.Leaving;
        public bool IsDoneToday => phase == Phase.Done;
        public int AppearancesToday { get; private set; }
        public float StartAt => startAt;
        public IReadOnlyList<PoliceOfficer> Officers => officers;
        public PoliceCruiser Cruiser => cruiser;
        public WastedScreen Wasted => wasted;
        public string Status => IsActive ? $"{(IsLeaving ? "떠나는 중" : "순찰 중")} · 수배 ★{Stars} · {Time.time - startedAt:0}초"
            : !string.IsNullOrEmpty(lastFailure) ? lastFailure : phase == Phase.Done ? "오늘 단속 끝"
            : $"{settings?.UnlockDay ?? 1}일차부터 · 하루 시작 {(startAt >= 0f ? startAt : settings != null ? settings.StartWindow.x : 10f):0}초 뒤";

        private void Awake()
        {
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            if (rider == null || pedestrians == null || traffic == null || settings == null || officerPrefab == null || carPrefab == null)
            { enabled = false; return; }
            day = session.Progress != null ? session.Progress.Day : 1;
        }

        private void OnEnable() => TrafficCar.RiderStruck += OnCarStruck;
        private void OnDisable()
        {
            TrafficCar.RiderStruck -= OnCarStruck;
            Finish();
        }

        private void Update()
        {
            if (session.Progress == null) return;
            if (session.Progress.Day != day)
            { Finish(); day = session.Progress.Day; phase = Phase.Waiting; startAt = -1f; AppearancesToday = 0; lastFailure = ""; }
            if (session.IsSettled || session.IsDayClosed) { if (IsActive) Finish(); return; }
            if (phase == Phase.Patrol && Time.time - startedAt >= settings.PatrolSeconds && !Caught
                && (Stars == 0 || Time.time - startedAt >= settings.PatrolSeconds + settings.ChaseExtraSeconds)) BeginLeave();
            if (phase != Phase.Waiting || !session.HasDayStarted || !session.CanMove || day < settings.UnlockDay || Time.time < nextAttempt) return;
            if (startAt < 0f) startAt = Random.Range(settings.StartWindow.x, settings.StartWindow.y);
            if (session.DayElapsedSeconds >= startAt) Begin();
        }

        // Developer tools: now, near the rider, whatever the day (it still counts as today's crackdown).
        public bool SummonForDevelopment()
        {
            if (!enabled || rider == null || session.IsSettled || session.IsDayClosed || session.IsPaused)
            { lastFailure = "일시정지·영업 마감·정산 중에는 부를 수 없습니다."; return false; }
            Finish();
            phase = Phase.Waiting;
            return Begin();
        }

        private bool Begin()
        {
            nextAttempt = Time.time + 2f;
            if (!FindCheckpoint(out var lane, out var distance, out var center, out var along))
            { lastFailure = "라이더 앞 길에 검문소를 세울 차로를 못 찾았습니다. 다시 시도합니다."; return false; }
            lastFailure = "";
            var cross = Vector3.Cross(Vector3.up, along).normalized;
            cruiser = Instantiate(carPrefab, center, Quaternion.LookRotation(along));
            cruiser.name = "PoliceCar";
            cruiser.Car.Initialize(traffic, lane, distance, Random.Range(1, int.MaxValue));
            cruiser.Join(this);
            cruiser.Park(Quaternion.LookRotation(cross));
            // Facing the way the rider comes from.
            var facing = along * Mathf.Sign(Vector3.Dot(rider.transform.position - center, along));
            BuildLine(center, cross, facing);
            phase = Phase.Patrol;
            startedAt = Time.time;
            AppearancesToday++;
            ResetWanted();
            Announced?.Invoke(AlertHead, AlertBody);
            return true;
        }

        private PoliceOfficer SpawnOfficer(Vector3 post, Vector3 facing, int number)
        {
            int path = 0; float at = 0f, best = float.PositiveInfinity;
            for (int p = 0; p < pedestrians.PathCount; p++)
            {
                var walk = pedestrians.Path(p);
                if (walk.connector) continue;
                for (float d = 0f; d <= walk.length; d += 2f)
                {
                    pedestrians.Sample(p, d, out var feet, out _);
                    float gap = (feet - post).sqrMagnitude;
                    if (gap < best) { best = gap; path = p; at = d; }
                }
            }
            var officer = Instantiate(officerPrefab, post, Quaternion.LookRotation(facing));
            officer.name = "PoliceOfficer" + number;
            officer.Walker.Initialize(pedestrians, path, at, Random.Range(1, int.MaxValue), null);
            officer.transform.SetPositionAndRotation(post, Quaternion.LookRotation(facing));
            officer.GetComponent<Rigidbody>().position = post;
            officer.Join(this);
            officer.PostAt(post, facing);
            officers.Add(officer);
            return officer;
        }

        // Out of reach, or out of time: the officers walk off and the car drives away, then they vanish.
        private void BeginLeave()
        {
            EndInspection(false);
            ClearLine();
            foreach (var officer in officers) if (officer != null) officer.Unpost();
            ResetWanted();
            phase = Phase.Leaving;
            leaveStartedAt = Time.time;
            foreach (var officer in officers) if (officer != null) officer.StopChase();
            if (cruiser != null)
            {
                cruiser.StopSiren();
                if (cruiser.Chasing) cruiser.Drive(cruiser.transform.position + cruiser.transform.forward * 200f, settings.CarChaseSpeed * 0.6f, settings.CarTurnDegrees, true);
            }
        }

        private void LeaveStep()
        {
            bool late = Time.time - leaveStartedAt >= settings.LeaveSeconds;
            var at = rider.transform.position;
            for (int i = officers.Count - 1; i >= 0; i--)
                if (officers[i] == null || late || Flat(officers[i].transform.position - at).magnitude > settings.LeaveDistance)
                { if (officers[i] != null) Destroy(officers[i].gameObject); officers.RemoveAt(i); }
            if (cruiser != null && (late || Flat(cruiser.transform.position - at).magnitude > settings.LeaveDistance))
            { Destroy(cruiser.gameObject); cruiser = null; }
            if (officers.Count == 0 && cruiser == null) phase = Phase.Done;
        }

        private void Finish()
        {
            EndInspection(false);
            ClearLine();
            foreach (var officer in officers) if (officer != null) Destroy(officer.gameObject);
            officers.Clear();
            if (cruiser != null) Destroy(cruiser.gameObject);
            cruiser = null;
            ResetWanted();
            if (IsActive) phase = Phase.Done;
        }

        private bool OpenAt(Vector3 point) => session.ZoneMap == null || session.IsZoneOpen(session.ZoneMap.ZoneAt(point));

        private readonly Collider[] spawnHits = new Collider[16];

        // No car, walker or rider within a car's length of the spot.
        private bool NothingMovingAt(Vector3 point)
        {
            int count = Physics.OverlapSphereNonAlloc(point + Vector3.up, 4f, spawnHits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) if (spawnHits[i].attachedRigidbody != null) return false;
            return true;
        }

        private static Vector3 Flat(Vector3 value) => Vector3.ProjectOnPlane(value, Vector3.up);
    }
}
