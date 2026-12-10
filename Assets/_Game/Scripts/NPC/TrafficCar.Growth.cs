using UnityEngine;

namespace DeliveryRider
{
    // ◆ 연쇄 펀치 on cars: a punched walker flying into a car throws it (the existing wreck flight). With a link left
    // over (rank 2) the thrown car sets off the next car or manhole it touches in turn.
    public sealed partial class TrafficCar : IChainTriggerable, IChainCarrier
    {
        private int wreckChainLinks;
        private Object wreckChainLast;
        public int ChainLinksLeft => IsWrecked ? wreckChainLinks : 0;

        public bool TryChainTrigger(Vector3 velocity, int onward, Component origin)
        {
            var session = network != null ? network.Session : null;
            if (session == null || session.IsPaused || session.IsSettled) return false;
            var s = session.GrowthSettings;
            var along = Vector3.ProjectOnPlane(velocity, Vector3.up);
            along = along.sqrMagnitude > 0.0001f ? along.normalized : transform.right;
            if (!TryThrow(along * s.ChainCarSpeed + Vector3.up * s.ChainCarLift, Random.onUnitSphere * 5f)) return false;
            wreckChainLinks = Mathf.Max(0, onward);
            wreckChainLast = origin;
            ReportRiderStrike();
            AudioManager.Instance?.PlaySFX3D("vehicle_hit", body.position);
            return true;
        }

        public void ContinueChain(Vector3 velocity, int onward, Object from)
        {
            if (!IsWrecked || body == null || body.isKinematic) return;
            body.linearVelocity = velocity;
            wreckChainLinks = Mathf.Max(0, onward);
            wreckChainLast = from;
        }

        // Each physics step of a thrown car that still carries a link.
        private void PassWreckChain()
        {
            if (wreckChainLinks <= 0 || body == null || body.isKinematic || shape == null || !shape.enabled
                || body.linearVelocity.magnitude < wreckKnockSpeed) return;
            int onward = wreckChainLinks - 1;
            wreckChainLinks = 0;
            var center = body.position + body.rotation * shape.center;
            var half = shape.size * 0.5f + Vector3.one * 0.3f;
            if (ChainLinks.PassBox(center, half, body.rotation, body.linearVelocity, onward, this, wreckChainLast) == null)
                wreckChainLinks = onward + 1;
        }
    }
}
