using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // events-calls: the pool's new events are drawn per call by the same scheduler as the team's triggers, so one place
    // decides how many wake, where, how far apart, what a hit ignites and when they sleep. The day lays out places only
    // (every open, usable candidate of a type some pool event stands on). Each call draws types by weight (VarietyWeights:
    // a drawn type drops for the run, the day effect biases families and types; one of each type per call, and types
    // woken in the last varietyRestCalls calls rest) and spawns a fresh copy at a free place, about routeShare of them
    // within 7 m of the call's route. They wake with the food out like triggers and are removed when the call ends.
    public sealed partial class HazardPlanner
    {
        [Header("새 사건 콜별 추첨 (다음 콜부터 적용)")]
        [Tooltip("Pool events woken per call on day 1, 2, 3, 4; later days repeat the last value [가정].")]
        [SerializeField] private int[] varietyPerDay = { 12, 20, 30, 36 };
        [Tooltip("A pool event type woken in one of the last this-many calls is not drawn (0: weights only).")]
        [SerializeField, Min(0)] private int varietyRestCalls = 1;

        // Random tries for a free place of one type before the type is passed over for this draw; pool types tried per ignite.
        private const int PlaceTries = 24, IgniteDraws = 6;

        private VarietyEventPool varietyPool;
        private bool varietyThief;
        private readonly HashSet<string> varietyTypes = new HashSet<string>();
        private readonly Dictionary<string, List<int>> varietyPlaces = new Dictionary<string, List<int>>();
        private readonly Dictionary<string, List<int>> routePlaces = new Dictionary<string, List<int>>();
        private readonly List<VarietyEventPool.Entry> drawable = new List<VarietyEventPool.Entry>();
        private readonly HashSet<VarietyEventPool.Entry> passedOver = new HashSet<VarietyEventPool.Entry>();
        private readonly List<int> nearby = new List<int>();
        private readonly List<string> varietyToday = new List<string>();
        public int SelectedVariety { get; private set; }
        public int NearSelectedVariety { get; private set; }
        public IReadOnlyList<string> VarietyDrawnToday => varietyToday;

        // VarietyEventPlanner hands the pool over in its Awake, before Start lays out the day.
        public void UseVarietyPool(VarietyEventPool pool) => varietyPool = pool;

        private bool IsVarietyPlaceType(string type) => varietyTypes.Contains(type);

        private void PrepareVarietyTypes()
        {
            varietyTypes.Clear();
            varietyPlaces.Clear();
            routePlaces.Clear();
            if (varietyPool == null) return;
            foreach (var entry in varietyPool.Entries)
                if (entry != null && entry.prefab != null && entry.unlockDay <= day) varietyTypes.Add(VarietyEventPool.PlaceType(entry));
        }

        private void AddVarietyPlace(string type, int index)
        {
            if (!varietyPlaces.TryGetValue(type, out var list)) varietyPlaces[type] = list = new List<int>();
            list.Add(index);
        }

        // Pool events make up this share of a call's draw (the ignite uses it to pick a pool event or a trigger first).
        private float VarietyShare()
        {
            int pool = varietyPool != null ? PerDay(varietyPerDay) : 0, team = PerDay(activePerDay);
            return pool + team > 0 ? pool / (float)(pool + team) : 0f;
        }

        private void ClearVarietyCall()
        {
            SelectedVariety = NearSelectedVariety = 0;
            varietyThief = false;
            routePlaces.Clear();
        }

        // After the team's triggers: first the route's share on the route, then the rest anywhere open.
        private void RollVariety(int route)
        {
            if (varietyPool == null || staging == null) return;
            VarietyWeights.StartCall(varietyRestCalls);
            int want = PerDay(varietyPerDay);
            DrawVariety(Mathf.RoundToInt(want * routeShare), route);
            DrawVariety(want - SelectedVariety, -1);
        }

        private void DrawVariety(int count, int onRoute)
        {
            passedOver.Clear();
            for (int target = SelectedVariety + count; SelectedVariety < target;)
            {
                var entry = DrawEntry();
                if (entry == null) return;
                int place = RandomFreePlace(PlacesOf(entry, onRoute));
                if (place >= 0) WakeVariety(entry, place);
                else passedOver.Add(entry);
            }
        }

        // One pool type by weight among those allowed now: unlocked, not yet woken this call, not resting, not passed
        // over in this draw, and at most one food snatcher per call [가정].
        private VarietyEventPool.Entry DrawEntry()
        {
            drawable.Clear();
            float total = 0f;
            foreach (var entry in varietyPool.Entries)
            {
                if (entry == null || entry.prefab == null || entry.unlockDay > day || passedOver.Contains(entry) || entry.needsFood && varietyThief
                    || VarietyWeights.WokenThisCall(entry.type) || VarietyWeights.Resting(entry.type)) continue;
                float weight = VarietyWeights.Weight(entry);
                if (weight <= 0f) continue;
                drawable.Add(entry);
                total += weight;
            }
            if (drawable.Count == 0) return null;
            double roll = callRandom.NextDouble() * total;
            foreach (var entry in drawable) if ((roll -= VarietyWeights.Weight(entry)) <= 0d) return entry;
            return drawable[drawable.Count - 1];
        }

        // Open places of the entry's type: all of them, or (route >= 0) those within 7 m of that call route.
        private List<int> PlacesOf(VarietyEventPool.Entry entry, int route)
        {
            string type = VarietyEventPool.PlaceType(entry);
            if (!varietyPlaces.TryGetValue(type, out var all)) return null;
            if (route < 0) return all;
            if (routePlaces.TryGetValue(type, out var near)) return near;
            routePlaces[type] = near = new List<int>();
            foreach (int index in all)
                if (System.Array.IndexOf(candidates.Routes(places[index].spot), route) >= 0) near.Add(index);
            return near;
        }

        // Free: nothing solid there today and 9 m from every manhole, hydrant and hazard drawn for this call.
        private bool FreePlace(int index) => Usable(index) && CallRoom(places[index].position, null, null);

        private int RandomFreePlace(List<int> list)
        {
            if (list == null || list.Count == 0) return -1;
            for (int tries = 0; tries < PlaceTries; tries++)
            {
                int index = list[callRandom.Next(list.Count)];
                if (FreePlace(index)) return index;
            }
            return -1;
        }

        // A hit lights a pool event at the free place nearest to it within the ignite radius.
        private bool IgniteVariety(Vector3 at)
        {
            if (varietyPool == null || staging == null) return false;
            passedOver.Clear();
            for (int draws = 0; draws < IgniteDraws; draws++)
            {
                var entry = DrawEntry();
                if (entry == null) return false;
                int place = NearestFreePlace(PlacesOf(entry, -1), at);
                if (place >= 0) { WakeVariety(entry, place); return true; }
                passedOver.Add(entry);
            }
            return false;
        }

        private int NearestFreePlace(List<int> list, Vector3 at)
        {
            if (list == null) return -1;
            nearby.Clear();
            float limit = igniteRadius * igniteRadius;
            foreach (int index in list)
                if (Vector3.ProjectOnPlane(places[index].position - at, Vector3.up).sqrMagnitude < limit) nearby.Add(index);
            nearby.Sort((a, b) => Vector3.ProjectOnPlane(places[a].position - at, Vector3.up).sqrMagnitude
                .CompareTo(Vector3.ProjectOnPlane(places[b].position - at, Vector3.up).sqrMagnitude));
            foreach (int index in nearby) if (FreePlace(index)) return index;
            return -1;
        }

        private void WakeVariety(VarietyEventPool.Entry entry, int place)
        {
            var slot = SpawnVariety(entry, places[place], slots.Count);
            slots.Add(slot);
            slot.Selected = true;
            SelectedVariety++;
            if (slot.IsOnRoute(Route)) NearSelectedVariety++;
            varietyThief |= entry.needsFood;
            VarietyWeights.Picked(entry.type, varietyPool.PickedWeightScale, varietyPool.RecoveryPerDraw);
            VarietyWeights.Woken(entry.type);
            varietyToday.Add(entry.type);
        }

        // Like SpawnOne: fitted under the switched-off staging parent, then parked switched off until a call wakes it.
        private HazardSlot SpawnVariety(VarietyEventPool.Entry entry, HazardCandidate spot, int index)
        {
            var obj = Instantiate(entry.prefab, spot.position, spot.rotation, staging);
            obj.name = $"V{index:000}_{entry.type}" + (spot.alley ? "_alley" : "");
            HazardSpawned?.Invoke(obj, entry.type);
            foreach (var hazard in obj.GetComponents<IPlacedHazard>()) hazard.Place(session, ground, spot);
            var slot = obj.AddComponent<HazardSlot>();
            slot.Configure(entry.type, HazardRole.Trigger, entry.unlockDay, candidates.Routes(spot.spot));
            slot.Variety = entry;
            slot.Candidate = spot;
            slot.StrikeAllowed = StrikeRule(slot);
            obj.SetActive(false);
            obj.transform.SetParent(transform, true);
            return slot;
        }

        // Switching it off first runs its teardown, as for a trigger put to sleep.
        private void RemoveVariety(int index)
        {
            var slot = slots[index];
            slot.gameObject.SetActive(false);
            Destroy(slot.gameObject);
            slots[index] = null;
        }
    }
}
