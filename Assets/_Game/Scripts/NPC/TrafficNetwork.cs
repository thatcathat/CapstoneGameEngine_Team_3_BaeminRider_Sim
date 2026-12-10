using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // One drivable path: a lane along a road edge, or a turn connector inside a junction.
    [Serializable]
    public sealed class TrafficPath
    {
        public Vector3[] points = Array.Empty<Vector3>();
        public float[] cumulative = Array.Empty<float>();
        public float length;
        [Tooltip("Junction this connector belongs to, or -1 for a lane.")]
        public int junction = -1;
        [Tooltip("Speed cap on this path (turns are slower).")]
        public float speedLimit = 100f;
        public int[] next = Array.Empty<int>();
        public float[] nextWeights = Array.Empty<float>();
        public bool IsConnector => junction >= 0;
    }

    [Serializable]
    public sealed class TrafficJunctionData
    {
        public Vector3 center;
    }

    [Serializable]
    public sealed class TrafficSignalStop
    {
        public int path;
        public float distance;
        public PedestrianCrossingSignal signal;
    }

    // Road traffic for the four-district map: lanes and junction connectors baked from the road splines
    // (Delivery Rider -> Apply Traffic Network), vehicles spawned at start. Junctions are reserved per connector so
    // vehicles whose paths could touch never meet; connectors clear of each other share the junction (2026-12-05).
    // Meteor strikes (design doc 8.9, stage 4) close a struck junction and its approaches for the rest of the day;
    // cars already in that set keep a permission until they leave it, and replacement cars only use open lanes.
    public sealed class TrafficNetwork : MonoBehaviour
    {
        [Serializable]
        public struct VehicleKind
        {
            public TrafficCar prefab;
            [Min(0f)] public float share;
            public Color[] colors;
        }

        [SerializeField] private DeliverySession session;
        [SerializeField] private TrafficPath[] paths = Array.Empty<TrafficPath>();
        [SerializeField] private TrafficJunctionData[] junctions = Array.Empty<TrafficJunctionData>();
        [SerializeField] private TrafficSignalStop[] signalStops = Array.Empty<TrafficSignalStop>();
        [Header("Spawning (test values)")]
        [SerializeField] private VehicleKind[] kinds = Array.Empty<VehicleKind>();
        [SerializeField, Min(0)] private int vehicleCount = 50;
        [SerializeField, Min(4f)] private float minimumSpacing = 14f;
        [Tooltip("No car starts this close to the rider's start position.")]
        [SerializeField, Min(0f)] private float playerClearance = 10f;
        [Tooltip("Off: always use the seed below, to reproduce a layout.")]
        [SerializeField] private bool randomEachRun = true;
        [SerializeField] private int seed = 7;
        [Tooltip("A car replacing one thrown by the moving truck appears at least this far from the rider.")]
        [SerializeField, Min(0f)] private float replacementClearance = 40f;
        [Header("Driving (test values)")]
        [Tooltip("Speed caps on junction connectors are multiplied by this (2026-12-05); lanes keep their own cap.")]
        [SerializeField, Min(0.1f)] private float connectorSpeedScale = 1.3f;
        [Header("Junctions (test values)")]
        [Tooltip("Room (m) added on every side of the largest vehicle when working out which connectors of a junction may be driven at the same time.")]
        [SerializeField, Min(0f)] private float conflictMargin = 0.2f;
        [Tooltip("Cars that may follow through on a connector already in use ahead of an earlier car waiting for a crossing one; then the junction turns over.")]
        [SerializeField, Min(0)] private int platoonFollowers = 2;
        private const float ReplaceRetrySeconds = 2f;
        // A meteor site this close to a baked junction centre is that junction.
        private const float JunctionMatch = 2f;
        // Lanes whose ends meet the other's ends within this distance run as a pair, one per direction.
        public const float PairReach = 6f;

        private sealed class JunctionState
        {
            public readonly List<TrafficCar> occupants = new List<TrafficCar>();
            // The connector each occupant entry holds, in step with occupants. against marks the hold of an overtaker
            // crossing on the oncoming connector (2026-12-05), which nobody may share; such a car has two entries.
            public readonly List<int> connectors = new List<int>();
            public readonly List<bool> against = new List<bool>();
            public readonly List<TrafficCar> waiting = new List<TrafficCar>();
        }

        private List<TrafficCar>[] occupants;
        private JunctionState[] states;
        // Per connector, the connectors of its junction it may not share the junction with (empty for lanes), the
        // margin they were worked out for, and how many cars in a row went ahead of a waiting crossing car on it.
        private int[][] conflicts;
        private float conflictsBuiltFor = -1f;
        private int[] platoonRun;
        // Overtaking: each lane's oncoming partner (-1 none) and the sideways gap to it, the cars of the partner lane
        // passing on this one (safe passes only), how many cars are passing from each lane, and the paths feeding each.
        private int[] pairs;
        private float[] pairGaps;
        private List<TrafficCar>[] crossed;
        private int[] overtakers;
        private List<int>[] incoming;
        private readonly List<TrafficCar> cars = new List<TrafficCar>();
        // Cars thrown by the moving truck, until they sink, and the kinds still waiting for a replacement.
        private readonly List<TrafficCar> wrecks = new List<TrafficCar>();
        private readonly List<int> pendingKinds = new List<int>();
        private readonly List<int> spawnLanes = new List<int>();
        private float spawnLength, kindShareTotal, nextReplaceAt;
        private System.Random spawnRandom;

        public DeliverySession Session => session;
        public int PathCount => paths.Length;
        public int JunctionCount => junctions.Length;
        public Vector3 JunctionCenter(int junction) => junction >= 0 && junction < junctions.Length ? junctions[junction].center : Vector3.zero;
        public TrafficPath Path(int index) => paths[index];
        public IReadOnlyList<TrafficCar> Cars => cars;
        public IReadOnlyList<VehicleKind> Kinds => kinds;
        public int ClosedPathCount
        {
            get
            {
                if (meteorClosed == null) return 0;
                int count = 0;
                foreach (bool closed in meteorClosed) if (closed) count++;
                return count;
            }
        }
        public bool IsPathClosed(int path) => meteorClosed != null && path >= 0 && path < meteorClosed.Length && meteorClosed[path];
        // A closed path can still reach an open path through other closed paths; a car on one that cannot is replaced.
        public bool CanEscapeClosure(int path) => canEscapeClosure == null || !IsPathClosed(path) || canEscapeClosure[path];

        // Vehicle-closure geometry queries, without changing car permissions. These paths are not pedestrian walls;
        // rider routes use the physical meteor footprint instead.
        public bool IsClosedPathNear(Vector2 point, float radius)
            => IsClosedPathNear(point, radius, meteorClosed);

        // A predicted closure uses the same map queries, without changing any car permissions.
        internal bool IsClosedPathNear(Vector2 point, float radius, bool[] closure)
        {
            if (closure == null || radius < 0f) return false;
            float reach = radius * radius;
            for (int i = 0; i < paths.Length; i++)
            {
                if (!closure[i]) continue;
                var points = paths[i].points;
                if (points == null || points.Length < 2) continue;
                for (int p = 1; p < points.Length; p++)
                {
                    var a = new Vector2(points[p - 1].x, points[p - 1].z);
                    var b = new Vector2(points[p].x, points[p].z);
                    if (DistanceToSegmentSqr(point, a, b) <= reach) return true;
                }
            }
            return false;
        }

        // A map-edge query avoids sampling the whole map edge at every closed path. Segment distance also catches a
        // path that crosses between two path points without needing a point of the path to land on the edge.
        public bool IsClosedPathNearSegment(Vector2 a, Vector2 b, float radius)
            => IsClosedPathNearSegment(a, b, radius, meteorClosed);

        internal bool IsClosedPathNearSegment(Vector2 a, Vector2 b, float radius, bool[] closure)
        {
            if (closure == null || radius < 0f) return false;
            float reach = radius * radius;
            for (int i = 0; i < paths.Length; i++)
            {
                if (!closure[i]) continue;
                var points = paths[i].points;
                if (points == null || points.Length < 2) continue;
                for (int p = 1; p < points.Length; p++)
                {
                    var c = new Vector2(points[p - 1].x, points[p - 1].z);
                    var d = new Vector2(points[p].x, points[p].z);
                    if (SegmentDistanceSqr(a, b, c, d) <= reach) return true;
                }
            }
            return false;
        }

        private static float SegmentDistanceSqr(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            if (SegmentsCross(a, b, c, d)) return 0f;
            return Mathf.Min(
                Mathf.Min(DistanceToSegmentSqr(a, c, d), DistanceToSegmentSqr(b, c, d)),
                Mathf.Min(DistanceToSegmentSqr(c, a, b), DistanceToSegmentSqr(d, a, b)));
        }

        private static bool SegmentsCross(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            const float Epsilon = 1e-5f;
            float abC = Cross(b - a, c - a);
            float abD = Cross(b - a, d - a);
            float cdA = Cross(d - c, a - c);
            float cdB = Cross(d - c, b - c);
            // Proper crossing only. Endpoint and collinear cases are already covered by the endpoint-to-segment
            // distances below, so a collinear pair that does not overlap must not count as a crossing.
            return (abC > Epsilon && abD < -Epsilon || abC < -Epsilon && abD > Epsilon)
                && (cdA > Epsilon && cdB < -Epsilon || cdA < -Epsilon && cdB > Epsilon);
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static float DistanceToSegmentSqr(Vector2 point, Vector2 a, Vector2 b)
        {
            var delta = b - a;
            float length = delta.sqrMagnitude;
            if (length < 1e-6f) return (point - a).sqrMagnitude;
            float t = Mathf.Clamp01(Vector2.Dot(point - a, delta) / length);
            return (point - (a + delta * t)).sqrMagnitude;
        }

        public void Configure(DeliverySession deliverySession, TrafficPath[] bakedPaths, TrafficJunctionData[] bakedJunctions, VehicleKind[] vehicleKinds)
        {
            session = deliverySession;
            paths = bakedPaths;
            junctions = bakedJunctions;
            kinds = vehicleKinds;
        }

        private void Awake()
        {
            occupants = new List<TrafficCar>[paths.Length];
            for (int i = 0; i < occupants.Length; i++) occupants[i] = new List<TrafficCar>();
            states = new JunctionState[junctions.Length];
            for (int i = 0; i < states.Length; i++) states[i] = new JunctionState();
            pairs = new int[paths.Length];
            pairGaps = new float[paths.Length];
            FindPairs(paths, pairs, pairGaps);
            crossed = new List<TrafficCar>[paths.Length];
            incoming = new List<int>[paths.Length];
            for (int i = 0; i < paths.Length; i++) { crossed[i] = new List<TrafficCar>(); incoming[i] = new List<int>(); }
            for (int i = 0; i < paths.Length; i++)
                foreach (int next in paths[i].next)
                    if (next >= 0 && next < paths.Length) incoming[next].Add(i);
            overtakers = new int[paths.Length];
            platoonRun = new int[paths.Length];
            BuildJunctionConflicts();
        }

        // Rebuilt when the margin is tuned in play (F1); a few hundred connector pairs, a few milliseconds.
        private void BuildJunctionConflicts()
        {
            VehicleFootprint(kinds, out float width, out float length);
            conflicts = BuildConflicts(paths, width, length, conflictMargin, out _, out _);
            conflictsBuiltFor = conflictMargin;
        }

        // The widest and the longest vehicle kind, so one table covers every pair of vehicles.
        public static void VehicleFootprint(IReadOnlyList<VehicleKind> vehicleKinds, out float width, out float length)
        {
            width = 0f;
            length = 0f;
            foreach (var kind in vehicleKinds)
            {
                if (!IsSpawnableKind(kind) || !kind.prefab.TryGetComponent<BoxCollider>(out var box)) continue;
                var size = Vector3.Scale(box.size, kind.prefab.transform.localScale);
                width = Mathf.Max(width, size.x);
                length = Mathf.Max(length, size.z);
            }
            if (width <= 0f) width = 2f;
            if (length <= 0f) length = 4.5f;
        }

        // Which connectors of each junction may be driven at the same time (2026-12-05): a vehicle of the given
        // footprint, grown by margin on every side, is swept along each connector from its start until its rear has
        // cleared the end (when it gives the junction back). Two connectors conflict when the sweeps touch anywhere, so
        // connectors that split from or merge into one lane always do. Returns, per path, the connectors it conflicts
        // with (empty for lanes) and counts the connector pairs and those that may run together.
        public static int[][] BuildConflicts(IReadOnlyList<TrafficPath> paths, float width, float length, float margin, out int pairCount, out int freeCount)
        {
            pairCount = freeCount = 0;
            int count = paths.Count;
            var found = new List<int>[count];
            var spots = new Vector2[count][];
            var headings = new Vector2[count][];
            var groups = new Dictionary<int, List<int>>();
            float tail = length * 0.5f + TrafficCar.JunctionStopMargin;
            for (int i = 0; i < count; i++)
            {
                if (!paths[i].IsConnector) continue;
                if (!groups.TryGetValue(paths[i].junction, out var group)) groups[paths[i].junction] = group = new List<int>();
                group.Add(i);
                Sweep(paths[i], tail, out spots[i], out headings[i]);
            }
            float halfWidth = width * 0.5f + margin, halfLength = length * 0.5f + margin;
            foreach (var group in groups.Values)
                for (int a = 0; a < group.Count; a++)
                    for (int b = a + 1; b < group.Count; b++)
                    {
                        pairCount++;
                        int first = group[a], second = group[b];
                        if (!SweepsTouch(spots[first], headings[first], spots[second], headings[second], halfWidth, halfLength)) { freeCount++; continue; }
                        (found[first] ??= new List<int>()).Add(second);
                        (found[second] ??= new List<int>()).Add(first);
                    }
            var result = new int[count][];
            for (int i = 0; i < count; i++) result[i] = found[i] != null ? found[i].ToArray() : Array.Empty<int>();
            return result;
        }

        private const float SweepStep = 0.5f;

        // Body centres along the connector every SweepStep, then straight on past its end by tail.
        private static void Sweep(TrafficPath path, float tail, out Vector2[] spots, out Vector2[] headings)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt((path.length + tail) / SweepStep));
            spots = new Vector2[steps + 1];
            headings = new Vector2[steps + 1];
            for (int s = 0; s <= steps; s++)
            {
                float distance = Mathf.Min(s * SweepStep, path.length + tail);
                SamplePath(path, distance, out var position, out var forward);
                if (distance > path.length) position += forward * (distance - path.length);
                var flat = new Vector2(forward.x, forward.z);
                spots[s] = new Vector2(position.x, position.z);
                headings[s] = flat.sqrMagnitude > 1e-6f ? flat.normalized : Vector2.up;
            }
        }

        private static bool SweepsTouch(Vector2[] spotsA, Vector2[] headingsA, Vector2[] spotsB, Vector2[] headingsB, float halfWidth, float halfLength)
        {
            float reach = 4f * (halfWidth * halfWidth + halfLength * halfLength);
            for (int a = 0; a < spotsA.Length; a++)
                for (int b = 0; b < spotsB.Length; b++)
                {
                    var offset = spotsB[b] - spotsA[a];
                    if (offset.sqrMagnitude <= reach && BoxesTouch(offset, headingsA[a], headingsB[b], halfWidth, halfLength)) return true;
                }
            return false;
        }

        // Two equal rectangles, the second offset from the first (separating axis test on both boxes' axes).
        private static bool BoxesTouch(Vector2 offset, Vector2 forwardA, Vector2 forwardB, float halfWidth, float halfLength)
        {
            var sideA = new Vector2(-forwardA.y, forwardA.x);
            var sideB = new Vector2(-forwardB.y, forwardB.x);
            return OverlapOn(forwardA, offset, forwardA, sideA, forwardB, sideB, halfWidth, halfLength)
                && OverlapOn(sideA, offset, forwardA, sideA, forwardB, sideB, halfWidth, halfLength)
                && OverlapOn(forwardB, offset, forwardA, sideA, forwardB, sideB, halfWidth, halfLength)
                && OverlapOn(sideB, offset, forwardA, sideA, forwardB, sideB, halfWidth, halfLength);
        }

        private static bool OverlapOn(Vector2 axis, Vector2 offset, Vector2 forwardA, Vector2 sideA, Vector2 forwardB, Vector2 sideB, float halfWidth, float halfLength)
        {
            float reachA = halfLength * Mathf.Abs(Vector2.Dot(forwardA, axis)) + halfWidth * Mathf.Abs(Vector2.Dot(sideA, axis));
            float reachB = halfLength * Mathf.Abs(Vector2.Dot(forwardB, axis)) + halfWidth * Mathf.Abs(Vector2.Dot(sideB, axis));
            return Mathf.Abs(Vector2.Dot(offset, axis)) <= reachA + reachB;
        }

        // Two connectors of one junction whose vehicles could touch. The same connector is one flow, not a conflict.
        private bool Conflicts(int connector, int other)
        {
            if (connector == other || other < 0) return false;
            var list = conflicts[connector];
            for (int i = 0; i < list.Length; i++) if (list[i] == other) return true;
            return false;
        }

        // Only a lane's front car asks for the junction: a car behind it holding the junction could never use it.
        public bool IsLaneHead(TrafficCar car)
        {
            foreach (var other in occupants[car.PathIndex])
                if (other != car && other.Distance > car.Distance && !other.OutOfLine) return false;
            return true;
        }

        // A connector whose ends point the same way (a straight through the junction, not a turn).
        public static bool IsStraight(TrafficPath path)
        {
            var points = path.points;
            if (points.Length < 2) return false;
            var first = Vector3.ProjectOnPlane(points[1] - points[0], Vector3.up);
            var last = Vector3.ProjectOnPlane(points[points.Length - 1] - points[points.Length - 2], Vector3.up);
            return first.sqrMagnitude > 1e-6f && last.sqrMagnitude > 1e-6f && Vector3.Angle(first, last) < StraightAngle;
        }

        private const float StraightAngle = 20f;

        // No car on the path with its rear before upTo.
        public bool PathEmptyBefore(int path, float upTo, TrafficCar ignore)
        {
            foreach (var other in occupants[path])
                if (other != ignore && other.Distance - other.Length * 0.5f < upTo) return false;
            return true;
        }

        // Pairs each lane with the lane running the other way along the same road: the one whose end is nearest this
        // lane's start and whose start is nearest this lane's end, both within PairReach, and only when it picks this
        // lane back. Straight connectors of one junction pair up the same way, so an overtaker can cross on the oncoming
        // straight. Not baked into the scenes (2026-12-05), so the Myeongji traffic data stays as it is. Returns the
        // number of paired paths; gaps holds the sideways distance between the two.
        public static int FindPairs(IReadOnlyList<TrafficPath> lanes, int[] pairs, float[] gaps)
        {
            int count = lanes.Count;
            var choice = new int[count];
            for (int a = 0; a < count; a++)
            {
                choice[a] = -1;
                pairs[a] = -1;
                gaps[a] = 0f;
                var pathA = lanes[a];
                if (pathA.points.Length < 2 || pathA.IsConnector && !IsStraight(pathA)) continue;
                var startA = pathA.points[0];
                var endA = pathA.points[pathA.points.Length - 1];
                float best = float.PositiveInfinity;
                for (int b = 0; b < count; b++)
                {
                    var pathB = lanes[b];
                    if (b == a || pathB.points.Length < 2 || pathB.IsConnector != pathA.IsConnector) continue;
                    if (pathB.IsConnector && (pathB.junction != pathA.junction || !IsStraight(pathB))) continue;
                    float near = Vector3.Distance(startA, pathB.points[pathB.points.Length - 1]);
                    float far = Vector3.Distance(endA, pathB.points[0]);
                    if (near > PairReach || far > PairReach || near + far >= best) continue;
                    best = near + far;
                    choice[a] = b;
                }
            }
            int paired = 0;
            for (int a = 0; a < count; a++)
            {
                int b = choice[a];
                if (b < 0 || choice[b] != a) continue;
                pairs[a] = b;
                var pathA = lanes[a];
                var pathB = lanes[b];
                gaps[a] = (Vector3.Distance(pathA.points[0], pathB.points[pathB.points.Length - 1])
                    + Vector3.Distance(pathA.points[pathA.points.Length - 1], pathB.points[0])) * 0.5f;
                paired++;
            }
            return paired;
        }

        public float SpeedLimit(int path) => paths[path].IsConnector ? paths[path].speedLimit * connectorSpeedScale : paths[path].speedLimit;
        public int Pair(int lane) => pairs != null && lane >= 0 && lane < pairs.Length ? pairs[lane] : -1;
        public float PairGap(int lane) => pairGaps != null && lane >= 0 && lane < pairGaps.Length ? pairGaps[lane] : 0f;

        // The spot on the paired lane level with this distance on the lane (the two run opposite ways).
        public float PairDistance(int lane, float distance)
        {
            int pair = Pair(lane);
            return pair < 0 ? 0f : (1f - Mathf.Clamp01(distance / paths[lane].length)) * paths[pair].length;
        }

        public void CrossOver(TrafficCar car, int lane) { int pair = Pair(lane); if (pair >= 0 && !crossed[pair].Contains(car)) crossed[pair].Add(car); }
        public void CrossBack(TrafficCar car, int lane) { int pair = Pair(lane); if (pair >= 0) crossed[pair].Remove(car); }

        public void SetOvertaking(int lane, bool on)
        {
            if (overtakers == null || lane < 0 || lane >= overtakers.Length) return;
            overtakers[lane] = Mathf.Max(0, overtakers[lane] + (on ? 1 : -1));
        }

        // Somebody is already passing on this road, from either direction.
        public bool OvertakingNear(int lane)
        {
            int pair = Pair(lane);
            return overtakers[lane] > 0 || pair >= 0 && overtakers[pair] > 0;
        }

        public bool HasSignalStop(int lane, float from, float to)
        {
            foreach (var stop in signalStops)
                if (stop.path == lane && stop.distance >= from && stop.distance <= to) return true;
            return false;
        }

        // The nearest car ahead on the same lane and the bumper-to-bumper gap to it.
        public bool LeaderAhead(TrafficCar car, out TrafficCar leader, out float gap)
        {
            leader = null;
            gap = float.PositiveInfinity;
            foreach (var other in occupants[car.PathIndex])
            {
                if (other == car || other.Distance <= car.Distance) continue;
                float between = other.Distance - car.Distance - (other.Length + car.Length) * 0.5f;
                if (between < gap) { gap = between; leader = other; }
            }
            return leader != null;
        }

        // No other car within span beyond the leader's front on its lane.
        public bool ClearAhead(TrafficCar leader, float span)
        {
            float front = leader.Distance + leader.Length * 0.5f;
            foreach (var other in occupants[leader.PathIndex])
                if (other != leader && other.Distance > leader.Distance && other.Distance - other.Length * 0.5f - front < span) return false;
            return true;
        }

        // No oncoming car on the paired lane is on the stretch level with from..to, or can drive onto it within seconds
        // at its own cruise speed; when that reach runs past the start of the paired lane, cars on the paths feeding it
        // count as well.
        public bool OncomingClear(int lane, float from, float to, float seconds, TrafficCar self)
        {
            int pair = Pair(lane);
            if (pair < 0) return false;
            float high = PairDistance(lane, from), low = PairDistance(lane, to);
            foreach (var other in occupants[pair])
            {
                if (other == self) continue;
                float reach = other.Cruise * seconds + other.Length * 0.5f;
                if (other.Distance <= high + other.Length * 0.5f && other.Distance >= low - reach) return false;
            }
            foreach (int feeder in incoming[pair])
                foreach (var other in occupants[feeder])
                {
                    float toLane = paths[feeder].length - other.Distance;
                    if (toLane <= other.Cruise * seconds + other.Length * 0.5f - low) return false;
                }
            return true;
        }

        private void Start() { if (!SceneController.IsLoading) Spawn(); }
        public System.Collections.IEnumerator PrepareForScene(System.Action<float> progress = null) => SpawnRoutine(true, progress);

        // Developer tools: replaces every car with a fresh fleet from the current settings. Switching a car off
        // first releases its lane and junction places.
        public void Respawn()
        {
            foreach (var car in cars)
                if (car != null) { car.gameObject.SetActive(false); Destroy(car.gameObject); }
            foreach (var wreck in wrecks)
                if (wreck != null) { wreck.gameObject.SetActive(false); Destroy(wreck.gameObject); }
            cars.Clear();
            wrecks.Clear();
            pendingKinds.Clear();
            Spawn();
        }

        // A car thrown by the moving truck leaves the fleet and every lane and junction queue at once, so no car
        // waits behind it.
        public void Wrecked(TrafficCar car)
        {
            cars.Remove(car);
            if (occupants != null) foreach (var lane in occupants) lane.Remove(car);
            if (crossed != null) foreach (var lane in crossed) lane.Remove(car);
            if (states != null) foreach (var state in states) Release(state, car);
            // A police car is the crackdown's own (it goes with the crackdown): no ordinary car comes back for it.
            if (!wrecks.Contains(car) && car.Police == null) wrecks.Add(car);
        }

        // The wreck is sinking (or fell off the map): a car of the same kind comes in away from the rider.
        public void WreckGone(TrafficCar car)
        {
            if (!wrecks.Remove(car)) return;
            pendingKinds.Add(car.KindIndex);
            ReplaceWrecks();
        }

        // A car with no open exit (a closure trap, a dead end, or a permitted car that cannot leave the closed set)
        // never waits at a lane end. It is switched off first so every lane and junction place is released, then a car
        // of the same kind comes back on a far open lane. ReplaceWrecks retries if no open lane has room yet.
        public void NoExit(TrafficCar car)
        {
            if (car == null || car.IsWrecked || !cars.Remove(car)) return;
            int kind = car.KindIndex;
            if (occupants != null) foreach (var lane in occupants) lane.Remove(car);
            if (crossed != null) foreach (var lane in crossed) lane.Remove(car);
            if (states != null) foreach (var state in states) Release(state, car);
            pendingKinds.Add(kind);
            car.gameObject.SetActive(false);
            Destroy(car.gameObject);
            ReplaceWrecks();
        }

        private void Update()
        {
            if (pendingKinds.Count > 0 && Time.time >= nextReplaceAt) ReplaceWrecks();
        }

        private void ReplaceWrecks()
        {
            nextReplaceAt = Time.time + ReplaceRetrySeconds;
            if (spawnRandom == null || spawnLanes.Count == 0) return;
            for (int i = pendingKinds.Count - 1; i >= 0; i--)
            {
                if (TrySpawn(pendingKinds[i], replacementClearance)) pendingKinds.RemoveAt(i);
            }
        }

        // Cars go on lanes only, weighted by lane length, at least minimumSpacing apart. With zones closed, only open
        // circulating lanes are used and the fleet shrinks with the open lane length (vehicleCount is for the whole map).
        private void Spawn()
        {
            var work = SpawnRoutine(false);
            try { while (work.MoveNext()) { } }
            finally { (work as System.IDisposable)?.Dispose(); }
        }

        private System.Collections.IEnumerator SpawnRoutine(bool spreadWork, System.Action<float> progress = null)
        {
            double frameStarted = Time.realtimeSinceStartupAsDouble;
            RefreshOpenPaths();
            spawnRandom = randomEachRun ? new System.Random() : new System.Random(seed);
            float allLanes = 0f;
            for (int i = 0; i < paths.Length; i++)
            {
                if (paths[i].IsConnector || paths[i].length <= 12f) continue;
                allLanes += paths[i].length;
            }
            RebuildSpawnLanes();
            bool limited = openPaths != null || meteorClosed != null;
            int count = limited && allLanes > 0f ? Mathf.RoundToInt(vehicleCount * spawnLength / allLanes) : vehicleCount;
            kindShareTotal = 0f;
            foreach (var kind in kinds) if (IsSpawnableKind(kind)) kindShareTotal += kind.share;
            if (spawnLanes.Count == 0 || kindShareTotal <= 0f) { spawnLanes.Clear(); yield break; }

            int attempts = 0;
            while (cars.Count < count && attempts++ < count * 40)
            {
                TrySpawn(-1, playerClearance);
                if (spreadWork && Time.realtimeSinceStartupAsDouble - frameStarted >= 0.003d)
                {
                    progress?.Invoke(Mathf.Max(cars.Count / (float)Mathf.Max(1, count), attempts / (float)Mathf.Max(1, count * 40)));
                    yield return null; frameStarted = Time.realtimeSinceStartupAsDouble;
                }
            }
            progress?.Invoke(1f);
        }

        // Meteor closure changes which lanes may receive cars without clearing the fleet already on the road.
        private void RebuildSpawnLanes()
        {
            spawnLanes.Clear();
            spawnLength = 0f;
            for (int i = 0; i < paths.Length; i++)
            {
                if (paths[i].IsConnector || paths[i].length <= 12f) continue;
                if (IsPathOpen(i)) { spawnLanes.Add(i); spawnLength += paths[i].length; }
            }
        }

        // One car on a random open lane spot, at least minimumSpacing from the cars on that lane (and from wrecks) and
        // clearance from the rider. kindIndex -1 picks a kind by share. The random draws keep their old order (lane,
        // kind, spot, colour, car seed), so a fixed seed still gives the same opening fleet.
        private bool TrySpawn(int kindIndex, float clearance)
        {
            if (spawnRandom == null || spawnLanes.Count == 0 || spawnLength <= 0f || kindShareTotal <= 0f) return false;
            var random = spawnRandom;
            float pick = (float)random.NextDouble() * spawnLength;
            int lane = spawnLanes[spawnLanes.Count - 1];
            foreach (int candidate in spawnLanes) { if (pick < paths[candidate].length) { lane = candidate; break; } pick -= paths[candidate].length; }
            // Older maps still list the prototype vehicles; filter them for
            // both the initial fleet and cars replacing wrecks.
            if (kindIndex < 0 || kindIndex >= kinds.Length || !IsSpawnableKind(kinds[kindIndex]))
                kindIndex = PickKind(random, kindShareTotal);
            if (kindIndex < 0) return false;
            var kind = kinds[kindIndex];
            float half = kind.prefab.Length * 0.5f;
            float distance = half + 2f + (float)random.NextDouble() * Mathf.Max(0f, paths[lane].length - kind.prefab.Length - 4f);
            foreach (var other in occupants[lane])
                if (Mathf.Abs(other.Distance - distance) < minimumSpacing + (other.Length + kind.prefab.Length) * 0.5f) return false;
            Sample(lane, distance, out var position, out _);
            if (session != null && session.Player != null
                && (position - session.Player.position).sqrMagnitude < clearance * clearance) return false;
            foreach (var wreck in wrecks)
                if (wreck != null && (wreck.transform.position - position).sqrMagnitude < minimumSpacing * minimumSpacing) return false;

            var car = Instantiate(kind.prefab, transform);
            car.name = kind.prefab.name + "_" + cars.Count;
            if (kind.colors != null && kind.colors.Length > 0) car.Paint(kind.colors[random.Next(kind.colors.Length)]);
            car.KindIndex = kindIndex;
            car.Initialize(this, lane, distance, random.Next());
            cars.Add(car);
            return true;
        }

        // A lane is open when its start, middle and end are; then branches that cannot reach a circulating route are
        // dropped, so cars never drive into a dead end at a closed border (html-tuning). Null without a zone map.
        private bool[] openPaths;
        // Paths closed by today's meteor strike (stage 4); null when no strike has happened today.
        private bool[] meteorClosed;
        // Closed paths from which an open path can still be reached, so permitted cars can finish leaving.
        private bool[] canEscapeClosure;

        private void RefreshOpenPaths()
        {
            if (session == null || session.ZoneMap == null) { openPaths = null; return; }
            var filter = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
            openPaths = new bool[paths.Length];
            for (int i = 0; i < paths.Length; i++)
            {
                var path = paths[i];
                if (path.points == null || path.points.Length < 2) continue;
                Sample(i, path.length * 0.5f, out var middle, out _);
                openPaths[i] = filter.PointOpen(path.points[0]) && filter.PointOpen(middle) && filter.PointOpen(path.points[path.points.Length - 1]);
            }
            bool changed;
            do
            {
                changed = false;
                for (int i = 0; i < paths.Length; i++)
                {
                    if (!openPaths[i]) continue;
                    bool exit = false;
                    foreach (int next in paths[i].next) if (IsPathOpen(next)) { exit = true; break; }
                    if (!exit) { openPaths[i] = false; changed = true; }
                }
            } while (changed);
        }

        public bool IsPathOpen(int path) => path >= 0 && path < paths.Length
            && (openPaths == null || openPaths[path]) && !IsPathClosed(path);

        // Stage 4 of the meteor strike (design doc 8.9): close the struck junction's connectors and the approach lanes
        // that end there, then back the closure up every path whose exits are all closed. Returns the number of closed
        // paths, or -1 when no traffic junction sits at centre.
        public int CloseAt(Vector3 centre)
        {
            var closure = PreviewMeteorClosure(centre);
            if (closure == null) return -1;
            meteorClosed = closure;
            return ApplyMeteorClosure();
        }

        // Compute the vehicle closure without changing live permissions; CloseAt applies it at impact.
        internal bool[] PreviewMeteorClosure(Vector3 centre)
        {
            int junction = -1;
            float closest = JunctionMatch * JunctionMatch;
            for (int i = 0; i < junctions.Length; i++)
            {
                float distance = (junctions[i].center - centre).sqrMagnitude;
                if (distance <= closest) { closest = distance; junction = i; }
            }
            if (junction < 0) return null;

            var closure = meteorClosed != null ? (bool[])meteorClosed.Clone() : new bool[paths.Length];
            for (int i = 0; i < paths.Length; i++)
            {
                if (paths[i].IsConnector)
                {
                    if (paths[i].junction == junction) closure[i] = true;
                    continue;
                }
                // A lane is an approach when its next path is a connector of this junction.
                foreach (int next in paths[i].next)
                {
                    if (next < 0 || next >= paths.Length || !paths[next].IsConnector || paths[next].junction != junction) continue;
                    closure[i] = true;
                    break;
                }
            }

            bool changed;
            do
            {
                changed = false;
                for (int i = 0; i < paths.Length; i++)
                {
                    if (closure[i]) continue;
                    bool exit = false;
                    foreach (int next in paths[i].next)
                        if (next >= 0 && next < paths.Length && !closure[next]) { exit = true; break; }
                    if (exit) continue;
                    closure[i] = true;
                    changed = true;
                }
            } while (changed);
            return closure;
        }

        private int ApplyMeteorClosure()
        {
            // A closed component with no open boundary would trap permitted cars forever. Mark the paths from which
            // an open path is still reachable; any other closed path is replaced at once (TrafficCar/NoExit).
            canEscapeClosure = new bool[paths.Length];
            for (int i = 0; i < paths.Length; i++)
                if (!meteorClosed[i] && (openPaths == null || openPaths[i])) canEscapeClosure[i] = true;
            bool changed;
            do
            {
                changed = false;
                for (int i = 0; i < paths.Length; i++)
                {
                    if (!meteorClosed[i] || canEscapeClosure[i]) continue;
                    foreach (int next in paths[i].next)
                        if (next >= 0 && next < paths.Length && canEscapeClosure[next])
                        { canEscapeClosure[i] = true; changed = true; break; }
                }
            } while (changed);

            RebuildSpawnLanes();

            int count = 0;
            foreach (bool closed in meteorClosed) if (closed) count++;
            return count;
        }

        // The next day (or a reload) reopens every path the meteor took.
        public void ClearMeteorClosure()
        {
            if (meteorClosed == null) return;
            meteorClosed = null;
            canEscapeClosure = null;
            RefreshOpenPaths();
            RebuildSpawnLanes();
        }

        private static bool IsSpawnableKind(VehicleKind kind)
            => kind.share > 0f && kind.prefab != null && kind.prefab.HasModelVariant;

        private int PickKind(System.Random random, float shareTotal)
        {
            float pick = (float)random.NextDouble() * shareTotal;
            int fallback = -1;
            for (int i = 0; i < kinds.Length; i++)
            {
                if (!IsSpawnableKind(kinds[i])) continue;
                if (pick < kinds[i].share) return i;
                pick -= kinds[i].share;
                fallback = i;
            }
            return fallback;
        }

        public void Sample(int path, float distance, out Vector3 position, out Vector3 forward)
            => SamplePath(paths[path], distance, out position, out forward);

        private static void SamplePath(TrafficPath p, float distance, out Vector3 position, out Vector3 forward)
        {
            var points = p.points;
            distance = Mathf.Clamp(distance, 0f, p.length);
            int i = Array.BinarySearch(p.cumulative, distance);
            if (i < 0) i = ~i - 1;
            i = Mathf.Clamp(i, 0, points.Length - 2);
            float span = p.cumulative[i + 1] - p.cumulative[i];
            position = Vector3.Lerp(points[i], points[i + 1], span > 0f ? (distance - p.cumulative[i]) / span : 0f);
            forward = points[i + 1] - points[i];
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
        }

        // allowClosed is set only while a car is already on a closed path: it then prefers an open exit, but may keep
        // crossing closed paths when every exit here is closed. Among closed exits, only ones that can still reach an
        // open path are selected; otherwise a car could enter a closed dead end it must be replaced out of.
        public int ChooseNext(int path, System.Random random, bool allowClosed = false)
        {
            var p = paths[path];
            if (p.next.Length == 0) return -1;
            bool anyOpen = false;
            for (int i = 0; i < p.next.Length; i++)
                if (IsPathOpen(p.next[i])) { anyOpen = true; break; }
            bool useClosed = allowClosed && !anyOpen;
            float safest = float.PositiveInfinity, highestRisk = 0f;
            foreach (int next in p.next)
            {
                if (!Selectable(next, useClosed)) continue;
                float risk = DisasterDanger.RouteCost(paths[next].points);
                safest = Mathf.Min(safest, risk);
                highestRisk = Mathf.Max(highestRisk, risk);
            }
            bool SafeExit(int next) => Selectable(next, useClosed) && DisasterDanger.RouteCost(paths[next].points) <= safest + 0.05f;
            if (highestRisk > 0f || DisasterDanger.RouteCost(p.points) > 0f)
            {
                int escape = -1;
                float quickest = float.PositiveInfinity;
                foreach (int next in p.next)
                {
                    if (!SafeExit(next)) continue;
                    float time = DisasterDanger.GroundTravelTime(paths[next].points) / Mathf.Max(1f, SpeedLimit(next));
                    if (time < quickest) { quickest = time; escape = next; }
                }
                return escape;
            }
            float total = 0f;
            for (int i = 0; i < p.next.Length; i++)
            {
                int next = p.next[i];
                if (SafeExit(next)) total += i < p.nextWeights.Length ? p.nextWeights[i] : 1f;
            }
            if (total <= 0f)
            {
                for (int i = 0; i < p.next.Length; i++)
                    if (SafeExit(p.next[i])) return p.next[i];
                return -1;
            }
            float pick = (float)random.NextDouble() * total;
            for (int i = 0; i < p.next.Length; i++)
            {
                if (!SafeExit(p.next[i])) continue;
                pick -= i < p.nextWeights.Length ? p.nextWeights[i] : 1f;
                if (pick <= 0f) return p.next[i];
            }
            for (int i = p.next.Length - 1; i >= 0; i--)
                if (SafeExit(p.next[i])) return p.next[i];
            return -1;
        }

        private bool Selectable(int next, bool useClosed)
            => useClosed ? IsPathClosed(next) && CanEscapeClosure(next) : IsPathOpen(next);

        public void Enter(TrafficCar car, int path) { if (path >= 0) occupants[path].Add(car); }
        public void Leave(TrafficCar car, int path) { if (path >= 0) occupants[path].Remove(car); }

        // Free space from the car's front bumper to the rear of the nearest car ahead along its planned paths. ignore is
        // the car being overtaken (beside, not ahead). A safe overtaker from the paired lane counts too, front to front,
        // so oncoming cars stop short of it.
        public float GapAhead(TrafficCar car, float lookAhead, TrafficCar ignore = null)
        {
            float best = lookAhead;
            float offset = 0f;
            int path = car.PathIndex;
            float from = car.Distance;
            for (int step = 0; step < 4 && path >= 0 && offset < lookAhead; step++)
            {
                foreach (var other in occupants[path])
                {
                    if (other == car || other == ignore) continue;
                    float ahead = offset + other.Distance - from;
                    if (ahead <= 0f) continue;
                    float gap = ahead - (other.Length + car.Length) * 0.5f;
                    if (gap < best) best = gap;
                }
                foreach (var other in crossed[path])
                {
                    if (other == car || other.PathIndex < 0) continue;
                    float ahead = offset + PairDistance(other.PathIndex, other.Distance) - from;
                    if (ahead <= 0f) continue;
                    float gap = ahead - (other.Length + car.Length) * 0.5f;
                    if (gap < best) best = gap;
                }
                foreach (var stop in signalStops)
                {
                    if (stop.path != path || stop.signal == null || !stop.signal.VehiclesMustStop) continue;
                    float gap = offset + stop.distance - from - car.Length * 0.5f;
                    // Vehicles whose front already passed the line must clear the crossing.
                    if (gap >= 0f) best = Mathf.Min(best, gap);
                }
                offset += paths[path].length - from;
                from = 0f;
                path = step == 0 ? car.NextIndex : (paths[path].next.Length == 1 ? paths[path].next[0] : -1);
            }
            return best;
        }

        // The whole car must fit beyond the junction, even when stopped at the next stop line, and behind the cars still
        // on its own connector (via), which get there first. A stop line needs only its boundary margin; an actual car
        // ahead needs the following gap.
        public bool HasEntryRoom(int lane, TrafficCar car, float followingGap, float entryClearance, int via = -1)
        {
            float half = car.Length * 0.5f;
            float stopCenter = paths[lane].length - half - TrafficCar.JunctionStopMargin;
            foreach (var other in occupants[lane])
                if (other != car)
                    stopCenter = Mathf.Min(stopCenter, other.Distance - other.Length * 0.5f - followingGap - half);

            // A leader's center may already be on the next connector while its rear is still in this lane.
            foreach (int next in paths[lane].next)
                foreach (var other in occupants[next])
                {
                    if (other == car) continue;
                    float rear = other.Distance - other.Length * 0.5f;
                    if (rear < 0f)
                        stopCenter = Mathf.Min(stopCenter, paths[lane].length + rear - followingGap - half);
                }
            if (via >= 0)
                foreach (var other in occupants[via])
                    if (other != car) stopCenter -= other.Length + followingGap;
            return stopCenter >= half + entryClearance;
        }

        // A junction lets several connectors in at once when their vehicles cannot touch (2026-12-05; before, one
        // connector at a time), first come first served: a car never goes ahead of an earlier waiting car whose
        // connector conflicts with its own, except as one of up to platoonFollowers cars in a row following through on
        // a connector already in use. Then the junction turns over to the waiting car.
        // An overtaker crossing on the oncoming connector also asks for that one, against its flow; it never cuts in.
        public bool TryEnterJunction(int junction, TrafficCar car, int connector, int against = -1)
        {
            if (conflictsBuiltFor != conflictMargin) BuildJunctionConflicts();
            var state = states[junction];
            Prune(state);
            if (state.occupants.Contains(car)) return true;
            if (!state.waiting.Contains(car)) state.waiting.Add(car);
            bool following = false;
            for (int i = 0; i < state.occupants.Count; i++)
            {
                int other = state.connectors[i];
                bool otherAgainst = state.against[i];
                if (other == connector && !otherAgainst) following = true;
                if (Clash(connector, false, other, otherAgainst) || Clash(against, true, other, otherAgainst)) return false;
            }
            bool cutsIn = false;
            foreach (var other in state.waiting)
            {
                if (other == car) break;
                if (Clashes(connector, against, other.NextIndex, other.JunctionAgainst)) { cutsIn = true; break; }
            }
            if (cutsIn)
            {
                if (against >= 0 || !following || platoonRun[connector] >= platoonFollowers) return false;
                platoonRun[connector]++;
            }
            else platoonRun[connector] = 0;
            state.waiting.Remove(car);
            Hold(state, car, connector, false);
            if (against >= 0) Hold(state, car, against, true);
            return true;
        }

        // Whether a car asking now for these holds would get them (an overtaker deciding to cross). Changes nothing.
        public bool CanEnterNow(int junction, int connector, int against)
        {
            if (conflictsBuiltFor != conflictMargin) BuildJunctionConflicts();
            var state = states[junction];
            Prune(state);
            for (int i = 0; i < state.occupants.Count; i++)
                if (Clash(connector, false, state.connectors[i], state.against[i]) || Clash(against, true, state.connectors[i], state.against[i])) return false;
            foreach (var other in state.waiting)
                if (Clashes(connector, against, other.NextIndex, other.JunctionAgainst)) return false;
            return true;
        }

        // Two holds clash when their connectors conflict, or on one connector when either runs against its flow.
        private bool Clash(int connector, bool againstFlow, int other, bool otherAgainstFlow)
        {
            if (connector < 0 || other < 0) return false;
            if (connector == other) return againstFlow || otherAgainstFlow;
            return Conflicts(connector, other);
        }

        private bool Clashes(int connector, int against, int other, int otherAgainst)
            => Clash(connector, false, other, false) || Clash(connector, false, otherAgainst, true)
            || Clash(against, true, other, false) || Clash(against, true, otherAgainst, true);

        private static void Hold(JunctionState state, TrafficCar car, int connector, bool againstFlow)
        {
            state.occupants.Add(car);
            state.connectors.Add(connector);
            state.against.Add(againstFlow);
        }

        private static void RemoveHold(JunctionState state, int index)
        {
            state.occupants.RemoveAt(index);
            state.connectors.RemoveAt(index);
            state.against.RemoveAt(index);
        }

        public void LeaveJunction(int junction, TrafficCar car)
        {
            if (junction < 0 || junction >= states.Length) return;
            Release(states[junction], car);
        }

        private static void Release(JunctionState state, TrafficCar car)
        {
            for (int i = state.occupants.Count - 1; i >= 0; i--)
                if (state.occupants[i] == car) RemoveHold(state, i);
            state.waiting.Remove(car);
        }

        private static void Prune(JunctionState state)
        {
            for (int i = state.occupants.Count - 1; i >= 0; i--)
                if (state.occupants[i] == null || !state.occupants[i].isActiveAndEnabled) RemoveHold(state, i);
            state.waiting.RemoveAll(c => c == null || !c.isActiveAndEnabled);
        }

        private void OnDrawGizmosSelected()
        {
            for (int i = 0; i < paths.Length; i++)
            {
                Gizmos.color = paths[i].IsConnector ? Color.yellow : Color.cyan;
                var points = paths[i].points;
                for (int k = 1; k < points.Length; k++) Gizmos.DrawLine(points[k - 1] + Vector3.up * 0.3f, points[k] + Vector3.up * 0.3f);
            }
            Gizmos.color = Color.magenta;
            foreach (var junction in junctions) Gizmos.DrawWireSphere(junction.center, 2f);
        }
    }
}
