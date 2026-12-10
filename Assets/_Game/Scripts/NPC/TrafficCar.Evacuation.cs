using UnityEngine;

namespace DeliveryRider
{
    public sealed partial class TrafficCar
    {
        [SerializeField, Min(1f)] private float evacuationSpeedScale = 1.3f;
        private bool evacuationTurning, evacuating;
        private float nextDangerScan, escapeUntil, evacuationTurnTime, evacuationTurnDistance, nextTurnAttempt;
        private int evacuationLane = -1, evacuationExit = -1;
        private Vector3 escapeDirection, evacuationFrom, evacuationTo, evacuationForward;
        private readonly Collider[] evacuationHits = new Collider[24];

        private bool UpdateEvacuation(float step)
        {
            if (evacuationTurning) { StepEvacuationTurn(step); return true; }
            if (Time.time >= nextDangerScan)
            {
                nextDangerScan = Time.time + 0.25f;
                if (DisasterDanger.TryGet(body.position, out var away))
                {
                    escapeUntil = Time.time + DisasterDanger.SafeSeconds;
                    if (!evacuating || Time.time >= nextTurnAttempt) escapeDirection = away;
                    if (!evacuating)
                    {
                        EndOvertake();
                        if (heldJunction < 0 && !network.Path(PathIndex).IsConnector)
                            NextIndex = network.ChooseNext(PathIndex, random, network.IsPathClosed(PathIndex));
                    }
                }
                evacuating = Time.time < escapeUntil;
            }
            if (!evacuating) return false;
            network.Sample(PathIndex, Distance, out _, out var forward);
            if (Vector3.Dot(forward, escapeDirection) > -0.25f || network.Path(PathIndex).IsConnector) return false;
            // Near a junction, use its existing connectors/reservations to choose the escape road.
            float margin = Length + 3f;
            if (Distance < margin || network.Path(PathIndex).length - Distance < margin) return false;
            speed = Mathf.MoveTowards(speed, 0f, braking * step);
            if (speed > 0.2f)
            { HitPeopleAhead(speed * step); Advance(speed * step); PlaceBody(); return true; }
            TryEvacuationTurn(forward);
            return true;
        }

        private void TryEvacuationTurn(Vector3 forward)
        {
            if (Time.time < nextTurnAttempt) return;
            nextTurnAttempt = Time.time + 0.5f;
            int pair = network.Pair(PathIndex);
            if (pair < 0 || !network.IsPathOpen(pair) || heldJunction >= 0 || clearingJunctions.Count > 0
                || network.OvertakingNear(PathIndex) || !network.OncomingClear(PathIndex, Distance - Length * 2f, Distance + Length * 2f, 2f, this)) return;
            float along = network.PairDistance(PathIndex, Distance);
            network.Sample(pair, along, out var target, out _);
            if (DisasterDanger.SegmentCost(body.position, target) > DisasterDanger.SegmentCost(body.position, body.position + escapeDirection * 4f) + 0.15f) return;
            evacuationFrom = body.position; evacuationTo = target; evacuationForward = forward;
            for (int i = 1; i <= 8; i++)
            {
                float t = i / 8f;
                var position = TurnPoint(t);
                var facing = TurnPoint(Mathf.Min(1f, t + 0.01f)) - TurnPoint(Mathf.Max(0f, t - 0.01f));
                int count = Physics.OverlapBoxNonAlloc(position + Vector3.up * 0.9f,
                    new Vector3(shape.size.x * 0.5f + 0.2f, 0.65f, Length * 0.5f + 0.2f), evacuationHits,
                    Quaternion.LookRotation(facing), HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
                if (count == evacuationHits.Length) return;
                for (int j = 0; j < count; j++) if (evacuationHits[j].attachedRigidbody != body) return;
            }
            evacuationLane = PathIndex; evacuationExit = pair; evacuationTurnDistance = along;
            evacuationTurnTime = 0f; evacuationTurning = true;
            network.SetOvertaking(evacuationLane, true); network.CrossOver(this, evacuationLane);
        }
        private Vector3 TurnPoint(float t) => Vector3.Lerp(evacuationFrom, evacuationTo, Mathf.SmoothStep(0f, 1f, t))
            + evacuationForward * (Mathf.Sin(t * Mathf.PI) * Mathf.Max(2f, Length * 0.5f));
        private void StepEvacuationTurn(float step)
        {
            float previousTime = evacuationTurnTime;
            var axle = body.rotation * Vector3.forward * (Length * 0.38f);
            float scale = mudMotion.AtAxles(body.position + axle, body.position - axle, step);
            evacuationTurnTime = Mathf.Min(1f, evacuationTurnTime + step * scale / 2f);
            float t = evacuationTurnTime;
            var point = TurnPoint(t);
            var direction = TurnPoint(Mathf.Min(1f, t + 0.01f)) - TurnPoint(Mathf.Max(0f, t - 0.01f));
            // Stop a manoeuvre if a new actor moves into its swept space.
            int count = Physics.OverlapBoxNonAlloc(point + Vector3.up * 0.9f,
                new Vector3(shape.size.x * 0.5f, 0.65f, Length * 0.5f), evacuationHits,
                Quaternion.LookRotation(direction), HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            bool blocked = count == evacuationHits.Length;
            for (int i = 0; i < count; i++) if (evacuationHits[i].attachedRigidbody != body) blocked = true;
            if (blocked) { evacuationTurnTime = previousTime; return; }
            body.MovePosition(point); body.MoveRotation(Quaternion.LookRotation(direction));
            if (t < 1f) return;
            network.Leave(this, PathIndex);
            PathIndex = evacuationExit; Distance = evacuationTurnDistance;
            network.Enter(this, PathIndex);
            NextIndex = network.ChooseNext(PathIndex, random);
            EndEvacuationTurn(); speed = 0f;
        }
        private void EndEvacuationTurn()
        {
            if (network != null && evacuationLane >= 0)
            { network.CrossBack(this, evacuationLane); network.SetOvertaking(evacuationLane, false); }
            evacuationTurning = false; evacuationLane = evacuationExit = -1;
        }
    }
}
