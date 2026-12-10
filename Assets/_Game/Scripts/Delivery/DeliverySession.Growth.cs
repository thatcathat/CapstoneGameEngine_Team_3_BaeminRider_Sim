using UnityEngine;

namespace DeliveryRider
{
    // Growth in the day scene: the tree effects other systems read, the vehicle (equipped in the vehicle window, put on
    // each morning), spending on the tree window, and the developer hooks (command line, forcing the day to close).
    public sealed partial class DeliverySession
    {
        [Header("Growth")]
        [Tooltip("Tree points, node values and the vehicle ladder. Empty uses the plan v1 defaults.")]
        [SerializeField] private GrowthSettings growthSettings;
        private GrowthSettings fallbackGrowth;
        private GrowthEffects growth;

        public GrowthSettings GrowthSettings
        {
            get
            {
                if (growthSettings != null) return growthSettings;
                if (fallbackGrowth == null)
                {
                    fallbackGrowth = ScriptableObject.CreateInstance<GrowthSettings>();
                    fallbackGrowth.hideFlags = HideFlags.DontSave;
                }
                return fallbackGrowth;
            }
        }
        public GrowthEffects Growth => growth ??= new GrowthEffects(GrowthSettings);
        // Ridden today: the equipped vehicle put on in the morning, or the one the vehicle window's 「장착」 put on.
        public int TodayVehicleTier { get; private set; }
        // The best vehicle the stars have unlocked; any unlocked one can be equipped (tier 0, 뚜벅이, is the E-off walk).
        public int UnlockedVehicleTier => Progress != null ? GrowthSettings.VehicleTier(Progress.Stars) : 0;
        // Put on next morning: the player's choice, never above what is unlocked. Reading it first puts on by itself a
        // vehicle the stars have newly unlocked (once per vehicle, RunProgress.CatchUpVehicle).
        public int EquippedVehicleTier
        {
            get
            {
                CatchUpVehicle();
                return Progress != null ? Mathf.Clamp(Progress.VehicleEquipped, 0, UnlockedVehicleTier) : 0;
            }
        }
        public int TomorrowVehicleTier => EquippedVehicleTier;
        // Unlocked and put on by itself since the last morning, not announced yet (-1: none): the vehicle window marks it.
        public int NewVehicleTier { get { CatchUpVehicle(); return Progress != null ? Progress.VehicleToAnnounce : -1; } }
        // Put on by itself and announced this morning (-1: none): the HUD's E cue says so.
        public int AnnouncedVehicleTier { get; private set; } = -1;
        public string VehicleName(int tier) => GrowthSettings.VehicleAt(tier).name;
        // Walking keeps the rider's own run speed (vehicle speed 0).
        public float VehicleSpeed(int tier)
        {
            float speed = GrowthSettings.VehicleAt(tier).speed;
            return speed > 0f ? speed : rider != null ? rider.BaseSpeed : 0f;
        }
        public int StarsToday
        {
            get
            {
                int stars = 0;
                for (int i = 0; i < results.Count; i++) stars += results[i].Stars;
                return stars;
            }
        }
        public float FoodDropChance => Growth.FoodDropChance(accidentFoodDropChance);
        public GrowthBases GrowthBases => new GrowthBases(phoneRecovery != null ? phoneRecovery.BaseDropChance : 0f,
            accidentFoodDropChance, rider != null ? rider.BasePunchRadius : 0f);

        private void SetUpGrowth()
        {
            GrowthTree.ApplyCommandLine(Progress, GrowthSettings);
            Growth.Bind(Progress);
            GrowthTree.BindForDevelopment(Progress, GrowthSettings);
            Progress.GrowthChanged += OnGrowthChanged;
            OrderPickedUp += ResetCallPay;
            int tier = EquippedVehicleTier;
            AnnouncedVehicleTier = Progress.TakeVehicleAnnouncement();
            PutOnVehicle(tier);
        }

        // The vehicle window's 「장착」: an unlocked vehicle (not 뚜벅이, that is E) for the next mornings, and on the rider at
        // once (the window opens at the settlement, so the rider rides it from the next morning's first step).
        public bool CanEquipVehicle(int tier) => Progress != null && !Progress.IsEnded && tier >= 1 && tier <= UnlockedVehicleTier;

        public bool TryEquipVehicle(int tier)
        {
            if (!CanEquipVehicle(tier)) return false;
            CatchUpVehicle();
            PutOnVehicle(tier);
            Progress.EquipVehicle(tier);
            Notify();
            return true;
        }

        private void CatchUpVehicle()
        {
            if (Progress != null) Progress.CatchUpVehicle(GrowthSettings.VehicleTier(Progress.Stars));
        }

        // On the rider: the vehicle, ridden, and the 뚜벅이 values for walking with it off.
        private void PutOnVehicle(int tier)
        {
            TodayVehicleTier = tier;
            if (rider == null) return;
            var foot = GrowthSettings.VehicleAt(0);
            var vehicle = GrowthSettings.VehicleAt(tier);
            rider.SetFootValues(foot.name, foot.speed, foot.accelerationScale);
            rider.EquipVehicle(tier, vehicle.name, vehicle.speed, vehicle.accelerationScale);
        }

        private void TearDownGrowth()
        {
            if (Progress == null) return;
            Progress.GrowthChanged -= OnGrowthChanged;
            OrderPickedUp -= ResetCallPay;
            GrowthTree.UnbindForDevelopment(Progress);
        }

        private void OnGrowthChanged() => Notify();

        public bool CanSpendGrowth(GrowthNode node) => IsSettled && GrowthTree.CanSpend(Progress, GrowthSettings, node);
        public bool TrySpendGrowth(GrowthNode node) => IsSettled && GrowthTree.TrySpend(Progress, GrowthSettings, node);

        public bool TryResetGrowth()
        {
            if (!IsSettled || Progress.IsEnded) return false;
            Progress.ClearGrowth();
            return true;
        }

        // ◆ 공중 배달: a thrown rider whose accident flight first comes down within the node's radius of the delivery door
        // delivers at once, with bonus stars. The rider calls this at that first floor contact; food dropped by the
        // accident is not carried, so it does not count.
        public int AirDeliveries { get; private set; }

        public bool TryAirDelivery(Vector3 landing)
        {
            float radius = Growth.AirDeliveryRadius;
            if (radius <= 0f || IsPaused || IsSettled || Stage != DeliveryStage.Carrying || ActiveOrder == null) return false;
            var door = ActiveOrder.DestinationPoint.position;
            if (Vector3.ProjectOnPlane(landing - door, Vector3.up).sqrMagnitude > radius * radius) return false;
            RefreshDayPhase();
            if (IsSettled || ActiveOrder == null) return false;
            AirDeliveries++;
            CompleteDelivery(Growth.AirDeliveryBonusStars);
            return true;
        }

        // The shortcut skips an unfinished order, but plays the ordinary close-of-day sequence.
        public bool DevOpenSettlementNow()
        {
            if (IsSettled || IsOpening || Progress == null || Progress.IsEnded || SceneController.IsLoading) return false;
            ActiveOrder = null;
            orderViewOpen = false;
            HasPickedUp = false;
            Stage = DeliveryStage.Complete;
            HasDayStarted = true;
            dayStartedAt = Time.timeAsDouble - dayDuration;
            if (Application.isPlaying) FindFirstObjectByType<DaySky>()?.DevSnapToClosing();
            EnterSettlement(developerShortcut: true);
            Notify();
            return IsSettled;
        }

        // Developer tools and checks: end today's clock now. With no order open the day settles at once; a carried order still finishes first, as at a normal closing.
        public bool DevCloseDayNow()
        {
            if (IsSettled || Progress == null || Progress.IsEnded || SceneController.IsLoading) return false;
            HasDayStarted = true;
            dayStartedAt = Time.timeAsDouble - dayDuration - 0.01d;
            RefreshDayPhase();
            return true;
        }
    }
}
