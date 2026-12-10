using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Every placed hazard is active without a call; only theft needs food.
    public sealed class HazardPlanner : MonoBehaviour
    {
        private const float DevelopmentTargetDistance = 5f;
        [SerializeField] private DeliverySession session;
        [SerializeField] private RiderMotor rider;
        [SerializeField] private RoadNetwork ground;
        [SerializeField] private HazardSpawnSettings settings;
        [SerializeField] private HazardCandidates candidates;
        [Tooltip("Off: always use the seed below, to reproduce a layout.")]
        [SerializeField] private bool randomEachRun = true;
        [SerializeField] private int seed = 11;
        private readonly List<HazardSlot> slots = new List<HazardSlot>();
        private int day = 1;
        [SerializeField, Min(1f)] private float replacementDistance = 30f;
        private float nextReplacementAt;
        private readonly System.Random replacementRandom = new System.Random();
        private readonly List<int> replacementCandidates = new List<int>();
        private readonly List<(Vector3 position, string type)> replacementOccupied = new List<(Vector3, string)>();

        private void LateUpdate()
        {
            if (session == null || session.IsPaused || session.IsSettled) return;
            // End-of-frame teardown lets the hazard finish its own recovery/throw callbacks first.
            for (int index = slots.Count - 1; index >= 0; index--)
            {
                var slot = slots[index];
                if (slot == null || !slot.Consumed) continue;
                if (slot.IsDevelopmentSpawn) RemoveDevelopmentSpawn(slot);
                else if (slot.gameObject.activeSelf) slot.gameObject.SetActive(false);
            }
            if (Time.time < nextReplacementAt || candidates == null || settings == null) return;
            nextReplacementAt = Time.time + 1f;
            var open = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
            float clearance = replacementDistance * replacementDistance;
            for (int index = 0; index < slots.Count; index++)
            {
                var old = slots[index];
                if (old == null || !old.Consumed || Flat(session.Player.position - old.SpawnPosition).sqrMagnitude < clearance) continue;
                HazardSpawnSettings.Kind kind = null;
                foreach (var option in settings.Kinds)
                    if (option.type == old.Type && option.prefab != null && option.unlockDay <= day)
                    {
                        kind = option;
                        break;
                    }
                if (kind == null) continue;
                replacementOccupied.Clear();
                foreach (var other in slots)
                    if (other != null && other != old && !other.Consumed && !other.IsDevelopmentSpawn)
                        replacementOccupied.Add((other.SpawnPosition, other.Type));
                replacementCandidates.Clear();
                for (int i = 0; i < candidates.Candidates.Count; i++)
                {
                    var spot = candidates.Candidates[i];
                    if (spot.type != kind.type || Flat(spot.position - session.Player.position).sqrMagnitude < clearance
                        || Flat(spot.position - old.SpawnPosition).sqrMagnitude < Mathf.Max(1f, settings.SameTypeSpacing * settings.SameTypeSpacing)
                        || !CandidateOpen(spot, open) || !HasRoom(replacementOccupied, spot.position, spot.type)) continue;
                    if (spot.type == "duck" && !CrossingFlockHazard.CanPlace(ground, spot)) continue;
                    if (spot.type == CreeperHazard.Type && !CreeperHazard.CanPlace(ground, spot.position)) continue;
                    replacementCandidates.Add(i);
                }
                if (replacementCandidates.Count == 0) continue; // Retry later without relaxing placement rules.
                int first = replacementRandom.Next(replacementCandidates.Count);
                var chosen = candidates.Candidates[replacementCandidates[first]];
                var crowd = kind.prefab.GetComponent<CelebrityCrowdHazard>();
                if (crowd != null)
                {
                    for (int j = 0; j < replacementCandidates.Count; j++)
                    {
                        var spot = candidates.Candidates[replacementCandidates[(first + j) % replacementCandidates.Count]];
                        if (!crowd.HasBuildingExit(ground, spot.position)) continue;
                        chosen = spot;
                        break;
                    }
                }
                var staging = new GameObject("HazardReplacementStaging"); staging.SetActive(false);
                try { SpawnOne(kind, chosen, staging.transform); }
                finally { Destroy(staging); }
                slots[index] = slots[slots.Count - 1];
                slots.RemoveAt(slots.Count - 1);
                Destroy(old.gameObject);
                break; // Bound instantiation work to one replacement per second.
            }
        }
        public int LiveTriggers
        {
            get
            {
                int count = 0;
                foreach (var slot in slots) if (slot != null && slot.Role == HazardRole.Trigger && slot.gameObject.activeSelf) count++;
                return count;
            }
        }
        public IReadOnlyList<HazardSlot> Slots => slots;
        public HazardSpawnSettings Settings => settings;
        public bool SpawnForDevelopment(string type, out string message)
        {
            message = "현재 상태에서는 테스트 사건을 실행할 수 없습니다.";
            if (!Debug.isDebugBuild || SceneController.IsLoading || session == null || rider == null ||
                !session.CanMove || session.IsDayClosed || rider.IsCarried) return false;
            if (settings == null || candidates == null || ground == null)
            {
                message = "사건 배치 설정 또는 후보지가 연결되어 있지 않습니다.";
                return false;
            }

            HazardSpawnSettings.Kind kind = null;
            foreach (var option in settings.Kinds)
                if (option.type == type && option.prefab != null) { kind = option; break; }
            if (kind == null) { message = "이 사건의 프리팹이 연결되어 있지 않습니다."; return false; }

            var target = rider.transform.position + Flat(rider.transform.forward).normalized * DevelopmentTargetDistance;
            var open = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
            float nearest = float.PositiveInfinity, fallbackDistance = float.PositiveInfinity;
            HazardCandidate chosen = default, fallback = default;
            var crowd = kind.prefab.GetComponent<CelebrityCrowdHazard>();
            foreach (var candidate in candidates.Candidates)
            {
                if (candidate.type != type) continue;
                float distance = Flat(candidate.position - target).sqrMagnitude;
                if (distance >= nearest || !CandidateOpen(candidate, open)) continue;
                if (type == "duck" && !CrossingFlockHazard.CanPlace(ground, candidate)) continue;
                if (candidate.type == CreeperHazard.Type && !CreeperHazard.CanPlace(ground, candidate.position)) continue;
                if (crowd != null && !crowd.HasBuildingExit(ground, candidate.position))
                {
                    if (distance < fallbackDistance) { fallback = candidate; fallbackDistance = distance; }
                    continue;
                }
                nearest = distance;
                chosen = candidate;
            }
            if (float.IsPositiveInfinity(nearest) && !float.IsPositiveInfinity(fallbackDistance))
            {
                chosen = fallback;
                nearest = fallbackDistance;
            }
            if (float.IsPositiveInfinity(nearest))
            {
                message = "열린 구역에 이 사건을 설치할 수 있는 후보지가 없습니다.";
                return false;
            }

            HazardSlot previous = null;
            foreach (var slot in slots)
            {
                if (slot == null || slot.Type != type) continue;
                if (type == UfoHazard.Type && slot.TryGetComponent<UfoHazard>(out var ufo) && ufo.IsActive)
                { message = "UFO가 이미 활동 중입니다."; return false; }
                if (slot.IsDevelopmentSpawn) previous = slot;
            }

            // Use the same initialization as daily placements without checking hazard spacing or the unlock day.
            var staging = new GameObject("HazardDevelopmentStaging");
            staging.SetActive(false);
            try
            {
                var slot = SpawnOne(kind, chosen, staging.transform, developmentSpawn: true);
                if (type == UfoHazard.Type && (!slot.TryGetComponent<UfoHazard>(out var ufo) || !ufo.SummonForDevelopment()))
                {
                    RemoveDevelopmentSpawn(slot);
                    message = "현재 UFO 수색을 시작할 수 없습니다.";
                    return false;
                }
                if (previous != null) RemoveDevelopmentSpawn(previous);
                message = type == "theft" && session.Stage != DeliveryStage.Carrying
                    ? "비둘기 도둑을 배치했습니다. 음식 수령 후 탈취가 발동합니다."
                    : $"테스트 사건을 활성화했습니다. 정면 5m 지점에서 {Mathf.Sqrt(nearest):0.0}m 떨어진 후보지입니다.";
                return true;
            }
            finally { Destroy(staging); }
        }

        private void RemoveDevelopmentSpawn(HazardSlot slot)
        {
            slots.Remove(slot);
            slot.gameObject.SetActive(false);
            Destroy(slot.gameObject);
        }
        // Raised for each new hazard before it is placed and woken, so developer tools can apply tuned values first.
        public event System.Action<GameObject, string> HazardSpawned;

        private void Start()
        {
            if (SceneController.IsLoading) return;
            day = session.Progress != null ? session.Progress.Day : 1;
            Spawn();
            OnSessionChanged();
        }
        public System.Collections.IEnumerator PrepareForScene(System.Action<float> progress = null)
        {
            day = session.Progress != null ? session.Progress.Day : 1;
            yield return SpawnRoutine(true, progress);
            OnSessionChanged();
        }

        // Reserve the flock's and wet mud's main-road candidates before the other objects and triggers.
        // All passes use the same spacing rules; a later type cannot consume a reserved flock location.
        private void Spawn()
        {
            var work = SpawnRoutine(false);
            try { while (work.MoveNext()) { } }
            finally { (work as System.IDisposable)?.Dispose(); }
        }
        private System.Collections.IEnumerator SpawnRoutine(bool spreadWork, System.Action<float> progress = null)
        {
            if (settings == null || candidates == null || ground == null)
                throw new System.InvalidOperationException("Hazard planner needs spawn settings, candidates and the road network.");
            double frameStarted = Time.realtimeSinceStartupAsDouble;
            int completedKinds = 0, totalKinds = 1; // Final pass belongs to the sky dancers.
            foreach (var k in settings.Kinds)
                if (k.type != SkyDancerHazard.Type && k.prefab != null && k.unlockDay <= day) totalKinds++;
            var random = randomEachRun ? new System.Random() : new System.Random(seed);
            var placed = new List<(Vector3 position, string type)>();
            var shuffled = new List<int>();
            // Prefabs are instantiated under an inactive parent so they can be fitted before they wake.
            var staging = new GameObject("HazardStaging");
            staging.SetActive(false);
            try
            {
                // Settings hold whole-map counts; with zones closed, the open part of the map keeps the same hazards per metre.
                var openRoads = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
                float openShare = openRoads.OpenRoadShare(ground.Roads);
                for (int priority = 0; priority < 3; priority++)
                    foreach (var kind in settings.Kinds)
                    {
                        int placementPriority = kind.type is "pigeonflock" or WetMudHazard.Type ? 0 : kind.role == HazardRole.Object ? 1 : 2;
                        // Sky dancers are placed per shop after everything else (PlaceSkyDancers).
                        if (kind.type == SkyDancerHazard.Type) continue;
                        if (placementPriority != priority || kind.prefab == null || kind.unlockDay > day) continue;
                        int want = HazardZoneFilter.ScaleCount(kind.Count(day), openShare), count = 0;
                        shuffled.Clear();
                        for (int i = 0; i < candidates.Candidates.Count; i++)
                        {
                            if (spreadWork && Time.realtimeSinceStartupAsDouble - frameStarted >= 0.003d)
                            {
                                progress?.Invoke((completedKinds + 0.4f * i / Mathf.Max(1, candidates.Candidates.Count)) / totalKinds);
                                yield return null; frameStarted = Time.realtimeSinceStartupAsDouble;
                            }
                            if (candidates.Candidates[i].type == kind.type && CandidateOpen(candidates.Candidates[i], openRoads)) shuffled.Add(i);
                        }
                        for (int i = shuffled.Count - 1; i > 0; i--) { int j = random.Next(i + 1); (shuffled[i], shuffled[j]) = (shuffled[j], shuffled[i]); }
                        int inspected = 0;
                        var crowd = kind.prefab.GetComponent<CelebrityCrowdHazard>();
                        var crowdFallbacks = crowd != null ? new List<HazardCandidate>() : null;
                        var crowdOneSided = crowd != null ? new List<HazardCandidate>() : null;
                        foreach (int index in shuffled)
                        {
                            inspected++;
                            if (spreadWork && Time.realtimeSinceStartupAsDouble - frameStarted >= 0.003d)
                            {
                                float portion = Mathf.Max(count / (float)Mathf.Max(1, want), inspected / (float)Mathf.Max(1, shuffled.Count));
                                progress?.Invoke((completedKinds + 0.4f + 0.6f * portion) / totalKinds);
                                yield return null; frameStarted = Time.realtimeSinceStartupAsDouble;
                            }
                            if (count >= want) break;
                            var spot = candidates.Candidates[index];
                            if (!HasRoom(placed, spot.position, kind.type)) continue;
                            if (kind.type == "duck" && !CrossingFlockHazard.CanPlace(ground, spot)) continue;
                            if (spot.type == CreeperHazard.Type && !CreeperHazard.CanPlace(ground, spot.position)) continue;
                            if (crowd != null)
                            {
                                int coverage = crowd.BuildingApproachCoverage(ground, spot.position);
                                if (coverage == 0) { crowdFallbacks.Add(spot); continue; }
                                if (coverage == 1)
                                {
                                    crowdOneSided.Add(spot);
                                    // Keep the shuffled choice fair and don't scan the whole map in search of a perfect site.
                                    if (crowdOneSided.Count >= Mathf.Max(6, want * 3)) break;
                                    continue;
                                }
                            }
                            SpawnOne(kind, spot, staging.transform);
                            placed.Add((spot.position, kind.type));
                            count++;
                        }
                        // Preserve narrower but usable building approaches before the no-wave fallback.
                        if (crowdOneSided != null) crowdOneSided.AddRange(crowdFallbacks);
                        // Maps without suitable buildings can still show and announce the celebrity.
                        if (crowdOneSided != null)
                            foreach (var spot in crowdOneSided)
                            {
                                if (count >= want) break;
                                if (!HasRoom(placed, spot.position, kind.type)) continue;
                                SpawnOne(kind, spot, staging.transform);
                                placed.Add((spot.position, kind.type));
                                count++;
                            }
                        if (count < want) Debug.LogWarning($"Hazards: placed {count} of {want} {kind.type} (not enough spaced candidates).", this);
                        progress?.Invoke(++completedKinds / (float)totalKinds);
                    }
                var dancers = PlaceSkyDancers(random, placed, staging.transform, openRoads, spreadWork);
                try { while (dancers.MoveNext()) yield return dancers.Current; }
                finally { (dancers as System.IDisposable)?.Dispose(); }
                progress?.Invoke(1f);
            }
            finally { if (staging != null) Destroy(staging); }
        }

        // Sky dancers stand in front of shops, outside the usual shop keep-out (user choice 2026-12-05): in every open
        // zone a random shop (skyDancerShopsPerZone of them) gets one, or with skyDancerPairChance two at least
        // skyDancerPairGap apart. They come last, so every other hazard is placed exactly as before, and they keep the
        // usual spacing from those; the same-type spacing does not apply to them. A shop's candidates are the ones
        // nearest its pickup point (the installer bakes them 4 to 7 m out, clear of its pickup range).
        private System.Collections.IEnumerator PlaceSkyDancers(System.Random random, List<(Vector3 position, string type)> placed,
            Transform staging, HazardZoneFilter openRoads, bool spreadWork)
        {
            HazardSpawnSettings.Kind kind = null;
            foreach (var k in settings.Kinds) if (k.type == SkyDancerHazard.Type) { kind = k; break; }
            var shops = session.ShopPoints;
            if (kind == null || kind.prefab == null || kind.unlockDay > day || settings.SkyDancerShopsPerZone <= 0 || shops == null || shops.Count == 0) yield break;
            double frameStarted = Time.realtimeSinceStartupAsDouble;
            var byShop = new List<int>[shops.Count];
            for (int i = 0; i < candidates.Candidates.Count; i++)
            {
                if (spreadWork && Time.realtimeSinceStartupAsDouble - frameStarted >= 0.003d)
                { yield return null; frameStarted = Time.realtimeSinceStartupAsDouble; }
                var candidate = candidates.Candidates[i];
                if (candidate.type != SkyDancerHazard.Type || !CandidateOpen(candidate, openRoads)) continue;
                int nearest = -1;
                float best = float.PositiveInfinity;
                for (int s = 0; s < shops.Count; s++)
                {
                    if (shops[s] == null) continue;
                    var offset = shops[s].position - candidate.position;
                    float squared = offset.x * offset.x + offset.z * offset.z;
                    if (squared < best) { best = squared; nearest = s; }
                }
                if (nearest < 0) continue;
                (byShop[nearest] ??= new List<int>()).Add(i);
            }
            // Shops grouped by their zone, in shop order, closed zones left out.
            var table = session.RouteTable;
            var zones = new List<(string zone, List<int> shops)>();
            for (int s = 0; s < shops.Count; s++)
            {
                if (byShop[s] == null) continue;
                string zone = table != null && table.IsValid && s < table.ShopCount ? table.ShopZone(s) : "";
                if (!session.IsZoneOpen(zone)) continue;
                int at = zones.FindIndex(z => z.zone == zone);
                if (at < 0) { zones.Add((zone, new List<int>())); at = zones.Count - 1; }
                zones[at].shops.Add(s);
            }
            foreach (var (zone, zoneShops) in zones)
            {
                Shuffle(zoneShops, random);
                int chosen = 0;
                foreach (int shop in zoneShops)
                {
                    if (chosen >= settings.SkyDancerShopsPerZone) break;
                    var spots = byShop[shop];
                    Shuffle(spots, random);
                    int first = spots.FindIndex(i => SkyDancerRoom(placed, candidates.Candidates[i].position));
                    if (first < 0) continue;
                    var a = candidates.Candidates[spots[first]];
                    SpawnOne(kind, a, staging);
                    placed.Add((a.position, kind.type));
                    chosen++;
                    if (random.NextDouble() >= settings.SkyDancerPairChance) continue;
                    float gap = settings.SkyDancerPairGap;
                    int second = spots.FindIndex(i => i != spots[first]
                        && Flat(candidates.Candidates[i].position - a.position).sqrMagnitude >= gap * gap
                        && SkyDancerRoom(placed, candidates.Candidates[i].position));
                    if (second < 0) continue;
                    var b = candidates.Candidates[spots[second]];
                    SpawnOne(kind, b, staging);
                    placed.Add((b.position, kind.type));
                }
                if (chosen == 0) Debug.LogWarning($"Hazards: no sky dancer placed in zone {zone} (no free candidate near its shops).", this);
            }
        }

        private static Vector3 Flat(Vector3 value) => new Vector3(value.x, 0f, value.z);

        // Keeps the usual spacing from other hazards; other sky dancers are handled per shop.
        private bool SkyDancerRoom(List<(Vector3 position, string type)> placed, Vector3 position)
        {
            foreach (var other in placed)
            {
                if (other.type == SkyDancerHazard.Type) continue;
                if (Flat(other.position - position).sqrMagnitude < settings.Spacing * settings.Spacing) return false;
            }
            return true;
        }

        private static void Shuffle(List<int> list, System.Random random)
        {
            for (int i = list.Count - 1; i > 0; i--) { int j = random.Next(i + 1); (list[i], list[j]) = (list[j], list[i]); }
        }

        // Nothing goes into a closed zone or against its wall; a pigeon thief also needs room to flee before the wall.
        private static bool CandidateOpen(HazardCandidate candidate, HazardZoneFilter openRoads)
            => openRoads.PointOpen(candidate.position) && (candidate.type != WetMudHazard.Type || WetMudHazard.FitsOpenZone(candidate, openRoads))
                && (candidate.type != "theft"
                || PigeonSnatchHazard.OpenEscapePoints(candidate, openRoads, PigeonSnatchHazard.MinimumEscapePoints) >= PigeonSnatchHazard.MinimumEscapePoints);

        // Developer tools: replaces today's hazards with a fresh layout from the current settings. Switching a hazard
        // off first runs its teardown (chicken control and slips end; a pigeon holding food sends the rider back to
        // the shop).
        public void Respawn()
        {
            foreach (var slot in slots)
                if (slot != null) { slot.gameObject.SetActive(false); Destroy(slot.gameObject); }
            slots.Clear();
            Spawn();
            OnSessionChanged();
        }

        private bool HasRoom(List<(Vector3 position, string type)> placed, Vector3 position, string type)
        {
            foreach (var other in placed)
            {
                float gap = other.type == type ? settings.SameTypeSpacing : settings.Spacing;
                var offset = other.position - position;
                if (offset.x * offset.x + offset.z * offset.z < gap * gap) return false;
            }
            return true;
        }

        private HazardSlot SpawnOne(HazardSpawnSettings.Kind kind, HazardCandidate spot, Transform staging, bool developmentSpawn = false)
        {
            var obj = Instantiate(kind.prefab, spot.position, spot.rotation, staging);
            obj.name = $"{slots.Count:00}_{kind.type}" + (spot.alley ? "_alley" : "");
            HazardSpawned?.Invoke(obj, kind.type);
            foreach (var hazard in obj.GetComponents<IPlacedHazard>()) hazard.Place(session, ground, spot);
            var slot = obj.AddComponent<HazardSlot>();
            slot.Configure(kind.type, kind.role, kind.unlockDay, candidates.Routes(spot.spot), developmentSpawn);
            slot.StrikeAllowed = kind.type != "theft" || session.Stage == DeliveryStage.Carrying;
            obj.SetActive(true);
            obj.transform.SetParent(transform, true);
            slots.Add(slot);
            return slot;
        }

        private void OnEnable()
        {
            session.Changed += OnSessionChanged;
        }

        private void OnDisable()
        {
            session.Changed -= OnSessionChanged;
        }

        private void OnSessionChanged()
        {
            foreach (var slot in slots)
                if (slot != null) slot.StrikeAllowed = !slot.Consumed && (slot.Type != "theft" || session.Stage == DeliveryStage.Carrying);
        }

    }
}
