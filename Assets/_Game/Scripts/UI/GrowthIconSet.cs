using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // The growth tree's node icons by node key (Lucide line icons in Art/UI/GrowthIcons, README.txt there has the table).
    // It lives under Resources so the runtime-built tree window and skill HUD find it without a scene reference.
    // Delivery Rider/Apply Growth Icons fills it from the icon folder.
    [CreateAssetMenu(menuName = "Delivery Rider/Growth Icon Set", fileName = ResourceName)]
    public sealed class GrowthIconSet : ScriptableObject
    {
        public const string ResourceName = "GrowthIconSet";

        [Serializable]
        public struct Entry
        {
            public string key;
            public Sprite icon;
        }

        [SerializeField] private Entry[] icons = Array.Empty<Entry>();
        private Dictionary<string, Sprite> byKey;

        public static GrowthIconSet Load() => Resources.Load<GrowthIconSet>(ResourceName);

        public Sprite For(GrowthNode node)
        {
            if (byKey == null)
            {
                byKey = new Dictionary<string, Sprite>(icons.Length);
                foreach (var entry in icons) if (!string.IsNullOrEmpty(entry.key)) byKey[entry.key] = entry.icon;
            }
            return byKey.TryGetValue(GrowthTree.Info(node).Key, out var icon) ? icon : null;
        }

        public void SetIcons(Entry[] entries)
        {
            icons = entries ?? Array.Empty<Entry>();
            byKey = null;
        }

        private void OnValidate() => byKey = null;
    }
}
