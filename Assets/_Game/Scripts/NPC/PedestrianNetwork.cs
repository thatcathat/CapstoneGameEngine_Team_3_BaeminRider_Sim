using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    [Serializable]
    public sealed class PedestrianPath
    {
        public Vector3[] points = Array.Empty<Vector3>();
        public float[] cumulative = Array.Empty<float>();
        public float length;
        public float halfWidth = 1.5f;
        public int reverse;
        public bool connector;
        public int[] next = Array.Empty<int>();
    }

    // Independent sidewalk traffic; no vehicle junction reservations or delivery recipient logic.
    // Paths are baked by Delivery Rider -> Apply Pedestrian Network; walkers are spawned from the prefab at start.
    public sealed partial class PedestrianNetwork : MonoBehaviour
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private PedestrianPath[] paths = Array.Empty<PedestrianPath>();
        [Header("Spawning (test values)")]
        [SerializeField] private TrafficPedestrian prefab;
        [SerializeField] private Material[] coats = Array.Empty<Material>();
        [SerializeField, Min(0.5f)] private float spawnSpacing = 3f;
        [SerializeField, Min(0)] private int population = 48;
        [Tooltip("No walker starts this close to the rider's start position.")]
        [SerializeField, Min(0f)] private float playerClearance = 10f;
        [Tooltip("Off: always use the seed below, to reproduce a layout.")]
        [SerializeField] private bool randomEachRun = true;
        [SerializeField] private int seed = 37;
        [Header("Everyday moods (test values)")]
        [Tooltip("Seconds between two moods over strolling walkers' heads; one walker in view at a time.")]
        [SerializeField] private Vector2 moodInterval = new Vector2(20f, 40f);
        [Tooltip("Only walkers this near to and this far from the camera show one.")]
        [SerializeField] private Vector2 moodDistance = new Vector2(5f, 22f);
        [Tooltip("Walkers this close to someone being knocked down are startled.")]
        [SerializeField, Min(0f)] private float startleDistance = 7f;
        private const int MaximumStartled = 3;
        private const float StartleChance = 0.7f;
        // Presentation only, so it never shifts the gameplay random numbers.
        private readonly System.Random moodRandom = new System.Random();
        private float nextMoodAt = -1f;
        private const float LaneOffset = 0.35f;
        // Lane offset slack when ruling out sidewalks and segments that cannot beat the best spot so far.
        private const float ReturnMargin = 0.01f;
        private Bounds[] returnBounds;
        public int ReturnSegmentsChecked { get; private set; }
        public int ReturnSpotsSampled { get; private set; }
        private readonly List<TrafficPedestrian> pedestrians = new List<TrafficPedestrian>();
        private readonly Collider[] spawnHits = new Collider[8];
        private readonly RaycastHit[] clearanceHits = new RaycastHit[24];
        private readonly Collider[] clearanceOverlaps = new Collider[24];
        private readonly Dictionary<int, bool> singleFile = new Dictionary<int, bool>();
        private readonly Dictionary<int, TrafficPedestrian> passageOwner = new Dictionary<int, TrafficPedestrian>();
        private const float WalkingRadius = 0.28f, PassingOffset = 0.39f, MinimumTwoWayHalfWidth = 0.75f;
        public DeliverySession Session => session;
        public int PathCount => paths.Length;
        public int PedestrianCount => pedestrians.Count;
        public int Population => population;
        public TrafficPedestrian Prefab => prefab;
        public IReadOnlyList<TrafficPedestrian> Pedestrians => pedestrians;
        public PedestrianPath Path(int index) => paths[index];
        public void Configure(DeliverySession owner, PedestrianPath[] routes, TrafficPedestrian walker, Material[] coatMaterials)
        { session = owner; paths = routes; prefab = walker; coats = coatMaterials; singleFile.Clear(); passageOwner.Clear(); walkLinksReady = false; }

        private void Start() { if (!SceneController.IsLoading) Spawn(); }
        public System.Collections.IEnumerator PrepareForScene(System.Action<float> progress = null) => SpawnRoutine(true, progress);

        // Developer tools: replaces every walker with a fresh crowd from the current settings.
        public void Respawn()
        {
            foreach (var walker in pedestrians)
                if (walker != null) { walker.gameObject.SetActive(false); Destroy(walker.gameObject); }
            pedestrians.Clear();
            passageOwner.Clear();
            Spawn();
        }

        // Walkers go on sidewalk lanes, weighted by lane length, spaced apart and clear of solid props.
        private void Spawn()
        {
            var work = SpawnRoutine(false);
            try { while (work.MoveNext()) { } }
            finally { (work as System.IDisposable)?.Dispose(); }
        }
        private System.Collections.IEnumerator SpawnRoutine(bool spreadWork, System.Action<float> progress = null)
        {
            if (prefab == null) yield break;
            PrepareWalkLinks();
            double frameStarted = Time.realtimeSinceStartupAsDouble;
            var random = randomEachRun ? new System.Random() : new System.Random(seed);
            var lanes = new List<int>();
            float total = 0f;
            for (int i = 0; i < paths.Length; i++)
                if (!paths[i].connector && paths[i].length > 6f) { lanes.Add(i); total += paths[i].length; }
            if (lanes.Count == 0) yield break;
            var start = session != null && session.Player != null ? session.Player.position : (Vector3?)null;

            int attempts = 0;
            int groups = 0, pairBudget = Mathf.RoundToInt(population * 0.05f);
            var pairRandom = new System.Random(unchecked(seed ^ (int)0x85ebca6bu));
            if (randomEachRun) pairRandom = new System.Random();
            while (pedestrians.Count < population && attempts++ < population * 60)
            {
                if (spreadWork && Time.realtimeSinceStartupAsDouble - frameStarted >= 0.003d)
                {
                    progress?.Invoke(Mathf.Max(pedestrians.Count / (float)Mathf.Max(1, population), attempts / (float)Mathf.Max(1, population * 60)));
                    yield return null; frameStarted = Time.realtimeSinceStartupAsDouble;
                }
                float pick = (float)random.NextDouble() * total;
                int lane = lanes[lanes.Count - 1];
                foreach (int candidate in lanes) { if (pick < paths[candidate].length) { lane = candidate; break; } pick -= paths[candidate].length; }
                float distance = 1f + (float)random.NextDouble() * (paths[lane].length - 2f);
                Sample(lane, distance, out var feet, out var forward);
                if (!IsSingleFile(lane))
                    feet += Vector3.Cross(Vector3.up, forward) * Mathf.Min(LaneOffset, Mathf.Max(0f, paths[lane].halfWidth - 0.35f));
                if (start.HasValue && (feet - start.Value).sqrMagnitude < playerClearance * playerClearance) continue;
                if (!PassageFree(lane, null) || !Free(feet, null) || !Clear(feet)) continue;

                var walker = Instantiate(prefab, feet, Quaternion.LookRotation(forward), transform);
                walker.name = prefab.name + "_" + pedestrians.Count;
                walker.Initialize(this, lane, distance, random.Next(), coats.Length > 0 ? coats[random.Next(coats.Length)] : null);
                pedestrians.Add(walker);
                TryEnterPassage(lane, walker);
                if (groups >= pairBudget || pedestrians.Count >= population || IsSingleFile(lane) || distance < 2.6f
                    || pairRandom.NextDouble() > (pedestrians.Count < population * 0.65f ? 0.08 : 0.28)) continue;
                float behind = distance - 1.25f;
                Sample(lane, behind, out var mateFeet, out var mateForward);
                mateFeet += Vector3.Cross(Vector3.up, mateForward) * Mathf.Min(LaneOffset, Mathf.Max(0f, paths[lane].halfWidth - 0.35f));
                if (start.HasValue && (mateFeet - start.Value).sqrMagnitude < playerClearance * playerClearance) continue;
                if (!Free(mateFeet, null) || !Clear(mateFeet) || !StaticClear(mateFeet, feet)) continue;
                var mate = Instantiate(prefab, mateFeet, Quaternion.LookRotation(mateForward), transform);
                mate.name = prefab.name + "_" + pedestrians.Count;
                mate.Initialize(this, lane, behind, pairRandom.Next(), coats.Length > 0 ? coats[pairRandom.Next(coats.Length)] : null);
                pedestrians.Add(mate);
                walker.PairWith(mate);
                groups++;
            }
            progress?.Invoke(1f);
        }

        private float MoodGap() => Mathf.Lerp(moodInterval.x, moodInterval.y, (float)moodRandom.NextDouble());

        // Now and then one walker the player can see shows what is on their mind.
        private void Update()
        {
            if (nextMoodAt < 0f) nextMoodAt = Time.time + MoodGap();
            if (Time.time < nextMoodAt || session != null && (session.IsPaused || session.IsSettled)) return;
            nextMoodAt = Time.time + 1f;
            var lens = Camera.main;
            if (lens == null) return;
            TrafficPedestrian chosen = null;
            int seen = 0;
            foreach (var walker in pedestrians)
            {
                if (walker == null || !walker.isActiveAndEnabled || !walker.IsStrolling || walker.Emotion.IsBusy) continue;
                var point = lens.WorldToViewportPoint(walker.transform.position + Vector3.up * 2f);
                if (point.z < moodDistance.x || point.z > moodDistance.y || point.x < 0.08f || point.x > 0.92f || point.y < 0.08f || point.y > 0.92f) continue;
                if (moodRandom.Next(++seen) == 0) chosen = walker;
            }
            if (chosen == null) return;
            chosen.Emotion.ShowEverydayMood();
            nextMoodAt = Time.time + MoodGap();
        }

        internal void StartleAround(TrafficPedestrian victim)
        {
            int startled = 0;
            foreach (var walker in pedestrians)
            {
                if (walker == null || walker == victim || !walker.isActiveAndEnabled || !walker.IsStrolling) continue;
                if ((walker.transform.position - victim.transform.position).sqrMagnitude > startleDistance * startleDistance) continue;
                if (moodRandom.NextDouble() >= StartleChance) continue;
                walker.Emotion.Startle();
                if (++startled >= MaximumStartled) return;
            }
        }

        // Pair the two directed copies of a sidewalk. Reserve a single-file run before
        // entering its connector, rather than letting walkers meet in the pinch point.
        internal int PassageKey(int route)
        {
            if (route < 0 || route >= paths.Length) return -1;
            var p = paths[route];
            if (p.connector)
            {
                if (p.next.Length != 1 || p.next[0] < 0 || p.next[0] >= paths.Length) return -1;
                route = p.next[0];
                p = paths[route];
            }
            return !p.connector && p.reverse >= 0 && p.reverse < paths.Length
                && paths[p.reverse].reverse == route ? Mathf.Min(route, p.reverse) : -1;
        }

        internal bool IsSingleFile(int route)
        {
            int key = PassageKey(route);
            if (key < 0) return false;
            if (singleFile.TryGetValue(key, out bool result)) return result;
            var p = paths[key];
            result = p.halfWidth < MinimumTwoWayHalfWidth;
            if (!result)
            {
                int samples = Mathf.Clamp(Mathf.CeilToInt(p.length / 1.25f), 1, 256);
                for (int i = 0; i <= samples; i++)
                {
                    Sample(key, p.length * i / samples, out var feet, out var forward);
                    var sideways = Vector3.Cross(Vector3.up, forward) * PassingOffset;
                    if (StaticClear(feet + sideways, feet + sideways) && StaticClear(feet + sideways, feet - sideways)) continue;
                    result = true;
                    break;
                }
            }
            singleFile[key] = result;
            return result;
        }

        internal bool PassageFree(int route, TrafficPedestrian walker)
        {
            int key = PassageKey(route);
            if (key < 0 || !IsSingleFile(route)) return true;
            if (!passageOwner.TryGetValue(key, out var owner) || owner == walker) return true;
            if (owner != null && owner.UsesPassage(key)) return false;
            passageOwner.Remove(key);
            return true;
        }

        internal bool TryEnterPassage(int route, TrafficPedestrian walker)
        {
            if (!PassageFree(route, walker)) return false;
            if (IsSingleFile(route)) passageOwner[PassageKey(route)] = walker;
            return true;
        }

        internal bool StaticClear(Vector3 from, Vector3 to)
        {
            int count = Physics.OverlapCapsuleNonAlloc(to + Vector3.up * 0.38f, to + Vector3.up * 1.42f,
                WalkingRadius, clearanceOverlaps, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            if (count == clearanceOverlaps.Length) return false;
            for (int i = 0; i < count; i++)
                if (clearanceOverlaps[i].attachedRigidbody == null) return false;
            var delta = to - from;
            if (delta.sqrMagnitude < 0.0001f) return true;
            count = Physics.CapsuleCastNonAlloc(from + Vector3.up * 0.38f, from + Vector3.up * 1.42f,
                WalkingRadius, delta.normalized, clearanceHits, delta.magnitude, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            if (count == clearanceHits.Length) return false;
            for (int i = 0; i < count; i++)
                if (clearanceHits[i].rigidbody == null && clearanceHits[i].normal.y < 0.7f) return false;
            return true;
        }

        private bool Clear(Vector3 feet)
        {
            // Starts well above the feet so a sloped sidewalk does not count as an obstruction.
            int count = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * 0.55f, feet + Vector3.up * 1.45f,
                0.27f, spawnHits, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            return count == 0;
        }

        public void Sample(int index, float distance, out Vector3 feet, out Vector3 forward)
        {
            var path = paths[index];
            int i = Array.BinarySearch(path.cumulative, Mathf.Clamp(distance, 0f, path.length));
            if (i < 0) i = ~i - 1;
            i = Mathf.Clamp(i, 0, path.points.Length - 2);
            float span = path.cumulative[i + 1] - path.cumulative[i];
            feet = Vector3.Lerp(path.points[i], path.points[i + 1], span > 0f ? (distance - path.cumulative[i]) / span : 0f);
            forward = Vector3.ProjectOnPlane(path.points[i + 1] - path.points[i], Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
        }

        public int Next(int index, System.Random random)
        {
            var path = paths[index];
            if (DisasterDanger.Any && path.next.Length > 0 && ExitTouchesDanger(path.points, path.next))
            {
                float best = float.PositiveInfinity, bestTime = float.PositiveInfinity; int selected = -1, ties = 0;
                foreach (int next in path.next)
                {
                    float cost = DisasterDanger.RouteCost(paths[next].points);
                    if (cost > best + 0.01f) continue;
                    float time = DisasterDanger.GroundTravelTime(paths[next].points);
                    if (cost < best - 0.01f || time < bestTime - 0.1f)
                    { best = cost; bestTime = time; selected = next; ties = 1; }
                    else if (Mathf.Abs(time - bestTime) <= 0.1f && random.Next(++ties) == 0) selected = next;
                }
                return selected;
            }
            return path.next.Length == 0 ? path.reverse : path.next[random.Next(path.next.Length)];
        }

        private bool ExitTouchesDanger(Vector3[] current, int[] options)
        {
            if (DisasterDanger.RouteCost(current) > 0f) return true;
            foreach (int next in options)
                if (DisasterDanger.RouteCost(paths[next].points) > 0f) return true;
            return false;
        }

        public bool FindReturn(Vector3 from, TrafficPedestrian self, out int pathIndex, out float distance, out Vector3 feet)
        {
            pathIndex = -1; distance = 0f; feet = from;
            float best = float.PositiveInfinity;
            ReturnSegmentsChecked = ReturnSpotsSampled = 0;
            if (returnBounds == null || returnBounds.Length != paths.Length) BuildReturnBounds();
            for (int p = 0; p < paths.Length; p++)
            {
                var path = paths[p];
                if (path.connector) continue;
                // Neither a sidewalk nor a segment can give a nearer spot than its line allows, lane offset included.
                float margin = Mathf.Abs(Mathf.Min(LaneOffset, path.halfWidth - 0.35f)) + ReturnMargin;
                if (Beyond(Mathf.Sqrt(returnBounds[p].SqrDistance(from)), margin, best) || !PassageFree(p, self)) continue;
                for (int i = 0; i < path.points.Length - 1; i++)
                {
                    var a = path.points[i];
                    var ab = path.points[i + 1] - a;
                    float t = Mathf.Clamp01(Vector3.Dot(from - a, ab) / Mathf.Max(0.001f, ab.sqrMagnitude));
                    ReturnSegmentsChecked++;
                    if (Beyond((a + ab * t - from).magnitude, margin, best)) continue;
                    ReturnSpotsSampled++;
                    float along = Mathf.Lerp(path.cumulative[i], path.cumulative[i + 1], t);
                    Sample(p, along, out var position, out var direction);
                    if (!IsSingleFile(p))
                        position += Vector3.Cross(Vector3.up, direction) * Mathf.Min(LaneOffset, Mathf.Max(0f, path.halfWidth - 0.35f));
                    float squared = (position - from).sqrMagnitude;
                    if (squared >= best || !Free(position, self) || !self.HasRoom(position)) continue;
                    best = squared; pathIndex = p; distance = along; feet = position;
                }
            }
            return pathIndex >= 0;
        }

        private static bool Beyond(float lineDistance, float margin, float bestSquared)
        {
            float nearest = lineDistance - margin;
            return nearest > 0f && nearest * nearest >= bestSquared;
        }

        private void BuildReturnBounds()
        {
            returnBounds = new Bounds[paths.Length];
            for (int p = 0; p < paths.Length; p++)
            {
                var points = paths[p].points;
                var box = new Bounds(points.Length > 0 ? points[0] : Vector3.zero, Vector3.zero);
                foreach (var point in points) box.Encapsulate(point);
                returnBounds[p] = box;
            }
        }

        public bool Free(Vector3 feet, TrafficPedestrian self)
        {
            foreach (var other in pedestrians)
                if (other != null && other != self && other.gameObject.activeInHierarchy
                    && (other.transform.position - feet).sqrMagnitude < spawnSpacing * spawnSpacing) return false;
            return true;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 1f, 0.7f, 0.7f);
            foreach (var path in paths)
                for (int i = 1; i < path.points.Length; i++) Gizmos.DrawLine(path.points[i - 1], path.points[i]);
        }
    }
}
