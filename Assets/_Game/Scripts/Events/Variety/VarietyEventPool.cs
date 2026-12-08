using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // events-trial: the large pool of extra event types (the "100 events" list). Each day the VarietyEventPlanner draws
    // countPerDay of them by weight; a drawn type loses most of its weight and recovers a little on every later draw,
    // so the same type rarely appears twice in a row. Every number here is a test value.
    public sealed class VarietyEventPool : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            [Tooltip("Unique id, e.g. drum, goose, flowerpot.")]
            public string type;
            [Tooltip("Korean name shown in tools and logs.")]
            public string label;
            [Tooltip("Behaviour family (roll, charge, chase, cross, crowd, fall, obscure, snatch, duel, pad, slip, pickup).")]
            public string archetype;
            public GameObject prefab;
            [Tooltip("Which baked candidate type to place on (boxercat, celebrity, chicken, duck, hydrant, manhole, melon, monkey, muscleman, pigeonflock, theft, tire).")]
            public string candidateType;
            [Min(1)] public int unlockDay = 1;
            [Min(0f)] public float weight = 1f;
            [Tooltip("Only strikes while the rider carries food (snatchers).")]
            public bool needsFood;
            [Tooltip("Helps the rider (pads, pickups) rather than hurting.")]
            public bool beneficial;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();
        [Tooltip("How many pool events are placed on day 1, 2, ...; the last value repeats.")]
        [SerializeField] private int[] countPerDay = { 24, 32, 40, 48, 56 };
        [Tooltip("A drawn type's weight is multiplied by this.")]
        [SerializeField, Range(0f, 1f)] private float pickedWeightScale = 0.2f;
        [Tooltip("Every later draw gives back this share of the full weight to every lowered type.")]
        [SerializeField, Range(0f, 1f)] private float recoveryPerDraw = 0.1f;
        [Tooltip("Smallest distance from any other hazard.")]
        [SerializeField, Min(0f)] private float spacing = 6f;
        [Tooltip("Smallest distance between two pool events of the same type.")]
        [SerializeField, Min(0f)] private float sameTypeSpacing = 40f;

        public IReadOnlyList<Entry> Entries => entries;
        public float PickedWeightScale => pickedWeightScale;
        public float RecoveryPerDraw => recoveryPerDraw;
        public float Spacing => spacing;
        public float SameTypeSpacing => sameTypeSpacing;
        public int Count(int day) => countPerDay.Length == 0 ? 0 : countPerDay[Mathf.Clamp(day - 1, 0, countPerDay.Length - 1)];

        public void Configure(Entry[] poolEntries) => entries = poolEntries;
    }

    // Weight multipliers that live for the whole run (scenes reload each day), plus a per-archetype bias that a day
    // modifier may set before the planner draws (for example "zoo escape day" doubles animal families).
    public static class VarietyWeights
    {
        private static readonly Dictionary<string, float> scale = new Dictionary<string, float>();
        private static readonly Dictionary<string, float> archetypeBias = new Dictionary<string, float>();
        private static readonly Dictionary<string, float> typeBias = new Dictionary<string, float>();

        public static float Scale(string type) => scale.TryGetValue(type, out var s) ? s : 1f;
        public static float ArchetypeBias(string archetype) => archetype != null && archetypeBias.TryGetValue(archetype, out var b) ? b : 1f;
        public static float TypeBias(string type) => type != null && typeBias.TryGetValue(type, out var b) ? b : 1f;
        public static void SetArchetypeBias(string archetype, float factor) => archetypeBias[archetype] = factor;
        public static void SetTypeBias(string type, float factor) => typeBias[type] = factor;
        public static void ClearBias() { archetypeBias.Clear(); typeBias.Clear(); }
        // Day 1 of a new run starts every type at full weight; bias belongs to the day modifier and is left alone.
        public static void ResetScale() => scale.Clear();

        // Lower the drawn type, let every other lowered type recover toward full weight.
        public static void Picked(string type, float pickedScale, float recovery)
        {
            foreach (var key in new List<string>(scale.Keys))
                if (key != type) scale[key] = Mathf.Min(1f, scale[key] + recovery);
            scale[type] = Scale(type) * pickedScale;
        }
    }
}
