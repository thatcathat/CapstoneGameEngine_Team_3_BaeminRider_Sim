using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider
{
    public enum DeliveryStage { Available, Pickup, Carrying, Complete, FoodLost, FoodDropped }
    public enum WorkDayPhase { Working, Overtime, Settlement }

    public sealed partial class DeliverySession : MonoBehaviour
    {
        [SerializeField] private Transform player;
        [Header("Distant simulation (test values)")]
        [SerializeField] private DistanceSimulationSettings distanceSimulation = new DistanceSimulationSettings();
        public DistanceSimulationSettings DistanceSimulation => distanceSimulation;
        [SerializeField, Range(1, 2)] private int candidateCount = 2;
        [Tooltip("The day clock starts once the player walks this far from the start point. 0 starts it immediately.")]
        [SerializeField, Min(0f)] private float homeLeaveDistance = 6f;
        [SerializeField] private GameObject foodBag;
        [SerializeField] private RiderPhoneRecovery phoneRecovery;
        [SerializeField, Range(0f, 1f)] private float accidentFoodDropChance = 0.1f;
        private DeliveryBagReadability bagReadability;
        private BoxCollider droppedBag;
        private CapsuleCollider riderCapsule;
        private bool overlappingAtDrop;
        [SerializeField] private float pickupRange = 2.8f;
        [SerializeField] private DeliveryDaySettings daySettings;
        [Header("Calls")]
        [SerializeField] private DeliveryRouteTable routeTable;
        [SerializeField] private DeliveryEconomySettings economy;
        [Tooltip("Pickup points in route table shop order.")]
        [SerializeField] private Transform[] shopPoints = Array.Empty<Transform>();
        [Tooltip("Recipient stand points in route table door order.")]
        [SerializeField] private Transform[] doorPoints = Array.Empty<Transform>();
        [SerializeField] private DeliveryResident recipient;
        public DeliveryResident Recipient => recipient;
        [SerializeField, Min(0f)] private float recipientHeight = 1.08f;
        [SerializeField] private string startZone = "C";
        [Tooltip("District polygons. With them, zones open one by one over the days (economy zone order); without, all are open.")]
        [SerializeField] private ZoneMap zoneMap;
        public event Action Changed;
        public event Action FoodTheftBlocked;
        public event Action OrderPickedUp;
        public Transform CarriedFood => Stage == DeliveryStage.Carrying && foodBag != null ? foodBag.transform : null;
        public event Action<float> PigeonFlockObscured;
        private float visionObscuredUntil;

        public bool TryObscureWithPigeons(float seconds)
        {
            if (IsPaused || IsMapOpen || IsSettled || Time.time < visionObscuredUntil) return false;
            float duration = Mathf.Max(0.1f, seconds);
            visionObscuredUntil = Time.time + duration;
            PigeonFlockObscured?.Invoke(duration);
            return true;
        }
        public event Action<float, Vector3> FlyerObscured;

        public bool TryObscureWithFlyer(float seconds, Vector3 direction)
        {
            if (IsPaused || IsMapOpen || IsSettled || Time.time < visionObscuredUntil) return false;
            float duration = Mathf.Max(0.1f, seconds);
            visionObscuredUntil = Time.time + duration;
            FlyerObscured?.Invoke(duration, direction);
            return true;
        }
        public DeliveryStage Stage { get; private set; }
        private bool paused;
        // Loading is a shared pause reason, so existing hazards and timers also stay suspended.
        public bool IsPaused { get => IsStreetPaused || IsOpening || IsTutorialOpen; private set => paused = value; }
        // The opening cinematic holds the day back the same way loading does: no clock, events, calls or input. Only the
        // street (cars, walkers, signals) and the camera keep going; they ask IsStreetPaused.
        public bool IsOpening { get; private set; }
        internal bool IsTutorialOpen { get; private set; }
        public bool IsStreetPaused => paused || SceneController.IsLoading;
        // The day is settled but its ending cinematic still plays: the street keeps moving and the settlement is not shown yet.
        public bool IsEnding { get; private set; }
        // The debt is paid and DebtPayoff plays; the ending card waits for it.
        public bool IsPayoff { get; private set; }
        public bool IsStreetStopped => IsStreetPaused || IsTutorialOpen || IsGuideHold || IsSettled && !IsEnding;
        // A new game's step guide (FirstRunGuide) holds the day the way the call screen does (time stopped, no walking or
        // looking) while it points at something; only the keys it names still work.
        public bool IsGuideHold { get; private set; }
        internal GuideKeys GuideAllows { get; private set; }
        // The pause receipt turned over to its settings side; Esc turns it back before it resumes the game.
        public bool IsPauseSettingsOpen { get; private set; }
        // The call screen shares the map panel; IsMapOpen means that panel is shown in either mode.
        public bool HasPhone => phoneRecovery == null || phoneRecovery.IsAvailable;
        public bool IsMapOpen => HasPhone && (mapOpen || IsCallOpen);
        public bool IsCallOpen { get; private set; }
        // The rider's phone held up on the current order (Tab during a delivery). Unlike the call screen, time runs and
        // the rider keeps riding; it closes with Tab or Esc, when the map opens, or when the order ends.
        public bool IsOrderViewOpen => HasPhone && orderViewOpen && ActiveOrder != null && !IsSettled;
        private bool mapOpen;
        private bool orderViewOpen;
        public Transform Player => player;
        public Transform DroppedFood => droppedBag != null ? droppedBag.transform : null;
        public int CompletedCount { get; private set; }
        public WorkDayPhase DayPhase { get; private set; }
        // Today's earnings; carried cash and debt live in Progress.
        public long Cash { get; private set; }
        public RunProgress Progress { get; private set; }
        public DeliveryEconomySettings Economy => economy;
        public int OnTimeCount { get; private set; }
        public int LateCount => CompletedCount - OnTimeCount;
        public DeliveryResult LastResult { get; private set; }
        public double SettlementElapsedSeconds { get; private set; }
        private readonly List<DeliveryResult> results = new List<DeliveryResult>();
        public IReadOnlyList<DeliveryResult> Results => results;
        private double dayStartedAt;
        private Vector3 homePosition;
        public bool HasDayStarted { get; private set; }
        private double dayDuration;
        private double pickedUpTime;
        private double orderDeadline;
        private double activeTimeLimit;
        // The delivery clock starts at the first pickup; re-pickups after theft keep it running.
        public bool HasPickedUp { get; private set; }
        private int activeOnTimeReward;
        private int activeLateReward;
        private bool leavingScene;
        public bool IsSettled => DayPhase == WorkDayPhase.Settlement;
        public bool IsDayClosed => DayPhase != WorkDayPhase.Working || HasDayStarted && Time.timeAsDouble >= dayStartedAt + dayDuration;
        public double DayRemainingSeconds => HasDayStarted ? Math.Max(0d, dayStartedAt + dayDuration - Time.timeAsDouble) : dayDuration;
        public double DayProgress => dayDuration <= 0d ? 1d : 1d - DayRemainingSeconds / dayDuration;
        // Game time since leaving home; pauses and the call screen stop it like the day clock.
        public double DayElapsedSeconds => HasDayStarted ? Time.timeAsDouble - dayStartedAt : 0d;
        // The working day's length; the pause receipt names the time of day by the share of it gone.
        public double DayLengthSeconds => dayDuration;
        public double OrderRemainingSeconds => ActiveOrder == null ? 0d : HasPickedUp ? Math.Max(0d, orderDeadline - Time.timeAsDouble) : activeTimeLimit;
        public double OrderOverdueSeconds => ActiveOrder == null || !HasPickedUp ? 0d : Math.Max(0d, Time.timeAsDouble - orderDeadline);
        public bool IsOrderLate => ActiveOrder != null && HasPickedUp && Time.timeAsDouble > orderDeadline;
        private readonly List<DeliveryOrderOffer> candidates = new List<DeliveryOrderOffer>();
        private int nextOrderNumber = 1;
        public IReadOnlyList<DeliveryOrderOffer> Candidates => candidates;
        public DeliveryOrderOffer SelectedOrder { get; private set; }
        public DeliveryOrderOffer ActiveOrder { get; private set; }
        public DeliveryOrderOffer LastCompletedOrder { get; private set; }
        public float AcceptedAt { get; private set; }
        public bool CanOpenCall => HasPhone && !IsPaused && !IsSettled && !IsDayClosed && ActiveOrder == null && (Stage == DeliveryStage.Available || Stage == DeliveryStage.Complete);
        public bool CanChooseOrder => IsCallOpen && CanOpenCall;
        private RiderMotor rider;
        internal RiderModelVisual RiderPreviewSource => rider != null
            ? rider.GetComponentInChildren<RiderModelVisual>(true) : null;
        // Calls start in the zone where the last delivery ended and prefer other open zones; with fewer zones open, a
        // return or a same-zone delivery is allowed (html-tuning, HTML v5.5).
        public string CurrentZone { get; private set; }
        public ZoneMap ZoneMap => zoneMap;
        private IReadOnlyList<string> openZones = Array.Empty<string>();
        public IReadOnlyCollection<string> OpenZones => openZones;
        public bool IsZoneOpen(string zone)
        {
            // Without a zone map nothing is closed.
            if (zoneMap == null) return true;
            for (int i = 0; i < openZones.Count; i++)
                if (openZones[i] == zone) return true;
            return false;
        }
        private string previousZone;
        private readonly HashSet<int> usedDoors = new HashSet<int>();
        private readonly HashSet<int> offeredDoors = new HashSet<int>();
        private readonly List<int> doorPool = new List<int>(32);
        private readonly List<int> shopPool = new List<int>(4);
        public DeliveryRouteTable RouteTable => routeTable;
        public IReadOnlyList<Transform> ShopPoints => shopPoints;
        public IReadOnlyList<Transform> DoorPoints => doorPoints;
        public float PickupRange => pickupRange;
        private bool UsesGeneratedCalls => routeTable != null && routeTable.IsValid && economy != null && recipient != null
            && shopPoints.Length == routeTable.ShopCount && doorPoints.Length == routeTable.DoorCount;
        private Transform recoveryTarget;
        private bool awaitingThief;
        public bool IsRecoveringFood => Stage == DeliveryStage.FoodLost;
        public bool IsChasingFood => IsRecoveringFood && recoveryTarget != null;
        public bool CanMove => !IsPaused && !IsMapOpen && !IsSettled && !IsGuideHold && (rider == null || !rider.IsRecovering);
        public Transform Target => ActiveOrder == null ? null : Stage == DeliveryStage.FoodDropped ? droppedBag.transform : IsChasingFood ? recoveryTarget :
            Stage == DeliveryStage.Pickup || IsRecoveringFood ? ActiveOrder.PickupPoint : ActiveOrder.Recipient.transform;
        public float TargetDistance => Target == null ? 0f : Vector3.Distance(player.position, Target.position);
        public bool CanPickup => (Stage == DeliveryStage.Pickup || (IsRecoveringFood && !IsChasingFood)) && CanMove && (rider == null || !rider.IsCarried) && ActiveOrder != null
            && Vector3.Distance(player.position, ActiveOrder.PickupPoint.position) <= pickupRange;

        private void Awake()
        {
            rider = player.GetComponent<RiderMotor>();
            bagReadability = DeliveryBagReadability.Create(foodBag);
            if (phoneRecovery == null) phoneRecovery = player.GetComponent<RiderPhoneRecovery>();
            riderCapsule = player.GetComponent<CapsuleCollider>();
            var controller = SceneController.Instance;
            Progress = controller != null ? controller.Progress : null;
            if (Progress == null)
            {
                // Playing the game scene directly starts a fresh day-1 run.
                Progress = new RunProgress(1, economy != null ? economy.StartingDebt : 0);
                if (controller != null) controller.Progress = Progress;
            }
            Progress.RestoreEndlessDue(economy);
            SetUpGrowth();
            homePosition = player.position;
            CurrentZone = startZone;
            openZones = TodaysZones();
            dayDuration = daySettings != null ? daySettings.DurationSeconds : 300d;
            if (homeLeaveDistance <= 0f && !Progress.NeedsEndlessGuide) StartDay();
            FillCandidates(); SelectedOrder = candidates.Count > 0 ? candidates[0] : null;
        }
        private void Start() { ApplyTimeScale(); RefreshBgm(); Notify(); }

        // The opening cinematic, behind the loading cover: holds the day back and moves today's start point. The day
        // still starts on leaving that point.
        public void BeginOpening(Vector3 position, Quaternion rotation)
        {
            IsOpening = true;
            AudioManager.Instance?.StopBGM(0);
            rider.StartFrom(position, rotation);
            homePosition = position;
        }

        public void EndOpening()
        {
            if (!IsOpening) return;
            IsOpening = false;
            ApplyTimeScale();
            RefreshBgm();
            Notify();
        }

        internal void SetTutorialOpen(bool open)
        {
            if (IsTutorialOpen == open) return;
            IsTutorialOpen = open;
            ApplyTimeScale();
            Notify();
        }

        internal void SetGuideHold(bool hold, GuideKeys allows = GuideKeys.None)
        {
            GuideAllows = hold ? allows : GuideKeys.None;
            if (IsGuideHold == hold) return;
            IsGuideHold = hold;
            ApplyTimeScale();
            Notify();
        }
        private bool GuideRefuses(GuideKeys key) => IsGuideHold && (GuideAllows & key) == 0;

        private void Update()
        {
            if (SceneController.IsLoading || IsOpening || IsTutorialOpen) return;
            if (!HasDayStarted && !Progress.NeedsEndlessGuide &&
                (player.position - homePosition).sqrMagnitude >= homeLeaveDistance * homeLeaveDistance) StartDay();
            RefreshDayPhase();
            if (IsRecoveringFood && awaitingThief && (recoveryTarget == null || !recoveryTarget.gameObject.activeInHierarchy))
                RequireReplacement(recoveryTarget);
        }

        public void TryDropFoodOnAccident(Vector3 position, LayerMask groundMask)
        {
            if (Stage != DeliveryStage.Carrying || ActiveOrder == null || !GrowthCallouts.Drops(accidentFoodDropChance, FoodDropChance, "음식 지킴!")) return;
            TryPlaceDroppedFood(position, groundMask);
        }

        public bool TryDropStolenFood(Transform thief)
        {
            if (!IsChasingFood || recoveryTarget != thief || ActiveOrder == null) return false;
            return TryPlaceDroppedFood(thief.position, Physics.DefaultRaycastLayers);
        }

        private bool TryPlaceDroppedFood(Vector3 position, LayerMask groundMask)
        {
            var hits = Physics.RaycastAll(position + Vector3.up * 0.1f, Vector3.down, Mathf.Infinity,
                groundMask, QueryTriggerInteraction.Ignore);
            RaycastHit ground = default;
            foreach (var hit in hits)
            {
                if (hit.rigidbody != null || hit.transform.IsChildOf(player) || hit.normal.y < 0.5f) continue;
                if (ground.collider == null || hit.distance < ground.distance) ground = hit;
            }
            // If there is no reachable floor below the accident, keep the carried order.
            if (ground.collider == null || foodBag == null) return false;
            var bag = Instantiate(foodBag);
            bag.name = "DroppedFood";
            bag.transform.localScale = foodBag.transform.lossyScale;
            bag.transform.rotation = Quaternion.FromToRotation(Vector3.up, ground.normal);
            var meshBounds = bag.GetComponent<MeshFilter>().sharedMesh.bounds;
            var bottomCentre = meshBounds.center - Vector3.up * meshBounds.extents.y;
            bag.transform.position = ground.point - bag.transform.TransformVector(bottomCentre);
            droppedBag = bag.AddComponent<BoxCollider>();
            droppedBag.center = meshBounds.center;
            droppedBag.size = meshBounds.size;
            droppedBag.isTrigger = true;
            bag.layer = LayerMask.NameToLayer("Ignore Raycast");
            bagReadability?.MarkDropped(bag, ground.point, ground.normal);
            bag.SetActive(true);
            overlappingAtDrop = TouchesDroppedBag();
            recoveryTarget = null;
            awaitingThief = false;
            Stage = DeliveryStage.FoodDropped;
            Notify();
            return true;
        }

        private bool TouchesDroppedBag() => Physics.ComputePenetration(
            riderCapsule, riderCapsule.transform.position, riderCapsule.transform.rotation,
            droppedBag, droppedBag.transform.position, droppedBag.transform.rotation, out _, out _);

        private void FixedUpdate()
        {
            if (Stage != DeliveryStage.FoodDropped || IsPaused) return;
            if (!TouchesDroppedBag())
            {
                overlappingAtDrop = false;
                return;
            }
            // The bag starts at the rider's feet. A return contact counts even during a tumble.
            if (overlappingAtDrop && rider.IsRecovering) return;
            Stage = DeliveryStage.Carrying;
            Destroy(droppedBag.gameObject);
            droppedBag = null;
            Notify();
        }

        public bool TryLoseFood(Transform thief)
        {
            RefreshDayPhase();
            if (!CanMove || ActiveOrder == null || Stage != DeliveryStage.Carrying) return false;
            if (ThiefCatchBlocks()) return false;
            recoveryTarget = thief;
            awaitingThief = thief != null;
            Stage = DeliveryStage.FoodLost;
            MarkThief(thief);
            Notify();
            return true;
        }

        public bool TryRecoverFood(Transform thief)
        {
            if (!CanMove || !IsChasingFood || recoveryTarget != thief) return false;
            AudioManager.Instance?.PlaySFX("food_recover");
            recoveryTarget = null;
            awaitingThief = false;
            Stage = DeliveryStage.Carrying;
            NoteFoodRecovered();
            Notify();
            return true;
        }

        public void RequireReplacement(Transform thief)
        {
            if (!IsRecoveringFood || recoveryTarget != thief) return;
            recoveryTarget = null;
            awaitingThief = false;
            Notify();
        }

        private void StartDay()
        {
            if (SceneController.IsLoading || IsOpening) return;
            HasDayStarted = true;
            dayStartedAt = Time.timeAsDouble;
            Notify();
        }

        // Called by both Update and entry points, preventing frame-order races at closing time.
        private void RefreshDayPhase()
        {
            // Without the phone, closing must not freeze the rider before it can be recovered.
            if (DayPhase == WorkDayPhase.Overtime && ActiveOrder == null && HasPhone && !IsPaused)
            { EnterSettlement(); Notify(); return; }
            if (DayPhase != WorkDayPhase.Working || !IsDayClosed) return;
            candidates.Clear();
            SelectedOrder = null;
            if (ActiveOrder != null || !HasPhone) DayPhase = WorkDayPhase.Overtime;
            else EnterSettlement();
            Notify();
        }

        private void EnterSettlement(bool developerShortcut = false)
        {
            if (IsSettled) return;
            if (!developerShortcut && !HasPhone) { DayPhase = WorkDayPhase.Overtime; return; }
            DayPhase = WorkDayPhase.Settlement;
            SettlementElapsedSeconds = developerShortcut ? dayDuration : HasDayStarted ? Time.timeAsDouble - dayStartedAt : 0d;
            Progress.CloseDay(Cash, CompletedCount, economy != null ? economy.LivingCost : 0);
            if (Progress.IsEndless && Progress.IsEnded && !Progress.IsEndlessPreview && !developerShortcut) RunProgress.DeleteEndlessSave();
            IsPaused = false;
            IsCallOpen = false;
            mapOpen = false;
            candidates.Clear();
            SelectedOrder = null;
            IsEnding = EndingCinematic.Begin(this, playOnDevelopmentSave: developerShortcut);
            ApplyTimeScale();
            RefreshBgm();
        }

        public void EndEnding()
        {
            if (!IsEnding) return;
            IsEnding = false;
            ApplyTimeScale();
            RefreshBgm();
            Notify();
        }

        public void SelectCandidate(int index)
        {
            RefreshDayPhase();
            if (!CanChooseOrder || index < 0 || index >= candidates.Count) return;
            SelectedOrder = candidates[index];
            Notify();
        }

        public void AcceptOrder() => TryAcceptOrder(SelectedOrder);

        public bool TryAcceptOrder(DeliveryOrderOffer offer)
        {
            RefreshDayPhase();
            if (!CanChooseOrder || offer == null || !offer.IsValid || !candidates.Contains(offer)) return false;
            ActiveOrder = offer;
            orderViewOpen = false;
            // The offers that were not taken are dropped, so the next call screen is built in the zone where this
            // delivery ends rather than offering a stale call from the old zone.
            candidates.Clear();
            SelectedOrder = null;
            AcceptedAt = Time.time;
            HasPickedUp = false;
            activeTimeLimit = Math.Max(1d, offer.TimeLimitSeconds);
            activeOnTimeReward = Mathf.Max(0, offer.OnTimeReward);
            activeLateReward = Mathf.Max(0, offer.LateReward);
            offer.Recipient.AssignHome(offer.DestinationPoint.position + Vector3.up * recipientHeight, offer.DestinationPoint.rotation);
            Stage = DeliveryStage.Pickup;
            IsCallOpen = false;
            mapOpen = false;
            ApplyTimeScale();
            Notify();
            return true;
        }

        public bool TryPickup()
        {
            RefreshDayPhase();
            if (!CanPickup) return false;
            recoveryTarget = null;
            awaitingThief = false;
            bool firstPickup = !HasPickedUp;
            if (firstPickup)
            {
                HasPickedUp = true;
                pickedUpTime = Time.timeAsDouble;
                orderDeadline = pickedUpTime + activeTimeLimit;
            }
            Stage = DeliveryStage.Carrying;
            Notify();
            AudioManager.Instance?.PlaySFX("delivery_start");
            // Once per call (a re-pickup after theft does not count): charges the 1·2·3 skills, starts the call's pay.
            if (firstPickup) OrderPickedUp?.Invoke();
            return true;
        }

        public bool TryDeliver(DeliveryResident recipient)
        {
            RefreshDayPhase();
            if (!CanMove || Stage != DeliveryStage.Carrying || ActiveOrder == null || recipient != ActiveOrder.Recipient) return false;
            CompleteDelivery(0);
            return true;
        }

        // A punch on the recipient, or (growth tree ◆ 공중 배달) a thrown rider landing near the door with bonus stars.
        private void CompleteDelivery(int bonusStars)
        {
            bool late = IsOrderLate;
            int reward = late ? activeLateReward : activeOnTimeReward;
            int stars = (late ? 1 : 2) + Mathf.Max(0, bonusStars);
            var result = new DeliveryResult(ActiveOrder, Time.timeAsDouble - pickedUpTime, late, reward, stars);
            LastCompletedOrder = ActiveOrder;
            if (ActiveOrder.DoorIndex >= 0)
            {
                usedDoors.Add(ActiveOrder.DoorIndex);
                previousZone = CurrentZone;
                CurrentZone = ActiveOrder.DestinationZone;
            }
            ActiveOrder = null;
            orderViewOpen = false;
            Stage = DeliveryStage.Complete;
            CompletedCount++;
            if (!late) OnTimeCount++;
            LastResult = result;
            results.Add(result);
            Cash += reward;
            PayRisk(late);
            Progress.AwardStars(stars);
            if (IsDayClosed) EnterSettlement();
            else
            {
                // The call screen is opened manually so the flying recipient stays in view.
                FillCandidates();
                SelectedOrder = candidates.Count > 0 ? candidates[0] : null;
            }
            Notify();
        }

        private void FillCandidates()
        {
            if (IsDayClosed) return;
            if (!UsesGeneratedCalls)
            {
                Debug.LogError("DeliverySession needs a route table, economy settings, recipient and matching shop/door points.", this);
                return;
            }
            FillGeneratedCandidates();
        }

        // Today's open zones: with a zone map they open in the economy's order, one more each day; without, every zone.
        private IReadOnlyList<string> TodaysZones()
        {
            if (zoneMap != null && economy != null && Progress != null) return economy.ZonesForDay(Progress.Day);
            var all = new List<string>();
            if (routeTable != null)
                for (int i = 0; i < routeTable.DoorCount; i++)
                    if (!all.Contains(routeTable.DoorZone(i))) all.Add(routeTable.DoorZone(i));
            return all;
        }

        // Each call picks up at a different shop of the current zone, nearest first (user rule), and goes to a house in
        // another open zone when there is one (html-tuning rule), with distance pricing. Doors are not reused within the
        // day unless nothing else is left.
        private void FillGeneratedCandidates()
        {
            if (candidates.Count > 0) return;
            ShopsByDistance(CurrentZone);
            if (shopPool.Count == 0) return;
            var zonePool = DeliveryZoneRules.CandidateZones(openZones, CurrentZone, previousZone,
                Mathf.Clamp(candidateCount, 1, 2), count => UnityEngine.Random.Range(0, count));
            offeredDoors.Clear();
            for (int z = 0; z < zonePool.Count; z++)
            {
                string zone = zonePool[z];
                int shop = shopPool[z % shopPool.Count];
                int door = PickDoor(shop, zone);
                if (door < 0) continue;
                offeredDoors.Add(door);
                float distance = routeTable.ShopToDoor(shop, door);
                var tier = economy.Tier(distance);
                int reward = economy.Reward(distance);
                candidates.Add(new DeliveryOrderOffer(nextOrderNumber++, shopPoints[shop], recipient, doorPoints[door],
                    routeTable.ShopName(shop), economy.RandomCustomer(), economy.RandomFood(), reward, economy.LateReward(reward),
                    economy.TimeLimit(distance) + Growth.CallTimeBonusSeconds, distance, tier.label, routeTable.ShopZone(shop), zone, shop, door));
            }
        }

        // The zone's shops, nearest to the rider first. Standing in a closed zone, any open zone's shop will do.
        private void ShopsByDistance(string zone)
        {
            shopPool.Clear();
            bool currentOpen = IsZoneOpen(zone);
            for (int i = 0; i < routeTable.ShopCount; i++)
                if (shopPoints[i] != null && (currentOpen ? routeTable.ShopZone(i) == zone : IsZoneOpen(routeTable.ShopZone(i)))) shopPool.Add(i);
            var from = player.position;
            shopPool.Sort((a, b) => HorizontalDistance(shopPoints[a].position, from).CompareTo(HorizontalDistance(shopPoints[b].position, from)));
        }

        private int PickDoor(int shop, string zone)
        {
            doorPool.Clear();
            for (int i = 0; i < routeTable.DoorCount; i++)
                if (routeTable.DoorZone(i) == zone && doorPoints[i] != null) doorPool.Add(i);
            var eligible = DeliveryZoneRules.EligibleDoors(doorPool, usedDoors, offeredDoors,
                i => routeTable.ShopToDoor(shop, i), i => HorizontalDistance(doorPoints[i].position, player.position),
                economy.MinimumDistanceForOpenCount(openZones.Count), economy.ReuseExclusionDistance);
            return eligible.Count == 0 ? -1 : eligible[UnityEngine.Random.Range(0, eligible.Count)];
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
            => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        public void TogglePause()
        {
            RefreshDayPhase();
            if (IsSettled || IsOpening || IsTutorialOpen) return;
            IsPaused = !IsPaused;
            IsPauseSettingsOpen = false;
            ApplyTimeScale();
            Notify();
        }

        public void SetPauseSettingsOpen(bool open)
        {
            if (!IsPaused || IsPauseSettingsOpen == open) return;
            IsPauseSettingsOpen = open;
            Notify();
        }

        // The map keeps the day running; only the call screen stops time. M on the call screen goes straight on to the
        // map, as Tab on the map goes straight on to the calls (user report 2026-11-30: it used to only close the calls).
        // A car hitting the rider while the map is open closes it, so the rider flies like in any car accident
        // (user choice 2026-12-05). The call screen stops time, so no car can reach the rider then.
        public void CloseMapForAccident()
        {
            if (!mapOpen) return;
            mapOpen = false;
            Notify();
        }

        public void ToggleMap()
        {
            RefreshDayPhase();
            if (!HasPhone || IsPaused || IsSettled || GuideRefuses(GuideKeys.Map)) return;
            if (IsCallOpen) CloseCall();
            mapOpen = !mapOpen;
            if (mapOpen) orderViewOpen = false;
            Notify();
        }

        public bool OpenCall()
        {
            RefreshDayPhase();
            if (IsCallOpen || !CanOpenCall) return false;
            if (candidates.Count == 0) FillCandidates();
            if (candidates.Count == 0) return false;
            if (SelectedOrder == null || !candidates.Contains(SelectedOrder)) SelectedOrder = candidates[0];
            IsCallOpen = true;
            mapOpen = false;
            ApplyTimeScale();
            Notify();
            return true;
        }

        public void CloseCall()
        {
            if (!IsCallOpen) return;
            IsCallOpen = false;
            ApplyTimeScale();
            Notify();
        }

        // Tab opens the call screen and closes it again; a call is accepted by clicking it. During a delivery Tab holds
        // the phone up on the current order instead (2026-11-29).
        public void ToggleCall()
        {
            if (!HasPhone || IsPaused || IsSettled || GuideRefuses(GuideKeys.Call)) return;
            if (IsCallOpen) { CloseCall(); return; }
            if (ActiveOrder != null)
            {
                orderViewOpen = !orderViewOpen;
                if (orderViewOpen) mapOpen = false;
                Notify();
                return;
            }
            OpenCall();
        }

        public void NotifyPhoneAvailabilityChanged()
        {
            if (!HasPhone) { mapOpen = false; orderViewOpen = false; IsCallOpen = false; }
            RefreshDayPhase();
            ApplyTimeScale();
            Notify();
        }

        public void HandleEscape()
        {
            if (IsPaused && IsPauseSettingsOpen) SetPauseSettingsOpen(false);
            else if (IsPaused) TogglePause();
            else if (IsCallOpen) CloseCall();
            else if (IsOrderViewOpen) { orderViewOpen = false; Notify(); }
            else if (mapOpen) ToggleMap();
            else TogglePause();
        }

        private void ApplyTimeScale() => Time.timeScale = IsStreetStopped || IsCallOpen ? 0f : 1f;
        public void ResumeAfterLoading()
        {
            if (!IsOpening) TryShowEndlessGuide();
            ApplyTimeScale(); RefreshBgm(); Notify();
        }

        internal void TryShowEndlessGuide()
        {
            if (Progress?.NeedsEndlessGuide != true || SceneController.IsLoading || IsOpening || IsTutorialOpen || IsSettled) return;
            SetTutorialOpen(true);
            StartCoroutine(DeliveryTutorial.Show(this, endless: true));
        }

        private void RefreshBgm()
        {
            // The cinematics start their own music: the opening with its first picture (OpeningCinematic), the
            // ending as the receipt lands (EndingCinematic). Skipping either comes here.
            if (SceneController.IsLoading || IsOpening || IsEnding) return;
            AudioManager.Instance?.PlayBGM(IsSettled ? "BGM_result" : "BGM_Ingame");
        }


        // Settlement actions. RunProgress applies the money rules; the session is the only caller. Tree points are spent
        // in DeliverySession.Growth.
        public bool TryRepayDebt()
        {
            long debt = Progress.Debt;
            if (!IsSettled || !Progress.TryRepay()) return false;
            RunProgress.DeleteSave();
            paidCampaignDebt = true;
            IsPayoff = DebtPayoff.Begin(this, debt);
            Notify();
            return true;
        }

        // Developer tools: the ending without having earned it. The save file stays.
        internal bool DevPayOff()
        {
            long debt = Progress.Debt;
            if (!IsSettled || IsEnding || !Progress.DevRepay()) return false;
            IsDevelopmentPayoff = true;
            IsPayoff = DebtPayoff.Begin(this, debt, playOnDevelopmentSave: true);
            Notify();
            return true;
        }

        internal void EndPayoff()
        {
            if (!IsPayoff) return;
            IsPayoff = false;
            Notify();
        }

        // Closing the settlement screen always saves the start of the next day, whether the player continues or quits.
        private bool paidCampaignDebt;
        internal bool IsDevelopmentPayoff { get; private set; }
        public bool CanStartEndless => (paidCampaignDebt || IsDevelopmentPayoff) && IsSettled && !IsPayoff && !IsEnding &&
            !leavingScene && economy != null && Progress.IsEnded && !Progress.IsEndless &&
            !RunProgress.HasEndlessSave;

        public long NextEndlessDue => Progress.IsEndless ? economy.EndlessCharge(Progress.EndlessDay + 1) : 0;

        public void ContinueToNextDay()
        {
            if (CanStartEndless)
            {
                var controller = SceneController.Instance;
                if (controller == null || SceneController.IsLoading || !Progress.EnterEndless(economy.EndlessCharge(1), IsDevelopmentPayoff)) return;
                leavingScene = true;
                Progress.Save();
                Time.timeScale = 1f;
                controller.NextScene(ESceneType.GameScene);
            }
            else if (!Progress.IsEnded) LeaveSettlement(ESceneType.GameScene);
        }
        public void SaveAndLeaveToTitle() => LeaveSettlement(ESceneType.Title);

        private void LeaveSettlement(ESceneType destination)
        {
            if (!IsSettled || IsPayoff || leavingScene) return;
            leavingScene = true;
            if (!Progress.IsEnded)
            {
                Progress.StartNextDay(NextEndlessDue);
                Progress.Save();
            }
            else if (SceneController.Instance != null) SceneController.Instance.Progress = null;
            // 정산 화면에서 멈춘 시간을 다시 흐르게 한 뒤 전역 매니저에게 씬 전환을 맡긴다.
            Time.timeScale = 1f;
            SceneController.Instance.NextScene(Progress.IsEnded ? ESceneType.Title : destination);
        }

        // A fixed event's goal pays straight into today's cash, settled with the deliveries.
        public void AwardEventBonus(int amount)
        {
            if (amount <= 0 || IsSettled) return;
            Cash += amount;
            Notify();
        }

        private void Notify()
        {
            foodBag.SetActive(Stage == DeliveryStage.Carrying);
            bool canLook = !IsMapOpen && !IsStreetStopped;
            Cursor.lockState = canLook ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !canLook;
            Changed?.Invoke();
        }

        private void OnDestroy()
        {
            TearDownGrowth();
            bagReadability?.Dispose();
            Time.timeScale = SceneController.IsLoading ? 0f : 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}
