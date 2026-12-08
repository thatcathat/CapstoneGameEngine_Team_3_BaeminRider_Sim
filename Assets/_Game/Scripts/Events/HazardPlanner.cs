using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // HTML roll (html-tuning port): manholes and hydrants are objects that always strike; every other hazard is a trigger
    // laid out for the day but switched off until a call draws it. Each call wakes a few triggers, mostly along the
    // call's route and in whole combo bundles, while the food is out; a hit lights one more nearby (Calls).
    // Bundles put the next hazard where the previous one throws the rider (Layout). The same call draw also wakes the
    // pool's new events, most of each call's hazards, under the same spacing, sight and ignite rules (Variety).
    public sealed partial class HazardPlanner : MonoBehaviour
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private RiderMotor rider;
        [SerializeField] private RoadNetwork ground;
        [SerializeField] private HazardSpawnSettings settings;
        [SerializeField] private HazardCandidates candidates;
        [Tooltip("Off: always use the seed below, to reproduce a layout.")]
        [SerializeField] private bool randomEachRun = true;
        [SerializeField] private int seed = 11;
        private readonly List<HazardSlot> slots = new List<HazardSlot>();
        private Transform staging;
        private int day = 1;
        public int LiveTriggers
        {
            get
            {
                int count = 0;
                foreach (var slot in slots) if (slot != null && slot.Role == HazardRole.Trigger && slot.IsLive) count++;
                return count;
            }
        }
        public IReadOnlyList<HazardSlot> Slots => slots;
        // Raised for each new hazard before it is placed and woken, so developer tools can apply tuned values first.
        public event System.Action<GameObject, string> HazardSpawned;

        private void Start()
        {
            day = session.Progress != null ? session.Progress.Day : 1;
            Spawn();
            OnSessionChanged();
        }

        private void Spawn()
        {
            if (settings == null || candidates == null || ground == null) { Debug.LogError("Hazard planner needs spawn settings, candidates and the road network.", this); return; }
            var random = randomEachRun ? new System.Random() : new System.Random(seed);
            if (staging == null)
            {
                // Prefabs are instantiated under an inactive parent so they can be fitted before they wake.
                staging = new GameObject("HazardStaging").transform;
                staging.SetParent(transform, false);
                staging.gameObject.SetActive(false);
            }
            PlaceDailyLayout(random);
        }

        // Developer tools: replaces today's hazards with a fresh layout from the current settings. Switching a hazard
        // off first runs its teardown (chicken control and slips end; a pigeon holding food sends the rider back to
        // the shop).
        public void Respawn()
        {
            foreach (var slot in slots)
                if (slot != null) { slot.gameObject.SetActive(false); Destroy(slot.gameObject); }
            slots.Clear();
            rolledOrder = null;
            Spawn();
            OnSessionChanged();
        }

        // Objects wake at once. A trigger is parented switched off, so it does not even run Awake until a call draws it.
        private HazardSlot SpawnOne(HazardSpawnSettings.Kind kind, HazardCandidate spot, int combo, int index)
        {
            var obj = Instantiate(kind.prefab, spot.position, spot.rotation, staging);
            obj.name = $"{index:00}_{kind.type}" + (spot.alley ? "_alley" : "") + (combo >= 0 ? $"_combo{combo}" : "");
            HazardSpawned?.Invoke(obj, kind.type);
            foreach (var hazard in obj.GetComponents<IPlacedHazard>()) hazard.Place(session, ground, spot);
            var slot = obj.AddComponent<HazardSlot>();
            slot.Configure(kind.type, kind.role, kind.unlockDay, candidates.Routes(spot.spot));
            slot.Kind = kind;
            slot.Candidate = spot;
            slot.Combo = combo;
            slot.StrikeAllowed = StrikeRule(slot);
            obj.SetActive(kind.role == HazardRole.Object);
            obj.transform.SetParent(transform, true);
            return slot;
        }

        private void OnEnable()
        {
            session.Changed += OnSessionChanged;
            if (rider != null) { rider.HazardHit += OnRiderHazardHit; rider.Mishap += OnRiderHazardHit; }
        }

        private void OnDisable()
        {
            session.Changed -= OnSessionChanged;
            if (rider != null) { rider.HazardHit -= OnRiderHazardHit; rider.Mishap -= OnRiderHazardHit; }
        }

        private void OnSessionChanged()
        {
            RefreshCall();
            ApplySlots();
        }

        private void Update() => ApplySlots();

        // Only food thieves (the pigeon and the pool's snatchers) need carried food; everything awake may strike.
        private bool StrikeRule(HazardSlot slot) => slot.Type != "theft" && (slot.Variety == null || !slot.Variety.needsFood)
            || session.Stage == DeliveryStage.Carrying;

        // Triggers strike while the food is out: carried, stolen by a thief, or dropped on the road (FoodDropped).
        private static bool DeliveryInProgress(DeliverySession owner) => owner != null
            && (owner.Stage == DeliveryStage.Carrying || owner.Stage == DeliveryStage.FoodLost || owner.Stage == DeliveryStage.FoodDropped);
    }
}
