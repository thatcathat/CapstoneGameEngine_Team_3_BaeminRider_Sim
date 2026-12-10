using UnityEngine;

namespace DeliveryRider
{
    // Overtaking and head-on crashes (user choice 2026-12-05, numbers are test values). Lanes run one per direction, so
    // a car stuck behind a clearly slower cruiser borrows the oncoming lane: it stays booked on its own lane (distance,
    // occupants, junctions) and only its body moves across, then back once it is returnGap ahead. It starts only where
    // the whole pass fits before a stop zone, with no signal line on the way, one leader at a time, nobody else
    // overtaking on the roads it uses, and (unless reckless) no oncoming car able to reach the stretch in time. A safe
    // overtaker is listed on the oncoming lane, so oncoming cars stop short of it, and it gives up when one comes. A
    // reckless one (recklessChance per pass) checks nothing and is not listed: meeting an oncoming car throws both.
    // Across a junction (user choice 2026-12-05): when the pass does not fit in the lane, it may run on through a
    // straight connector that has an oncoming straight partner, onto the next lane, if the car ahead goes the same way;
    // the body then follows the oncoming connector and moves back only on the next lane. A safe overtaker reserves its
    // own connector and the oncoming one against its flow; a reckless one barges in unreserved and is thrown together
    // with any car its body meets inside the junction, crossing traffic included.
    public sealed partial class TrafficCar
    {
        [Header("Overtaking (test values)")]
        [Tooltip("Chance, drawn once per car, that it overtakes at all (the installer sets 0 for the bus).")]
        [SerializeField, Range(0f, 1f)] private float overtakeChance = 1f;
        [Tooltip("Chance, drawn per pass, that the pass is reckless: no oncoming check, no giving way, no junction reservation, crashes.")]
        [SerializeField, Range(0f, 1f)] private float recklessChance = 0.3f;
        [Tooltip("The car ahead must cruise at least this much slower (m/s).")]
        [SerializeField, Min(0f)] private float overtakeSpeedMargin = 2f;
        [Tooltip("Speed while passing, as a share of this car's cruise speed (never above the caps of the paths it uses).")]
        [SerializeField, Min(1f)] private float overtakeBoost = 1.2f;
        [Tooltip("Starts when the car ahead is this close beyond the following gap (m).")]
        [SerializeField, Min(0f)] private float overtakeTriggerGap = 6f;
        [Tooltip("Moves back once its rear is this far ahead of the passed car's front (m).")]
        [SerializeField, Min(0f)] private float returnGap = 3f;
        [SerializeField, Min(0.1f)] private float laneChangeSeconds = 0.5f;
        [Header("Head-on crash (test values)")]
        [Tooltip("Each car flies back at this share of the closing speed (the two velocities' difference).")]
        [SerializeField, Min(0f)] private float headOnThrowPerSpeed = 0.4f;
        [SerializeField, Min(0f)] private float headOnLiftPerSpeed = 0.25f;
        [SerializeField] private Vector2 headOnSpinTurns = new Vector2(1f, 3f);
        [Tooltip("Debris and smoke where two cars meet head-on.")]
        [SerializeField] private CarCrashEffect crashEffect;

        private const int OvertakeScanInterval = 5;
        private const float AbortSlowdown = 3f, RetreatSpeed = 3f, StuckSeconds = 1f, MinimumGain = 0.5f, HeadOnReach = 25f;
        // A safe overtaker crossing a junction asks for it this much earlier than a car in line, to fall back in time.
        private const float PassReserveLead = 8f;
        private readonly Collider[] carHits = new Collider[8];
        private bool overtaker, overtaking, reckless, returning, aborting;
        private TrafficCar leader;
        private float overtakeSpeed, overtakeEnd, shift, stuckFor;
        private int overtakeLane = -1, overtakeScan;
        // The pass route: the lane it started on and, across a junction, the straight connector and the lane after it
        // (-1 otherwise). overtakeEnd is measured along this route from the start lane's beginning.
        private int routeStart = -1, routeConnector = -1, routeExit = -1;

        public bool Overtaking => overtaking;
        // Body moved toward the oncoming lane: not a car in line for the junction queue.
        public bool OutOfLine => evacuationTurning || overtaking && shift > 0f;
        public CarCrashEffect CrashEffect => crashEffect;

        // The oncoming connector a safe overtaker will cross the junction on, while it may still ask for it.
        public int JunctionAgainst => overtaking && !reckless && !aborting && !returning && routeConnector >= 0 && PathIndex == routeStart
            ? network.Pair(routeConnector) : -1;

        // Passing: the passing speed; falling back after giving up: slower than the car it tried to pass.
        private float DriveTarget => !overtaking || returning ? Cruise
            : aborting ? (leader != null ? Mathf.Max(0f, leader.Speed - AbortSlowdown) : Cruise) : overtakeSpeed;

        // The car being passed is beside, not ahead; everything beyond it still counts.
        private TrafficCar OvertakeIgnore => overtaking && !aborting && !returning ? leader : null;

        // Out of line and about to cross the junction ahead on the oncoming connector.
        private bool CrossingJunctionAhead => overtaking && !aborting && !returning && shift > 0f
            && routeConnector >= 0 && PathIndex == routeStart && NextIndex == routeConnector;

        private int RouteLast => routeExit >= 0 ? routeExit : routeStart;

        // Where a path of the route begins, measured along the route; -1 when the path is not on it.
        private float RouteOffset(int path)
        {
            if (path < 0) return -1f;
            if (path == routeStart) return 0f;
            float start = network.Path(routeStart).length;
            if (path == routeConnector) return start;
            if (path == routeExit) return start + network.Path(routeConnector).length;
            return -1f;
        }

        private bool TryRoutePosition(TrafficCar car, out float position)
        {
            float offset = RouteOffset(car.PathIndex);
            position = offset + car.Distance;
            return offset >= 0f;
        }

        private void UpdateOvertake(float step)
        {
            if (!overtaking)
            {
                if (overtaker && ++overtakeScan >= OvertakeScanInterval) { overtakeScan = 0; TryStartOvertake(); }
                return;
            }
            float half = Length * 0.5f;
            TryRoutePosition(this, out float mine);
            float theirs = 0f;
            bool leaderGone = leader == null || leader.IsWrecked || !TryRoutePosition(leader, out theirs);
            if (!returning && !aborting)
            {
                // Across a junction it moves back only on the lane after it.
                bool mayReturn = routeExit < 0 || PathIndex == routeExit;
                if (mayReturn && (leaderGone || (mine - half) - (theirs + leader.Length * 0.5f) >= returnGap)) returning = true;
                // Out of lane before the stop zone, the passed car speeding up, or (safe passes only) an oncoming car.
                else if (PathIndex == RouteLast && Distance + half >= StopZoneStart(network.Path(PathIndex).length, overtakeSpeed)
                    || !leaderGone && overtakeSpeed - leader.Speed < MinimumGain
                    || !reckless && !RouteOncomingClear())
                    aborting = true;
            }
            if (aborting && !returning)
            {
                // Fall back behind the passed car, then move in; stuck beside it (it stopped), back off slowly.
                if (leaderGone || mine + half <= theirs - leader.Length * 0.5f - 0.5f) returning = true;
                else if (speed < 0.3f && (stuckFor += step) > StuckSeconds) Distance = Mathf.Max(half, Distance - RetreatSpeed * step);
            }
            shift = Mathf.MoveTowards(shift, returning ? 0f : 1f, step / laneChangeSeconds);
            if (returning && shift <= 0f) EndOvertake();
        }

        // The rest of the route, path by path, against the oncoming cars that could reach it in the time left.
        private bool RouteOncomingClear()
        {
            float seconds = RemainingSeconds();
            int path = PathIndex;
            float from = Distance;
            for (int i = 0; i < 3 && path >= 0; i++)
            {
                bool last = path == RouteLast;
                float to = last ? overtakeEnd - RouteOffset(path) : network.Path(path).length;
                if (!network.OncomingClear(path, from, Mathf.Max(from, to), seconds, this)) return false;
                if (last) return true;
                path = path == routeStart ? routeConnector : path == routeConnector ? routeExit : -1;
                from = 0f;
            }
            return true;
        }

        private void TryStartOvertake()
        {
            var path = network.Path(PathIndex);
            if (path.IsConnector || IsWrecked) return;
            int pair = network.Pair(PathIndex);
            if (pair < 0 || !network.IsPathOpen(pair) || network.OvertakingNear(PathIndex)) return;
            if (!network.LeaderAhead(this, out var lead, out float gap) || gap - followGap > overtakeTriggerGap) return;
            // Only a car cruising clearly slower, not one held up by a stop line, a queue or the car ahead of it.
            if (lead.Overtaking || lead.Cruise > Cruise - overtakeSpeedMargin || lead.Speed < lead.Cruise * 0.8f) return;
            network.Sample(PathIndex, Distance, out _, out var forward);
            float pass = Mathf.Min(Cruise * overtakeBoost, network.SpeedLimit(PathIndex));
            if (Mathf.Abs(forward.y) > 0.03f) pass = Mathf.Min(pass, slopeSpeed);
            float span = gap + lead.Length + Length + returnGap;
            if (pass - lead.Speed < MinimumGain) return;
            float seconds = span / (pass - lead.Speed);
            // The move out happens while closing in on the car ahead; only the move back adds distance (relaxed
            // 2026-12-05: counting both left no lane long enough to pass on).
            float end = Distance + pass * seconds + laneChangeSeconds * pass;
            int connector = -1, exit = -1;
            if (end > StopZoneStart(path.length, pass) || network.HasSignalStop(PathIndex, Distance, end))
            {
                // Too long for this lane: try running on across the junction ahead.
                if (!TryPlanAcross(lead, gap, ref pass, out seconds, out end, out connector, out exit)) return;
            }
            else if (!network.ClearAhead(lead, returnGap + Length + followGap)) return;
            bool rash = random.NextDouble() < recklessChance;
            int against = connector >= 0 ? network.Pair(connector) : -1;
            if (!rash)
            {
                routeStart = PathIndex; routeConnector = connector; routeExit = exit;
                bool clear = OncomingClearAlong(end, seconds + laneChangeSeconds)
                    && (connector < 0 || network.CanEnterNow(network.Path(connector).junction, connector, against));
                routeStart = routeConnector = routeExit = -1;
                if (!clear) return;
            }
            overtaking = true;
            reckless = rash;
            returning = aborting = false;
            leader = lead;
            overtakeSpeed = pass;
            overtakeEnd = end;
            overtakeLane = PathIndex;
            routeStart = PathIndex;
            routeConnector = connector;
            routeExit = exit;
            stuckFor = 0f;
            SetRouteOvertaking(true);
            // Oncoming cars stop short of a safe overtaker; a reckless one is invisible to them.
            if (!reckless) network.CrossOver(this, overtakeLane);
        }

        // The lane ahead runs through a straight connector with an oncoming straight partner onto a paired lane, the
        // car ahead takes that connector too, and the pass (at the lowest cap on the way) ends on the next lane before
        // its stop zone with no signal line, nobody on the connector or the next lane's stretch, and nobody else passing.
        private bool TryPlanAcross(TrafficCar lead, float gap, ref float pass, out float seconds, out float end, out int connector, out int exit)
        {
            seconds = end = 0f;
            connector = NextIndex;
            exit = -1;
            if (connector < 0 || lead.NextIndex != connector) return false;
            var through = network.Path(connector);
            if (!through.IsConnector || !TrafficNetwork.IsStraight(through) || through.next.Length != 1) return false;
            int against = network.Pair(connector);
            exit = through.next[0];
            if (against < 0 || network.Pair(exit) < 0 || !network.IsPathOpen(exit) || !network.IsPathOpen(network.Pair(exit))) return false;
            if (network.OvertakingNear(connector) || network.OvertakingNear(exit)) return false;
            pass = Mathf.Min(pass, Mathf.Min(network.SpeedLimit(connector), network.SpeedLimit(exit)));
            float gain = pass - lead.Speed;
            if (gain < MinimumGain) return false;
            seconds = (gap + lead.Length + Length + returnGap) / gain;
            float lane = network.Path(PathIndex).length, before = lane + through.length;
            // It stays out until it is on the next lane, then needs a lane change's distance to move back.
            end = Mathf.Max(Distance + pass * seconds, before) + laneChangeSeconds * pass;
            float onExit = end - before;
            if (onExit > StopZoneStart(network.Path(exit).length, pass)) return false;
            if (network.HasSignalStop(PathIndex, Distance, lane) || network.HasSignalStop(exit, 0f, onExit)) return false;
            return network.ClearAhead(lead, float.PositiveInfinity) && network.PathEmptyBefore(connector, through.length, null)
                && network.PathEmptyBefore(exit, onExit + Length + followGap, null);
        }

        // Safe passes only: no oncoming car on any path of the planned route (set before calling) can reach it in time.
        private bool OncomingClearAlong(float end, float seconds)
        {
            int path = routeStart;
            float from = Distance;
            for (int i = 0; i < 3 && path >= 0; i++)
            {
                bool last = path == RouteLast;
                float to = last ? end - RouteOffset(path) : network.Path(path).length;
                if (!network.OncomingClear(path, from, Mathf.Max(from, to), seconds, this)) return false;
                if (last) return true;
                path = path == routeStart ? routeConnector : path == routeConnector ? routeExit : -1;
                from = 0f;
            }
            return true;
        }

        private float RemainingSeconds()
        {
            TryRoutePosition(this, out float mine);
            return Mathf.Max(0f, overtakeEnd - mine) / Mathf.Max(1f, overtakeSpeed);
        }

        // Where the lane's stop zone begins: beyond it the car must be back in line to stop at the end.
        private float StopZoneStart(float laneLength, float atSpeed)
            => laneLength - Length * 0.5f - JunctionStopMargin - (atSpeed * atSpeed / (2f * braking) + 4f);

        // Every path of the route counts as passed on, so nobody starts another pass onto it meanwhile.
        private void SetRouteOvertaking(bool on)
        {
            network.SetOvertaking(routeStart, on);
            if (routeConnector >= 0) network.SetOvertaking(routeConnector, on);
            if (routeExit >= 0) network.SetOvertaking(routeExit, on);
        }

        // Moving on to the next path while out of line: only along the route, which a junction pass continues on.
        private bool CarriesOver(int next) => overtaking && shift > 0f && next >= 0 && (next == routeConnector || next == routeExit);

        private void MoveOvertake(int path)
        {
            if (!reckless) network.CrossBack(this, overtakeLane);
            overtakeLane = path;
            if (!reckless) network.CrossOver(this, overtakeLane);
        }

        // Back in line at once (lane change, throw, removal).
        private void EndOvertake()
        {
            if (!overtaking) { shift = 0f; return; }
            if (network != null && overtakeLane >= 0)
            {
                network.CrossBack(this, overtakeLane);
                SetRouteOvertaking(false);
            }
            overtaking = reckless = returning = aborting = false;
            leader = null;
            overtakeLane = routeStart = routeConnector = routeExit = -1;
            shift = 0f;
        }

        // Toward the paired oncoming path at the matching spot, eased in and out.
        private Vector3 OvertakeOffset(Vector3 onLane)
        {
            if (shift <= 0f || overtakeLane < 0 || overtakeLane != PathIndex) return Vector3.zero;
            int pair = network.Pair(PathIndex);
            if (pair < 0) return Vector3.zero;
            network.Sample(pair, network.PairDistance(PathIndex, Distance), out var across, out _);
            return Vector3.ProjectOnPlane(across - onLane, Vector3.up) * Mathf.SmoothStep(0f, 1f, shift);
        }

        // A reckless overtaker out of line looks just ahead of its real body for a car coming the other way. The strip
        // covers both cars' travel in one step, so they cannot pass through each other unseen. Inside a junction it
        // entered unreserved, its whole body counts too and any car not running alongside it is hit, crossing ones
        // included. Non-allocating.
        private bool CheckHeadOn()
        {
            if (!overtaking || !reckless || shift <= 0f) return false;
            bool barging = PathIndex == routeConnector;
            var forward = body.rotation * Vector3.forward;
            float depth = (speed + HeadOnReach) * Time.fixedDeltaTime + 0.4f;
            float back = barging ? Length + 0.3f : 0f;
            var center = body.position + body.rotation * shape.center + forward * (Length * 0.5f + (depth - back) * 0.5f);
            var half = new Vector3(shape.size.x * 0.5f + (barging ? 0.15f : 0f), shape.size.y * 0.5f, (depth + back) * 0.5f);
            int count = Physics.OverlapBoxNonAlloc(center, half, carHits, body.rotation, obstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var other = carHits[i].attachedRigidbody;
                if (other == null || other == body || !other.TryGetComponent<TrafficCar>(out var car) || car.IsWrecked || car == leader) continue;
                float facing = Vector3.Dot(car.transform.forward, forward);
                if (facing >= (barging ? 0.5f : -0.5f)) continue;
                HeadOn(car);
                return true;
            }
            return false;
        }

        // Both cars fly back and apart at a share of the closing speed, spinning; debris, smoke and a crash where they met.
        private void HeadOn(TrafficCar other)
        {
            float closing = (transform.forward * speed - other.transform.forward * other.speed).magnitude;
            var point = (body.position + other.body.position) * 0.5f + Vector3.up;
            var myColour = paint;
            var theirColour = other.paint;
            Throw(this, other, closing);
            Throw(other, this, closing);
            var fx = IncidentFx.For(this);
            if (fx != null) fx.PlayCarCrash(point, myColour, theirColour);
            else if (crashEffect != null)
            {
                Collider riderCollider = null;
                if (network.Session != null && network.Session.Player != null) riderCollider = network.Session.Player.GetComponent<Collider>();
                Instantiate(crashEffect, point, Quaternion.identity).Burst(point, myColour, theirColour, riderCollider);
            }
            AudioManager.Instance?.PlaySFX3D("car_head_on", point);
        }

        private static void Throw(TrafficCar car, TrafficCar from, float closing)
        {
            var forward = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up).normalized;
            var away = Vector3.ProjectOnPlane(car.body.position - from.body.position, Vector3.up);
            var side = Vector3.ProjectOnPlane(away, forward);
            if (side.sqrMagnitude < 0.0001f) side = Vector3.Cross(Vector3.up, forward) * (car.random.NextDouble() < 0.5 ? -1f : 1f);
            var direction = (-forward * 0.8f + side.normalized * 0.6f).normalized;
            var axis = new Vector3((float)car.random.NextDouble() * 2f - 1f, (float)car.random.NextDouble() * 2f - 1f, (float)car.random.NextDouble() * 2f - 1f);
            if (axis.sqrMagnitude < 0.01f) axis = Vector3.right;
            float turns = Mathf.Lerp(car.headOnSpinTurns.x, car.headOnSpinTurns.y, (float)car.random.NextDouble());
            car.headOnWreck = true;
            car.TryThrow(direction * (closing * car.headOnThrowPerSpeed) + Vector3.up * (closing * car.headOnLiftPerSpeed), axis.normalized * (turns * 2f * Mathf.PI));
        }
    }
}
