using UnityEngine;

namespace DeliveryRider
{
    // Growth in the day scene: the tree effects other systems read, today's vehicle, spending on the tree window, and
    // the developer hooks (command line, forcing the day to close).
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
        // Chosen from the stars at the start of the day: stars earned today change the vehicle from tomorrow.
        public int TodayVehicleTier { get; private set; }
        public int TomorrowVehicleTier => GrowthSettings.VehicleTier(Progress.Stars);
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
            TodayVehicleTier = GrowthSettings.VehicleTier(Progress.Stars);
            var vehicle = GrowthSettings.VehicleAt(TodayVehicleTier);
            if (rider != null) rider.EquipVehicle(TodayVehicleTier, vehicle.name, vehicle.speed, vehicle.accelerationScale);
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

        // Developer tools and checks: end today's clock now. With no order open the day settles at once and the tree
        // window opens; a carried order still finishes first, as at a normal closing.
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
