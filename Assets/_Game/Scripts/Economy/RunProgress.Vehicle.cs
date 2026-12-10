using System;

namespace DeliveryRider
{
    // The vehicle the run rides each morning (탈것 창 「장착」, 12/10). A vehicle the stars unlock for the first time is
    // put on by itself once (CatchUpVehicle); after that the player's choice stays. Both numbers are saved; a save from
    // before this reads 0 for both and catches up to its best vehicle at the next morning, as it rode before.
    public sealed partial class RunProgress
    {
        public int VehicleEquipped { get; private set; }
        // The highest tier already put on by itself.
        public int VehicleSeen { get; private set; }
        // A tier first unlocked and put on by itself, not yet announced on a morning (-1: none). Not saved.
        public int VehicleToAnnounce { get; private set; } = -1;

        public void EquipVehicle(int tier)
        {
            tier = Math.Max(0, tier);
            if (tier == VehicleEquipped) return;
            VehicleEquipped = tier;
            GrowthChanged?.Invoke();
        }

        // True when unlocked is new: it is equipped now and waits to be announced.
        public bool CatchUpVehicle(int unlocked)
        {
            if (unlocked <= VehicleSeen) return false;
            VehicleSeen = unlocked;
            VehicleEquipped = unlocked;
            VehicleToAnnounce = unlocked;
            return true;
        }

        // The morning's announcement: the tier to announce if it is still the one equipped, once.
        public int TakeVehicleAnnouncement()
        {
            int tier = VehicleToAnnounce == VehicleEquipped ? VehicleToAnnounce : -1;
            VehicleToAnnounce = -1;
            return tier;
        }

        private void LoadVehicle(int equipped, int seen)
        {
            VehicleEquipped = Math.Max(0, equipped);
            VehicleSeen = Math.Max(0, seen);
        }
    }
}
