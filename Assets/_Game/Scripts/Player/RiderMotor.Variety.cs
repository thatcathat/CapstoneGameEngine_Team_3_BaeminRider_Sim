using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // events-trial: small hooks the extra pool events use. Speed effects multiply; each source owns one entry.
    public sealed partial class RiderMotor
    {
        private readonly Dictionary<Object, (float scale, float until)> varietySpeed = new Dictionary<Object, (float, float)>();

        public float VarietySpeedScale
        {
            get
            {
                float result = 1f, now = Time.time;
                foreach (var pair in varietySpeed)
                    if (pair.Key != null && pair.Value.until > now) result *= pair.Value.scale;
                return result;
            }
        }

        // Boost (>1), slow (<1) or hold still (0) for some seconds; calling again from the same source replaces it.
        public void SetVarietySpeed(Object source, float scale, float seconds)
        {
            if (source == null) return;
            PruneVarietySpeed();
            varietySpeed[source] = (Mathf.Max(0f, scale), Time.time + Mathf.Max(0.05f, seconds));
        }

        public void ClearVarietySpeed(Object source) { if (source != null) varietySpeed.Remove(source); }
        public bool HasVarietySpeed(Object source) => source != null && varietySpeed.TryGetValue(source, out var v) && v.until > Time.time;

        private void PruneVarietySpeed()
        {
            List<Object> dead = null;
            foreach (var pair in varietySpeed)
                if (pair.Key == null || pair.Value.until <= Time.time) (dead ??= new List<Object>()).Add(pair.Key);
            if (dead != null) foreach (var key in dead) varietySpeed.Remove(key);
        }

        // For pool events that neither crash nor slip the rider (being stuck, a screen cover): joins the same
        // hazard bookkeeping (chain counter, short re-hit guard) and raises HazardHit. False = ignore this contact.
        public bool TryVarietyHit(Object source)
        {
            if (!AcceptHazard(source)) return false;
            IsVarietySoftHit = true;
            try { HazardHit?.Invoke(source); }
            finally { IsVarietySoftHit = false; }
            return true;
        }
        // True only while a TryVarietyHit contact (stuck, screen cover) is being announced: not a crash, so no phone drop.
        public bool IsVarietySoftHit { get; private set; }

        // Mash-to-escape for chickens on the head: each press takes this many seconds off the clinging time.
        public void ShortenChickenAttachment(float seconds)
        {
            if (!HasAttachedChickens) return;
            chickenAttachedUntil -= Mathf.Max(0f, seconds);
            if (Time.time >= chickenAttachedUntil) ClearChickenAttachments();
        }
        public bool HasAnyChickenAttached => HasAttachedChickens;
    }
}
