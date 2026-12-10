using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Pedestrian-only admission. Cars keep driving, so walkers check for a free crossing before entering.
    public sealed class PedestrianCrossingSignal : MonoBehaviour
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private TrafficNetwork traffic;
        [SerializeField] private GameObject[] pedestrianRed = Array.Empty<GameObject>();
        [SerializeField] private GameObject[] pedestrianGreen = Array.Empty<GameObject>();
        [SerializeField] private Renderer[] vehicleHeads = Array.Empty<Renderer>();
        [Header("Cycle (test values, seconds)")]
        [SerializeField, Min(1f)] private float driveSeconds = 22f;
        [SerializeField, Min(1f)] private float amberSeconds = 3f;
        [SerializeField, Min(1f)] private float clearanceSeconds = 2f;
        [SerializeField, Min(1f)] private float walkSeconds = 8f;
        [SerializeField] private Vector2 crossingHalfSize = new Vector2(1.3f, 4.5f);

        private enum Phase { Drive, Amber, Clearing, Walk, AfterWalk }
        private Phase phase;
        private float elapsed, walkBudget;
        private TrafficPedestrian crossingWalker, pairedWalker;
        private bool pairedSlotUsed;
        private readonly List<WalkRequest> walkQueue = new List<WalkRequest>(2);
        private struct WalkRequest { public TrafficPedestrian walker; public float seconds; }

        internal Vector2 CrossingHalfSize => crossingHalfSize;
        internal bool HasMappedTrafficLanes => traffic != null && traffic.HasMappedCrossingLanes(this);
        private bool LeaderActive => crossingWalker != null && crossingWalker.HoldsCrossing(this);
        private bool PairActive => pairedWalker != null && pairedWalker.HoldsCrossing(this);

        internal void WaitToCross(TrafficPedestrian walker, float seconds)
        {
            for (int i = 0; i < walkQueue.Count; i++)
                if (walkQueue[i].walker == walker)
                { walkQueue[i] = new WalkRequest { walker = walker, seconds = seconds }; return; }
            walkQueue.Add(new WalkRequest { walker = walker, seconds = seconds });
        }

        internal bool TryEnterCrossing(TrafficPedestrian walker, float seconds)
        {
            if (!isActiveAndEnabled || phase != Phase.Walk || seconds > walkBudget - elapsed
                || CrossingOccupied()) return false;
            CleanWalkQueue();
            if (LeaderActive)
            {
                if (pairedSlotUsed || PairActive || !walker.CanFollowPairedCrossing(this, crossingWalker)) return false;
                for (int i = 0; i < walkQueue.Count; i++)
                {
                    if (walkQueue[i].walker != walker) continue;
                    walkQueue.RemoveAt(i);
                    pairedWalker = walker;
                    pairedSlotUsed = true;
                    return true;
                }
                return false;
            }
            if (PairActive || walkQueue.Count == 0 || walkQueue[0].walker != walker) return false;
            walkQueue.RemoveAt(0);
            crossingWalker = walker;
            pairedSlotUsed = false;
            return true;
        }

        internal void LeaveCrossing(TrafficPedestrian walker)
        {
            if (crossingWalker == walker) crossingWalker = null;
            if (pairedWalker == walker) pairedWalker = null;
            for (int i = walkQueue.Count - 1; i >= 0; i--) if (walkQueue[i].walker == walker) walkQueue.RemoveAt(i);
        }

        private void CleanWalkQueue()
        {
            for (int i = walkQueue.Count - 1; i >= 0; i--)
                if (walkQueue[i].walker == null || !walkQueue[i].walker.WantsCrossing(this)) walkQueue.RemoveAt(i);
        }
        private struct Lens { public Renderer renderer; public int slot; public int color; }
        private readonly List<Lens> lenses = new List<Lens>();
        private MaterialPropertyBlock block;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly Color Dark = new Color(.035f, .045f, .045f);
        private static readonly Color[] Colors = { new Color(1f,.04f,.015f), new Color(1f,.5f,.01f), new Color(.02f,1f,.16f) };

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            foreach (var head in vehicleHeads)
            {
                if (head == null) continue;
                var materials = head.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null) continue;
                    string name = materials[i].name;
                    int color = name.StartsWith("ST_SignalRed") ? 0 : name.StartsWith("ST_SignalAmber") ? 1 : name.StartsWith("ST_SignalGreen") ? 2 : -1;
                    if (color >= 0) lenses.Add(new Lens { renderer = head, slot = i, color = color });
                }
            }
            SetPhase(Phase.Drive);
        }

        private void Update()
        {
            if (session != null && (session.IsStreetPaused || session.IsSettled)) return;
            elapsed += Time.deltaTime;
            float duration = phase == Phase.Drive ? driveSeconds : phase == Phase.Amber ? amberSeconds : phase == Phase.Walk ? walkBudget : clearanceSeconds;
            if (elapsed < duration) return;
            SetPhase(phase == Phase.AfterWalk ? Phase.Drive : (Phase)((int)phase + 1));
        }

        private bool CrossingOccupied()
        {
            if (traffic == null) return false;
            foreach (var car in traffic.Cars)
            {
                if (car == null || !car.isActiveAndEnabled) continue;
                Vector3 offset = Quaternion.Inverse(transform.rotation) * (car.transform.position - transform.position);
                // Conservative bounds include cars turning across the crossing.
                if (Mathf.Abs(offset.x) < crossingHalfSize.x + car.Length * .5f &&
                    Mathf.Abs(offset.z) < crossingHalfSize.y + 1.1f) return true;
            }
            return false;
        }

        private void SetPhase(Phase value)
        {
            phase = value;
            elapsed = 0f;
            if (value == Phase.Walk)
            {
                CleanWalkQueue();
                walkBudget = walkSeconds;
                // The authored 8 seconds is a minimum. A registered companion can
                // use the same green in single file; admission still checks time and gap.
                if (walkQueue.Count > 0)
                {
                    var first = walkQueue[0];
                    float trail = first.walker.CanLeadPairedCrossing(this) ? 4.8f : 0.6f;
                    walkBudget = Mathf.Max(walkBudget, first.seconds + trail);
                }
            }
            ApplyLights(value == Phase.Walk, 2); // This crossing never tells vehicles to stop.
        }

        private void ApplyLights(bool walk, int vehicleColor)
        {
            foreach (var light in pedestrianRed) if (light != null) light.SetActive(!walk);
            foreach (var light in pedestrianGreen) if (light != null) light.SetActive(walk);
            if (block == null) return;
            foreach (var lens in lenses)
            {
                // On scene unload OnDisable can run after the signal heads are already destroyed.
                if (lens.renderer == null) continue;
                bool on = lens.color == vehicleColor;
                block.Clear();
                block.SetColor(BaseColor, on ? Colors[lens.color] : Dark);
                block.SetColor(EmissionColor, on ? Colors[lens.color] * 2f : Color.black);
                lens.renderer.SetPropertyBlock(block, lens.slot);
            }
        }

        private void OnDisable()
        {
            crossingWalker = pairedWalker = null;
            pairedSlotUsed = false;
            walkQueue.Clear();
            ApplyLights(false, -1);
        }
    }
}
