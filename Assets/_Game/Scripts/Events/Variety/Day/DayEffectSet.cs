using System;
using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day (list #88-96): the whole-day effects. One is picked per day (never the same as yesterday);
    // it tilts the day's pool draws through VarietyWeights and spawns its prefab, whose parts change the town at runtime
    // only (sky, fog, gravity, walkers). Every number here is a test value; the Day pack installer rewrites this asset.
    [CreateAssetMenu(menuName = "Delivery Rider/Day Effect Set")]
    public sealed class DayEffectSet : ScriptableObject
    {
        [Serializable]
        public struct Bias
        {
            [Tooltip("Pool archetype (roll, fall, slip, ...) or pool type id, depending on the list.")]
            public string key;
            [Min(0f)] public float factor;
            public Bias(string key, float factor) { this.key = key; this.factor = factor; }
        }

        [Serializable]
        public sealed class Effect
        {
            [Tooltip("Unique id, e.g. rain, wind, fog.")]
            public string id;
            [Tooltip("Korean name shown in tools and logs.")]
            public string label;
            [Tooltip("The one line shown for a few seconds when the day starts.")]
            public string banner;
            [Tooltip("Spawned for the day; its IDayEffectPart components do the work. May be empty (bias only).")]
            public GameObject prefab;
            [Min(1)] public int unlockDay = 1;
            [Min(0f)] public float weight = 1f;
            public Bias[] archetypeBias = Array.Empty<Bias>();
            public Bias[] typeBias = Array.Empty<Bias>();
        }

        [SerializeField] private Effect[] effects = Array.Empty<Effect>();
        [Tooltip("Weight of an ordinary day with no effect, against the effects' weights.")]
        [SerializeField, Min(0f)] private float plainDayWeight;
        [Tooltip("Effects start on this day.")]
        [SerializeField, Min(1)] private int firstEffectDay = 1;
        [Tooltip("Seconds the day's banner stays on screen (counted only while it can be seen).")]
        [SerializeField, Min(0.5f)] private float bannerSeconds = 3f;

        public Effect[] Effects => effects;
        public float PlainDayWeight => plainDayWeight;
        public int FirstEffectDay => firstEffectDay;
        public float BannerSeconds => bannerSeconds;

        public Effect Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var effect in effects) if (effect != null && effect.id == id) return effect;
            return null;
        }

        public void Configure(Effect[] dayEffects, float plainWeight, int firstDay, float banner)
        {
            effects = dayEffects;
            plainDayWeight = plainWeight;
            firstEffectDay = firstDay;
            bannerSeconds = banner;
        }
    }
}
