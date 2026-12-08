using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day (#92 축제 날): more people out on the sidewalks. Extra walkers come from the team's own walker
    // prefab on the pedestrian lanes (same lane choice as PedestrianNetwork), kept away from the rider's start and from
    // solid props; they are this effect's own and leave with it.
    public sealed class DayExtraWalkers : MonoBehaviour, IDayEffectPart
    {
        [Tooltip("Extra walkers as a share of the town's population (1 = twice as many people).")]
        [SerializeField, Min(0f)] private float extraShare = 1f;
        [SerializeField, Min(0f)] private float riderClearance = 10f;
        [SerializeField, Min(0f)] private float laneOffset = 0.6f;
        private readonly Collider[] hits = new Collider[4];
        private readonly List<TrafficPedestrian> made = new List<TrafficPedestrian>();

        public void Begin(DayContext context)
        {
            var network = context.Pedestrians;
            if (network == null || network.Prefab == null || network.PathCount == 0) return;
            var random = context.Random ?? new System.Random();
            var lanes = new List<int>();
            float total = 0f;
            for (int i = 0; i < network.PathCount; i++)
            {
                var path = network.Path(i);
                if (!path.connector && path.length > 6f) { lanes.Add(i); total += path.length; }
            }
            if (lanes.Count == 0) return;
            var start = context.Session != null && context.Session.Player != null ? context.Session.Player.position : (Vector3?)null;
            int want = Mathf.RoundToInt(network.Population * extraShare);
            for (int attempts = 0; made.Count < want && attempts < want * 40; attempts++)
            {
                float pick = (float)random.NextDouble() * total;
                int lane = lanes[lanes.Count - 1];
                foreach (int candidate in lanes) { if (pick < network.Path(candidate).length) { lane = candidate; break; } pick -= network.Path(candidate).length; }
                float along = 1f + (float)random.NextDouble() * (network.Path(lane).length - 2f);
                network.Sample(lane, along, out var feet, out var forward);
                feet += Vector3.Cross(Vector3.up, forward) * Mathf.Min(laneOffset, Mathf.Max(0f, network.Path(lane).halfWidth - 0.35f));
                if (start.HasValue && (feet - start.Value).sqrMagnitude < riderClearance * riderClearance) continue;
                if (Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * 0.55f, feet + Vector3.up * 1.45f, 0.27f, hits,
                    HazardPhysics.Everything, QueryTriggerInteraction.Ignore) > 0) continue;
                var walker = Instantiate(network.Prefab, feet, Quaternion.LookRotation(forward), transform);
                walker.name = "FestivalWalker_" + made.Count;
                walker.Initialize(network, lane, along, random.Next(), null);
                made.Add(walker);
            }
        }

        private void OnDisable()
        {
            foreach (var walker in made) if (walker != null) Destroy(walker.gameObject);
            made.Clear();
        }
    }
}
