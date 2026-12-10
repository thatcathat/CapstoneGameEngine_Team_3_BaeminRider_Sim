using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Short words that pop up when a growth node does its work (「폰 지킴!」「뿌리침!」「+60 퇴치 수당」). Systems call Show;
    // the HUD listens to Shown. The same words are not sent again within RepeatSeconds, so one accident that rolls
    // twice shows them once.
    public static class GrowthCallouts
    {
        public const float RepeatSeconds = 0.5f;
        private static readonly Dictionary<string, float> lastShown = new Dictionary<string, float>();

        public static event Action<string> Shown;

        public static void Show(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            float now = Time.realtimeSinceStartup;
            if (lastShown.TryGetValue(text, out float at) && now - at < RepeatSeconds) return;
            lastShown[text] = now;
            Shown?.Invoke(text);
        }

        // One drop roll: true when the thing drops. When the grown chance spared what the base chance would have
        // dropped, the spared words are shown.
        public static bool Drops(float baseChance, float chance, string spared)
        {
            float roll = UnityEngine.Random.value;
            if (roll < chance) return true;
            if (roll < baseChance) Show(spared);
            return false;
        }

        // Entering Play without a domain reload keeps statics: start each run with no listeners and no history.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlay()
        {
            Shown = null;
            lastShown.Clear();
        }
    }
}
