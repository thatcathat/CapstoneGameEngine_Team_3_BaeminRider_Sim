using System.Collections;
using UnityEngine.SceneManagement;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Each gathering lasts ten gameplay seconds and rearms after the rider leaves.
    public sealed class CelebrityCrowdHazard : MonoBehaviour, IPlacedHazard, ISimulationPriority
    {
        bool ISimulationPriority.RequiresFullSimulation => appeared;
        public const float FanDistance = 2f;
        [SerializeField] private Material celebrityCoat;
        [SerializeField] private Material glowMaterial;
        [SerializeField, Min(0.1f)] private float triggerRadius = 10f;
        [SerializeField, Min(0.1f)] private float spawnRadius = 15f;
        [SerializeField, Min(1)] private int waitingFans = 6;
        [SerializeField, Min(1)] private int incomingFans = 26;
        [SerializeField, Min(0.1f)] private float fanSpeedMultiplier = 3.75f;
        [SerializeField, Min(1f)] private float fanResistance = 2f;
        [SerializeField, Min(0.1f)] private float fanMassMultiplier = 3f;
        private DeliverySession session;
        private PedestrianNetwork network;
        private TrafficNetwork traffic;
        private RoadNetwork ground;
        private HazardSlot slot;
        private int centerPath;
        private float centerAlong, retryAt;
        private Transform celebrity;
        private CrowdExit celebrityExit;
        private bool appeared;
        private bool waitingForExit, searchedExits;
        private float activeSeconds;
        private const float GatheringDuration = 10f;
        [SerializeField, Min(6f)] private float ambienceInterval = 8f;
        private float nextAmbienceAt;
        private IncidentFx fx;
        private TrafficPedestrian star;
        private bool greeted;
        private float nextHeart, nextFlash, nextGlitter;
        internal bool HasCelebrity => star != null;
        private readonly List<TrafficPedestrian> actors = new List<TrafficPedestrian>();
        private sealed class CrowdExit
        {
            public Collider Building;
            public Vector3 Origin, Lead;
            public bool IsDoor;
            public float NextAt;
        }

        private struct Arrival
        {
            public CrowdExit Exit;
            public Vector3 Goal;
            public bool Released;
        }

        private readonly List<CrowdExit> exits = new List<CrowdExit>();
        private readonly List<Arrival> arrivals = new List<Arrival>();
        private readonly Collider[] nearbyGeometry = new Collider[256];
        private readonly Collider[] nearbyObstacles = new Collider[24];
        private readonly RaycastHit[] approachHits = new RaycastHit[32];

        // The celebrity has just shown up with the extra fans (the rider phone announces it).
        public static event System.Action Appeared;

        public void Place(DeliverySession owner, RoadNetwork roads, HazardCandidate spot)
        {
            session = owner;
            ground = roads;
        }

        private void Start()
        {
            network = FindFirstObjectByType<PedestrianNetwork>();
            traffic = FindFirstObjectByType<TrafficNetwork>();
            slot = GetComponent<HazardSlot>();
            fx = IncidentFx.For(this);
            if (session == null || network == null || network.Prefab == null ||
                !FindCenter(network, transform.position, out centerPath, out centerAlong)) { enabled = false; return; }
            SpawnWaitingFans();
        }

        private void SpawnWaitingFans()
        {
            for (int i = 0; i < waitingFans; i++)
                SpawnFan(centerPath, centerAlong, WaitingSpot(transform.position, transform.rotation, i), true, i);
            Physics.SyncTransforms();
        }

        // Six equally spaced directions, each two metres from the celebrity spawn point.
        public static Vector3 WaitingSpot(Vector3 center, Quaternion rotation, int index)
        {
            float angle = index * Mathf.PI / 3f;
            return center + rotation * new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * FanDistance;
        }

        private void Update()
        {
            if (session == null || network == null || session.IsPaused) return;
            if (appeared)
            {
                activeSeconds += Time.deltaTime;
                if (activeSeconds >= GatheringDuration)
                {
                    slot?.CompleteEncounter();
                    DisperseActors();
                    ClearActors();
                    appeared = false;
                    activeSeconds = 0f;
                    retryAt = 0f;
                    nextAmbienceAt = 0f;
                    waitingForExit = true;
                    return;
                }
            }
            if (waitingForExit)
            {
                var exitOffset = session.Player.position - transform.position;
                if (Mathf.Abs(exitOffset.y) <= 4f &&
                    Vector3.ProjectOnPlane(exitOffset, Vector3.up).sqrMagnitude <= triggerRadius * triggerRadius) return;
                waitingForExit = false;
                SpawnWaitingFans();
            }
            if (appeared && !session.IsSettled && !session.IsMapOpen)
            {
                if (arrivals.Count == 0 && exits.Count > 0 && Time.time >= retryAt)
                {
                    PlanArrivals();
                    retryAt = Time.time + 1f;
                }
                ReleaseArrivals();
            }
            if (appeared && session != null && !session.IsPaused && !session.IsSettled && !session.IsMapOpen
                && Time.time >= nextAmbienceAt && Vector3.Distance(session.Player.position, transform.position) < 15f)
            {
                nextAmbienceAt = Time.time + ambienceInterval;
                AudioManager.Instance?.PlaySFX3D("crowd_ambience", transform.position);
            }
            if (appeared || network == null || !enabled || Time.time < retryAt || session.IsPaused || session.IsSettled || session.IsMapOpen
                || slot != null && !slot.StrikeAllowed) return;
            var offset = session.Player.position - transform.position;
            if (Mathf.Abs(offset.y) > 4f || Vector3.ProjectOnPlane(offset, Vector3.up).sqrMagnitude > triggerRadius * triggerRadius) return;
            // Find safe exit-to-sidewalk routes before starting the encounter, not random spawn points in the open.
            Physics.SyncTransforms();
            // The celebrity arrives even if a building exit is temporarily blocked.
            // Only incoming fans require validated routes from actual building geometry.
            PlanArrivals();
            retryAt = Time.time + 1f;
            appeared = true;
            activeSeconds = 0f;
            star = SpawnActor(centerPath, centerAlong, transform.position, false, celebrityCoat, 1f, 1f, 100);
            star.name = "Celebrity";
            greeted = false;
            CrowdCheerVisual.Attach(star, null, 0, session);
            celebrity = star.transform;
            foreach (var actor in actors) if (actor != star) actor.SetCrowdCenter(celebrity);
            celebrityExit = FindCelebrityEntrance();
            if (celebrityExit != null) star.BeginCelebrityEntrance(celebrityExit.Origin, celebrityExit.Lead);
            ReleaseArrivals();
            Physics.SyncTransforms();
            Appeared?.Invoke();
            nextAmbienceAt = Time.time + 2f;
            AudioManager.Instance?.PlaySFX3D("crowd_cheer", transform.position);
        }

        // Presentation only: spotlight and glitter on the celebrity; hearts, camera flashes and confetti from the fans.
        private void LateUpdate()
        {
            if (fx == null || star == null || star.ModelVisual == null || session.IsPaused || session.IsSettled || session.IsMapOpen) return;
            if (star.ModelVisual.IsRagdollActive || star.Anger != null && star.Anger.IsAngry) return;
            var feet = star.ModelVisual.Root.transform.position;
            fx.ShowSpotlight(feet);
            if (Time.time >= nextGlitter) { nextGlitter = Time.time + .06f; fx.Glitter(feet); }
            if (star.IsCelebrityEntering) return;
            if (!greeted) { greeted = true; fx.Confetti(feet); }
            if (Time.time >= nextHeart)
            {
                nextHeart = Time.time + .13f;
                if (CheeringFan() is { } fan) fx.Heart(fan.transform.position);
            }
            if (Time.time < nextFlash) return;
            nextFlash = Time.time + Mathf.Lerp(.1f, .4f, (float)looks.NextDouble());
            if (CheeringFan() is { } photographer) fx.CameraFlash(photographer.transform.position + photographer.transform.forward * .45f + Vector3.up * 1.35f);
        }

        // Cosmetic choices must not consume Unity's gameplay random numbers.
        private readonly System.Random looks = new System.Random(311);
        private TrafficPedestrian CheeringFan()
        {
            var fan = actors.Count > 0 ? actors[looks.Next(actors.Count)] : null;
            return fan != null && fan != star && !fan.IsCrowdArriving && (fan.Anger == null || !fan.Anger.IsAngry)
                && fan.ModelVisual != null && !fan.ModelVisual.IsRagdollActive ? fan : null;
        }

        private TrafficPedestrian SpawnFan(int route, float along, Vector3 spot, bool waiting, int index)
        {
            var actor = SpawnActor(route, along, ground.OnGround(spot, 0f), true, null, fanSpeedMultiplier, fanResistance, index);
            actor.SetCrowdCenter(celebrity != null ? celebrity : transform);
            actor.name = waiting ? $"WaitingFan_{index:00}" : $"IncomingFan_{index:00}";
            var visual = actor.transform.Find("Visual");
            var modelHand = actor.ModelVisual != null ? actor.ModelVisual.RightHand : null;
            var stick = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stick.name = "GlowStick";
            var collider = stick.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            stick.transform.SetParent(modelHand != null ? modelHand : visual != null ? visual : actor.transform, false);
            stick.transform.localPosition = modelHand != null ? new Vector3(0f, 0.1f, 0f) : new Vector3(0.42f, 1.6f, 0.1f);
            stick.transform.localRotation = Quaternion.Euler(0f, 0f, -22f);
            stick.transform.localScale = new Vector3(0.065f, 0.3f, 0.065f);
            stick.GetComponent<Renderer>().sharedMaterial = glowMaterial;
            if (modelHand != null)
            {
                // Bone import scales differ from the feet-space primitive rig. Keep the stick's world size.
                var scale = modelHand.lossyScale;
                stick.transform.localScale = new Vector3(0.065f / Mathf.Abs(scale.x), 0.3f / Mathf.Abs(scale.y), 0.065f / Mathf.Abs(scale.z));
                stick.transform.localPosition = new Vector3(0f, 0.12f / Mathf.Abs(scale.y), 0f);
                if (actor.Anger != null) actor.Anger.HideWhileAngry(stick);
                CrowdCheerVisual.Attach(actor, stick.transform, index, session);
                return actor;
            }
            var hand = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            hand.name = "GlowStickHand";
            var handCollider = hand.GetComponent<Collider>();
            handCollider.enabled = false;
            Destroy(handCollider);
            hand.transform.SetParent(stick.transform.parent, false);
            hand.transform.localPosition = new Vector3(0.38f, 1.38f, 0.1f);
            hand.transform.localScale = Vector3.one * 0.13f;
            var head = actor.transform.Find("Visual/Head");
            if (head != null) hand.GetComponent<Renderer>().sharedMaterial = head.GetComponent<Renderer>().sharedMaterial;
            // The fists replace the glow stick while the fan is angry.
            if (actor.Anger != null) { actor.Anger.HideWhileAngry(stick); actor.Anger.HideWhileAngry(hand); }
            actor.GetComponent<DistanceAnimation>()?.RefreshRenderers();
            return actor;
        }

        private TrafficPedestrian SpawnActor(int route, float along, Vector3 spot, bool fan, Material coat, float speed, float resistance, int seed)
        {
            var actor = Instantiate(network.Prefab, spot, transform.rotation, transform);
            actor.InitializeCrowd(network, route, along, Random.Range(1, 100000) + seed, coat,
                transform, spot, fan, speed, resistance, fan ? fanMassMultiplier : 1f, this);
            actors.Add(actor);
            return actor;
        }

        private CrowdExit FindCelebrityEntrance()
        {
            CrowdExit best = null;
            float bestScore = float.PositiveInfinity;
            foreach (var exit in exits)
            {
                float score = Vector3.Distance(exit.Lead, transform.position) + (exit.IsDoor ? 0f : 12f);
                if (score >= bestScore || !StaticSegment(exit.Lead, transform.position)) continue;
                best = exit;
                bestScore = score;
            }
            return best;
        }

        private void DisperseActors()
        {
            if (actors.Count == 0 || session.IsSettled) return;
            // The planner deactivates this slot at the end of this frame. Only detached models outlive it.
            var dispersal = new CrowdDispersal(gameObject.scene);
            for (int i = 0; i < actors.Count; i++)
            {
                var actor = actors[i];
                if (actor == null) continue;
                var feet = actor.transform.position;
                FindDeparture(feet, actor.IsCelebrity ? celebrityExit : null, i, out var lead, out var end, out var inside);
                var appearance = actor.DetachDispersingVisual(dispersal.Root, out var model);
                if (appearance == null) continue;
                if (model.TryGetComponent<CrowdCheerVisual>(out var cheer)) cheer.Release();
                dispersal.Add(appearance, model, lead, end, inside, i);
            }
            session.StartCoroutine(dispersal.Play(session));
        }

        private void FindDeparture(Vector3 feet, CrowdExit preferred, int index, out Vector3 lead, out Vector3 end, out Vector3? inside)
        {
            inside = null;
            CrowdExit best = preferred != null && SameGround(feet, preferred.Lead) && StaticSegment(feet, preferred.Lead)
                ? preferred : null;
            float bestDistance = 14f * 14f;
            if (best == null)
            {
                foreach (var exit in exits)
                {
                    float distance = (feet - exit.Lead).sqrMagnitude;
                    if (distance >= bestDistance || !SameGround(feet, exit.Lead) || !StaticSegment(feet, exit.Lead)) continue;
                    best = exit;
                    bestDistance = distance;
                }
            }
            if (best != null)
            {
                lead = best.Lead;
                end = best.Origin;
                inside = InsideBuilding(best);
                return;
            }

            // Fall back to the same sidewalk that located the original gathering.
            float side = index % 2 == 0 ? 1f : -1f;
            network.Sample(centerPath, centerAlong + side * (4f + index % 4), out var sidewalk, out _);
            network.Sample(centerPath, centerAlong + side * (6f + index % 4), out var farther, out _);
            lead = SameGround(feet, sidewalk) && StaticSegment(feet, sidewalk) ? sidewalk : feet;
            end = SameGround(lead, farther) && StaticSegment(lead, farther) ? farther : lead;
        }

        // A point behind the facade, so leaving models walk out of sight instead of shrinking away in the street.
        private static Vector3 InsideBuilding(CrowdExit exit)
        {
            var inward = exit.IsDoor || exit.Building == null ? exit.Origin - exit.Lead
                : exit.Building.bounds.ClosestPoint(exit.Origin) - exit.Origin;
            inward = Vector3.ProjectOnPlane(inward, Vector3.up);
            if (inward.sqrMagnitude < .0001f) inward = exit.Origin - exit.Lead;
            return exit.Origin + inward.normalized * 1.5f;
        }

        private void PlanArrivals()
        {
            arrivals.Clear();
            if (!searchedExits)
            {
                FindBuildingExits();
                searchedExits = true;
            }
            if (exits.Count == 0) return;

            var center = transform.position;
            var eye = Camera.main != null ? Camera.main.transform.position : session.Player.position + Vector3.up * 1.5f;
            var options = new List<ExitOption>(exits.Count);
            foreach (var exit in exits)
            {
                if ((exit.Origin - session.Player.position).sqrMagnitude < 9f) continue;
                var outward = Vector3.ProjectOnPlane(exit.Lead - center, Vector3.up).normalized;
                float degrees = Mathf.Atan2(outward.x, outward.z) * Mathf.Rad2Deg;
                options.Add(new ExitOption { Exit = exit, Direction = outward,
                    Sector = (int)Mathf.Repeat((degrees + 22.5f) / 45f, 8f), Score = ExitScore(exit, eye) });
            }

            // Probe a few more exits than we intend to use: a good-looking entrance isn't
            // useful if its approach can't reach any clear spaces where fans can settle.
            var candidates = SelectApproaches(options, 10, false);
            if (candidates.Count == 0) return;
            var spots = BuildStandingSpots(center, candidates);
            for (int i = 0; i < candidates.Count; i++)
            {
                var option = candidates[i];
                option.Bit = 1 << i;
                foreach (var spot in spots)
                    if ((spot.ReachableFrom & option.Bit) != 0) option.ReachableSpots++;
                candidates[i] = option;
            }
            var sources = SelectApproaches(candidates, 5, true);
            if (sources.Count == 0) return;
            foreach (var source in sources) source.Exit.NextAt = 0f;

            // Relax only for constrained streets: never go back to shoulder-to-shoulder placement.
            var best = new List<Arrival>();
            foreach (float gap in new[] { 1.65f, 1.40f, 1.20f })
            {
                arrivals.Clear();
                if (AssignStandingSpots(center, sources, spots, gap)) return;
                if (arrivals.Count <= best.Count) continue;
                best.Clear();
                best.AddRange(arrivals);
            }
            // A constrained block can support a smaller wave rather than none at all.
            arrivals.Clear();
            arrivals.AddRange(best);
        }

        private struct ExitOption
        {
            public CrowdExit Exit;
            public Vector3 Direction;
            public int Sector, Bit, ReachableSpots;
            public float Score;
        }

        private static List<ExitOption> SelectApproaches(List<ExitOption> options, int limit, bool checkReach)
        {
            var chosen = new List<ExitOption>(limit);
            while (chosen.Count < limit)
            {
                int best = -1;
                float scoreBest = float.PositiveInfinity;
                for (int i = 0; i < options.Count; i++)
                {
                    var candidate = options[i];
                    if (checkReach && candidate.ReachableSpots == 0) continue;
                    bool sameBuilding = false, sameDirection = false, tooClose = false;
                    foreach (var previous in chosen)
                    {
                        if (FlatDistanceSquared(candidate.Exit.Origin, previous.Exit.Origin) < 9f)
                        { tooClose = true; break; }
                        sameBuilding |= candidate.Exit.Building.transform == previous.Exit.Building.transform;
                        sameDirection |= candidate.Sector == previous.Sector
                            || Vector3.Dot(candidate.Direction, previous.Direction) > .82f;
                    }
                    if (tooClose) continue;
                    // Both kinds of variety matter. Favor another building and a genuinely
                    // different bearing over another corner next to the same facade.
                    float score = candidate.Score + (sameBuilding ? 32f : 0f) + (sameDirection ? 27f : 0f)
                        + (checkReach ? Mathf.Max(0, 12 - candidate.ReachableSpots) : 0);
                    if (score >= scoreBest) continue;
                    best = i;
                    scoreBest = score;
                }
                if (best < 0) break;
                chosen.Add(options[best]);
            }
            return chosen;
        }

        private sealed class StandingSpot
        {
            public Vector3 Feet;
            public float Radius;
            public int Sector, ReachableFrom;
            public bool InStreet;
        }

        private List<StandingSpot> BuildStandingSpots(Vector3 center, List<ExitOption> sources)
        {
            const int sectorCount = 8;
            var spots = new List<StandingSpot>(360);
            var roads = new List<RoadSurface>();
            foreach (var road in ground.Roads)
                if (road.isActiveAndEnabled && road.FootprintContains(center, 15f)) roads.Add(road);
            var lanes = roads.Count == 0 ? NearbyLaneSegments(center) : null;
            for (int ring = 0; ring < 11; ring++)
            {
                float radius = 3.2f + ring * .94f;
                int count = Mathf.CeilToInt(radius * 7f);
                float offset = ring * .382f;
                for (int i = 0; i < count; i++)
                {
                    float turn = Mathf.Repeat(i / (float)count + offset, 1f);
                    float angle = turn * Mathf.PI * 2f;
                    var feet = ground.OnGround(center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius, 0f);
                    if (!SameGround(feet, center) || !StaticClear(feet)) continue;
                    // The places to stand must not plug any building entrance.
                    if (sources.Exists(e => FlatDistanceSquared(e.Exit.Origin, feet) < 2.56f
                        || FlatDistanceSquared(e.Exit.Lead, feet) < 1.21f)) continue;
                    int reachable = 0;
                    for (int s = 0; s < sources.Count; s++)
                        if (FlatDistanceSquared(feet, sources[s].Exit.Lead) <= 24f * 24f && StaticSegment(sources[s].Exit.Lead, feet))
                            reachable |= 1 << s;
                    if (reachable == 0) continue;
                    bool street = roads.Exists(r => r.FootprintContains(feet, 0f)
                        && r.DistanceToCentre(feet) < r.HalfWidth - .22f);
                    if (lanes != null)
                        street = lanes.Exists(segment => LaneDistanceSquared(feet, segment.Start, segment.End) <= 2.25f);
                    spots.Add(new StandingSpot { Feet = feet, Radius = radius,
                        Sector = Mathf.Min(sectorCount - 1, (int)(turn * sectorCount)), ReachableFrom = reachable, InStreet = street });
                }
            }
            return spots;
        }

        // Baked maps can have traffic lanes but no RoadSurface objects to query.
        private List<(Vector3 Start, Vector3 End)> NearbyLaneSegments(Vector3 center)
        {
            const float reach = 15f; // Furthest candidate ring plus the lane margin.
            var segments = new List<(Vector3 Start, Vector3 End)>();
            if (traffic == null) return segments;
            for (int i = 0; i < traffic.PathCount; i++)
            {
                var path = traffic.Path(i);
                if (path.IsConnector) continue;
                var points = path.points;
                for (int j = 1; j < points.Length; j++)
                {
                    var start = points[j - 1];
                    var end = points[j];
                    if (LaneDistanceSquared(center, start, end) <= reach * reach)
                        segments.Add((start, end));
                }
            }
            return segments;
        }

        private static float LaneDistanceSquared(Vector3 point, Vector3 start, Vector3 end)
        {
            end -= start;
            point -= start;
            end.y = point.y = 0f;
            float lengthSquared = end.sqrMagnitude;
            float progress = lengthSquared > .0001f
                ? Mathf.Clamp01(Vector3.Dot(point, end) / lengthSquared) : 0f;
            return (point - end * progress).sqrMagnitude;
        }

        private bool AssignStandingSpots(Vector3 center, List<ExitOption> sources, List<StandingSpot> spots, float gap)
        {
            var reserved = new List<Vector3>(incomingFans + waitingFans + 1) { center };
            foreach (var actor in actors) if (actor != null) reserved.Add(actor.transform.position);
            var occupiedSectors = new int[8];
            int streetCount = 0, streetTarget = Mathf.CeilToInt(incomingFans * .42f);
            float gapSquared = gap * gap;
            var chosen = new bool[spots.Count];
            var assigned = new int[sources.Count];
            var order = new int[sources.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            int CompareAssigned(int a, int b)
            {
                int comparison = assigned[a].CompareTo(assigned[b]);
                return comparison != 0 ? comparison : a.CompareTo(b);
            }
            while (arrivals.Count < incomingFans)
            {
                bool added = false;
                int usedDirections = 0;
                System.Array.Sort(order, CompareAssigned);
                foreach (int sourceIndex in order)
                {
                    var approach = sources[sourceIndex];
                    int directionBit = 1 << approach.Sector;
                    if ((usedDirections & directionBit) != 0) continue;
                    var source = approach.Exit;
                    int pick = -1; float best = float.NegativeInfinity;
                    int sourceBit = approach.Bit;
                    for (int i = 0; i < spots.Count; i++)
                    {
                        var spot = spots[i];
                        if (chosen[i] || (spot.ReachableFrom & sourceBit) == 0) continue;
                        float nearest = float.PositiveInfinity;
                        foreach (var point in reserved)
                        {
                            nearest = Mathf.Min(nearest, FlatDistanceSquared(spot.Feet, point));
                            if (nearest < gapSquared) break;
                        }
                        if (nearest < gapSquared) continue;
                        float travel = Mathf.Sqrt(FlatDistanceSquared(spot.Feet, source.Lead));
                        // Space people both across and along the street. Favor reachable curb/lane positions
                        // without turning the center into an immovable wall, and keep most fans locally relevant.
                        float score = Mathf.Min(Mathf.Sqrt(nearest), 3.7f) * 1.25f
                            - occupiedSectors[spot.Sector] * .55f
                            - Mathf.Abs(spot.Radius - 7.6f) * .50f
                            - travel * .12f - Mathf.Max(0f, travel - 17f) * .28f
                            + (spot.InStreet ? (streetCount < streetTarget ? 2.45f : -.40f) : 0f);
                        if (score <= best) continue;
                        best = score;
                        pick = i;
                    }
                    if (pick < 0) continue;
                    var selected = spots[pick];
                    chosen[pick] = true;
                    reserved.Add(selected.Feet);
                    occupiedSectors[selected.Sector]++;
                    if (selected.InStreet) streetCount++;
                    arrivals.Add(new Arrival { Exit = source, Goal = selected.Feet });
                    assigned[sourceIndex]++;
                    usedDirections |= directionBit;
                    added = true;
                    if (arrivals.Count == incomingFans) return true;
                }
                if (!added) break;
            }
            return false;
        }

        private static float FlatDistanceSquared(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x, z = a.z - b.z;
            return x * x + z * z;
        }

        private float ExitScore(CrowdExit exit, Vector3 eye)
        {
            float score = Vector3.Distance(exit.Lead, transform.position) - (exit.IsDoor ? 6f : 0f);
            var delta = exit.Origin + Vector3.up * 1.15f - eye;
            int hits = Physics.RaycastNonAlloc(eye, delta.normalized, approachHits, delta.magnitude,
                HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
                if (approachHits[i].collider != null && IsFacade(approachHits[i].collider)) return score - 10f;
            return score;
        }

        // Runtime candidates were baked for standing space, before arrivals needed real buildings.
        internal bool HasBuildingExit(RoadNetwork roads, Vector3 center)
        {
            if (roads == null) return false;
            var found = new List<CrowdExit>(1);
            FindBuildingExits(roads, center, found, 1);
            return found.Count != 0;
        }

        internal int BuildingApproachCoverage(RoadNetwork roads, Vector3 center)
        {
            if (roads == null) return 0;
            var found = new List<CrowdExit>();
            FindBuildingExits(roads, center, found, 2);
            return HasSeparatedBuildingPair(found, center) ? 2 : found.Count != 0 ? 1 : 0;
        }

        private static bool HasSeparatedBuildingPair(List<CrowdExit> found, Vector3 center, bool newestOnly = false)
        {
            for (int i = 0; i < found.Count; i++)
            {
                var first = found[i];
                var firstDirection = Vector3.ProjectOnPlane(first.Lead - center, Vector3.up).normalized;
                for (int j = newestOnly ? found.Count - 1 : i + 1; j < found.Count && j > i; j++)
                {
                    var second = found[j];
                    if (first.Building.transform == second.Building.transform
                        || FlatDistanceSquared(first.Origin, second.Origin) < 25f) continue;
                    var secondDirection = Vector3.ProjectOnPlane(second.Lead - center, Vector3.up).normalized;
                    if (Vector3.Dot(firstDirection, secondDirection) <= .57f) return true;
                }
            }
            return false;
        }

        private void FindBuildingExits() => FindBuildingExits(ground, transform.position, exits, 0);

        private void FindBuildingExits(RoadNetwork roads, Vector3 center, List<CrowdExit> found, int minimumApproaches)
        {
            var radius = Mathf.Clamp(spawnRadius + 12f, 16f, 32f);
            int count = Physics.OverlapSphereNonAlloc(center + Vector3.up, radius, nearbyGeometry,
                HazardPhysics.Everything, QueryTriggerInteraction.Ignore);

            bool anyFacade = false;
            for (int i = 0; i < count; i++)
                if (IsFacade(nearbyGeometry[i])) { anyFacade = true; break; }
            if (!anyFacade) return;

            bool Enough() => minimumApproaches == 1 || minimumApproaches == 2 && HasSeparatedBuildingPair(found, center, true);
            // At encounter time collect authored entrances first. For placement, first try the
            // nearby geometry and skip the scene-wide marker query if it already proves viable.
            if (minimumApproaches == 0) CollectMarkers();
            for (int i = 0; i < count; i++)
            {
                var building = nearbyGeometry[i];
                if (!IsFacade(building)) continue;
                var b = building.bounds;
                // Most scenery blocks are sealed meshes. Turn a building corner rather than walking through its wall.
                Vector3 outside = b.extents + new Vector3(.52f, 0f, .52f);
                for (int x = -1; x <= 1; x += 2)
                    for (int z = -1; z <= 1; z += 2)
                    {
                        var corner = new Vector3(b.center.x + x * outside.x, center.y, b.center.z + z * outside.z);
                        if (AddExit(roads, center, found, building, corner - Vector3.right * x * 1.65f, corner + Vector3.forward * z * .65f, false)
                            && Enough()) return;
                        if (AddExit(roads, center, found, building, corner - Vector3.forward * z * 1.65f, corner + Vector3.right * x * .65f, false)
                            && Enough()) return;
                    }
            }
            if (minimumApproaches != 0) CollectMarkers();

            void CollectMarkers()
            {
                foreach (var marker in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (marker.name != "EntranceMarker" || (marker.position - center).sqrMagnitude > radius * radius) continue;
                    Collider building = null; float best = 2.25f;
                    for (int i = 0; i < count; i++)
                    {
                        var c = nearbyGeometry[i];
                        if (!IsFacade(c)) continue;
                        var sample = marker.position + Vector3.up * .7f;
                        var b = c.bounds;
                        float distance = (sample - b.ClosestPoint(sample)).sqrMagnitude;
                        if (distance >= best) continue;
                        building = c; best = distance;
                    }
                    if (building == null) continue;
                    var forward = Vector3.ProjectOnPlane(marker.forward, Vector3.up).normalized;
                    foreach (var direction in new[] { forward, -forward, Vector3.Cross(Vector3.up, forward), Vector3.Cross(forward, Vector3.up) })
                        if (AddExit(roads, center, found, building, marker.position + direction * .28f, marker.position + direction * 1.55f, true))
                        {
                            if (Enough()) return;
                            break;
                        }
                }
            }
        }

        private bool AddExit(RoadNetwork roads, Vector3 center, List<CrowdExit> found,
            Collider building, Vector3 origin, Vector3 lead, bool isDoor)
        {
            origin = roads.OnGround(origin, 0f);
            lead = roads.OnGround(lead, 0f);
            if ((origin - center).sqrMagnitude < 12.25f || (lead - center).sqrMagnitude > 26f * 26f
                || !SameGround(origin, lead) || !SameGround(lead, center) || !StaticClear(origin) || !StaticClear(lead)
                || !StaticSegment(origin, lead)) return false;

            // Do not select a dead-end on the opposite side of an entire block.
            var outward = Vector3.ProjectOnPlane(lead - center, Vector3.up).normalized;
            var landing = roads.OnGround(center + outward * 4.5f, 0f);
            if (!StaticSegment(lead, landing) &&
                !StaticSegment(lead, roads.OnGround(center + Quaternion.Euler(0f, 54f, 0f) * outward * 5f, 0f)) &&
                !StaticSegment(lead, roads.OnGround(center + Quaternion.Euler(0f, -54f, 0f) * outward * 5f, 0f))) return false;

            found.Add(new CrowdExit { Building = building, Origin = origin, Lead = lead, IsDoor = isDoor });
            return true;
        }

        private static bool IsFacade(Collider c)
        {
            if (c == null || c.attachedRigidbody != null) return false;
            var b = c.bounds.size;
            if (b.y < 2f || b.x < 1.6f || b.z < 1.6f || b.x > 40f || b.z > 40f) return false;
            var name = c.gameObject.name;
            return name.StartsWith("AB01_") || name.StartsWith("Real_House") || name.StartsWith("Fill_House")
                || name.StartsWith("Block_House") || name == "Building" || name.StartsWith("Building_");
        }

        private static bool SameGround(Vector3 a, Vector3 b) => Mathf.Abs(a.y - b.y) <= .8f;

        private bool StaticClear(Vector3 feet)
        {
            int count = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * .52f, feet + Vector3.up * 1.4f,
                .30f, nearbyObstacles, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            if (count == nearbyObstacles.Length) return false;
            for (int i = 0; i < count; i++)
                if (nearbyObstacles[i].attachedRigidbody == null) return false;
            return true;
        }

        private bool StaticSegment(Vector3 from, Vector3 to)
        {
            var delta = to - from;
            if (delta.sqrMagnitude < .001f) return true;
            int count = Physics.CapsuleCastNonAlloc(from + Vector3.up * .55f, from + Vector3.up * 1.45f,
                .27f, delta.normalized, approachHits, delta.magnitude, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            if (count == approachHits.Length) return false;
            for (int i = 0; i < count; i++)
                if (approachHits[i].rigidbody == null && approachHits[i].normal.y < .7f) return false;
            return true;
        }

        private void ReleaseArrivals()
        {
            for (int i = 0; i < arrivals.Count; i++)
            {
                var arrival = arrivals[i];
                var exit = arrival.Exit;
                if (arrival.Released || Time.time < exit.NextAt) continue;
                if (DisasterDanger.Risk(exit.Origin) > 0.08f || DisasterDanger.SegmentCost(exit.Lead, arrival.Goal) > 0.18f) continue;
                if ((exit.Origin - session.Player.position).sqrMagnitude < 2.25f || !Clear(exit.Origin))
                {
                    exit.NextAt = Time.time + .12f;
                    continue;
                }
                var fan = SpawnFan(centerPath, centerAlong, exit.Origin, false, waitingFans + i);
                fan.BeginCrowdArrival(exit.Lead, arrival.Goal);
                arrival.Released = true;
                arrivals[i] = arrival;
                exit.NextAt = Time.time + .23f;
            }
        }

        // Incoming fans let each other through the bottleneck. World, traffic and rider collisions
        // remain unchanged, and a pair regains crowd contact once both participants have settled.
        internal void RefreshArrivalCollisions(TrafficPedestrian fan)
        {
            var a = fan.GetComponent<CapsuleCollider>();
            if (a == null || !a.enabled) return;
            foreach (var other in actors)
            {
                if (other == null || other == fan || other.IsCelebrity) continue;
                var b = other.GetComponent<CapsuleCollider>();
                if (b != null && b.enabled) Physics.IgnoreCollision(a, b, fan.IsCrowdArriving || other.IsCrowdArriving);
            }
        }

        // Fan capsules can pass through one another while entering. Once on the street,
        // steer away from feet that are almost touching instead of walking in lockstep.
        internal Vector3 ArrivalSeparation(TrafficPedestrian fan, Vector3 feet)
        {
            const float clearance = .85f;
            Vector3 steer = Vector3.zero;
            foreach (var other in actors)
            {
                if (other == null || other == fan) continue;
                var apart = feet - other.transform.position;
                if (Mathf.Abs(apart.y) > .5f) continue;
                apart.y = 0f;
                float distanceSquared = apart.sqrMagnitude;
                if (distanceSquared >= clearance * clearance) continue;
                float distance = Mathf.Sqrt(distanceSquared);
                steer += (distance > .01f ? apart / distance : fan.transform.right)
                    * ((clearance - distance) / clearance);
            }
            return Vector3.ClampMagnitude(steer, .9f);
        }

        public static bool Clear(Vector3 feet) => !Physics.CheckCapsule(feet + Vector3.up * 0.55f,
            feet + Vector3.up * 1.45f, 0.3f, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);

        // Spawn only where a fan can reach the two-metre ring directly. Do not place fans behind buildings.
        public static bool HasDirectApproach(Vector3 feet, Vector3 center)
        {
            var outward = Vector3.ProjectOnPlane(feet - center, Vector3.up).normalized;
            var target = center + outward * FanDistance;
            var delta = target - feet;
            if (delta.sqrMagnitude < 0.0001f) return true;
            foreach (var hit in Physics.CapsuleCastAll(feet + Vector3.up * 0.65f, feet + Vector3.up * 1.45f,
                0.3f, delta.normalized, delta.magnitude, HazardPhysics.Everything, QueryTriggerInteraction.Ignore))
                if (hit.rigidbody == null && hit.normal.y < 0.7f) return false;
            return true;
        }

        public static bool FindCenter(PedestrianNetwork sidewalks, Vector3 center, out int route, out float along)
        {
            route = -1; along = 0f;
            float best = 4f;
            for (int p = 0; p < sidewalks.PathCount; p++)
            {
                var lane = sidewalks.Path(p);
                if (lane.connector) continue;
                for (int i = 1; i < lane.points.Length; i++)
                {
                    var a = lane.points[i - 1]; var delta = lane.points[i] - a;
                    float t = Mathf.Clamp01(Vector3.Dot(center - a, delta) / Mathf.Max(0.001f, delta.sqrMagnitude));
                    float squared = (Vector3.Lerp(a, lane.points[i], t) - center).sqrMagnitude;
                    if (squared >= best) continue;
                    best = squared; route = p; along = Mathf.Lerp(lane.cumulative[i - 1], lane.cumulative[i], t);
                }
            }
            return route >= 0;
        }

        // Knocking down the celebrity always angers its fans, even when the celebrity's own anger roll failed.
        public void SpreadAnger(TrafficPedestrian source)
        {
            if (!source.IsCelebrity) return;
            foreach (var actor in actors) if (actor != null && actor != source) actor.JoinAnger();
        }

        private void OnDisable() => ClearActors();

        private void ClearActors()
        {
            foreach (var actor in actors) if (actor != null) { actor.gameObject.SetActive(false); Destroy(actor.gameObject); }
            actors.Clear();
            celebrity = null;
            star = null;
            celebrityExit = null;
            arrivals.Clear();
        }
    }

    // The encounter is already over. These models have no pedestrian bodies, reactions or colliders.
    internal sealed class CrowdDispersal
    {
        private sealed class Walker
        {
            public Transform Visual;
            public CharacterModelVisual Model;
            public Vector3 Start, Lead, End, Inside, Scale;
            public bool Indoors;
            public float StartAt, Length, FirstLeg, LastLeg, Pace;
        }

        private readonly List<Walker> walkers = new List<Walker>();
        private readonly GameObject root;
        internal Transform Root => root.transform;

        internal CrowdDispersal(Scene scene)
        {
            root = new GameObject("Celebrity crowd dispersal");
            SceneManager.MoveGameObjectToScene(root, scene);
        }

        internal void Add(Transform visual, CharacterModelVisual model, Vector3 lead, Vector3 end, Vector3? inside, int index)
        {
            float first = Vector3.Distance(visual.position, lead);
            float distance = first + Vector3.Distance(lead, end);
            model.SetMotion(CharacterModelVisual.Motion.Idle);
            walkers.Add(new Walker
            {
                Visual = visual, Model = model, Start = visual.position, Lead = lead, End = end, Scale = visual.localScale,
                Inside = inside ?? end, Indoors = inside.HasValue, LastLeg = inside.HasValue ? Vector3.Distance(end, inside.Value) : 0f,
                StartAt = (index * 7 % 17) * .027f, Length = distance, FirstLeg = first,
                Pace = Mathf.Clamp(distance / 3f, 1.85f, 4.7f)
            });
        }

        internal IEnumerator Play(DeliverySession session)
        {
            float elapsed = 0f;
            try
            {
                while (root != null && session != null && !session.IsSettled && walkers.Count > 0)
                {
                    bool paused = session.IsPaused;
                    if (!paused) elapsed += Time.deltaTime;
                    Advance(elapsed, paused);
                    yield return null;
                }
            }
            finally { if (root != null) Object.Destroy(root); }
        }

        private void Advance(float elapsed, bool paused)
        {
            for (int i = walkers.Count - 1; i >= 0; i--)
            {
                var walker = walkers[i];
                walker.Model.SetPaused(paused);
                if (paused || elapsed < walker.StartAt) continue;
                float age = elapsed - walker.StartAt;
                float traveled = age * walker.Pace;
                float tail = age - (walker.Length + walker.LastLeg) / walker.Pace;
                // Indoors the wall hides them. Only someone with no building to enter still shrinks away.
                if (tail >= (walker.Indoors ? 0f : .28f))
                {
                    walker.Visual.gameObject.SetActive(false);
                    Object.Destroy(walker.Visual.gameObject);
                    walkers.RemoveAt(i);
                    continue;
                }
                Vector3 from = walker.Start, to = walker.Lead;
                float leg = walker.FirstLeg, along = traveled;
                if (traveled >= walker.Length && walker.Indoors)
                { from = walker.End; to = walker.Inside; leg = walker.LastLeg; along = traveled - walker.Length; }
                else if (traveled >= walker.FirstLeg)
                { from = walker.Lead; to = walker.End; leg = walker.Length - walker.FirstLeg; along = traveled - walker.FirstLeg; }
                var visual = walker.Visual;
                visual.position = Vector3.Lerp(from, to, along / Mathf.Max(.01f, leg));
                var heading = Vector3.ProjectOnPlane(to - from, Vector3.up);
                if (heading.sqrMagnitude > .001f)
                    visual.rotation = Quaternion.RotateTowards(visual.rotation, Quaternion.LookRotation(heading), 600f * Time.deltaTime);
                walker.Model.SetLocomotion(tail < 0f ? walker.Pace : 0f);
                visual.localScale = walker.Scale * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(tail / .28f)));
            }
        }
    }
}
