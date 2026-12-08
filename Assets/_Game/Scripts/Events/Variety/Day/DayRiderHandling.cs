using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day: how the rider handles for the whole day. Grip below 1 makes starting, stopping and turning
    // slow (rain: wet asphalt); speed below 1 tires the rider out (heatwave). Both go back to normal when disabled.
    public sealed class DayRiderHandling : MonoBehaviour, IDayEffectPart
    {
        [SerializeField, Range(0.05f, 1f)] private float grip = 1f;
        [SerializeField, Range(0.3f, 1.5f)] private float speed = 1f;
        private RiderMotor rider;

        public void Begin(DayContext context)
        {
            rider = context.Rider;
            if (rider == null) return;
            if (!Mathf.Approximately(grip, 1f)) rider.SetDayGrip(grip);
            // A day-long entry in the rider's speed effects; the day ends long before it would expire.
            if (!Mathf.Approximately(speed, 1f)) rider.SetVarietySpeed(this, speed, 3600f);
        }

        private void OnDisable()
        {
            if (rider == null) return;
            rider.SetDayGrip(1f);
            rider.ClearVarietySpeed(this);
        }
    }
}
