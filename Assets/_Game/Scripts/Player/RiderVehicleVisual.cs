using UnityEngine;

namespace DeliveryRider
{
    // Presentation only: today's vehicle under the rider (tier 2 bicycle, tier 3 scooter; tier 1's inline skates are
    // part of the rider model, RiderModelVisual). Each vehicle's root sits on the rider model's root, so the riding
    // clips (Bike_Rider, Scooter_Rider) seat the rider on it; a plain jump keeps it under the rider. An accident
    // (thrown, getting up, carried) hides the vehicle and the rider falls in its own poses; back on the move it shows
    // again. The vehicle does not fly along. The jetpack and the glide fly the rider's own body (RiderSkillPropVisual),
    // so the vehicle is put away for them too: the jetpack would sit in the scooter's box, the umbrella on a grip.
    [DisallowMultipleComponent]
    public sealed class RiderVehicleVisual : MonoBehaviour
    {
        public const int None = 0, Bicycle = 2, Scooter = 3;
        private static readonly int BikeState = Animator.StringToHash("Base Layer.Bike_Rider");

        [SerializeField] private RiderMotor motor;
        [SerializeField] private Animator animator;
        [SerializeField] private GameObject bicycle, scooter;
        [SerializeField] private Transform[] bicycleWheels, scooterWheels;
        [SerializeField] private Transform crank, pedalLeft, pedalRight;
        // Model units (the Blender files): the wheel axle's height. The model's scale is applied on top.
        [SerializeField] private float bicycleWheelRadius = .19f, scooterWheelRadius = .14f;

        private Quaternion crankRest = Quaternion.identity, pedalLeftRest = Quaternion.identity, pedalRightRest = Quaternion.identity;
        private int shown = -1;

        // The vehicle the rider is on this frame; RiderModelVisual plays the matching riding state.
        public int Riding => motor == null || motor.VehicleTier < Bicycle || motor.IsCarried || motor.IsJetting || motor.IsGliding
            || motor.ReactionState != RiderReactionState.Normal ? None : motor.VehicleTier >= Scooter ? Scooter : Bicycle;
        public int Shown => Mathf.Max(None, shown);
        // Turned so far, in degrees (the checks read them).
        public float WheelDegrees { get; private set; }
        public float CrankDegrees { get; private set; }
        public Transform Crank => crank;
        public Transform PedalLeft => pedalLeft;

        internal Transform PreviewModel(int tier)
        {
            var model = tier == Bicycle ? bicycle : tier == Scooter ? scooter : null;
            return model != null ? model.transform : null;
        }

        internal void HideForCinematicCopy()
        {
            if (bicycle != null) bicycle.SetActive(false);
            if (scooter != null) scooter.SetActive(false);
        }

        private void Awake()
        {
            if (motor == null) motor = GetComponentInParent<RiderMotor>();
            if (crank != null) crankRest = crank.localRotation;
            if (pedalLeft != null) pedalLeftRest = pedalLeft.localRotation;
            if (pedalRight != null) pedalRightRest = pedalRight.localRotation;
        }

        private void OnEnable() => shown = -1;

        private void LateUpdate()
        {
            int riding = Riding;
            if (riding != shown)
            {
                shown = riding;
                if (bicycle != null) bicycle.SetActive(riding == Bicycle);
                if (scooter != null) scooter.SetActive(riding == Scooter);
            }
            if (riding == None) return;
            var model = riding == Bicycle ? bicycle : scooter;
            if (model == null) return;
            var root = model.transform;
            // Local +X turns a wheel forward; the angle covers the ground the vehicle moved over.
            float radius = (riding == Bicycle ? bicycleWheelRadius : scooterWheelRadius) * root.lossyScale.y;
            float degrees = Vector3.Dot(motor.Velocity, root.forward) / Mathf.Max(.01f, radius) * Mathf.Rad2Deg * Time.deltaTime;
            foreach (var wheel in riding == Bicycle ? bicycleWheels : scooterWheels)
                if (wheel != null) wheel.Rotate(Vector3.right, degrees, Space.Self);
            WheelDegrees += Mathf.Abs(degrees);
            if (riding == Bicycle) TurnCrank();
        }

        // One loop of Bike_Rider is one turn of the crank (frame 0: right pedal forward and level), so the feet stay
        // on the pedals; the pedals turn back by the same angle to stay level.
        private void TurnCrank()
        {
            if (crank == null || animator == null || !animator.isActiveAndEnabled) return;
            var state = animator.GetCurrentAnimatorStateInfo(0);
            if (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).fullPathHash == BikeState)
                state = animator.GetNextAnimatorStateInfo(0);
            if (state.fullPathHash != BikeState) return;
            float turn = Mathf.Repeat(state.normalizedTime, 1f) * 360f;
            var spin = Quaternion.Euler(turn, 0f, 0f);
            crank.localRotation = crankRest * spin;
            var level = Quaternion.Inverse(spin);
            if (pedalLeft != null) pedalLeft.localRotation = level * pedalLeftRest;
            if (pedalRight != null) pedalRight.localRotation = level * pedalRightRest;
            CrankDegrees = turn;
        }
    }
}
