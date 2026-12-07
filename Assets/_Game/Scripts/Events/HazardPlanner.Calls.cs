using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // HTML roll (html-tuning HazardPlanner.Calls): each accepted call wakes a few of the day's triggers, about 70% of
    // them within 7 m of this call's shop-to-door route, bundle members together and a little ahead in the draw. They
    // strike while the food is out and sleep again when the call ends. A hit lights the nearest sleeping trigger.
    public sealed partial class HazardPlanner
    {
        [Header("HTML 콜별 추첨 (다음 콜부터 적용)")]
        [Tooltip("Triggers woken per call on day 1, 2, 3, 4; later days repeat the last value [가정].")]
        [SerializeField] private int[] activePerDay = { 5, 8, 10, 13 };
        [Tooltip("Share of the woken triggers taken within 7 m of the call's route.")]
        [SerializeField, Range(0f, 1f)] private float routeShare = 0.7f;
        [Tooltip("Chance that each trigger type near the route gets one place first.")]
        [SerializeField, Range(0f, 1f)] private float typeGuarantee = 0.5f;
        [Tooltip("How far bundle members move up the draw order.")]
        [SerializeField, Range(0f, 1f)] private float comboFirst = 0.35f;
        [Tooltip("Chance that a call may wake one pigeon thief.")]
        [SerializeField, Range(0f, 1f)] private float stealChance = 0.5f;
        [Tooltip("Chance that a call wakes one duck crossing on its route (ducks start from 30 m away).")]
        [SerializeField, Range(0f, 1f)] private float duckChance = 0.25f;
        [Tooltip("Chance that a call wakes one celebrity crowd on its route; never more than one awake [가정].")]
        [SerializeField, Range(0f, 1f)] private float celebrityChance = 0.15f;
        [Tooltip("A hazard this close and on screen is not switched on or off until it is out of sight.")]
        [SerializeField, Min(0f)] private float visibilityHoldRadius = 25f;
        [Header("HTML 연쇄 점화")]
        [Tooltip("After a trigger hits the rider, chance to wake the nearest sleeping trigger.")]
        [SerializeField, Range(0f, 1f)] private float igniteChance = 0.8f;
        [Tooltip("After a manhole or hydrant hits the rider, chance to wake the nearest sleeping trigger.")]
        [SerializeField, Range(0f, 1f)] private float objectIgniteChance = 0.3f;
        [SerializeField, Min(0f)] private float igniteRadius = 40f;

        private DeliveryOrderOffer rolledOrder;
        private System.Random callRandom;
        private Camera viewCamera;
        private bool applying, stealAllowed;
        private readonly List<HazardSlot> callPool = new List<HazardSlot>();
        private readonly List<HazardSlot> nearPool = new List<HazardSlot>();
        private readonly List<HazardSlot> group = new List<HazardSlot>();
        private readonly Dictionary<string, int> callCounts = new Dictionary<string, int>();
        private readonly Dictionary<HazardSlot, float> rollKeys = new Dictionary<HazardSlot, float>();
        private readonly HashSet<string> tried = new HashSet<string>();
        public int SelectedTriggers { get; private set; }
        public int NearSelectedTriggers { get; private set; }

        private int Route => rolledOrder != null && session.RouteTable != null && rolledOrder.ShopIndex >= 0 && rolledOrder.DoorIndex >= 0
            ? rolledOrder.ShopIndex * session.RouteTable.DoorCount + rolledOrder.DoorIndex : -1;

        // A new call (or the end of one) clears the last draw; the triggers go to sleep in ApplySlots.
        private void RefreshCall()
        {
            if (ReferenceEquals(rolledOrder, session.ActiveOrder)) return;
            rolledOrder = session.ActiveOrder;
            if (callRandom == null) callRandom = randomEachRun ? new System.Random() : new System.Random(seed);
            foreach (var slot in slots) if (slot != null && slot.Role == HazardRole.Trigger) slot.Selected = false;
            SelectedTriggers = NearSelectedTriggers = 0;
            callCounts.Clear();
            stealAllowed = false;
            if (rolledOrder != null) RollCall();
        }

        private void RollCall()
        {
            callPool.Clear(); nearPool.Clear(); rollKeys.Clear(); tried.Clear();
            foreach (var slot in slots)
            {
                if (slot == null || slot.Role != HazardRole.Trigger || slot.Type == "celebrity" || slot.UnlockDay > day) continue;
                callPool.Add(slot);
                rollKeys[slot] = (float)callRandom.NextDouble() - (slot.Combo >= 0 ? comboFirst : 0f);
            }
            callPool.Sort((a, b) => rollKeys[a].CompareTo(rollKeys[b]));
            int route = Route;
            foreach (var slot in callPool) if (slot.IsOnRoute(route)) nearPool.Add(slot);
            var types = new HashSet<string>();
            foreach (var slot in callPool) types.Add(slot.Type);
            int want = activePerDay.Length == 0 ? 0 : activePerDay[Mathf.Clamp(day - 1, 0, activePerDay.Length - 1)];
            want = Mathf.Min(want, callPool.Count);
            // No type takes more than a quarter of the call once four or more types are in play.
            int cap = types.Count >= 4 ? Mathf.Max(2, Mathf.CeilToInt(want * 0.25f)) : want;
            stealAllowed = callRandom.NextDouble() < stealChance;
            // html-tuning user rule: a successful duck roll wakes one duck on the route, outside the bundles.
            if (callRandom.NextDouble() < duckChance)
            {
                var duck = nearPool.Find(s => s.Type == "duck");
                if (duck != null && CallRoom(duck, null)) Select(duck, route);
            }
            foreach (var slot in nearPool)
                if (SelectedTriggers < want && tried.Add(slot.Type) && Eligible(slot) && (slot.Type == "theft" || callRandom.NextDouble() < typeGuarantee))
                    TurnOn(slot, want, cap, route);
            int routeWant = Mathf.RoundToInt(want * routeShare);
            foreach (var slot in nearPool) if (NearSelectedTriggers < routeWant && SelectedTriggers < want && Eligible(slot)) TurnOn(slot, want, cap, route);
            foreach (var slot in callPool) if (SelectedTriggers < want && Eligible(slot)) TurnOn(slot, want, cap, route);
            // Whole bundles can leave a seat or two: fill them with stand-alone triggers only.
            foreach (var slot in callPool) if (SelectedTriggers < want && slot.Combo < 0 && Eligible(slot)) TurnOn(slot, want, cap, route);
            // The celebrity crowd is rare and alone: at most one awake, on this route, outside the count.
            if (callRandom.NextDouble() < celebrityChance && !AnyAwake("celebrity"))
            {
                var crowds = new List<HazardSlot>();
                foreach (var slot in slots)
                    if (slot != null && slot.Type == "celebrity" && slot.Role == HazardRole.Trigger && slot.UnlockDay <= day && slot.IsOnRoute(route) && CallRoom(slot, null)) crowds.Add(slot);
                if (crowds.Count > 0) Select(crowds[callRandom.Next(crowds.Count)], route);
            }
        }

        private bool Eligible(HazardSlot slot) => !slot.Selected && slot.Type != "duck"
            && (slot.Type != "theft" || stealAllowed && !callCounts.ContainsKey("theft"));

        private bool AnyAwake(string type)
        {
            foreach (var slot in slots) if (slot != null && slot.Type == type && (slot.Selected || slot.gameObject.activeSelf)) return true;
            return false;
        }

        // A bundle member wakes the whole bundle (its triggers; its manhole or hydrant is always there) or nothing.
        private bool TurnOn(HazardSlot candidate, int want, int cap, int route)
        {
            group.Clear();
            if (candidate.Combo < 0) group.Add(candidate);
            else foreach (var other in callPool) if (other.Combo == candidate.Combo && Eligible(other)) group.Add(other);
            if (group.Count == 0 || SelectedTriggers + group.Count > want) return false;
            var additions = new Dictionary<string, int>();
            foreach (var member in group)
            {
                if (!CallRoom(member, group)) return false;
                additions[member.Type] = additions.TryGetValue(member.Type, out int n) ? n + 1 : 1;
            }
            foreach (var entry in additions)
                if ((callCounts.TryGetValue(entry.Key, out int n) ? n : 0) + entry.Value > cap || entry.Key == "theft" && entry.Value > 1) return false;
            foreach (var member in group) Select(member, route);
            return true;
        }

        // Awake hazards keep 9 m apart, members of one bundle 2.9 m.
        private bool CallRoom(HazardSlot candidate, List<HazardSlot> members)
        {
            var at = candidate.transform.position;
            foreach (var other in slots)
            {
                if (other == null || other == candidate || other.Role == HazardRole.Trigger && !other.Selected) continue;
                float gap = candidate.Combo >= 0 && other.Combo == candidate.Combo ? BundleInnerGap : LooseGap;
                if (Vector3.ProjectOnPlane(at - other.transform.position, Vector3.up).sqrMagnitude < gap * gap) return false;
            }
            if (members != null)
                foreach (var other in members)
                    if (other != candidate && Vector3.ProjectOnPlane(at - other.transform.position, Vector3.up).sqrMagnitude < BundleInnerGap * BundleInnerGap) return false;
            return true;
        }

        private void Select(HazardSlot slot, int route)
        {
            if (slot.Selected) return;
            slot.Selected = true;
            SelectedTriggers++;
            if (slot.IsOnRoute(route)) NearSelectedTriggers++;
            callCounts[slot.Type] = callCounts.TryGetValue(slot.Type, out int n) ? n + 1 : 1;
        }

        // HTML ignite: a hit (or a chicken landing, a monkey grab) may wake the sleeping trigger nearest to that hazard.
        private void OnRiderHazardHit(Object source)
        {
            if (!DeliveryInProgress(session) || callRandom == null || !(source is Component component)) return;
            var from = component.GetComponentInParent<HazardSlot>(true);
            if (from == null || callRandom.NextDouble() >= (from.Role == HazardRole.Object ? objectIgniteChance : igniteChance)) return;
            HazardSlot closest = null;
            float best = igniteRadius * igniteRadius;
            foreach (var slot in slots)
            {
                if (slot == null || slot.Role != HazardRole.Trigger || slot.Selected || slot.UnlockDay > day
                    || slot.Type == "celebrity" || slot.Type == "duck" || slot.Type == "theft" && (!stealAllowed || callCounts.ContainsKey("theft"))) continue;
                float distance = Vector3.ProjectOnPlane(slot.transform.position - from.transform.position, Vector3.up).sqrMagnitude;
                if (distance < best && CallRoom(slot, null)) { best = distance; closest = slot; }
            }
            if (closest != null) Select(closest, Route);
        }

        // Wakes drawn triggers while the food is out and puts the rest to sleep. Nothing pops in or out on screen
        // nearby: a hazard to wake waits until it is out of sight, one to put away is frozen in place until then.
        private void ApplySlots()
        {
            if (applying) return;
            applying = true;
            try
            {
                bool delivering = DeliveryInProgress(session);
                if (viewCamera == null) viewCamera = Camera.main;
                for (int i = 0; i < slots.Count; i++)
                {
                    var slot = slots[i];
                    if (slot == null) continue;
                    if (slot.Role == HazardRole.Object) { slot.StrikeAllowed = StrikeRule(slot); continue; }
                    bool awake = slot.Selected && delivering;
                    if (awake && slot.IsLive) { slot.StrikeAllowed = StrikeRule(slot); continue; }
                    if (!awake && !slot.gameObject.activeSelf) continue;
                    bool inSight = InSight(slot);
                    if (!awake)
                    {
                        if (!inSight) slot.gameObject.SetActive(false);
                        else if (!slot.IsPaused) slot.PauseKeepingVisuals();
                        continue;
                    }
                    if (inSight) continue;
                    if (slot.Used) slot = Replace(i);
                    slot.Used = true;
                    slot.StrikeAllowed = StrikeRule(slot);
                    slot.gameObject.SetActive(true);
                }
            }
            finally { applying = false; }
        }

        private bool InSight(HazardSlot slot)
        {
            if (rider == null || session.IsMapOpen) return false;
            var position = slot.transform.position;
            if ((position - rider.transform.position).sqrMagnitude > visibilityHoldRadius * visibilityHoldRadius) return false;
            if (viewCamera == null) return true;
            var view = viewCamera.WorldToViewportPoint(position + Vector3.up);
            return view.z > 0f && view.x >= -0.1f && view.x <= 1.1f && view.y >= -0.1f && view.y <= 1.1f;
        }

        // A trigger that has been awake is swapped for a fresh copy from its prefab, at the same place in the same bundle.
        private HazardSlot Replace(int index)
        {
            var old = slots[index];
            var fresh = SpawnOne(old.Kind, old.Candidate, old.Combo, index);
            fresh.Selected = old.Selected;
            old.gameObject.SetActive(false);
            Destroy(old.gameObject);
            slots[index] = fresh;
            return fresh;
        }
    }
}
