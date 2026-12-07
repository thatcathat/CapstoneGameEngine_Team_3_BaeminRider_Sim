using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // How many hazards of each type the planner spawns at random candidates each run. Every number is a test value.
    public sealed class HazardSpawnSettings : ScriptableObject
    {
        [Serializable]
        public sealed class Kind
        {
            public string type;
            public GameObject prefab;
            public HazardRole role;
            [Min(1)] public int unlockDay = 1;
            [Tooltip("Objects: how many are placed on day 1, 2, ...; the last value repeats.")]
            public int[] countPerDay = Array.Empty<int>();
            [Tooltip("Triggers: places laid out for the day; each accepted call wakes only a few of them (HTML roll).")]
            [Min(0)] public int poolSize = 10;
            [Tooltip("Share of the stand-alone count put on car-free alleys; the rest goes on main roads. -1: anywhere, no split.")]
            [Range(-1f, 1f)] public float alleyShare = -1f;

            public int Count(int day) => role == HazardRole.Trigger ? poolSize
                : countPerDay.Length == 0 ? 0 : countPerDay[Mathf.Clamp(day - 1, 0, countPerDay.Length - 1)];
        }

        // One member of an HTML combo bundle: a type placed this far along the road from the bundle centre.
        [Serializable]
        public sealed class ComboMember
        {
            [Tooltip("Hazard type; B is a hydrant on main roads and a manhole in alleys (the HTML gas can).")]
            public string type;
            [Tooltip("Metres along the road from the bundle centre.")]
            public float along;
            [Tooltip("+1 / -1: which side of the road, relative to the bundle's random side.")]
            public int side = 1;
            [Tooltip("Sideways offset as a share of the road half width; negative uses the default near the kerb.")]
            public float lateralFraction = -1f;
            [Tooltip("When no place fits, leave this member out instead of dropping the bundle.")]
            public bool optional;
        }

        [Serializable]
        public sealed class ComboTemplate
        {
            public string name;
            public bool alley;
            [Tooltip("Bundles of this kind on the whole map; scaled by the open share of main roads or alleys.")]
            public int count;
            public ComboMember[] members = Array.Empty<ComboMember>();
        }

        [SerializeField] private Kind[] kinds = Array.Empty<Kind>();
        [Tooltip("Smallest distance between any two hazards.")]
        [SerializeField, Min(0f)] private float spacing = 8f;
        [Tooltip("Smallest distance between two hazards of the same type.")]
        [SerializeField, Min(0f)] private float sameTypeSpacing = 25f;
        [Tooltip("HTML combo bundles: the next hazard is laid where the previous one throws or pushes the rider.")]
        [SerializeField] private ComboTemplate[] combos = Array.Empty<ComboTemplate>();

        public IReadOnlyList<Kind> Kinds => kinds;
        public float Spacing => spacing;
        public float SameTypeSpacing => sameTypeSpacing;
        public IReadOnlyList<ComboTemplate> Combos => combos;

        public void Configure(Kind[] hazardKinds) => kinds = hazardKinds;
    }
}
