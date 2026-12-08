using System;
using UnityEngine;

namespace DeliveryRider
{
    // Objects are always placed for the day and strike any time (even before pickup).
    // Triggers lie dormant (switched off) until a call draws them; they strike only while the food is out (HTML roll).
    public enum HazardRole { Object, Trigger }

    // Planner data for one spawned hazard; HazardPlanner adds it at spawn and turns the hazard on and off.
    [DisallowMultipleComponent]
    public sealed class HazardSlot : MonoBehaviour
    {
        [SerializeField] private string type;
        [SerializeField] private HazardRole role;
        [SerializeField, Min(1)] private int unlockDay = 1;
        [Tooltip("Call routes (shop index x door count + door index) that pass within 7 m.")]
        [SerializeField] private int[] routes = Array.Empty<int>();

        public string Type => type;
        public HazardRole Role => role;
        public int UnlockDay => unlockDay;
        // Set by the planner; hazards check it before starting an attack.
        public bool StrikeAllowed { get; set; } = true;

        // Planner bookkeeping: where the slot was laid out, its bundle (-1: none) and this call's draw.
        public HazardSpawnSettings.Kind Kind { get; set; }
        // A new event from the pool (null for the team's hazards); spawned fresh for one call, removed when it ends.
        public VarietyEventPool.Entry Variety { get; set; }
        public HazardCandidate Candidate { get; set; }
        public int Combo { get; set; } = -1;
        public bool Selected { get; set; }
        // A trigger that has been awake keeps whatever state its last encounter left; the planner swaps in a fresh copy
        // before waking it again, so no hazard needs its own reset.
        public bool Used { get; set; }
        // Frozen in sight: switched off but still drawn, until the planner can hide it out of view.
        public bool IsPaused { get; private set; }
        public bool IsLive => gameObject.activeSelf && !IsPaused;

        public bool IsOnRoute(int route) => route >= 0 && Array.IndexOf(routes, route) >= 0;

        public void Configure(string slotType, HazardRole slotRole, int slotUnlockDay, int[] slotRoutes)
        {
            type = slotType;
            role = slotRole;
            unlockDay = slotUnlockDay;
            routes = slotRoutes ?? Array.Empty<int>();
        }

        // Stops every behaviour (their OnDisable teardown runs: chickens let go, a monkey drops the rider, fans leave)
        // and every collider, then puts the visible pose back so nothing vanishes on screen.
        public void PauseKeepingVisuals()
        {
            if (IsPaused || !gameObject.activeSelf) return;
            var nodes = GetComponentsInChildren<Transform>(true);
            var positions = new Vector3[nodes.Length];
            var rotations = new Quaternion[nodes.Length];
            var active = new bool[nodes.Length];
            for (int i = 0; i < nodes.Length; i++)
            {
                positions[i] = nodes[i].localPosition;
                rotations[i] = nodes[i].localRotation;
                active[i] = nodes[i].gameObject.activeSelf;
            }
            var visuals = GetComponentsInChildren<Renderer>(true);
            var shown = new bool[visuals.Length];
            for (int i = 0; i < visuals.Length; i++) shown[i] = visuals[i].enabled;
            StrikeAllowed = false;
            foreach (var behaviour in GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour != null && behaviour != this && behaviour.GetType().Namespace == nameof(DeliveryRider)) behaviour.enabled = false;
            foreach (var body in GetComponentsInChildren<Rigidbody>(true)) if (body != null) body.isKinematic = true;
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i] == null) continue;
                nodes[i].localPosition = positions[i];
                nodes[i].localRotation = rotations[i];
                if (nodes[i] != transform) nodes[i].gameObject.SetActive(active[i]);
            }
            for (int i = 0; i < visuals.Length; i++) if (visuals[i] != null) visuals[i].enabled = shown[i];
            foreach (var volume in GetComponentsInChildren<Collider>(true)) if (volume != null) volume.enabled = false;
            IsPaused = true;
        }
    }
}
