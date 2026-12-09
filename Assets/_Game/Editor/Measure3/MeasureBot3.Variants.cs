using System.Reflection;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // Opt-in measurement variants, both in memory only:
    //   -measurePlan clean   no placed hazards, cars, walkers, meteor, dinosaur or moving truck: the travel-time baseline.
    //   -measureJumpDogs 1   jump (the Space key's queued jump) when a charging dog is about to reach the rider; the dog is
    //                        sized to be jumped over. Without it a bot on a route past a dog can be caught again and again.
    public sealed partial class MeasureBot3
    {
        // Looked up when the variant is used, so a build without these fields fails only that variant (loudly).
        private static FieldInfo JumpQueuedField => Field(typeof(RiderMotor), "jumpQueued");
        private static FieldInfo DogPhaseField => Field(typeof(DogHazard), "phase");
        private static FieldInfo DogHeadingField => Field(typeof(DogHazard), "heading");
        private static FieldInfo DogSpeedField => Field(typeof(DogHazard), "chargeSpeed");
        private DogHazard[] dogs = new DogHazard[0];

        private void ApplyPlan()
        {
            dogs = Object.FindObjectsByType<DogHazard>(FindObjectsSortMode.None);
            if (config.Plan != "clean") return;
            var planner = Object.FindFirstObjectByType<HazardPlanner>();
            if (planner != null)
            {
                planner.enabled = false;
                foreach (var slot in planner.Slots) if (slot != null) slot.gameObject.SetActive(false);
            }
            foreach (var network in Object.FindObjectsByType<TrafficNetwork>(FindObjectsSortMode.None)) network.enabled = false;
            foreach (var network in Object.FindObjectsByType<PedestrianNetwork>(FindObjectsSortMode.None)) network.enabled = false;
            foreach (var car in Object.FindObjectsByType<TrafficCar>(FindObjectsSortMode.None)) car.gameObject.SetActive(false);
            foreach (var walker in Object.FindObjectsByType<TrafficPedestrian>(FindObjectsSortMode.None)) walker.gameObject.SetActive(false);
            foreach (var strike in Object.FindObjectsByType<MeteorStrikeEvent>(FindObjectsSortMode.None)) strike.enabled = false;
            foreach (var dinosaur in Object.FindObjectsByType<DinosaurEvent>(FindObjectsSortMode.None)) dinosaur.enabled = false;
            foreach (var truck in Object.FindObjectsByType<MovingTruckEvent>(FindObjectsSortMode.None)) truck.enabled = false;
            dogs = new DogHazard[0];
            Physics.SyncTransforms();
        }

        private void JumpDogs()
        {
            if (!config.JumpDogs || !rider.IsGroundedForHazards || rider.IsSlipping) return;
            var position = body.position;
            foreach (var dog in dogs)
            {
                if (dog == null || !dog.isActiveAndEnabled || DogPhaseField.GetValue(dog).ToString() != "Charge") continue;
                var away = Flat(position - dog.transform.position);
                float distance = away.magnitude;
                if (distance > 12f || distance < 0.01f) continue;
                var dogVelocity = (Vector3)DogHeadingField.GetValue(dog) * (float)DogSpeedField.GetValue(dog);
                float closing = Vector3.Dot(dogVelocity - Flat(body.linearVelocity), away / distance);
                if (closing < 1f) continue;
                // A jump clears the dog's height from about 0.28 s to 0.84 s after take-off; aim the contact at its middle.
                if ((distance - 0.9f) / closing > 0.5f) continue;
                JumpQueuedField.SetValue(rider, true);
                record.dogJumps++;
                return;
            }
        }
    }
}
