using UnityEngine;

namespace DeliveryRider
{
    // People a passing car throws (walkers, crowd members, the delivery recipient). The car keeps driving.
    public interface IVehicleHittable
    {
        // Returns false when the person cannot be thrown now (already flying, time stopped).
        bool TryVehicleHit(Vector3 velocity);
    }
}
