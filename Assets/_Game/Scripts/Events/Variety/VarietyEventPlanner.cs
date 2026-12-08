using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // events-trial: places the day's pool events after HazardPlanner has placed the team's hazards. Types are drawn
    // one at a time by weight (VarietyWeights lowers a drawn type), then each gets a random open candidate of its
    // candidate type that keeps its distance from everything already placed.
    [DefaultExecutionOrder(50)]
    public sealed class VarietyEventPlanner : MonoBehaviour
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private HazardPlanner hazards;
        [SerializeField] private RoadNetwork ground;
        [SerializeField] private HazardCandidates candidates;
        [SerializeField] private VarietyEventPool pool;
        [SerializeField] private bool randomEachRun = true;
        [SerializeField] private int seed = 23;
        [SerializeField] private bool logDraws = true;
        private readonly List<(HazardSlot slot, bool needsFood)> placed = new List<(HazardSlot, bool)>();
        private readonly List<string> todays = new List<string>();
        private int day = 1;

        public IReadOnlyList<string> TodaysTypes => todays;
        public static VarietyEventPlanner Current { get; private set; }

        private void Awake() => Current = this;

        // Pool event types are not team hazards: the phone stays quiet for them and beneficial ones never drop the phone.
        public static bool IsPoolType(string type) => FindEntry(type) != null;
        public static bool IsBeneficialType(string type) { var entry = FindEntry(type); return entry != null && entry.beneficial; }
        private static VarietyEventPool.Entry FindEntry(string type)
        {
            if (string.IsNullOrEmpty(type) || Current == null || Current.pool == null) return null;
            foreach (var entry in Current.pool.Entries) if (entry != null && entry.type == type) return entry;
            return null;
        }

        private void Start()
        {
            day = session != null && session.Progress != null ? session.Progress.Day : 1;
            if (day <= 1) VarietyWeights.ResetScale();
            Spawn();
            OnSessionChanged();
        }

        private void OnEnable() { if (session != null) session.Changed += OnSessionChanged; }
        private void OnDisable() { if (session != null) session.Changed -= OnSessionChanged; }

        private void OnSessionChanged()
        {
            if (session == null) return;
            foreach (var (slot, needsFood) in placed)
                if (slot != null) slot.StrikeAllowed = !needsFood || session.Stage == DeliveryStage.Carrying;
        }

        private void Spawn()
        {
            if (session == null || ground == null || candidates == null || pool == null) { Debug.LogError("Variety planner needs session, roads, candidates and pool.", this); return; }
            var random = randomEachRun ? new System.Random() : new System.Random(seed + day);
            var openRoads = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
            float openShare = openRoads.OpenRoadShare(ground.Roads);
            int want = HazardZoneFilter.ScaleCount(pool.Count(day), openShare);
            var taken = new List<(Vector3 position, string type)>();
            if (hazards != null)
                foreach (var slot in hazards.Slots)
                    if (slot != null) taken.Add((slot.transform.position, slot.Type));
            var usable = new List<VarietyEventPool.Entry>();
            foreach (var entry in pool.Entries)
                if (entry != null && entry.prefab != null && entry.unlockDay <= day && entry.weight > 0f) usable.Add(entry);
            var byType = new Dictionary<string, List<int>>();
            var staging = new GameObject("VarietyStaging");
            staging.SetActive(false);
            int failures = 0;
            while (todays.Count < want && usable.Count > 0 && failures < want * 4)
            {
                var entry = Draw(usable, random);
                if (entry == null) break;
                if (!TryPlace(entry, random, openRoads, byType, taken, staging.transform)) { failures++; usable.Remove(entry); continue; }
                VarietyWeights.Picked(entry.type, pool.PickedWeightScale, pool.RecoveryPerDraw);
                todays.Add(entry.type);
            }
            Destroy(staging);
            if (logDraws) Debug.Log($"Variety events day {day}: {todays.Count}/{want} placed ({UniqueCount()} types): {string.Join(", ", todays)}", this);
        }

        private int UniqueCount() => new HashSet<string>(todays).Count;

        private static VarietyEventPool.Entry Draw(List<VarietyEventPool.Entry> usable, System.Random random)
        {
            float total = 0f;
            foreach (var e in usable) total += Weight(e);
            if (total <= 0f) return null;
            double roll = random.NextDouble() * total;
            foreach (var e in usable) { roll -= Weight(e); if (roll <= 0) return e; }
            return usable[usable.Count - 1];
        }

        private static float Weight(VarietyEventPool.Entry e)
            => e.weight * VarietyWeights.Scale(e.type) * VarietyWeights.ArchetypeBias(e.archetype) * VarietyWeights.TypeBias(e.type);

        private bool TryPlace(VarietyEventPool.Entry entry, System.Random random, HazardZoneFilter openRoads,
            Dictionary<string, List<int>> byType, List<(Vector3 position, string type)> taken, Transform staging)
        {
            string from = string.IsNullOrEmpty(entry.candidateType) ? entry.type : entry.candidateType;
            if (!byType.TryGetValue(from, out var list))
            {
                list = new List<int>();
                for (int i = 0; i < candidates.Candidates.Count; i++)
                    if (candidates.Candidates[i].type == from && Open(candidates.Candidates[i], openRoads)) list.Add(i);
                byType[from] = list;
            }
            for (int tries = 0; tries < 60 && list.Count > 0; tries++)
            {
                int pick = random.Next(list.Count);
                var spot = candidates.Candidates[list[pick]];
                if (!HasRoom(taken, spot.position, entry.type)) continue;
                if (from == "duck" && !CrossingFlockHazard.CanPlace(ground, spot)) continue;
                list.RemoveAt(pick);
                SpawnOne(entry, spot, staging);
                taken.Add((spot.position, entry.type));
                return true;
            }
            return false;
        }

        private static bool Open(HazardCandidate c, HazardZoneFilter openRoads)
            => openRoads.PointOpen(c.position) && (c.type != "theft"
                || PigeonSnatchHazard.OpenEscapePoints(c, openRoads, PigeonSnatchHazard.MinimumEscapePoints) >= PigeonSnatchHazard.MinimumEscapePoints);

        private bool HasRoom(List<(Vector3 position, string type)> taken, Vector3 position, string type)
        {
            foreach (var other in taken)
            {
                float gap = other.type == type ? pool.SameTypeSpacing : pool.Spacing;
                var offset = other.position - position;
                if (offset.x * offset.x + offset.z * offset.z < gap * gap) return false;
            }
            return true;
        }

        private void SpawnOne(VarietyEventPool.Entry entry, HazardCandidate spot, Transform staging)
        {
            var obj = Instantiate(entry.prefab, spot.position, spot.rotation, staging);
            obj.name = $"V{placed.Count:00}_{entry.type}" + (spot.alley ? "_alley" : "");
            foreach (var hazard in obj.GetComponents<IPlacedHazard>()) hazard.Place(session, ground, spot);
            var slot = obj.AddComponent<HazardSlot>();
            slot.Configure(entry.type, HazardRole.Object, entry.unlockDay, candidates.Routes(spot.spot));
            slot.StrikeAllowed = !entry.needsFood || session.Stage == DeliveryStage.Carrying;
            obj.SetActive(true);
            obj.transform.SetParent(transform, true);
            placed.Add((slot, entry.needsFood));
        }
    }
}
