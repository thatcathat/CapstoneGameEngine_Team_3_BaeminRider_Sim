using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // The day's layout (html-tuning HazardPlanner.Layout, rebuilt for the current wide map at run time): HTML combo
    // bundles first, then stand-alone hazards up to each type's count, split between main roads and alleys.
    // Places come from the baked candidates, but each one is checked against today's colliders before use, so a spot
    // swallowed by the enlarged buildings (c1438c5) is skipped. Bundles are measured from the planner's own road
    // splines: a straight line along the street (it may cross a crossroads, as the wide map's blocks are 30-60 m) that
    // stays on road surface all the way, so the next member lies where the rider is thrown along the street.
    public sealed partial class HazardPlanner
    {
        [Header("HTML 묶음 배치 (다시 배치 때 적용)")]
        [Tooltip("Lay out the HTML combo bundles before the stand-alone hazards.")]
        [SerializeField] private bool combosEnabled = true;
        [Tooltip("Multiplies every bundle count in the spawn settings.")]
        [SerializeField, Range(0f, 3f)] private float comboCountScale = 1f;
        [Tooltip("A bundle member takes the nearest free place of its type within this distance of its planned point.")]
        [SerializeField, Min(1f)] private float comboSearchRadius = 6f;
        [Tooltip("Manholes and hydrants are never laid closer together than this.")]
        [SerializeField, Min(0f)] private float objectMinimumSpacing = 5f;

        // HTML distances: members of one bundle 2.9 m apart, anything else 9 m; bundle centres 30 m (main) / 20 m (alley).
        private const float BundleInnerGap = 2.9f, LooseGap = 9f, MainBundleGap = 30f, AlleyBundleGap = 20f;
        private const float RoadSampleStep = 1f, JunctionMargin = 1f, RoadGridCell = 8f, PlaceGridCell = 8f, SpanStep = 2f;
        private const int BundleAttempts = 60;

        // One road's centre line sampled every metre: direction, and the samples where another road's carriageway joins.
        private sealed class RoadLine
        {
            public bool alley;
            public float halfWidth, length;
            public Vector3[] points, forward;
            public bool[] junction;
        }

        private readonly List<RoadLine> roadLines = new List<RoadLine>();
        private readonly Dictionary<Vector2Int, List<(int line, int sample)>> roadGrid = new Dictionary<Vector2Int, List<(int, int)>>();
        private float widestHalfWidth;
        private HazardZoneFilter openRoads;
        // Today's open candidates (alley flag re-measured where the bake did not), with a lazy "nothing solid here" check.
        private readonly List<HazardCandidate> places = new List<HazardCandidate>();
        private readonly List<sbyte> placeState = new List<sbyte>();
        private readonly Dictionary<string, List<int>> placesByKey = new Dictionary<string, List<int>>();
        private readonly Dictionary<(string key, int x, int z), List<int>> placeGrid = new Dictionary<(string, int, int), List<int>>();
        private readonly List<(HazardSpawnSettings.Kind kind, int place, int combo)> plan = new List<(HazardSpawnSettings.Kind, int, int)>();
        private readonly List<int> planned = new List<int>();
        private readonly List<Vector3> bundleCenters = new List<Vector3>();
        private readonly List<int> bundle = new List<int>();
        private readonly List<HazardSpawnSettings.Kind> bundleKinds = new List<HazardSpawnSettings.Kind>();
        private readonly Collider[] overlaps = new Collider[16];
        public int PlacedCombos { get; private set; }

        private static string PlaceKey(string type, bool alley) => type + (alley ? ":alley" : ":main");
        private static bool GroundObject(string type) => type == "manhole" || type == "hydrant";

        private HazardSpawnSettings.Kind KindFor(string type)
        {
            foreach (var kind in settings.Kinds)
                if (kind.type == type) return kind.prefab != null && kind.unlockDay <= day ? kind : null;
            return null;
        }

        private void PlaceDailyLayout(System.Random random)
        {
            openRoads = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
            if (roadLines.Count == 0) BuildRoadLines();
            PreparePlaces();
            plan.Clear(); planned.Clear(); bundleCenters.Clear(); PlacedCombos = 0;
            // Sky dancers first: each open zone gets its shop-front ones, and the rest keeps its spacing from them.
            PlaceSkyDancers(random);
            // Settings hold whole-map counts; with zones closed, the open part keeps the same hazards per metre.
            float mainOpen = 0f, mainTotal = 0f, alleyOpen = 0f, alleyTotal = 0f;
            foreach (var road in ground.Roads)
            {
                if (road == null) continue;
                var line = road.Container;
                if (road.Kind == RoadKind.Alley) openRoads.AddRoad(ref alleyOpen, ref alleyTotal, line.CalculateLength(), t => (Vector3)line.EvaluatePosition(t));
                else openRoads.AddRoad(ref mainOpen, ref mainTotal, line.CalculateLength(), t => (Vector3)line.EvaluatePosition(t));
            }
            float mainShare = mainTotal > 0f ? mainOpen / mainTotal : 1f, alleyShare = alleyTotal > 0f ? alleyOpen / alleyTotal : 1f;
            float allShare = mainTotal + alleyTotal > 0f ? (mainOpen + alleyOpen) / (mainTotal + alleyTotal) : 1f;
            if (combosEnabled)
                foreach (var template in settings.Combos)
                {
                    int want = Mathf.RoundToInt(template.count * comboCountScale * (template.alley ? alleyShare : mainShare));
                    for (int n = 0; n < want; n++) TryPlaceBundle(template, random);
                }
            // Stand-alone hazards fill each type's count on top of the bundles; scarce sidewalk types go first.
            for (int priority = 0; priority < 5; priority++)
                foreach (var kind in settings.Kinds)
                {
                    // Sky dancers stand in front of shops, laid first (PlaceSkyDancers).
                    if (kind.type == SkyDancerHazard.Type) continue;
                    if (kind.prefab == null || kind.unlockDay > day || PlacementPriority(kind) != priority) continue;
                    int total = kind.Count(day);
                    if (kind.alleyShare < 0f) { PlaceLoose(kind, null, HazardZoneFilter.ScaleCount(total, allShare), random); continue; }
                    int alley = Mathf.RoundToInt(total * kind.alleyShare);
                    PlaceLoose(kind, false, HazardZoneFilter.ScaleCount(total - alley, mainShare), random);
                    PlaceLoose(kind, true, HazardZoneFilter.ScaleCount(alley, alleyShare), random);
                }
            foreach (var item in plan) slots.Add(SpawnOne(item.kind, places[item.place], item.combo, slots.Count));
        }

        private static int PlacementPriority(HazardSpawnSettings.Kind kind)
            => kind.type == "celebrity" ? 0 : kind.type == "muscleman" ? 1 : kind.type == "pigeonflock" ? 2 : kind.role == HazardRole.Object ? 3 : 4;

        private void PlaceLoose(HazardSpawnSettings.Kind kind, bool? alley, int want, System.Random random)
        {
            if (want <= 0) return;
            var order = new List<int>();
            if (alley != true && placesByKey.TryGetValue(PlaceKey(kind.type, false), out var main)) order.AddRange(main);
            if (alley != false && placesByKey.TryGetValue(PlaceKey(kind.type, true), out var narrow)) order.AddRange(narrow);
            for (int i = order.Count - 1; i > 0; i--) { int j = random.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            int count = 0;
            foreach (int index in order)
            {
                if (count >= want) break;
                if (!Usable(index) || !LayoutRoom(index, null)) continue;
                plan.Add((kind, index, -1));
                planned.Add(index);
                count++;
            }
            if (count < want) Debug.LogWarning($"Hazards: placed {count} of {want} stand-alone {kind.type}{(alley == null ? "" : alley.Value ? " (alley)" : " (main)")}.", this);
        }

        // One bundle around a random point of a road of the template's kind, facing a random way along it, on a random side.
        // The whole span must run along the street on road surface; members stand by the same street, not in a junction.
        private void TryPlaceBundle(HazardSpawnSettings.ComboTemplate template, System.Random random)
        {
            float first = 0f, last = 0f, roads = 0f;
            foreach (var member in template.members) { first = Mathf.Min(first, member.along); last = Mathf.Max(last, member.along); }
            foreach (var line in roadLines) if (line.alley == template.alley) roads += line.length;
            if (roads <= 0f) return;
            float gap = template.alley ? AlleyBundleGap : MainBundleGap;
            for (int attempt = 0; attempt < BundleAttempts; attempt++)
            {
                float pick = (float)random.NextDouble() * roads;
                RoadLine road = null;
                foreach (var line in roadLines)
                {
                    if (line.alley != template.alley) continue;
                    road = line;
                    if ((pick -= line.length) <= 0f) break;
                }
                int sample = random.Next(road.points.Length);
                if (road.junction[sample]) continue;
                var center = road.points[sample];
                var direction = road.forward[sample] * (random.Next(2) == 0 ? 1f : -1f);
                var right = Vector3.Cross(Vector3.up, direction);
                float side = random.Next(2) == 0 ? 1f : -1f;
                if (!openRoads.PointOpen(center) || bundleCenters.Exists(p => Vector3.ProjectOnPlane(p - center, Vector3.up).sqrMagnitude < gap * gap)) continue;
                bool straight = true;
                for (float t = first; t <= last + 0.01f && straight; t += SpanStep) straight = AlongStreet(center + direction * t, direction);
                if (!straight) continue;
                bundle.Clear(); bundleKinds.Clear();
                bool failed = false;
                foreach (var member in template.members)
                {
                    string type = member.type == "B" ? (template.alley ? "manhole" : "hydrant") : member.type;
                    var kind = KindFor(type);
                    // A type not unlocked yet is simply absent today, as in the HTML day filter.
                    if (kind == null) continue;
                    float lateral = member.lateralFraction >= 0f ? road.halfWidth * member.lateralFraction : Mathf.Max(0.4f, road.halfWidth - 1.2f);
                    int found = NearestPlace(PlaceKey(type, template.alley), center + direction * member.along + right * (side * member.side * lateral), direction);
                    if (found >= 0) { bundle.Add(found); bundleKinds.Add(kind); continue; }
                    if (member.optional || member.type == "B") continue;
                    failed = true;
                    break;
                }
                if (failed || bundle.Count < 2) continue;
                int combo = PlacedCombos++;
                for (int i = 0; i < bundle.Count; i++) { plan.Add((bundleKinds[i], bundle[i], combo)); planned.Add(bundle[i]); }
                bundleCenters.Add(center);
                return;
            }
        }

        // On the carriageway of a road running this way, or inside a junction (a crossroads the street goes through).
        private bool AlongStreet(Vector3 point, Vector3 direction)
        {
            int cx = Mathf.FloorToInt(point.x / RoadGridCell), cz = Mathf.FloorToInt(point.z / RoadGridCell);
            for (int x = cx - 1; x <= cx + 1; x++)
                for (int z = cz - 1; z <= cz + 1; z++)
                {
                    if (!roadGrid.TryGetValue(new Vector2Int(x, z), out var cell)) continue;
                    foreach (var (line, sample) in cell)
                    {
                        var road = roadLines[line];
                        float reach = road.halfWidth + 0.5f;
                        if (Vector3.ProjectOnPlane(road.points[sample] - point, Vector3.up).sqrMagnitude > reach * reach) continue;
                        if (road.junction[sample] || Mathf.Abs(Vector3.Dot(road.forward[sample], direction)) >= 0.95f) return true;
                    }
                }
            return false;
        }

        // The nearest road centre to a member runs the bundle's way and is not a junction.
        private bool BesideStreet(Vector3 point, Vector3 direction)
        {
            float best = float.PositiveInfinity;
            bool beside = false;
            int cx = Mathf.FloorToInt(point.x / RoadGridCell), cz = Mathf.FloorToInt(point.z / RoadGridCell);
            for (int x = cx - 1; x <= cx + 1; x++)
                for (int z = cz - 1; z <= cz + 1; z++)
                {
                    if (!roadGrid.TryGetValue(new Vector2Int(x, z), out var cell)) continue;
                    foreach (var (line, sample) in cell)
                    {
                        var road = roadLines[line];
                        float distance = Vector3.ProjectOnPlane(road.points[sample] - point, Vector3.up).sqrMagnitude;
                        if (distance >= best) continue;
                        best = distance;
                        beside = !road.junction[sample] && Mathf.Abs(Vector3.Dot(road.forward[sample], direction)) >= 0.9f;
                    }
                }
            return beside;
        }

        private int NearestPlace(string key, Vector3 target, Vector3 direction)
        {
            int best = -1;
            float bestDistance = comboSearchRadius * comboSearchRadius;
            int cx = Mathf.FloorToInt(target.x / PlaceGridCell), cz = Mathf.FloorToInt(target.z / PlaceGridCell);
            for (int x = cx - 1; x <= cx + 1; x++)
                for (int z = cz - 1; z <= cz + 1; z++)
                {
                    if (!placeGrid.TryGetValue((key, x, z), out var cell)) continue;
                    foreach (int index in cell)
                    {
                        float distance = Vector3.ProjectOnPlane(places[index].position - target, Vector3.up).sqrMagnitude;
                        if (distance >= bestDistance || !Usable(index) || !LayoutRoom(index, bundle) || !BesideStreet(places[index].position, direction)) continue;
                        best = index;
                        bestDistance = distance;
                    }
                }
            return best;
        }

        // HTML spacing, as html-tuning applied it: manholes and hydrants keep their own distance; members of one bundle
        // and different trigger types may stand close (the call draw keeps the awake ones 9 m apart); the rest 9 m.
        private bool LayoutRoom(int index, List<int> sameBundle)
        {
            var c = places[index];
            foreach (int other in planned) if (other == index || TooClose(c, places[other], false)) return false;
            if (sameBundle != null) foreach (int other in sameBundle) if (other == index || TooClose(c, places[other], true)) return false;
            return true;
        }

        private bool TooClose(HazardCandidate a, HazardCandidate b, bool sameBundle)
        {
            float rule = a.type == b.type ? settings.SameTypeSpacing : settings.Spacing;
            bool aObject = GroundObject(a.type), bObject = GroundObject(b.type);
            float gap = aObject && bObject ? Mathf.Max(objectMinimumSpacing, rule > LooseGap ? rule : 0f)
                : sameBundle ? BundleInnerGap
                : !aObject && !bObject && a.type != b.type ? BundleInnerGap
                : Mathf.Max(LooseGap, rule);
            return Vector3.ProjectOnPlane(a.position - b.position, Vector3.up).sqrMagnitude < gap * gap;
        }

        // Nothing solid where the hazard stands today (buildings were enlarged after the candidates were baked), and the
        // type's own placement rule. Checked once per place, only when a place is considered.
        private bool Usable(int index)
        {
            if (placeState[index] != 0) return placeState[index] > 0;
            var c = places[index];
            bool clear = c.type != "duck" || CrossingFlockHazard.CanPlace(ground, c);
            if (clear)
            {
                float radius = c.type == "muscleman" ? 0.75f : c.type == "celebrity" ? 0.6f : 0.35f;
                int count = Physics.OverlapCapsuleNonAlloc(c.position + Vector3.up * (radius + 0.25f), c.position + Vector3.up * 1.8f,
                    radius, overlaps, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
                if (count == overlaps.Length) clear = false;
                for (int i = 0; i < count && clear; i++)
                    if (overlaps[i].attachedRigidbody == null && !overlaps[i].transform.IsChildOf(transform)) clear = false;
            }
            placeState[index] = (sbyte)(clear ? 1 : -1);
            return clear;
        }

        // Open places of every type a team hazard or a pool event of today stands on.
        private void PreparePlaces()
        {
            places.Clear(); placeState.Clear(); placesByKey.Clear(); placeGrid.Clear();
            PrepareVarietyTypes();
            Physics.SyncTransforms();
            bool bakedAlleyMonkeys = false;
            foreach (var c in candidates.Candidates) if (c.type == "monkey" && c.alley) { bakedAlleyMonkeys = true; break; }
            var monkey = KindFor("monkey");
            foreach (var source in candidates.Candidates)
            {
                var c = source;
                bool pool = IsVarietyPlaceType(c.type);
                if (KindFor(c.type) == null && !pool || !CandidateOpen(c)) continue;
                // The bake marked every sidewalk place as main road; the nearest road decides.
                if (c.type == "muscleman" || c.type == "celebrity") c.alley = NearestRoadIsAlley(c.position, c.alley);
                int index = AddPlace(c);
                if (pool) AddVarietyPlace(c.type, index);
                // [가정] Monkeys stand in for the HTML dog. The wide map baked them on main-road kerbs only, so alley
                // bundles borrow the boxer cat's alley-edge places.
                if (c.type == "boxercat" && c.alley && monkey != null && !bakedAlleyMonkeys) { c.type = "monkey"; AddPlace(c); }
            }
        }

        private int AddPlace(HazardCandidate c)
        {
            int index = places.Count;
            places.Add(c);
            placeState.Add(0);
            string key = PlaceKey(c.type, c.alley);
            if (!placesByKey.TryGetValue(key, out var list)) placesByKey[key] = list = new List<int>();
            list.Add(index);
            var cell = (key, Mathf.FloorToInt(c.position.x / PlaceGridCell), Mathf.FloorToInt(c.position.z / PlaceGridCell));
            if (!placeGrid.TryGetValue(cell, out var members)) placeGrid[cell] = members = new List<int>();
            members.Add(index);
            return index;
        }

        // Nothing goes into a closed zone or against its wall; a pigeon thief also needs room to flee before the wall.
        private bool CandidateOpen(HazardCandidate candidate)
            => openRoads.PointOpen(candidate.position) && (candidate.type != "theft"
                || PigeonSnatchHazard.OpenEscapePoints(candidate, openRoads, PigeonSnatchHazard.MinimumEscapePoints) >= PigeonSnatchHazard.MinimumEscapePoints);

        private bool NearestRoadIsAlley(Vector3 point, bool fallback)
        {
            float best = float.PositiveInfinity;
            bool alley = fallback;
            int cx = Mathf.FloorToInt(point.x / RoadGridCell), cz = Mathf.FloorToInt(point.z / RoadGridCell);
            for (int x = cx - 1; x <= cx + 1; x++)
                for (int z = cz - 1; z <= cz + 1; z++)
                {
                    if (!roadGrid.TryGetValue(new Vector2Int(x, z), out var cell)) continue;
                    foreach (var (line, sample) in cell)
                    {
                        var road = roadLines[line];
                        float edge = Vector3.ProjectOnPlane(road.points[sample] - point, Vector3.up).magnitude - road.halfWidth;
                        if (edge < best) { best = edge; alley = road.alley; }
                    }
                }
            return alley;
        }

        // Every road of the planner's network as a polyline, and where another road's carriageway reaches it.
        private void BuildRoadLines()
        {
            roadLines.Clear(); roadGrid.Clear(); widestHalfWidth = 0f;
            foreach (var road in ground.Roads)
            {
                if (road == null || road.Container == null || road.Container.Spline == null || road.Container.Spline.Count < 2) continue;
                var container = road.Container;
                int count = Mathf.Max(2, Mathf.CeilToInt(container.CalculateLength() / RoadSampleStep) + 1);
                var line = new RoadLine { alley = road.Kind == RoadKind.Alley, halfWidth = road.HalfWidth,
                    points = new Vector3[count], forward = new Vector3[count], junction = new bool[count] };
                for (int i = 0; i < count; i++) line.points[i] = (Vector3)container.EvaluatePosition(i / (float)(count - 1));
                for (int i = 0; i < count; i++)
                {
                    line.forward[i] = Vector3.ProjectOnPlane(line.points[Mathf.Min(i + 1, count - 1)] - line.points[Mathf.Max(i - 1, 0)], Vector3.up).normalized;
                    if (i > 0) line.length += Vector3.ProjectOnPlane(line.points[i] - line.points[i - 1], Vector3.up).magnitude;
                }
                widestHalfWidth = Mathf.Max(widestHalfWidth, line.halfWidth);
                int index = roadLines.Count;
                roadLines.Add(line);
                for (int i = 0; i < count; i++)
                {
                    var key = new Vector2Int(Mathf.FloorToInt(line.points[i].x / RoadGridCell), Mathf.FloorToInt(line.points[i].z / RoadGridCell));
                    if (!roadGrid.TryGetValue(key, out var cell)) roadGrid[key] = cell = new List<(int, int)>();
                    cell.Add((index, i));
                }
            }
            float reach = widestHalfWidth + JunctionMargin;
            int cells = Mathf.CeilToInt(reach / RoadGridCell);
            for (int a = 0; a < roadLines.Count; a++)
            {
                var line = roadLines[a];
                for (int i = 0; i < line.points.Length; i++)
                {
                    var p = line.points[i];
                    int cx = Mathf.FloorToInt(p.x / RoadGridCell), cz = Mathf.FloorToInt(p.z / RoadGridCell);
                    for (int x = cx - cells; x <= cx + cells && !line.junction[i]; x++)
                        for (int z = cz - cells; z <= cz + cells && !line.junction[i]; z++)
                        {
                            if (!roadGrid.TryGetValue(new Vector2Int(x, z), out var cell)) continue;
                            foreach (var (other, sample) in cell)
                            {
                                if (other == a) continue;
                                // Crossing, or ending at either road's kerb (a side road joining from either side).
                                float limit = Mathf.Max(line.halfWidth, roadLines[other].halfWidth) + JunctionMargin;
                                if (Vector3.ProjectOnPlane(roadLines[other].points[sample] - p, Vector3.up).sqrMagnitude >= limit * limit) continue;
                                line.junction[i] = true;
                                break;
                            }
                        }
                }
            }
        }
    }
}
