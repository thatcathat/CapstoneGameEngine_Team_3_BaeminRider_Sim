using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // A road vehicle on the TrafficNetwork: follows lanes and junction connectors, keeps distance to the car ahead,
    // waits for junction reservations and for room on the exit lane. Each car drives at its own share of its kind's
    // cruise speed and may overtake a slower car on the oncoming lane (TrafficCar.Overtake.cs). No car slows or stops
    // for the rider, the map open or not (user choice 2026-12-05): touching the rider throws them by a bonnet bounce,
    // closing the map first if it is open. People in its way (walkers, crowd, the delivery recipient) are thrown by
    // the same bounce and the car drives on. Kinematic.
    [RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
    public sealed partial class TrafficCar : MonoBehaviour, ISimulationPriority
    {
        [Header("Driving (test values)")]
        [SerializeField, Min(0.1f)] private float cruiseSpeed = 12f;
        [SerializeField, Min(0.1f)] private float acceleration = 2.5f;
        [SerializeField, Min(0.1f)] private float braking = 7f;
        [SerializeField, Min(0.1f)] private float slopeSpeed = 9f;
        [SerializeField, Min(0.1f)] private float followGap = 2.5f;
        [Tooltip("Each car drives at cruiseSpeed times a factor drawn once between 1 - spread and 1 + spread (2026-12-05).")]
        [SerializeField, Range(0f, 0.9f)] private float cruiseSpread = 0.2f;
        [Header("Hitting the rider (test values)")]
        [Tooltip("Total rider launch speed cap, including upward motion. 11 is half the previous full-speed head-on cap of 22.")]
        [SerializeField, Min(1f)] private float maximumLaunchSpeed = 11f;
        [Tooltip("The front is treated as a bonnet sloping up by this angle, so the bounce itself throws the rider upward.")]
        [SerializeField, Range(0f, 60f)] private float bonnetAngle = 30f;
        [Tooltip("Normal-direction restitution before the launch speed cap: 0 follows the car, 1 gives a fully elastic bounce.")]
        [SerializeField, Range(0f, 1f)] private float restitution = 0.6f;
        [Tooltip("Share of the rider's own motion along the car's front (mostly sideways) kept through the hit.")]
        [SerializeField, Range(0f, 1f)] private float sideSpeedKeep = 0.5f;
        [Tooltip("Shortest time between two launches of the rider by this kind of car.")]
        [SerializeField, Min(0.05f)] private float relaunchInterval = 0.3f;
        [SerializeField] private LayerMask obstacleMask = ~0;
        [SerializeField] private Renderer bodyRenderer;
        [SerializeField] private Renderer brakeLights;
        [SerializeField] private GameObject[] modelVariants;
        private Renderer[] modelPaint;
        public void ConfigureModels(GameObject[] variants) => modelVariants = variants;
        public bool HasModelVariant => SelectModelVariant(0) != null;

        private GameObject SelectModelVariant(int seed)
        {
            if (modelVariants == null || modelVariants.Length == 0) return null;
            int first = (int)((uint)seed % (uint)modelVariants.Length);
            for (int i = 0; i < modelVariants.Length; i++)
            {
                var variant = modelVariants[(first + i) % modelVariants.Length];
                if (variant != null) return variant;
            }
            return null;
        }
        public const float JunctionStopMargin = 0.3f;
        private const float JunctionEntryClearance = 1f;
        // A car asks for the junction once within its stopping distance plus ReserveMargin of the line (4 m before
        // 2026-12-05). Before that it slows to the connector's cap, reaching it ApproachMargin short of where it would
        // ask at full speed, so a turning car holds the junction only from close by.
        private const float ReserveMargin = 1f, ApproachMargin = 2f;
        private struct JunctionClearance
        {
            public int junction;
            public float remaining;
        }
        private readonly Collider[] peopleHits = new Collider[16];
        private readonly List<JunctionClearance> clearingJunctions = new List<JunctionClearance>(2);
        private TrafficNetwork network;
        private Rigidbody body;
        private BoxCollider shape;
        private System.Random random;
        private float speed, cruiseScale = 1f;
        private Color paint = Color.white;
        private int heldJunction = -1;
        private SimulationUpdateGate simulation;
        private bool fullVisuals;
        bool ISimulationPriority.RequiresFullSimulation => IsWrecked || evacuating || overtaking || shift > 0f || fullVisuals;

        public int PathIndex { get; private set; } = -1;
        public int NextIndex { get; private set; } = -1;
        public float Distance { get; private set; }
        public float Speed => speed;
        // This car's own cruise speed: the kind's value times its drawn factor, so tuning cruiseSpeed still applies.
        public float Cruise => cruiseSpeed * cruiseScale;
        public Color PaintColor => paint;
        private float length = -1f;
        private WetMudHazard.GroundMotion mudMotion;
        public float Length => length > 0f ? length : length = GetComponent<BoxCollider>().size.z;

        public void Paint(Color color)
        {
            paint = color;
            if (bodyRenderer == null) return;
            var block = new MaterialPropertyBlock();
            bodyRenderer.GetPropertyBlock(block);
            block.SetColor("_BaseColor", color);
            bodyRenderer.SetPropertyBlock(block);
            if (modelPaint != null)
                foreach (var part in modelPaint) if (part != null) part.SetPropertyBlock(block);
        }

        public void Initialize(TrafficNetwork owner, int path, float distance, int randomSeed)
        {
            network = owner;
            random = new System.Random(randomSeed);
            var source = SelectModelVariant(randomSeed);
            if (source != null)
            {
                var instance = Instantiate(source, transform, false);
                bodywork = instance.transform;
                var painted = new List<Renderer>(2);
                foreach (var part in instance.GetComponentsInChildren<Renderer>())
                    if (part.name == "Body" || part.name == "SideMirror") painted.Add(part);
                modelPaint = painted.ToArray();
                Paint(paint);
            }
            cruiseScale = 1f + ((float)random.NextDouble() * 2f - 1f) * cruiseSpread;
            overtaker = random.NextDouble() < overtakeChance;
            body = GetComponent<Rigidbody>();
            shape = GetComponent<BoxCollider>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            PathIndex = path;
            Distance = distance;
            NextIndex = network.ChooseNext(path, random);
            network.Enter(this, path);
            network.Sample(path, distance, out var position, out var forward);
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up));
            speed = Cruise * 0.5f;
            DistanceAnimation.Configure(gameObject, network.Session);
        }

        private void FixedUpdate()
        {
            if (network == null) return;
            var session = network.Session;
            if (session != null && session.IsStreetStopped) { speed = 0f; return; }
            bool near = simulation.IsNear(session, body.position);
            fullVisuals = near;
            simulation.PhysicsDetail(body, near);
            if (!simulation.FixedStep(session, body.position, false, out float step)) return;
            if (IsWrecked)
            {
                // Off-screen wrecks finish through the normal cleanup/replacement path without more collisions.
                if (!near && sinkFrom < 0f) Sink();
                WreckStep();
                return;
            }
            if (PoliceStep(step, near)) return;
            if (PathIndex < 0) return;
            if (near)
            {
                if (UpdateEvacuation(step)) return;
            }
            else
            {
                EndOvertake();
                EndEvacuationTurn();
                evacuating = false;
            }
            // A meteor closure can leave a car with nowhere to go; never let it stop at the end of the lane.
            if (network.IsPathClosed(PathIndex) && !network.CanEscapeClosure(PathIndex))
            {
                network.NoExit(this);
                return;
            }
            // A path chosen before the closure may now be a closed dead end. Drop that plan and choose a usable exit.
            if (NextIndex >= 0 && network.IsPathClosed(NextIndex) && !network.CanEscapeClosure(NextIndex)) NextIndex = -1;
            if (NextIndex < 0 && !TryChooseOpenExit()) return;
            var path = network.Path(PathIndex);
            float half = Length * 0.5f;
            float stopping = speed * speed / (2f * braking);
            float lookAhead = Mathf.Max(8f, stopping + followGap + 6f);

            // Car ahead along the planned paths (an overtaken car alongside is passed by, not followed).
            float available = network.GapAhead(this, lookAhead, OvertakeIgnore) - followGap;
            available = Mathf.Min(available, CheckpointRoom(lookAhead)); // 경찰 검문소 (TrafficCar.Police.cs)

            // Junction ahead: slow to the connector's cap, then reserve it (the lane's front car only) and make sure the
            // exit lane has room, otherwise stop at the lane end.
            float approachCap = float.MaxValue;
            if (!path.IsConnector && NextIndex >= 0)
            {
                var connector = network.Path(NextIndex);
                float toStopLine = path.length - Distance - half - JunctionStopMargin;
                if (connector.IsConnector)
                    approachCap = Mathf.Max(network.SpeedLimit(NextIndex), Mathf.Sqrt(2f * braking * Mathf.Max(0f, toStopLine - ApproachMargin)));
                // An overtaker crossing on the oncoming connector: a reckless one barges in unreserved; a safe one asks
                // early for its connector and the oncoming one, and falls back behind the passed car if refused.
                bool crossing = connector.IsConnector && CrossingJunctionAhead;
                bool barging = crossing && reckless;
                float window = stopping + ReserveMargin + (crossing ? PassReserveLead : 0f);
                if (!barging && connector.IsConnector && toStopLine < window && heldJunction != connector.junction)
                {
                    int exitLane = connector.next.Length > 0 ? connector.next[0] : -1;
                    bool room = exitLane < 0 || network.HasEntryRoom(exitLane, this, followGap, JunctionEntryClearance, NextIndex);
                    // In line, the lane's front car asks; out of line, only an overtaker crossing the junction.
                    bool mayAsk = crossing || shift <= 0f && network.IsLaneHead(this);
                    int against = crossing ? network.Pair(NextIndex) : -1;
                    if (room && mayAsk && network.TryEnterJunction(connector.junction, this, NextIndex, against)) heldJunction = connector.junction;
                    else
                    {
                        // Waiting for exit room must not hold a place in the junction queue.
                        if (!room) network.LeaveJunction(connector.junction, this);
                        available = Mathf.Min(available, toStopLine);
                        // Refused through the first half of its early window, it keeps asking; after that it gives up.
                        if (crossing && toStopLine < stopping + ReserveMargin + PassReserveLead * 0.5f) aborting = true;
                    }
                }
            }

            network.Sample(PathIndex, Distance, out _, out var forward);
            float desired = Mathf.Min(Mathf.Min(DriveTarget * (evacuating ? evacuationSpeedScale : 1f), network.SpeedLimit(PathIndex)), approachCap);
            if (Mathf.Abs(forward.y) > 0.03f) desired = Mathf.Min(desired, slopeSpeed);
            if (near)
            {
                float axle = Length * 0.38f;
                network.Sample(PathIndex, Distance + axle, out var frontFeet, out _);
                network.Sample(PathIndex, Distance - axle, out var rearFeet, out _);
                desired *= mudMotion.AtAxles(frontFeet, rearFeet, step);
            }
            desired = Mathf.Min(desired, Mathf.Sqrt(2f * braking * Mathf.Max(0f, available)));
            speed = Mathf.MoveTowards(speed, desired, (desired < speed ? braking : acceleration) * step);
            float travel = Mathf.Clamp(Mathf.Min(speed * step, available), 0f, speed * step);
            if (travel < speed * step) speed = travel / step;
            if (near)
            {
                if (!evacuating) UpdateOvertake(step);
                HitPeopleAhead(travel);
                if (CheckHeadOn()) return;
            }
            Advance(travel);
            PlaceBody();
            if (near && brakeLights != null) brakeLights.enabled = desired < Cruise * 0.7f;
        }

        private void Advance(float travel)
        {
            ClearJunctionsAfterTravel(travel);
            Distance += travel;
            int guard = 0;
            while (Distance > network.Path(PathIndex).length && guard++ < 4)
            {
                if (NextIndex < 0) { Distance = network.Path(PathIndex).length; return; }
                Distance -= network.Path(PathIndex).length;
                bool leavingConnector = network.Path(PathIndex).IsConnector;
                // Never onto a connector out of line, except along a pass crossing the junction: an unfinished
                // overtake snaps back here.
                bool carry = CarriesOver(NextIndex);
                if (!carry) EndOvertake();
                network.Leave(this, PathIndex);
                PathIndex = NextIndex;
                network.Enter(this, PathIndex);
                // A car already inside the meteor closure may keep crossing closed paths until it finds an open exit.
                NextIndex = network.ChooseNext(PathIndex, random, network.IsPathClosed(PathIndex));
                if (carry) MoveOvertake(PathIndex);
                if (leavingConnector && heldJunction >= 0)
                {
                    // Distance includes this step's overshoot beyond the connector's end.
                    float remaining = Length * 0.5f + JunctionStopMargin - Distance;
                    if (remaining > 0f)
                        clearingJunctions.Add(new JunctionClearance { junction = heldJunction, remaining = remaining });
                    else network.LeaveJunction(heldJunction, this);
                    heldJunction = -1;
                }
            }
        }

        // A closure can leave a car with no open exit. Retry one; a car already inside the closure may keep crossing
        // closed paths to reach the boundary. If no selectable exit exists, the network replaces it.
        private bool TryChooseOpenExit()
        {
            int next = network.ChooseNext(PathIndex, random, network.IsPathClosed(PathIndex));
            if (next >= 0) { NextIndex = next; return true; }
            network.NoExit(this);
            return false;
        }

        private void ClearJunctionsAfterTravel(float travel)
        {
            for (int i = clearingJunctions.Count - 1; i >= 0; i--)
            {
                var clearance = clearingJunctions[i];
                clearance.remaining -= travel;
                if (clearance.remaining <= 0f)
                {
                    network.LeaveJunction(clearance.junction, this);
                    clearingJunctions.RemoveAt(i);
                }
                else clearingJunctions[i] = clearance;
            }
        }

        // On the lane, or moved across toward the oncoming lane while overtaking; it faces the way it actually moves.
        private void PlaceBody()
        {
            network.Sample(PathIndex, Distance, out var position, out var forward);
            position += OvertakeOffset(position);
            var move = Vector3.ProjectOnPlane(position - body.position, Vector3.up);
            var facing = forward;
            if (shift > 0f && shift < 1f && move.sqrMagnitude > 0.0004f)
            {
                facing = move.normalized;
                facing.y = forward.y;
            }
            body.MovePosition(position);
            body.MoveRotation(Quaternion.LookRotation(facing, Vector3.up));
        }

        private static bool IsRider(Rigidbody other) => other != null && other.TryGetComponent<RiderMotor>(out _);

        // Every contact the car can bounce the rider off throws them (no car stops for the rider). An open map closes
        // first, so the rider flies like in any car accident; a side scrape neither throws nor closes it.
        private void OnCollisionEnter(Collision collision)
        {
            if (IsWrecked) { WreckContact(collision); return; }
            HitRider(collision);
        }

        private void OnCollisionStay(Collision collision)
        {
            if (!IsWrecked) HitRider(collision);
        }

        private void HitRider(Collision collision)
        {
            if (!IsRider(collision.rigidbody)) return;
            var rider = collision.rigidbody.GetComponent<RiderMotor>();
            if (PoliceContact(rider)) return;
            if (!TryBounce(rider, collision, speed, out var launch)) return;
            if (network != null && network.Session != null) network.Session.CloseMapForAccident();
            if (rider.TryTrafficRelaunch(launch, 1.1f, relaunchInterval, this))
            {
                RiderIncidentVfx.PlayVehicleHit(rider, collision, launch);
                Jolt();
            }
        }

        // Walking people are kinematic like the car, so no collision event would ever tell it about them: every step the
        // car checks the strip its front is about to sweep (this step's travel plus a margin, so a fast car cannot pass
        // over anyone between two steps) and throws whoever is there. No braking, no stop.
        // Non-allocating query; components are looked up only on bodies found in the strip.
        private readonly ImpactAttack roadImpact = new ImpactAttack();
        private void HitPeopleAhead(float travel)
        {
            if (speed < 1f || !simulation.IsNear(network.Session, body.position)) return;
            roadImpact.Begin();
            var forward = body.rotation * Vector3.forward;
            float depth = travel + 0.4f;
            var center = body.position + body.rotation * shape.center + forward * (Length * 0.5f + depth * 0.5f - 0.2f);
            var half = new Vector3(shape.size.x * 0.5f, shape.size.y * 0.5f, depth * 0.5f);
            int count = Physics.OverlapBoxNonAlloc(center, half, peopleHits, body.rotation, obstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var other = peopleHits[i].attachedRigidbody;
                if (other == null || other == body || !ImpactAttack.CanReceive(other)) continue;
                if (!Bounce(other.position, other.isKinematic ? Vector3.zero : other.linearVelocity, other.position - body.position, speed, out var launch)) continue;
                if (roadImpact.TryHit(this, ImpactAttack.Owner(other), ImpactKind.Traffic, peopleHits[i].bounds.ClosestPoint(center), launch))
                    AudioManager.Instance?.PlaySFX3D("vehicle_hit", other.position);
            }
        }

        // The rider bounces off the car like off a much heavier body whose front is a bonnet sloping up by
        // bonnetAngle: along that sloped normal it leaves at (1 + restitution) times the car's speed plus
        // restitution times any speed it ran in with, so the hit throws it up as well as away; sideSpeedKeep of
        // its motion along the front is kept. Motion away from the car (being pushed) does not soften the
        // bounce, so a pushed rider is thrown clear.
        private bool TryBounce(RiderMotor rider, Collision collision, float carSpeed, out Vector3 launch)
            => Bounce(rider.transform.position, rider.ContactVelocity,
                collision.contactCount > 0 ? collision.GetContact(0).normal : Vector3.zero, carSpeed, out launch);

        // The same bounce for anyone: the rider, a walker or the recipient.
        private bool Bounce(Vector3 target, Vector3 targetVelocity, Vector3 contactNormal, float carSpeed, out Vector3 launch)
        {
            launch = Vector3.zero;
            var toTarget = Vector3.ProjectOnPlane(target - body.position, Vector3.up);
            var flat = Vector3.ProjectOnPlane(contactNormal, Vector3.up);
            if (flat.sqrMagnitude < 0.0001f) flat = toTarget;
            flat.Normalize();
            if (Vector3.Dot(flat, toTarget) < 0f) flat = -flat;
            var carVelocity = transform.forward * carSpeed;
            // A side scrape, or a car crawling, does not throw anyone.
            if (Vector3.Dot(carVelocity, flat) < 1f) return false;
            float slope = bonnetAngle * Mathf.Deg2Rad;
            var normal = flat * Mathf.Cos(slope) + Vector3.up * Mathf.Sin(slope);
            float carAlong = Vector3.Dot(carVelocity, normal);
            var ownVelocity = Vector3.ProjectOnPlane(targetVelocity, Vector3.up);
            float ownAlong = Vector3.Dot(ownVelocity, normal);
            float approach = Mathf.Min(ownAlong, 0f);
            var alongFront = (ownVelocity - normal * ownAlong) * sideSpeedKeep;
            launch = Vector3.ClampMagnitude(alongFront + normal * ((1f + restitution) * carAlong - restitution * approach), maximumLaunchSpeed);
            return true;
        }

        private void OnDisable() => ReleasePlaces();

        // Gives back the lane and every junction place this car holds or is clearing, and any overtake it is in.
        private void ReleasePlaces()
        {
            EndEvacuationTurn();
            if (network == null) return;
            EndOvertake();
            network.Leave(this, PathIndex);
            if (heldJunction >= 0) network.LeaveJunction(heldJunction, this);
            foreach (var clearance in clearingJunctions) network.LeaveJunction(clearance.junction, this);
            clearingJunctions.Clear();
            heldJunction = -1;
        }
    }
}
