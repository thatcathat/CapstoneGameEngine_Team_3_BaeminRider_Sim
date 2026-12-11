using System;
using System.IO;
using UnityEngine;

namespace DeliveryRider
{
    // Progress that survives scene reloads and is saved when a day is closed.
    // Day-only values (today's income, deliveries) stay in DeliverySession.
    public sealed partial class RunProgress
    {
        public int Day { get; private set; }
        public long Cash { get; private set; }
        public long Debt { get; private set; }
        // Accumulated like experience and never spent (growth plan v1): tree points and the vehicle follow it.
        public long Stars { get; private set; }
        public void AwardStars(int amount) { if (!DayClosed && !IsEnded && amount > 0) Stars += amount; }
        public int TotalDeliveries { get; private set; }
        public bool IsEnded { get; private set; }
        public int EndlessDay { get; private set; }
        private bool endlessGuideSeen;
        internal bool NeedsEndlessGuide => EndlessDay == 1 && !endlessGuideSeen && !DayClosed && !IsEnded;
        internal void ConfirmEndlessGuide()
        {
            if (!NeedsEndlessGuide) return;
            endlessGuideSeen = true;
            Save();
        }
        public bool IsEndless => EndlessDay > 0;
        internal bool IsEndlessPreview { get; private set; }
        public long EndlessDue { get; private set; }
        public long DisplayedDebt => IsEndless ? EndlessDue : Debt;

        internal void RestoreEndlessDue(DeliveryEconomySettings economy)
        {
            if (IsEndless && !DayClosed && EndlessDue <= 0 && economy != null)
                EndlessDue = economy.EndlessCharge(EndlessDay);
        }
        public long EndlessPaid { get; private set; }
        private int endlessStartDeliveries;
        public int EndlessDeliveries => IsEndless ? Math.Max(0, TotalDeliveries - endlessStartDeliveries) : 0;
        public long EndlessShortfall => IsEndless && DayClosed && IsEnded ? EndlessDue - EndlessPaid : 0;

        internal static long EndlessCharge(int day, int initialCharge, float dailyIncreasePercent)
        {
            const long maximum = long.MaxValue - long.MaxValue % 100;
            if (initialCharge <= 0) return 0;
            // Compute from the original charge, not yesterday's rounded display amount.
            double amount = initialCharge * Math.Pow(1d + Math.Max(0d, dailyIncreasePercent) / 100d, Math.Max(1, day) - 1);
            double units = Math.Round(amount / 100d, MidpointRounding.AwayFromZero);
            return units >= maximum / 100L ? maximum : (long)units * 100L;
        }

        internal bool EnterEndless(long firstCharge, bool preview)
        {
            if (!IsEnded || IsEndless || !DayClosed || Debt != 0) return false;
            IsEnded = false;
            EndlessDay = 1;
            IsEndlessPreview = preview;
            endlessStartDeliveries = TotalDeliveries;
            EndlessDue = firstCharge;
            Cash = 0;
            Day++;
            DayClosed = false;
            LivingCostPaid = DebtAddedToday = 0;
            return true;
        }

        // Settlement of the current day, applied at most once per day.
        public bool DayClosed { get; private set; }
        public long LivingCostPaid { get; private set; }
        public long DebtAddedToday { get; private set; }

        public RunProgress(int day, long debt)
        {
            Day = Mathf.Max(1, day);
            Debt = Math.Max(0, debt);
        }

        // Income joins the cash, then the living cost is taken; any shortfall becomes debt (cash never goes negative).
        public void CloseDay(long income, int deliveries, long livingCost)
        {
            if (DayClosed || IsEnded) return;
            DayClosed = true;
            income = Math.Max(0, income);
            Cash = IsEndless && income > long.MaxValue - Cash ? long.MaxValue : Cash + income;
            TotalDeliveries += Math.Max(0, deliveries);
            if (IsEndless)
            {
                EndlessPaid = Math.Min(Cash, EndlessDue);
                Cash -= EndlessPaid;
                IsEnded = EndlessPaid < EndlessDue;
                return;
            }
            livingCost = Math.Max(0, livingCost);
            LivingCostPaid = Math.Min(Cash, livingCost);
            DebtAddedToday = livingCost - LivingCostPaid;
            Cash -= LivingCostPaid;
            Debt += DebtAddedToday;
        }

        // Debt is repaid only in full, which ends the run.
        public bool CanRepay => DayClosed && !IsEnded && !IsEndless && Debt > 0 && Cash >= Debt;

        public bool TryRepay()
        {
            if (!CanRepay) return false;
            Cash -= Debt;
            Debt = 0;
            IsEnded = true;
            return true;
        }

        // Developer tools: pays whatever is owed, even without the money for it.
        internal bool DevRepay()
        {
            if (IsEndless) return false;
            if (Cash < Debt) Cash = Debt;
            return TryRepay();
        }

        public void StartNextDay(long nextEndlessDue = 0)
        {
            if (!DayClosed || IsEnded) return;
            Day++;
            if (IsEndless)
            {
                EndlessDay++;
                EndlessDue = nextEndlessDue;
                EndlessPaid = 0;
            }
            DayClosed = false;
            LivingCostPaid = DebtAddedToday = 0;
        }

        [Serializable]
        private sealed class SaveData
        {
            public int version = SaveVersion;
            public int day;
            public long cash;
            public long debt; public long stars;
            public int totalDeliveries;
            public int endlessDay, endlessStartDeliveries;
            public bool endlessGuideSeen;
            public long endlessDue;
            // Tree ranks by GrowthNode index for the tree layout growthVersion names. A save from another layout (tree v1
            // had 21 nodes and no growthVersion, read as 0) keeps its day, money and stars but none of its ranks: the
            // stars stay, so the points come back to spend again. No initializer, so a missing field reads as 0.
            public int growthVersion;
            public int[] growth;
            // The equipped vehicle and the highest one put on by itself (RunProgress.Vehicle.cs); missing reads 0.
            public int vehicleEquipped, vehicleSeen;
        }

        private const int SaveVersion = 1;
        // The tree layout of the saved ranks (growth tree v2, 12/10). Raising it clears the ranks of older saves only.
        // 3 (12/11): same layout, but a node now needs its linked nodes at full rank, so a tree taken under the old
        // rule (rank 1 was enough) could break it; those ranks are dropped and the stars give the points back.
        private const int GrowthVersion = 3;
        // Checks point this elsewhere so they never touch the player's save.
        public static string SaveFileName { get; set; } = "save.json";
        private static string SavePath => Path.Combine(Application.persistentDataPath, SaveFileName);
        private static string EndlessSavePath => SavePath + ".endless";
        public static bool HasEndlessSave => File.Exists(EndlessSavePath);
        public static bool HasSave => File.Exists(SavePath) || HasEndlessSave;

        // Saves the start of the next day; call after StartNextDay.
        public void Save()
        {
            if (IsEnded || IsEndlessPreview) return;
            var data = new SaveData { day = Day, cash = Cash, stars = Stars, debt = Debt, totalDeliveries = TotalDeliveries,
                endlessDay = EndlessDay, endlessDue = EndlessDue, endlessStartDeliveries = endlessStartDeliveries,
                endlessGuideSeen = endlessGuideSeen,
                growthVersion = GrowthVersion, growth = (int[])growthRanks.Clone(), vehicleEquipped = VehicleEquipped, vehicleSeen = VehicleSeen };
            try { File.WriteAllText(IsEndless ? EndlessSavePath : SavePath, JsonUtility.ToJson(data)); }
            catch (Exception exception) { Debug.LogWarning("Save failed: " + exception.Message); }
        }

        public static RunProgress Load() => LoadSlot(SavePath, false) ?? LoadSlot(EndlessSavePath, true);

        private static RunProgress LoadSlot(string path, bool endless)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var data = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
                if (data == null || data.version != SaveVersion || data.day < 1 || (data.endlessDay > 0) != endless) return null;
                var run = new RunProgress(data.day, data.debt)
                {
                    Cash = Math.Max(0, data.cash), Stars = Math.Max(0, data.stars), TotalDeliveries = data.totalDeliveries,
                    EndlessDay = data.endlessDay, EndlessDue = Math.Max(0, data.endlessDue),
                    endlessStartDeliveries = Math.Max(0, data.endlessStartDeliveries),
                    endlessGuideSeen = data.endlessGuideSeen
                };
                if (data.growthVersion == GrowthVersion) run.LoadGrowth(data.growth);
                run.LoadVehicle(data.vehicleEquipped, data.vehicleSeen);
                return run;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Save could not be read, starting fresh: " + exception.Message);
                return null;
            }
        }

        public static void DeleteSave() => DeleteSlot(SavePath);
        internal static void DeleteEndlessSave() => DeleteSlot(EndlessSavePath);

        private static void DeleteSlot(string path)
        {
            try { File.Delete(path); }
            catch (Exception exception) { Debug.LogWarning("Save could not be deleted: " + exception.Message); }
        }
    }
}
