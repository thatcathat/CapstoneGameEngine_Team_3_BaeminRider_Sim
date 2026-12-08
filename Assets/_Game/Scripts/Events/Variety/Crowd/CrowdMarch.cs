using UnityEngine;

namespace DeliveryRider
{
    // Something comes down the road at the rider in formation.
    // 46 festival parade: a wide float fills the middle of the road with dancers beside it; the float shoves the rider
    // aside, dancers can be punched out of the way to slip past, or the rider can go round along the pavement.
    // 85 public bikes: a single file of cyclists rides down the rider's lane; step aside, or punch the leader and the
    // ones behind pile into it.
    public sealed class CrowdMarch : CrowdHazard
    {
        private enum Phase { Ready, Marching, Spent }
        [Tooltip("Optional: the float (solid, cannot be punched), centred on the road.")]
        [SerializeField] private CrowdFigure lead;
        [SerializeField, Min(0.5f)] private float leadBuiltWidth = 4f;
        [SerializeField] private CrowdFigure[] members = System.Array.Empty<CrowdFigure>();
        [Tooltip("Per member: x = sideways (share of the road half width, + right of travel), y = metres behind the front.")]
        [SerializeField] private Vector2[] slots = System.Array.Empty<Vector2>();
        [Header("Test values")]
        [SerializeField, Min(0.1f)] private float speed = 3f;
        [Tooltip("They start this far ahead of the rider along the road.")]
        [SerializeField, Min(2f)] private float startAhead = 20f;
        [SerializeField, Min(0f)] private float minimumStartAhead = 9f;
        [Tooltip("The whole formation rides in the rider's lane (bikes) instead of the middle.")]
        [SerializeField] private bool aimAtRiderLane;
        [Tooltip("A knocked member trips the ones following it.")]
        [SerializeField] private bool domino;
        [SerializeField, Min(0f)] private float leadWidthShare = 0.75f;
        [SerializeField, Min(0f)] private float hitSpeed = 9f, hitLift = 5f;
        [SerializeField, Min(0.1f)] private float hitRecovery = 0.7f;
        [SerializeField, Min(0f)] private float catchUpSpeed = 4f;
        [SerializeField] private string startSound = "crowd_cheer", hitSound = "duck_hit", pileSound = "cargo_hit";
        private CrowdPolyline route;
        private Phase phase;
        private bool hidePending;
        private float head, direction, lane, end;
        private Collider leadShape;
        private bool[] appeared;

        protected override bool Setup()
        {
            if (members.Length == 0 && lead == null) return false;
            route = new CrowdPolyline(CrowdKit.RoadRoute(session, ground, spot, 16));
            if (route.Length < startAhead) return false;
            if (lead != null)
            {
                leadShape = lead.GetComponent<Collider>();
                lead.KnockOnPunch = false;
                var scale = lead.transform.localScale;
                lead.transform.localScale = new Vector3(Mathf.Max(1f, spot.halfWidth * 2f * leadWidthShare) / leadBuiltWidth, scale.y, scale.z);
                lead.Hide();
            }
            foreach (var member in members) member.Hide();
            appeared = new bool[members.Length];
            return true;
        }

        // Switching child objects while this one is being switched off is not allowed: end now, hide them on the next step.
        private void OnDisable() { if (phase == Phase.Marching) { phase = Phase.Spent; Spend(); hidePending = true; } }

        private void FixedUpdate()
        {
            if (hidePending) { hidePending = false; Finish(); }
            if (!Live) { if (phase == Phase.Marching && session.IsSettled) Finish(); return; }
            switch (phase)
            {
                case Phase.Ready:
                    if (MayStart) TryStart();
                    break;
                case Phase.Marching:
                    head += direction * speed * Time.fixedDeltaTime;
                    Formation();
                    if ((direction > 0f && head - Rear() > end) || (direction < 0f && head + Rear() < end)) Finish();
                    break;
                case Phase.Spent:
                    if (TryRearm(transform.position)) phase = Phase.Ready;
                    break;
            }
        }

        // Starts when the rider is on the road stretch, coming from the side the rider is heading toward.
        private void TryStart()
        {
            float off = route.Closest(RiderPosition, out float riderAlong);
            if (off > spot.halfWidth + 2f || !RiderLevel(transform.position, 4f)) return;
            route.Sample(riderAlong, out var forward);
            float heading = Vector3.Dot(rider.Velocity, forward);
            float toward = Mathf.Abs(heading) > 1f ? Mathf.Sign(heading) : (riderAlong < route.Length * 0.5f ? 1f : -1f);
            float start = Mathf.Clamp(riderAlong + toward * startAhead, 0f, route.Length);
            if (Mathf.Abs(start - riderAlong) < minimumStartAhead) return;
            head = start;
            direction = -toward;
            end = direction > 0f ? route.Length : 0f;
            var riderPoint = route.Sample(riderAlong, out _);
            lane = aimAtRiderLane ? Mathf.Clamp(Vector3.Dot(RiderPosition - riderPoint, Vector3.Cross(Vector3.up, forward * direction)), -(spot.halfWidth - 0.8f), spot.halfWidth - 0.8f) : 0f;
            phase = Phase.Marching;
            Note($"marching from {head:0} m toward the rider at {riderAlong:0} m");
            for (int i = 0; i < appeared.Length; i++) appeared[i] = false;
            if (lead != null) { var p = route.Sample(head, out var f); lead.Show(p, Quaternion.LookRotation(f * direction)); }
            Sound(startSound, route.Sample(head, out _));
        }

        private float Rear()
        {
            float rear = 0f;
            foreach (var s in slots) rear = Mathf.Max(rear, s.y);
            return rear + 1f;
        }

        private float SlotAlong(int i) => head - direction * (i < slots.Length ? slots[i].y : i * 2f);

        private Vector3 SlotPoint(int i, out Quaternion facing)
        {
            var slotValue = i < slots.Length ? slots[i] : new Vector2(0f, i * 2f);
            var point = route.Sample(SlotAlong(i), out var forward);
            var travel = forward * direction;
            facing = Quaternion.LookRotation(travel);
            var right = Vector3.Cross(Vector3.up, travel);
            return CrowdKit.Ground(ground, point + right * (lane + slotValue.x * spot.halfWidth));
        }

        private void Formation()
        {
            float now = Time.time;
            route.Sample(head, out var forward);
            var travel = forward * direction;
            if (lead != null && lead.Shown && (head < 0f || head > route.Length)) lead.Hide();
            if (lead != null && lead.Standing)
            {
                lead.MoveTo(route.Sample(head, out _), Quaternion.LookRotation(travel));
                lead.Pose(Mathf.Abs(Mathf.Sin(now * 3f)) * 0.05f, 0f);
                if (CrowdKit.Touches(riderShape, leadShape, 0.1f)) HitRider(lead.Feet, travel, hitSpeed, hitLift, hitRecovery, hitSound);
            }
            for (int i = 0; i < members.Length; i++)
            {
                var member = members[i];
                float along = SlotAlong(i);
                bool passed = direction > 0f ? along > route.Length : along < 0f;
                bool waiting = direction > 0f ? along < 0f : along > route.Length;
                if (passed) { member.Hide(); continue; }
                if (!member.Shown)
                {
                    if (waiting || appeared[i]) continue;
                    appeared[i] = true;
                    var spawn = SlotPoint(i, out var spawnFacing);
                    member.Show(spawn, spawnFacing);
                }
                if (!member.Standing) { if (domino) Trip(i, travel); continue; }
                var target = SlotPoint(i, out var facing);
                var feet = member.Feet;
                var delta = CrowdKit.Flat(target - feet);
                float step = (speed + catchUpSpeed) * Time.fixedDeltaTime;
                member.MoveTo(delta.magnitude <= step ? target : CrowdKit.Ground(ground, feet + delta.normalized * step), facing);
                member.Pose(Mathf.Abs(Mathf.Sin(now * 9f + i * 1.3f)) * 0.08f, 0f);
                if (CrowdKit.Touches(riderShape, member.Center, member.ContactRadius)) HitRider(member.Feet, travel, hitSpeed, hitLift, hitRecovery, hitSound);
            }
        }

        // A downed member trips the standing ones that run into it.
        private void Trip(int fallen, Vector3 travel)
        {
            var at = members[fallen].Feet;
            foreach (var other in members)
            {
                if (other == members[fallen] || !other.Standing || CrowdKit.FlatDistance(other.Feet, at) > 1.4f) continue;
                if (other.Knock(travel * 6f + Vector3.up * 4f)) Sound(pileSound, other.Feet);
            }
        }

        private void Finish()
        {
            if (lead != null) lead.Hide();
            foreach (var member in members) if (member != null) member.Hide();
            phase = Phase.Spent;
            Spend();
        }
    }
}
