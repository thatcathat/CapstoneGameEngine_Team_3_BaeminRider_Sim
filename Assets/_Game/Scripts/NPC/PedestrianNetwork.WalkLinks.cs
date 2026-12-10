using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    public sealed partial class PedestrianNetwork
    {
        internal readonly struct WalkAnchor
        {
            public readonly int Route;
            public readonly float Along;
            public readonly Vector3 Feet, Forward;
            public WalkAnchor(int route, float along, Vector3 feet, Vector3 forward)
            { Route = route; Along = along; Feet = feet; Forward = forward; }
        }

        internal sealed class WalkLink
        {
            public PedestrianCrossingSignal Signal;
            public int Side;
            public WalkAnchor Entry, Exit;
            public Vector3 Destination, Bay, Interest;
            public bool CanLinger, HasMeeting;
            public Vector3 Meeting;
            public Vector3[] Points;
        }

        private readonly Dictionary<int, List<WalkLink>> linksByRoute = new Dictionary<int, List<WalkLink>>();
        private readonly Dictionary<(PedestrianCrossingSignal, int), TrafficPedestrian> crossingBays =
            new Dictionary<(PedestrianCrossingSignal, int), TrafficPedestrian>();
        private readonly Dictionary<Vector3, TrafficPedestrian> visits = new Dictionary<Vector3, TrafficPedestrian>();
        private readonly List<WalkLink> crossingApproaches = new List<WalkLink>();
        private readonly Dictionary<TrafficPedestrian, Vector3> lingering = new Dictionary<TrafficPedestrian, Vector3>();
        private readonly RaycastHit[] walkingGround = new RaycastHit[24];
        private bool walkLinksReady;

        private void PrepareWalkLinks()
        {
            if (walkLinksReady) return;
            walkLinksReady = true;
            linksByRoute.Clear();
            crossingBays.Clear();
            visits.Clear();
            lingering.Clear();
            crossingApproaches.Clear();
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var signal in root.GetComponentsInChildren<PedestrianCrossingSignal>())
                    if (signal.HasMappedTrafficLanes) AddCrossing(signal);
            foreach (var options in linksByRoute.Values)
                foreach (var crossing in options)
                    if (crossing.Signal != null) crossing.HasMeeting = FindMeeting(crossing, out crossing.Meeting);
            if (session == null) return;
            foreach (var shop in session.ShopPoints)
                if (shop != null) AddVisit(shop.position);
        }

        private void AddCrossing(PedestrianCrossingSignal signal)
        {
            var origin = signal.transform.position;
            var forward = Vector3.ProjectOnPlane(signal.transform.forward, Vector3.up).normalized;
            var right = Vector3.Cross(Vector3.up, forward);
            var half = signal.CrossingHalfSize;
            bool FindSide(int side, out WalkAnchor anchor) => FindAnchor(
                origin + forward * side * (half.y + 1.45f), 2.2f, out anchor,
                point => Vector3.Dot(point - origin, forward) * side > half.y + 0.35f
                    && Mathf.Abs(Vector3.Dot(point - origin, right)) <= half.x - 0.35f, right);

            if (!FindSide(-1, out var a) || !FindSide(1, out var b)) return;
            if (!GroundLine(a.Feet, b.Feet, out var pathPoints)) return;
            if (!FindBay(a, -forward, out var bayA) || !FindBay(b, forward, out var bayB)) return;
            AddBothDirections(new WalkLink { Signal = signal, Side = -1, Entry = a, Exit = ChooseExit(b), Bay = bayA, Points = pathPoints });
            var backwards = (Vector3[])pathPoints.Clone();
            System.Array.Reverse(backwards);
            AddBothDirections(new WalkLink { Signal = signal, Side = 1, Entry = b, Exit = ChooseExit(a), Bay = bayB, Points = backwards });
        }

        private bool FindMeeting(WalkLink link, out Vector3 meeting)
        {
            var away = Vector3.ProjectOnPlane(link.Exit.Feet - link.Entry.Feet, Vector3.up).normalized;
            for (int i = 0; i < 6; i++)
            {
                float ahead = 1.55f + (i / 2) * 0.45f;
                var sample = link.Exit.Feet + away * (1.2f + i % 2 * 0.33f) + link.Exit.Forward * ahead;
                if (!GroundAt(sample, out meeting) || !VisitPointAllowed(meeting) || !AwayFromWalkTraffic(meeting)
                    || !GroundLine(link.Exit.Feet, meeting, out _)) continue;
                return true;
            }
            meeting = default;
            return false;
        }

        private WalkAnchor ChooseExit(WalkAnchor anchor)
        {
            var reverse = Reverse(anchor);
            return paths[anchor.Route].length - anchor.Along >= paths[reverse.Route].length - reverse.Along ? anchor : reverse;
        }

        private bool FindBay(WalkAnchor anchor, Vector3 awayFromRoad, out Vector3 bay)
        {
            for (int i = 0; i < 3; i++)
            {
                var point = anchor.Feet + awayFromRoad * (0.65f + i * 0.2f);
                if (GroundAt(point, out bay) && GroundLine(anchor.Feet, bay, out _) && VisitPointAllowed(bay)) return true;
            }
            // A building can sit directly behind the crossing mouth. Look along the
            // same curb for a recessed place instead of rejecting the whole crossing.
            var alongCurb = Vector3.Cross(Vector3.up, awayFromRoad);
            for (int i = 0; i < 24; i++)
            {
                int pair = i / 2;
                float offset = (1.05f + (pair / 3) * 0.46f) * (i % 2 == 0 ? 1f : -1f);
                var point = anchor.Feet + alongCurb * offset + awayFromRoad * (0.65f + (pair % 3) * 0.24f);
                if (GroundAt(point, out bay) && VisitPointAllowed(bay) && GroundLine(anchor.Feet, bay, out _)) return true;
            }
            // A shallow lay-by can still work when the adjacent through strip remains
            // clear. Require that strip as well as the walk to the crossing.
            for (int i = 0; i < 8; i++)
            {
                float offset = (1.05f + (i / 2) * 0.45f) * (i % 2 == 0 ? 1f : -1f);
                var basePoint = anchor.Feet + alongCurb * offset;
                if (!GroundAt(basePoint + awayFromRoad * 0.28f, out bay) || !VisitPointAllowed(bay)
                    || !GroundLine(anchor.Feet, bay, out _)) continue;
                var through = basePoint - awayFromRoad * 0.41f;
                if (!GroundAt(through - alongCurb * 0.60f, out var from)
                    || !GroundAt(through + alongCurb * 0.60f, out var to)
                    || !GroundLine(from, to, out _) || FlatSquared(through - bay) < 0.64f * 0.64f) continue;
                return true;
            }
            bay = default;
            return false;
        }

        private void AddVisit(Vector3 shop)
        {
            var radius = Mathf.Max(3f, session.PickupRange + 2f);
            if (!FindAnchor(shop, radius + 4f, out var entry, p => VisitPointAllowed(p))) return;
            var right = Vector3.Cross(Vector3.up, entry.Forward);
            float side = Vector3.Dot(right, shop - entry.Feet) < 0f ? -1f : 1f;
            WalkLink fallback = null;
            for (int i = 0; i < 12; i++)
            {
                float sideways = 0.85f + (i % 4) * 0.25f;
                float ahead = i < 4 ? 0f : i < 8 ? 0.8f : -0.8f;
                var p = entry.Feet + right * side * sideways + entry.Forward * ahead;
                if (!GroundAt(p, out var goal) || !VisitPointAllowed(goal) || !GroundLine(entry.Feet, goal, out _)) continue;
                var visit = new WalkLink { Entry = entry, Exit = entry, Destination = goal, Interest = shop };
                fallback ??= visit;
                if (IsSingleFile(entry.Route) || !AwayFromWalkTraffic(goal)) continue;
                visit.CanLinger = true;
                AddBothDirections(visit);
                return;
            }
            if (fallback != null) AddBothDirections(fallback);
        }

        // A stationary body must leave room for both lanes and must not occupy a corner
        // connector, pedestrian signal bay, door or pickup area.
        private bool AwayFromWalkTraffic(Vector3 goal)
        {
            foreach (var crossing in crossingApproaches)
            {
                var signal = crossing.Signal;
                var offset = goal - signal.transform.position;
                if (FlatSquared(goal - crossing.Bay) < 1.4f * 1.4f
                    || (Mathf.Abs(Vector3.Dot(offset, signal.transform.right)) < signal.CrossingHalfSize.x + 0.6f
                    && Mathf.Abs(Vector3.Dot(offset, signal.transform.forward)) < signal.CrossingHalfSize.y + 0.7f))
                    return false;
            }
            for (int i = 0; i < paths.Length; i++)
            {
                var route = paths[i];
                if (route.points == null) continue;
                for (int j = 1; j < route.points.Length; j++)
                {
                    var from = route.points[j - 1];
                    var delta = route.points[j] - from;
                    float square = FlatSquared(delta);
                    if (square < 0.0001f) continue;
                    var relative = goal - from;
                    float t = Mathf.Clamp01((relative.x * delta.x + relative.z * delta.z) / square);
                    var closest = from + delta * t;
                    float clearance = route.halfWidth >= 0.99f && !route.connector ? 1.26f : 1.05f;
                    if (Mathf.Abs(goal.y - closest.y) < 0.9f && FlatSquared(goal - closest) < clearance * clearance)
                        return false;
                }
            }
            return true;
        }

        internal bool TryLinger(WalkLink link, TrafficPedestrian walker, Vector3? reunion = null)
        {
            if (!reunion.HasValue && (!link.CanLinger || !LinkOpen(link))) return false;
            int available = 0;
            foreach (var actor in pedestrians)
                if (actor != null && actor.isActiveAndEnabled) available++;
            if (lingering.Count >= available / 5 || lingering.ContainsKey(walker)) return false;
            Vector3 goal = reunion ?? link.Destination;
            foreach (var reserved in lingering.Values)
                if (FlatSquared(reserved - goal) < 1.05f * 1.05f) return false;
            lingering.Add(walker, goal);
            return true;
        }

        internal void StopLingering(TrafficPedestrian walker) => lingering.Remove(walker);

        private bool VisitPointAllowed(Vector3 point)
        {
            if (session == null) return true;
            float pickup = session.PickupRange + 0.7f;
            foreach (var shop in session.ShopPoints)
                if (shop != null && FlatSquared(shop.position - point) < pickup * pickup) return false;
            foreach (var door in session.DoorPoints)
                if (door != null && FlatSquared(door.position - point) < 1.5f * 1.5f) return false;
            return true;
        }

        private static float FlatSquared(Vector3 v) => v.x * v.x + v.z * v.z;
        private bool FindAnchor(Vector3 wanted, float reach, out WalkAnchor anchor,
            System.Func<Vector3, bool> allowed, Vector3 preferredHeading = default)
        {
            anchor = default;
            float best = reach * reach;
            bool found = false;
            for (int i = 0; i < paths.Length; i++)
            {
                var p = paths[i];
                if (p.connector) continue;
                for (int j = 1; j < p.points.Length; j++)
                {
                    var from = p.points[j - 1];
                    var delta = p.points[j] - from;
                    var flat = Vector3.ProjectOnPlane(delta, Vector3.up);
                    if (flat.sqrMagnitude < 0.001f) continue;
                    var direction = flat.normalized;
                    if (preferredHeading.sqrMagnitude > 0f && Mathf.Abs(Vector3.Dot(direction, preferredHeading)) < 0.8f) continue;
                    float t = Mathf.Clamp01(Vector3.Dot(wanted - from, flat) / flat.sqrMagnitude);
                    var feet = from + delta * t;
                    float score = (feet - wanted).sqrMagnitude;
                    if (score >= best || !allowed(feet)) continue;
                    if (!StaticClear(feet, feet)) continue;
                    best = score;
                    anchor = new WalkAnchor(i, Mathf.Lerp(p.cumulative[j - 1], p.cumulative[j], t), feet, direction);
                    found = true;
                }
            }
            return found;
        }

        private bool GroundLine(Vector3 from, Vector3 to, out Vector3[] points)
        {
            int count = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(from, to) / 0.45f), 2, 96);
            points = new Vector3[count + 1];
            points[0] = from;
            for (int i = 1; i <= count; i++)
            {
                Vector3 sample = Vector3.Lerp(from, to, (float)i / count);
                if (!GroundAt(sample, out var feet)) return false;
                if (i == count) feet = to;
                if (Mathf.Abs(feet.y - points[i - 1].y) > 0.28f || !StaticClear(points[i - 1], feet)) return false;
                points[i] = feet;
            }
            return true;
        }

        internal bool SupportsPairFoot(Vector3 sample)
            => GroundAt(sample, out var ground) && Mathf.Abs(ground.y - sample.y) <= 0.16f;

        private bool GroundAt(Vector3 sample, out Vector3 feet)
        {
            feet = sample;
            int count = Physics.RaycastNonAlloc(sample + Vector3.up * 0.65f, Vector3.down,
                walkingGround, 1.35f, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            float best = float.PositiveInfinity;
            if (count == walkingGround.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var hit = walkingGround[i];
                if (hit.rigidbody != null || hit.normal.y < 0.7f || hit.distance >= best) continue;
                best = hit.distance;
                feet = hit.point + Vector3.up * 0.02f;
            }
            return !float.IsPositiveInfinity(best);
        }

        private WalkAnchor Reverse(WalkAnchor a)
        {
            int reverse = paths[a.Route].reverse;
            if (reverse < 0 || reverse >= paths.Length || paths[reverse].reverse != a.Route) return a;
            return new WalkAnchor(reverse, Mathf.Clamp(paths[reverse].length - a.Along, 0f, paths[reverse].length), a.Feet, -a.Forward);
        }

        private void AddBothDirections(WalkLink link)
        {
            AddWalkLink(link);
            if (link.Signal != null) crossingApproaches.Add(link);
            var reverse = Reverse(link.Entry);
            if (reverse.Route == link.Entry.Route) return;
            AddWalkLink(new WalkLink { Signal = link.Signal, Side = link.Side, Bay = link.Bay, Points = link.Points,
                Entry = reverse, Exit = link.Signal == null ? reverse : link.Exit, Destination = link.Destination,
                Interest = link.Interest, CanLinger = link.CanLinger });
        }

        private void AddWalkLink(WalkLink link)
        {
            if (!linksByRoute.TryGetValue(link.Entry.Route, out var options))
                linksByRoute.Add(link.Entry.Route, options = new List<WalkLink>());
            options.Add(link);
        }

        internal bool OpenForWalk(Vector3 position) => session == null || session.ZoneMap == null
            || session.IsZoneOpen(session.ZoneMap.ZoneAt(position));
        private bool LinkOpen(WalkLink link)
        {
            if (link.Signal != null && !link.Signal.isActiveAndEnabled) return false;
            if (link.Signal == null) return OpenForWalk(link.Destination) && DisasterDanger.Risk(link.Destination) < 0.05f;
            foreach (var point in link.Points)
                if (!OpenForWalk(point) || DisasterDanger.IsUrgent(point)) return false;
            return true;
        }

        internal WalkLink WalkPlan(int route, float along, float lookAhead, TrafficPedestrian walker, bool crossingOnly = false)
        {
            if (!linksByRoute.TryGetValue(route, out var options)) return null;
            WalkLink chosen = null;
            float nearest = lookAhead;
            foreach (var link in options)
            {
                if (crossingOnly && link.Signal == null) continue;
                float ahead = link.Entry.Along - along;
                if (ahead < -0.08f || ahead > nearest || !LinkOpen(link)) continue;
                if (link.Signal != null)
                {
                    if (crossingBays.TryGetValue((link.Signal, link.Side), out var waiting) && waiting != null
                        && waiting.OwnsWalkBay(link) && waiting != walker) continue;
                }
                else if (visits.TryGetValue(link.Destination, out var visitor) && visitor != null && visitor.OwnsWalkBay(link) && visitor != walker)
                    continue;
                chosen = link;
                nearest = ahead;
            }
            return chosen;
        }

        internal int NextTowardsWalkLink(int current, TrafficPedestrian walker)
        {
            if (DisasterDanger.Any) return -1; // evacuation's route choice always takes priority
            int chosen = -1;
            float threshold = 18f;
            foreach (int next in paths[current].next)
            {
                var edge = paths[next];
                if (edge.connector && edge.next.Length != 1) continue;
                int lane = edge.connector ? edge.next[0] : next;
                var plan = WalkPlan(lane, 0f, threshold, walker);
                if (plan == null) continue;
                float cost = plan.Entry.Along + (edge.connector ? edge.length : 0f);
                if (cost > threshold) continue;
                threshold = cost;
                chosen = next;
            }
            return chosen;
        }

        internal bool HasSignalAhead(int route, float along, float distance)
        {
            if (!linksByRoute.TryGetValue(route, out var options)) return false;
            foreach (var option in options)
                if (option.Signal != null && Mathf.Abs(option.Entry.Along - along) <= distance) return true;
            return false;
        }

        internal bool WalkLinkOpen(WalkLink link) => link != null && LinkOpen(link);
        internal bool ClaimWalkLink(WalkLink link, TrafficPedestrian walker)
        {
            if (!LinkOpen(link)) return false;
            if (link.Signal == null)
            {
                if (visits.TryGetValue(link.Destination, out var old) && old != null && old.OwnsWalkBay(link)) return false;
                visits[link.Destination] = walker;
            }
            else
            {
                var key = (link.Signal, link.Side);
                if (crossingBays.TryGetValue(key, out var old) && old != null && old.OwnsWalkBay(link)) return false;
                crossingBays[key] = walker;
            }
            return true;
        }

        internal void ReleaseWalkLink(WalkLink link, TrafficPedestrian walker)
        {
            if (link == null) return;
            if (link.Signal == null)
            {
                if (visits.TryGetValue(link.Destination, out var owner) && owner == walker) visits.Remove(link.Destination);
                return;
            }
            var key = (link.Signal, link.Side);
            if (crossingBays.TryGetValue(key, out var waiting) && waiting == walker) crossingBays.Remove(key);
        }

        internal static float CrossingSeconds(WalkLink link, float speed)
        {
            var points = link.Points;
            float bayMud = Mathf.Min(WetMudHazard.SpeedScaleAt(link.Bay), WetMudHazard.SpeedScaleAt(points[0]));
            float seconds = 0.8f + points.Length * Time.fixedDeltaTime
                + Vector3.Distance(link.Bay, points[0]) / Mathf.Max(0.15f, speed * bayMud);
            for (int i = 1; i < points.Length; i++)
            {
                float mud = Mathf.Min(WetMudHazard.SpeedScaleAt(points[i - 1]), WetMudHazard.SpeedScaleAt(points[i]));
                seconds += Vector3.Distance(points[i - 1], points[i]) / Mathf.Max(0.15f, speed * mud);
            }
            return seconds;
        }
    }
}
