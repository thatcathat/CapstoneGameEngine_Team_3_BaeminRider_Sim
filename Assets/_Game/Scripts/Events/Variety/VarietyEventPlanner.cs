using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // events-calls: the scene's link to the pool of new events. HazardPlanner draws pool events per call together with
    // the team's triggers (HazardPlanner.Variety), so this only hands it the pool, starts a new run's weights fresh on
    // day 1, and tells other systems whether a hazard type comes from the pool. Awake runs after DeliverySession's
    // (run progress) and before any Start, where HazardPlanner lays out the day.
    [DefaultExecutionOrder(50)]
    public sealed class VarietyEventPlanner : MonoBehaviour
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private HazardPlanner hazards;
        [SerializeField] private VarietyEventPool pool;

        // Pool types drawn so far today (the play checks log it).
        public IReadOnlyList<string> TodaysTypes => hazards != null ? hazards.VarietyDrawnToday : Array.Empty<string>();
        public static VarietyEventPlanner Current { get; private set; }

        private void Awake()
        {
            Current = this;
            int day = session != null && session.Progress != null ? session.Progress.Day : 1;
            if (day <= 1) VarietyWeights.ResetScale();
            if (hazards == null || pool == null) { Debug.LogError("Variety planner needs the hazard planner and the pool.", this); return; }
            hazards.UseVarietyPool(pool);
        }

        private void OnDestroy() { if (Current == this) Current = null; }

        // Pool event types are not team hazards: the phone stays quiet for them and beneficial ones never drop the phone.
        public static bool IsPoolType(string type) => FindEntry(type) != null;
        public static bool IsBeneficialType(string type) { var entry = FindEntry(type); return entry != null && entry.beneficial; }
        private static VarietyEventPool.Entry FindEntry(string type)
        {
            if (string.IsNullOrEmpty(type) || Current == null || Current.pool == null) return null;
            foreach (var entry in Current.pool.Entries) if (entry != null && entry.type == type) return entry;
            return null;
        }
    }
}
