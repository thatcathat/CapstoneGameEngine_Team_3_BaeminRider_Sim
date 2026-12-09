using System;
using UnityEngine;

namespace DeliveryRider
{
    // Objects are always placed for the day and strike any time (even before pickup).
    // Placed triggers are active without a call. Only the food thief requires carried food.
    public enum HazardRole { Object, Trigger }

    // Planner data for one spawned hazard; HazardPlanner adds it at spawn and turns the hazard on and off.
    [DisallowMultipleComponent]
    public sealed class HazardSlot : MonoBehaviour
    {
        [SerializeField] private string type;
        [SerializeField] private HazardRole role;
        [SerializeField, Min(1)] private int unlockDay = 1;
        [Tooltip("Call routes (shop index x door count + door index) that pass within 7 m.")]
        [SerializeField] private int[] routes = Array.Empty<int>();

        public string Type => type;
        public HazardRole Role => role;
        public int UnlockDay => unlockDay;
        public Vector3 SpawnPosition { get; private set; }
        public bool Consumed { get; private set; }
        public bool IsDevelopmentSpawn { get; private set; }
        public bool Relocates => IsRelocatingType(type);
        public static bool IsRelocatingType(string type) => type == "melon" || type == "duck" || type == "chicken" || type == "muscleman"
            || type == "celebrity" || type == "boxercat" || type == "monkey"
            || type == "tire" || type == "theft" || type == "pigeonflock" || type == "runningcrew" || type == UfoHazard.Type || type == CreeperHazard.Type;

        // Completion is idempotent. Never consume a slot merely because the planner disables it.
        public void CompleteEncounter()
        {
            if (!isActiveAndEnabled || !Relocates || Consumed) return;
            Consumed = true;
            StrikeAllowed = false;
        }
        // Set by the planner; hazards check it before starting an attack.
        public bool StrikeAllowed { get; set; } = true;

        public bool IsOnRoute(int route) => route >= 0 && Array.IndexOf(routes, route) >= 0;

        public void Configure(string slotType, HazardRole slotRole, int slotUnlockDay, int[] slotRoutes, bool developmentSpawn = false)
        {
            type = slotType;
            SpawnPosition = transform.position;
            role = slotRole;
            unlockDay = slotUnlockDay;
            routes = slotRoutes ?? Array.Empty<int>();
            IsDevelopmentSpawn = developmentSpawn;
        }
    }
}
