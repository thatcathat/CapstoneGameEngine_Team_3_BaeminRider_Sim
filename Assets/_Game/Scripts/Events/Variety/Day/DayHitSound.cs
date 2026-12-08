using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day (#92 축제 날): the festival crowd cheers when the rider goes flying. Sound only, with a
    // cool-down so a chain of hits cheers once.
    public sealed class DayHitSound : MonoBehaviour, IDayEffectPart
    {
        [SerializeField] private string sound = "crowd_cheer";
        [SerializeField, Min(0f)] private float coolDown = 4f;
        private RiderMotor rider;
        private float nextAt;

        public void Begin(DayContext context)
        {
            rider = context.Rider;
            if (rider == null) return;
            rider.HazardHit += OnHit;
            rider.Mishap += OnHit;
        }

        private void OnHit(Object source)
        {
            if (Time.time < nextAt) return;
            nextAt = Time.time + coolDown;
            AudioManager.Instance?.PlaySFX3D(sound, rider.transform.position, 0.25f);
        }

        private void OnDisable()
        {
            if (rider == null) return;
            rider.HazardHit -= OnHit;
            rider.Mishap -= OnHit;
        }
    }
}
