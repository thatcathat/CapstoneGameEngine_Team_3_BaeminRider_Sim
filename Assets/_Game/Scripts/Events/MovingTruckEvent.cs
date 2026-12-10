using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // Day-one fixed event "이삿짐 트럭 대참사" (design doc 9.1; every number here is a test value). Once the day has run
    // startAfterSeconds and the rider is carrying food, a moving truck appears on a lane near the rider, heading their way.
    // After the warning it sheds boxes, then furniture, then the landlord asleep on his bed, which rolls after the rider.
    // Punching the landlord awake ends the event early with a bonus; otherwise it ends on time. Either way the truck drives
    // off and everything it dropped sinks away. Calls, order timers and the other hazards carry on throughout.
    public sealed class MovingTruckEvent : MonoBehaviour
    {
        private enum Phase { Waiting, Warning, Running, Leaving, Done }

        [SerializeField] private DeliverySession session;
        [SerializeField] private TrafficNetwork traffic;
        [SerializeField] private MovingTruck truckPrefab;
        [Tooltip("On: the rider's phone shows the messages as notifications and this event's own card stays hidden.")]
        [SerializeField] private bool announceOnPhone;
        [SerializeField] private MovingTruckCargo boxPrefab;
        [SerializeField] private MovingTruckCargo[] furniturePrefabs = System.Array.Empty<MovingTruckCargo>();
        [SerializeField] private MovingTruckBed bedPrefab;
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private Sprite card;

        [Header("When (test values)")]
        [SerializeField, Min(1)] private int eventDay = 1;
        [SerializeField, Min(0f)] private float startAfterSeconds = 150f;
        [Header("Length (test values)")]
        [SerializeField, Min(0f)] private float warningSeconds = 8f;
        [SerializeField, Min(1f)] private float eventSeconds = 110f;
        [SerializeField, Min(0f)] private float furnitureFrom = 35f;
        [SerializeField, Min(0f)] private float bedFrom = 70f;
        [SerializeField] private Vector2 boxInterval = new Vector2(2.5f, 3.5f);
        [SerializeField] private Vector2 furnitureInterval = new Vector2(6f, 8f);
        [Header("Truck (test values)")]
        [Tooltip("Distance along the lanes behind the rider's nearest lane point.")]
        [SerializeField] private Vector2 startDistance = new Vector2(40f, 60f);
        [Tooltip("The rider must be this close to a car lane for the truck to come.")]
        [SerializeField, Min(1f)] private float laneReach = 25f;
        [SerializeField, Min(1f)] private float truckSpeed = 9f;
        [SerializeField, Min(0f)] private float dropBackSpeed = 2.5f;
        [SerializeField, Min(0f)] private float dropUpSpeed = 2f;
        [SerializeField, Min(0f)] private float dropSideSpeed = 1f;
        [SerializeField, Min(0f)] private float dropSpin = 3f;
        [SerializeField, Min(0f)] private float leaveSeconds = 8f;
        [Header("Outcome (test values)")]
        [SerializeField, Min(0)] private int bonus = 1000;
        [SerializeField, Min(0f)] private float cleanupDelay = 2f;
        [SerializeField, Min(0.1f)] private float sinkSeconds = 2f;

        private const string WarningText = "이삿짐 트럭이 온다! 떨어지는 짐을 피하세요";
        private const string GoalText = "굴러오는 침대 위 집주인을 주먹으로 깨우세요!";

        private RiderMotor rider;
        private MovingTruck truck;
        // Developer tools tune the truck through its prefab and the one live copy.
        public MovingTruck TruckPrefab => truckPrefab;
        public MovingTruck Truck => truck;
        private MovingTruckBed bed;
        private readonly List<MovingTruckCargo> dropped = new List<MovingTruckCargo>();
        private List<int>[] previous;
        private System.Random random;
        private Phase phase;
        private float clock, nextDrop, retryAt, bannerUntil;
        private int furnitureIndex;
        private bool bedDropped, cleared;
        private GameObject bannerRoot;
        private TMP_Text bannerText;
        private string goal;

        public string Status
        {
            get
            {
                if (!enabled) return "꺼짐 (트럭·경로·라이더 연결을 확인하세요)";
                switch (phase)
                {
                    case Phase.Waiting:
                        return session.Progress != null && session.Progress.Day == eventDay
                            ? $"대기: {eventDay}일차 {startAfterSeconds:0}초 뒤 배달 중일 때 (지금 {session.DayElapsedSeconds:0}초)"
                            : $"대기: {eventDay}일차에만 일어남";
                    case Phase.Warning: return $"전조 {clock:0}/{warningSeconds:0}초";
                    case Phase.Running: return $"진행 {clock:0}/{eventSeconds:0}초" + (bedDropped ? " · 침대" : clock >= furnitureFrom ? " · 가구" : " · 상자");
                    case Phase.Leaving: return "종료 · 트럭이 떠나는 중";
                    default: return "끝남 (오늘은 다시 일어나지 않음)";
                }
            }
        }

        // What the on-screen guide points at: the truck until the bed is down, then the bed, which is the goal.
        public Transform GuideTarget => phase == Phase.Warning || phase == Phase.Running
            ? (bed != null ? bed.transform : truck != null ? truck.transform : null) : null;
        public string GuideLabel => bed != null ? "집주인" : "트럭";
        public float GuideHeight => bed != null ? 1.8f : 3.6f;

        private void Awake()
        {
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            random = new System.Random(System.Environment.TickCount);
            if (rider == null || traffic == null || traffic.PathCount == 0 || truckPrefab == null || boxPrefab == null || bedPrefab == null)
            {
                Debug.LogWarning("Moving truck event is missing its rider, lanes or prefabs (Delivery Rider/Apply Moving Truck).", this);
                enabled = false;
                return;
            }
            BuildBanner();
            IncidentFx.For(this); // Build the shared pictures now, not at the first drop.
        }

        private void OnDestroy()
        {
            if (bed != null) bed.Woken -= OnWoken;
        }

        // Developer tools: start now, whatever the day, time or delivery stage.
        public bool StartNow() => enabled && (phase == Phase.Waiting || phase == Phase.Done) && Begin();

        private void Update()
        {
            UpdateBanner();
            if (phase == Phase.Waiting)
            {
                if (ReadyToStart()) Begin();
                return;
            }
            if (phase == Phase.Done) return;
            if (session.IsSettled)
            {
                // Settlement closes the day at once: nothing of the event stays on screen.
                if (phase != Phase.Leaving) End(false);
                Cleanup();
                Finish();
                return;
            }
            clock += Time.deltaTime;
            switch (phase)
            {
                case Phase.Warning:
                    if (clock >= warningSeconds) { phase = Phase.Running; clock = 0f; nextDrop = 0.5f; }
                    break;
                case Phase.Running:
                    Run();
                    break;
                case Phase.Leaving:
                    if (!cleared && clock >= cleanupDelay) Cleanup();
                    // Gone once out of the rider's way, or after a while regardless.
                    if (clock >= leaveSeconds && (truck == null || Vector3.Distance(truck.transform.position, rider.transform.position) > 40f || clock >= leaveSeconds + 10f))
                        Finish();
                    break;
            }
        }

        private bool ReadyToStart()
        {
            var progress = session.Progress;
            return Time.time >= retryAt && progress != null && progress.Day == eventDay && session.HasDayStarted && !session.IsSettled
                && !session.IsDayClosed && !session.IsPaused && session.Stage == DeliveryStage.Carrying
                && session.DayElapsedSeconds >= startAfterSeconds;
        }

        private bool Begin()
        {
            if (!FindStart(out int lane, out float along))
            {
                retryAt = Time.time + 2f;
                return false;
            }
            truck = Instantiate(truckPrefab);
            truck.Begin(traffic, lane, along, rider.transform, random.Next(), truckSpeed);
            phase = Phase.Warning;
            clock = 0f;
            furnitureIndex = 0;
            bedDropped = cleared = false;
            dropped.Clear();
            goal = null;
            Banner(WarningText, warningSeconds + 2f);
            AudioManager.Instance?.PlaySFX("truck_warning");
            return true;
        }

        // Lanes are short pieces between junctions, so the start is found by walking back from the lane point nearest the
        // rider through the lanes that lead into it. Driving forward from there brings the truck to the rider.
        private bool FindStart(out int lane, out float along)
        {
            lane = -1;
            along = 0f;
            var at = rider.transform.position;
            float best = laneReach * laneReach;
            for (int i = 0; i < traffic.PathCount; i++)
            {
                var path = traffic.Path(i);
                if (!traffic.IsPathOpen(i)) continue;
                for (float s = 0f; s <= path.length; s += 2f)
                {
                    traffic.Sample(i, s, out var position, out _);
                    float d = Vector3.ProjectOnPlane(at - position, Vector3.up).sqrMagnitude;
                    if (d < best) { best = d; lane = i; along = s; }
                }
            }
            if (lane < 0) return false;
            if (previous == null) BuildPrevious();
            float minimum = Mathf.Min(startDistance.x, startDistance.y) * 0.6f;
            float remaining = Range(startDistance);
            for (int guard = 0; guard < 64; guard++)
            {
                if (along >= remaining)
                {
                    along -= remaining;
                    traffic.Sample(lane, along, out var position, out _);
                    if (Vector3.ProjectOnPlane(at - position, Vector3.up).magnitude >= minimum) return true;
                    // The road winds back toward the rider here: keep walking back.
                    remaining = 5f;
                    continue;
                }
                remaining -= along;
                var before = previous[lane];
                if (before.Count == 0)
                {
                    // The network begins here; start at the lane's beginning.
                    along = 0f;
                    return true;
                }
                lane = before[random.Next(before.Count)];
                along = traffic.Path(lane).length;
            }
            return false;
        }

        private void BuildPrevious()
        {
            previous = new List<int>[traffic.PathCount];
            for (int i = 0; i < previous.Length; i++) previous[i] = new List<int>();
            for (int i = 0; i < traffic.PathCount; i++)
                foreach (int next in traffic.Path(i).next)
                    if (next >= 0 && next < previous.Length && traffic.IsPathOpen(i)) previous[next].Add(i);
        }

        private void Run()
        {
            if (clock >= eventSeconds) { End(false); return; }
            if (clock < bedFrom)
            {
                if (clock < nextDrop) return;
                if (clock < furnitureFrom || furniturePrefabs.Length == 0) { Throw(boxPrefab); nextDrop = clock + Range(boxInterval); }
                else { Throw(furniturePrefabs[furnitureIndex++ % furniturePrefabs.Length]); nextDrop = clock + Range(furnitureInterval); }
            }
            else if (!bedDropped) DropBed();
        }

        private T Drop<T>(T prefab) where T : Component
        {
            var side = truck.transform.right * Signed() * 0.6f;
            var item = Instantiate(prefab, truck.Rear.position + side, Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f));
            var truckColliders = truck.GetComponentsInChildren<Collider>();
            foreach (var mine in item.GetComponentsInChildren<Collider>())
                foreach (var theirs in truckColliders) Physics.IgnoreCollision(mine, theirs);
            return item;
        }

        private void Throw(MovingTruckCargo prefab)
        {
            if (prefab == null) return;
            var cargo = Drop(prefab);
            var back = -truck.transform.forward;
            var velocity = truck.Velocity * 0.5f + back * dropBackSpeed + Vector3.up * dropUpSpeed + truck.transform.right * Signed() * dropSideSpeed;
            cargo.Launch(velocity, new Vector3(Signed(), Signed(), Signed()) * dropSpin);
            dropped.Add(cargo);
            truck.Jolt();
            AudioManager.Instance?.PlaySFX3D("cargo_throw", cargo.transform.position);
        }

        private void DropBed()
        {
            bedDropped = true;
            bed = Drop(bedPrefab);
            var back = -truck.transform.forward;
            bed.Begin(session, rider, back, truck.Velocity.magnitude * 0.3f + 2f);
            bed.Woken += OnWoken;
            truck.Jolt();
            goal = GoalText;
            Banner(GoalText, 1f);
        }

        private void OnWoken()
        {
            if (phase == Phase.Running) End(true);
        }

        private void End(bool woken)
        {
            goal = null;
            if (woken)
            {
                session.AwardEventBonus(bonus);
                Banner($"집주인이 깼어요! 보상 {bonus:N0}원", 4f);
            }
            else Banner("이삿짐 트럭이 떠났어요", 3f);
            phase = Phase.Leaving;
            clock = 0f;
            if (truck != null) truck.TargetSpeed = truckSpeed * 1.3f;
        }

        private void Cleanup()
        {
            cleared = true;
            foreach (var cargo in dropped) if (cargo != null) cargo.Sink(sinkSeconds);
            dropped.Clear();
            if (bed != null)
            {
                bed.Woken -= OnWoken;
                bed.Sink(sinkSeconds);
                bed = null;
            }
        }

        private void Finish()
        {
            if (truck != null) Destroy(truck.gameObject);
            truck = null;
            phase = Phase.Done;
        }

        private float Range(Vector2 range) => Mathf.Lerp(Mathf.Min(range.x, range.y), Mathf.Max(range.x, range.y), (float)random.NextDouble());
        private float Signed() => (float)random.NextDouble() * 2f - 1f;

        // A light rounded card under the day dial, in the HUD's delivery-app style.
        private void BuildBanner()
        {
            if (font == null) return;
            bannerRoot = new GameObject("MovingTruckBanner", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            bannerRoot.transform.SetParent(transform, false);
            var canvas = bannerRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var scaler = bannerRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var panel = new GameObject("Card", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)panel.transform;
            rect.SetParent(bannerRoot.transform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -300f);
            rect.sizeDelta = new Vector2(780f, 72f);
            var image = panel.GetComponent<Image>();
            image.sprite = card;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 48f / 20f;
            image.color = new Color(1f, 1f, 1f, 0.96f);
            image.raycastTarget = false;

            var label = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            var labelRect = (RectTransform)label.transform;
            labelRect.SetParent(rect, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(24f, 6f);
            labelRect.offsetMax = new Vector2(-24f, -6f);
            bannerText = label.GetComponent<TextMeshProUGUI>();
            bannerText.font = font;
            bannerText.enableAutoSizing = true;
            bannerText.fontSizeMin = 20f;
            bannerText.fontSizeMax = 32f;
            bannerText.alignment = TextAlignmentOptions.Center;
            bannerText.color = new Color32(29, 43, 51, 255);
            bannerText.raycastTarget = false;
            bannerRoot.SetActive(false);
        }

        // Each message also goes to listeners (the rider's phone shows it as a notification, 2026-11-29).
        public event System.Action<string> Announced;

        private void Banner(string text, float seconds)
        {
            Announced?.Invoke(text);
            if (bannerText == null) return;
            bannerText.text = text;
            bannerUntil = Time.time + seconds;
        }

        // A timed message wins; the bed's goal stays up between messages until the event ends.
        private void UpdateBanner()
        {
            if (bannerRoot == null) return;
            bool timed = Time.time < bannerUntil;
            if (!timed && goal != null && bannerText.text != goal) bannerText.text = goal;
            bool show = !announceOnPhone && (timed || goal != null) && !session.IsPaused && !session.IsSettled && !session.IsMapOpen;
            if (bannerRoot.activeSelf != show) bannerRoot.SetActive(show);
        }
    }
}
