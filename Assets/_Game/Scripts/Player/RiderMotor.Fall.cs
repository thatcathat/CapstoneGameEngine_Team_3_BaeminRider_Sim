namespace DeliveryRider
{
    // events-trial pack Fall: mash-to-escape (MashEscape) reads the rider's own jump and punch buttons
    // (Space, F, left click), so a rebind or a blocked keyboard applies to mashing as well.
    public sealed partial class RiderMotor
    {
        public bool MashPressedThisFrame => gameplay != null && gameplay.enabled && CanLook
            && (jump.WasPressedThisFrame() || punch.WasPressedThisFrame());
    }
}
