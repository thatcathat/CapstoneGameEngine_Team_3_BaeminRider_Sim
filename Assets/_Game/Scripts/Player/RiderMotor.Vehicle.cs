using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryRider
{
    // The vehicle under the rider (팀 메모 12/10: 「탈것 인게임에서 키로 On/Off · 탈것 선택은 업그레이드 창에서 장착」). Each
    // morning the session puts on the equipped vehicle, ridden (on). E gets off: the vehicle is put away and the rider
    // goes on foot at the 뚜벅이 values (GrowthSettings vehicles[0]); E again gets back on the equipped one. E does
    // nothing while thrown or getting up, carried, on the jetpack or gliding, or with the game stopped. Vehicles only
    // change speed and inertia; what is drawn follows VehicleTier (RiderModelVisual, RiderVehicleVisual).
    public sealed partial class RiderMotor
    {
        private InputAction vehicleKey;
        private float vehicleSpeed, vehicleAccelerationScale = 1f;
        private float equippedSpeed, equippedAccelerationScale = 1f, footSpeed, footAccelerationScale = 1f;
        private string equippedName = "", footName = "";

        // Put on for today (0: nothing to ride) and whether the rider is on it.
        public int EquippedTier { get; private set; }
        public bool VehicleOn { get; private set; } = true;
        // Ridden now: the equipped vehicle while on, nothing (0, on foot) while off.
        public int VehicleTier => VehicleOn ? EquippedTier : 0;
        // Tier 1 shows the inline skates; tier 2 and 3 sit on the bicycle and scooter models (RiderVehicleVisual).
        public bool HasInline => VehicleTier == 1;
        public string VehicleName => VehicleTier > 0 || EquippedTier == 0 ? equippedName : footName;
        // Raised after E switched (true: back on). Presentation listens (RiderDust); counted for the checks.
        public event System.Action<bool> VehicleToggled;
        public int VehicleToggles { get; private set; }

        public bool CanToggleVehicle => EquippedTier > 0 && isActiveAndEnabled && !inputBlocked && session != null
            && !session.IsPaused && !session.IsSettled && !session.IsMapOpen && !session.IsCallOpen && !session.IsGuideHold
            && ReactionState == RiderReactionState.Normal && !IsRecovering && !IsCarried && !IsJetting && !IsGliding && !zoneHopping;

        private void CreateVehicleInput()
        {
            vehicleKey = gameplay.AddAction("Vehicle", InputActionType.Button, "<Keyboard>/e");
            vehicleKey.performed += _ => TryToggleVehicle();
        }

        // The session's morning call (and the vehicle window's 「장착」): the rider is on it at once.
        public void EquipVehicle(int tier, string vehicleName, float topSpeed, float accelerationScale)
        {
            EquippedTier = Mathf.Max(0, tier);
            equippedName = vehicleName ?? "";
            equippedSpeed = EquippedTier > 0 ? Mathf.Max(0f, topSpeed) : 0f;
            equippedAccelerationScale = EquippedTier > 0 ? Mathf.Clamp(accelerationScale, 0.1f, 1f) : 1f;
            VehicleOn = true;
            ApplyVehicle();
        }

        // On foot (off, or nothing equipped yet): speed 0 keeps the rider's own run speed, as 뚜벅이 does.
        public void SetFootValues(string name, float topSpeed, float accelerationScale)
        {
            footName = name ?? "";
            footSpeed = Mathf.Max(0f, topSpeed);
            footAccelerationScale = Mathf.Clamp(accelerationScale <= 0f ? 1f : accelerationScale, 0.1f, 1f);
            ApplyVehicle();
        }

        public bool TryToggleVehicle()
        {
            if (!CanToggleVehicle) return false;
            VehicleOn = !VehicleOn;
            VehicleToggles++;
            ApplyVehicle();
            AudioManager.Instance?.PlaySFX("jump");
            VehicleToggled?.Invoke(VehicleOn);
            return true;
        }

        // Without E's sound and dust: the opening cinematic puts the vehicle away for the walk out of the door.
        internal void SetVehicleOn(bool on)
        {
            VehicleOn = on;
            ApplyVehicle();
        }

        private void ApplyVehicle()
        {
            bool riding = VehicleTier > 0;
            vehicleSpeed = riding ? equippedSpeed : footSpeed;
            vehicleAccelerationScale = riding ? equippedAccelerationScale : footAccelerationScale;
        }
    }
}
