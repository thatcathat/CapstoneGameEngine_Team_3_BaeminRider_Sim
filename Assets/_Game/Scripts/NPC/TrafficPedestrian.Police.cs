using UnityEngine;

namespace DeliveryRider
{
    // 경찰 단속: a walker with a PoliceOfficer. The rider's knocks are reported (hook in Launch); while the event has it
    // chase, it gets up and runs straight at the rider instead of walking its path (hook in FixedUpdate after the flight).
    public sealed partial class TrafficPedestrian
    {
        private PoliceOfficer police;
        private bool policeRan;

        public PoliceOfficer Police => police;
        // Flying from a hit the rider started (punch, body knock, bulldozer, or a chain from those).
        public bool IsRiderFlight => flying && playerFlight;

        public void BecomePolice(PoliceOfficer officer) => police = officer;

        // 신고 출동 (PoliceCrackdownEvent.Report.cs): the rider knocked an ordinary walker over. Only the first one hit, not
        // the ones its flight reaches.
        public static event System.Action<TrafficPedestrian> RiderKnocked;

        private void PoliceHit() => PoliceHit(chainDepth == 0);

        // first: the walker the rider hit itself. The bulldozer says so: without 도미노 its flight starts at the chain limit.
        private void PoliceHit(bool first)
        {
            if (police != null) police.ReportHit();
            else if (first) RiderKnocked?.Invoke(this);
        }

        private bool PoliceStep(float dt, bool detailed)
        {
            if (police == null) return false;
            if (!police.Chasing && !police.Posted)
            {
                if (!policeRan) return false;
                // The chase is over: back to the nearest sidewalk the usual way.
                policeRan = false;
                if (!returning) WalkToSidewalk();
                return true;
            }
            if (returning && Time.time < getUpStartedAt + getUpSeconds) return true;
            returning = needsSidewalk = false;
            policeRan = true;
            // At the checkpoint it walks back to its place in the line and faces down the street.
            var goal = police.Chasing ? police.Goal : police.Stand;
            var toward = Vector3.ProjectOnPlane(goal - body.position, Vector3.up);
            float distance = toward.magnitude;
            if (distance < 0.05f)
            {
                if (!police.Chasing && police.Facing.sqrMagnitude > 0.01f)
                    body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(police.Facing), turnSpeed * dt));
                return true;
            }
            var direction = toward / distance;
            float pace = police.Chasing ? police.RunSpeed : speed * 1.5f;
            float step = Mathf.Min(distance, pace * WetMudHazard.SpeedScaleAt(body.position) * dt);
            if (!detailed)
            {
                var next = body.position + direction * step;
                next.y = GroundHeight(next, body.position.y);
                body.MovePosition(next);
                body.MoveRotation(Quaternion.LookRotation(direction));
                return true;
            }
            // Round a walker or a post: straight first, then 45° and 80° to either side.
            foreach (float turn in new[] { 0f, 45f, -45f, 80f, -80f })
            {
                var way = Quaternion.Euler(0f, turn, 0f) * direction;
                var next = body.position + way * step;
                next.y = GroundHeight(next, body.position.y);
                if (!ClearMove(body.position, next)) continue;
                body.MovePosition(next);
                body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(direction), turnSpeed * dt));
                return true;
            }
            body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(direction), turnSpeed * dt));
            return true;
        }
    }
}
