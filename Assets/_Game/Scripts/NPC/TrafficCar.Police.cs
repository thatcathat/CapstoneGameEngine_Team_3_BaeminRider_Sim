using UnityEngine;

namespace DeliveryRider
{
    // 경찰 단속 on cars. Cars the rider throws (차 받아치기, 불도저, a chain) are marked so a police officer or car they hit
    // counts as the rider's hit; the police car leaves its lane to ram the rider (hook at the top of FixedUpdate) and its
    // touch is the catch (hook in HitRider).
    public sealed partial class TrafficCar
    {
        private PoliceCruiser police;
        private readonly RaycastHit[] policeHits = new RaycastHit[16];

        public PoliceCruiser Police => police;
        public bool ThrownByRider { get; private set; }
        // The rider struck a car (its own throw or a chain it started); the crackdown listens for its car.
        public static event System.Action<TrafficCar> RiderStruck;

        public void BecomePolice(PoliceCruiser cruiser) => police = cruiser;

        public void ReportRiderStrike()
        {
            if (IsWrecked) ThrownByRider = true;
            RiderStruck?.Invoke(this);
        }

        private bool PoliceContact(RiderMotor rider) => police != null && police.Contact(rider);

        // 검문소: an ordinary car on either side stops short of the standing line (hook after the gap ahead in
        // FixedUpdate). Followed along its own route, so a car turning in at a junction stops as well; one already
        // touching the line when it went up drives on out of it.
        private const float CheckpointStopGap = 0.6f, CheckpointSampleStep = 0.5f;

        private float CheckpointRoom(float lookAhead)
        {
            if (police != null || !PoliceCrackdownEvent.TryGetLine(out var center, out var along, out float halfWidth)) return float.PositiveInfinity;
            float half = Length * 0.5f;
            var position = body.position;
            if (Vector3.ProjectOnPlane(position - center, Vector3.up).magnitude > lookAhead + halfWidth + Length) return float.PositiveInfinity;
            var cross = Vector3.Cross(Vector3.up, along);
            var heading = body.rotation * Vector3.forward;
            if (InCheckpoint(position + heading * half, center, along, cross, halfWidth)
                || InCheckpoint(position, center, along, cross, halfWidth)
                || InCheckpoint(position - heading * half, center, along, cross, halfWidth)) return float.PositiveInfinity;
            for (float ahead = half; ahead <= lookAhead + half; ahead += CheckpointSampleStep)
                if (RoutePoint(ahead, out var point) && InCheckpoint(point, center, along, cross, halfWidth))
                    return Mathf.Max(0f, ahead - half - CheckpointStopGap);
            return float.PositiveInfinity;
        }

        private static bool InCheckpoint(Vector3 point, Vector3 center, Vector3 along, Vector3 cross, float halfWidth)
        {
            var offset = point - center;
            return Mathf.Abs(offset.y) < 3f && Mathf.Abs(Vector3.Dot(offset, along)) <= PoliceCrackdownEvent.LineHalfDepth
                && Mathf.Abs(Vector3.Dot(offset, cross)) <= halfWidth + 0.5f;
        }

        // The point this far ahead of the car's centre on its lane, the planned next path and (after a connector) the
        // lane it leads to.
        private bool RoutePoint(float ahead, out Vector3 point)
        {
            point = Vector3.zero;
            int path = PathIndex;
            float at = Distance + ahead;
            for (int hop = 0; hop < 3 && path >= 0; hop++)
            {
                var lane = network.Path(path);
                if (at <= lane.length) { network.Sample(path, at, out point, out _); return true; }
                at -= lane.length;
                path = hop == 0 ? NextIndex : lane.IsConnector && lane.next.Length > 0 ? lane.next[0] : -1;
            }
            return false;
        }

        // Off the lanes for good: turns toward the goal at a capped rate, stops short of walls, throws walkers in the way.
        private bool PoliceStep(float dt, bool detailed)
        {
            if (police != null && police.Parked && !IsWrecked)
            {
                speed = 0f;
                body.MoveRotation(police.ParkRotation);
                return true;
            }
            if (police == null || !police.Chasing || IsWrecked || network == null) return false;
            if (PathIndex >= 0) { ReleasePlaces(); PathIndex = NextIndex = -1; }
            var session = network.Session;
            if (session != null && (session.IsPaused || session.IsSettled)) { speed = 0f; return true; }
            var forward = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Vector3.up).normalized;
            var toward = Vector3.ProjectOnPlane(police.Goal - body.position, Vector3.up);
            if (toward.sqrMagnitude > 0.01f)
                forward = Vector3.RotateTowards(forward, toward.normalized, police.TurnDegrees * Mathf.Deg2Rad * dt, 0f);
            float target = police.DriveSpeed * WetMudHazard.SpeedScaleAt(body.position);
            float reach = Length * 0.5f + speed * dt + 0.6f;
            var center = body.position + body.rotation * shape.center;
            int count = detailed ? Physics.SphereCastNonAlloc(center, shape.size.x * 0.4f, forward, policeHits, reach, obstacleMask, QueryTriggerInteraction.Ignore) : 0;
            for (int i = 0; i < count; i++)
                if (policeHits[i].rigidbody == null && policeHits[i].normal.y < 0.6f && !policeHits[i].collider.transform.IsChildOf(transform))
                    target = 0f;
            speed = Mathf.MoveTowards(speed, target, (target < speed ? braking : acceleration * 3f) * dt);
            float travel = speed * dt;
            if (detailed) HitPeopleAhead(travel);
            var next = body.position + forward * travel;
            if (Physics.Raycast(next + Vector3.up * 0.6f, Vector3.down, out var ground, 3f, obstacleMask, QueryTriggerInteraction.Ignore) && ground.rigidbody == null)
                next.y = ground.point.y;
            body.MovePosition(next);
            body.MoveRotation(Quaternion.LookRotation(forward, Vector3.up));
            if (brakeLights != null) brakeLights.enabled = target < speed;
            return true;
        }
    }
}
