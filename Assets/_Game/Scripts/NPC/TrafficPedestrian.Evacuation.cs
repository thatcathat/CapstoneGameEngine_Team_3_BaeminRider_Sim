using UnityEngine;

namespace DeliveryRider
{
    public sealed partial class TrafficPedestrian
    {
        [SerializeField, Min(0.1f)] private float evacuationSpeed = 4.5f;
        private bool evacuating, rejoiningAfterDisaster;
        private float evacuationUntil, nextEvacuationScan, nextEvacuationTurn, ordinarySpeed;

        private void UpdateEvacuation()
        {
            if (returning && Time.time < getUpStartedAt + getUpSeconds) return;
            if (Time.time < nextEvacuationScan) return;
            nextEvacuationScan = Time.time + 0.2f;
            bool threatened = DisasterDanger.TryGet(body.position, out var away);
            if (threatened) evacuationUntil = Time.time + DisasterDanger.SafeSeconds;
            else if (evacuating && crowdMember && DisasterDanger.SegmentCost(body.position, crowdHome) > 0.08f)
                evacuationUntil = Time.time + DisasterDanger.SafeSeconds;
            bool next = threatened || evacuating && Time.time < evacuationUntil;
            if (next && !evacuating)
            {
                ordinarySpeed = speed;
                if (anger != null) anger.Calm();
                // Crowd actors have been moving independently of the walking graph.
                if (crowdMember && network.FindReturn(body.position, this, out var lane, out var along, out _))
                { EndCrowdArrival(); path = lane; distance = along; returning = needsSidewalk = walkingHome = false; ResetAvoidance(); }
            }
            if (!next && evacuating)
            {
                speed = ordinarySpeed;
                if (crowdMember) { rejoiningAfterDisaster = true; WalkHomeToCentre(); }
            }
            evacuating = next;
            if (!evacuating) return;
            if (anger != null && anger.IsAngry) anger.Calm();
            if (!body.isKinematic)
            { body.linearVelocity = body.angularVelocity = Vector3.zero; SetWalking(); }
            speed = Mathf.Max(evacuationSpeed, ordinarySpeed * 2.5f);
            waitUntil = 0f; idleAt = Time.time + 5f;
            if (!threatened || returning || Time.time < nextEvacuationTurn) return;
            network.Sample(path, distance, out _, out var forward);
            // Reverse only when the path is clearly taking the walker back into danger.
            if (!network.Path(path).connector && Vector3.Dot(forward, away) < -0.2f)
            {
                TurnBack(network.Path(path)); waitUntil = 0f;
                nextEvacuationTurn = Time.time + 1f;
            }
        }
    }
}
