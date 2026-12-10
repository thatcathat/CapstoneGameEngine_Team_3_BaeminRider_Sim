using UnityEngine;

namespace DeliveryRider
{
    public sealed partial class TrafficPedestrian
    {
        private TrafficPedestrian partner;
        private bool leadsPair, pairWide, pairCanSpread, rearFallingBack;
        private float neutralSpeed, pairCheckAt, pairApartSince = -1f, pairCrossingUntil;
        private float reunionUntil, reunionBlocked;
        private int pairTurnFrom = -1, pairTurnTo = -1;
        private PedestrianNetwork.WalkLink pairCrossing;
        private readonly Collider[] partnerClearanceHits = new Collider[24];

        internal void PairWith(TrafficPedestrian follower)
        {
            partner = follower;
            follower.partner = this;
            leadsPair = true;
            follower.leadsPair = false;
            everydayProfile = follower.everydayProfile = EverydayProfile.Companion;
            speed = neutralSpeed;
            follower.speed = follower.neutralSpeed;
        }

        private void SeparatePair()
        {
            if (partner == null) return;
            var other = partner;
            ResetPair();
            if (other.partner == this) other.ResetPair();
        }

        private void ResetPair()
        {
            partner = null;
            pairWide = pairCanSpread = rearFallingBack = false;
            pairCrossing = null;
            pairApartSince = -1f;
        }

        private float PairBaseSpeed() => partner != null && partner.IsEverydayWalker
            ? Mathf.Min(speed, partner.speed) : speed;

        private float PairWalkSpeed()
        {
            float pace = PairBaseSpeed();
            if (partner == null || !partner.IsEverydayWalker || partner.path != path) return pace;
            if (leadsPair) return pairWide ? pace * 0.95f : pace;
            float gap = partner.distance - distance;
            if (rearFallingBack) return pace * 0.55f;
            float target = pairWide ? 0.22f : 1.18f;
            return pace * Mathf.Clamp(1f + (gap - target) * 0.65f, 0.30f, 1.25f);
        }

        private void UpdatePair(PedestrianPath route, Vector3 feet, Vector3 forward, Vector3 right)
        {
            if (partner == null) { pairWide = false; return; }
            if (!IsEverydayWalker || !partner.IsEverydayWalker) { SeparatePair(); return; }
            if (pairCrossing != null && Time.time >= pairCrossingUntil && walkLink == null) pairCrossing = null;
            if (leadsPair && walkLink == null && partner.walkLink == null && partner.pairCrossing == null
                && (partner.body.position - body.position).sqrMagnitude > 7f * 7f)
            {
                if (pairApartSince < 0f) pairApartSince = Time.time;
                else if (Time.time - pairApartSince > 5f) { SeparatePair(); return; }
            }
            else pairApartSince = -1f;

            bool sameLane = path == partner.path && !route.connector && walkLink == null && partner.walkLink == null
                && avoidPhase == AvoidPhase.None && partner.avoidPhase == AvoidPhase.None;
            if (!sameLane || network.IsSingleFile(path) || route.halfWidth < 0.99f)
            { pairWide = false; pairCanSpread = false; rearFallingBack = false; return; }

            if (leadsPair)
            {
                if (Time.time >= pairCheckAt)
                {
                    pairCheckAt = Time.time + 0.28f;
                    pairCanSpread = distance > 2f && route.length - distance > 5.5f
                        && !network.HasSignalAhead(path, distance, 5.2f)
                        && Mathf.Abs(distance - partner.distance) < 2.1f
                        && PairCorridorClear(feet, forward, right);
                }
                pairWide = pairCanSpread || (pairWide && distance - partner.distance < 0.82f);
            }
            else
            {
                bool leave = !partner.pairCanSpread;
                rearFallingBack = leave && (pairWide || partner.pairWide) && partner.distance - distance < 0.82f;
                pairWide = !leave || rearFallingBack;
            }
        }

        private bool PairCorridorClear(Vector3 feet, Vector3 forward, Vector3 right)
        {
            var outer = feet + right * 0.65f;
            var inner = feet - right * 0.05f;
            if (!network.SupportsPairFoot(outer) || !network.SupportsPairFoot(inner)
                || !network.SupportsPairFoot(outer + forward * 1.5f) || !network.SupportsPairFoot(inner + forward * 1.5f)
                || !network.StaticClear(outer, outer + forward * 1.5f)
                || !network.StaticClear(inner, inner + forward * 1.5f)) return false;
            foreach (var walker in network.Pedestrians)
            {
                if (walker == null || walker == this || walker == partner || !walker.isActiveAndEnabled) continue;
                var delta = walker.transform.position - feet;
                if (Mathf.Abs(delta.y) < 1f && Mathf.Abs(Vector3.Dot(delta, right)) < 1.35f
                    && Vector3.Dot(delta, forward) > -1.7f && Vector3.Dot(delta, forward) < 4.5f) return false;
            }
            // Use actual occupants, including event NPCs, not merely the two ordinary walking lanes.
            int count = Physics.OverlapSphereNonAlloc(feet + forward * 0.75f + Vector3.up * 0.9f,
                2.65f, partnerClearanceHits, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            if (count == partnerClearanceHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var hit = partnerClearanceHits[i];
                if (hit == null || hit.attachedRigidbody == body || hit.attachedRigidbody == partner.body) continue;
                if (hit.attachedRigidbody != null && (hit.attachedRigidbody.TryGetComponent<TrafficPedestrian>(out _)
                    || hit.attachedRigidbody.TryGetComponent<RiderMotor>(out _))) return false;
            }
            return true;
        }

        private void RecordPairTurn(int from, int to)
        {
            if (partner == null || !leadsPair) return;
            pairTurnFrom = from;
            pairTurnTo = to;
        }

        private int FollowPairExit(PedestrianPath route)
        {
            if (partner == null || leadsPair || !partner.IsEverydayWalker) return -1;
            int next = partner.path == path ? partner.plannedExit
                : partner.pairTurnFrom == path ? partner.pairTurnTo : partner.path;
            foreach (int edge in route.next) if (edge == next) return next;
            return -1;
        }

        private PedestrianNetwork.WalkLink PairCrossingPlan()
        {
            if (partner == null || leadsPair || pairCrossing == null || Time.time >= pairCrossingUntil
                || pairCrossing.Entry.Route != path || !network.WalkLinkOpen(pairCrossing)) return null;
            float near = pairCrossing.Entry.Along - distance;
            return near >= -0.32f && near <= 0.75f ? pairCrossing : null;
        }

        private float DistanceToPairCrossing()
        {
            if (PairCrossingPlan() == null) return float.PositiveInfinity;
            return Mathf.Max(0f, pairCrossing.Entry.Along - distance);
        }

        private void SharePairCrossing(PedestrianNetwork.WalkLink crossing)
        {
            if (!leadsPair || partner == null || !partner.IsEverydayWalker || partner.path != path
                || Mathf.Abs(distance - partner.distance) > 3.5f) return;
            partner.pairCrossing = crossing;
            partner.pairCrossingUntil = Time.time + 66f;
            pairWide = pairCanSpread = false;
        }

        internal bool CanLeadPairedCrossing(PedestrianCrossingSignal signal)
            => leadsPair && partner != null && partner.IsEverydayWalker && walkLink != null && walkLink.Signal == signal
                && partner.pairCrossing == walkLink && Time.time < partner.pairCrossingUntil;

        internal bool CanFollowPairedCrossing(PedestrianCrossingSignal signal, TrafficPedestrian leader)
        {
            if (leader == null || partner != leader || !leader.CanLeadPairedCrossing(signal)
                || leader.crossingMove != CrossingMove.Crossing || walkLink != leader.walkLink) return false;
            float along = Vector3.Dot(leader.body.position - walkLink.Entry.Feet,
                Vector3.ProjectOnPlane(walkLink.Exit.Feet - walkLink.Entry.Feet, Vector3.up).normalized);
            return along >= 1.35f;
        }

        private bool TryStartReunion(PedestrianNetwork.WalkLink link)
        {
            if (!CanLeadPairedCrossing(link.Signal) || !link.HasMeeting || !network.OpenForWalk(link.Meeting)
                || DisasterDanger.Risk(link.Meeting) >= 0.05f || !HasRoom(link.Meeting)
                || !ClearMove(body.position, link.Meeting) || !network.TryLinger(link, this, link.Meeting)) return false;
            path = link.Exit.Route;
            distance = link.Exit.Along;
            plannedFrom = plannedExit = walkRepairPath = -1;
            ResetAvoidance();
            reunionUntil = Time.time + 45f;
            reunionBlocked = 0f;
            crossingMove = CrossingMove.ToReunion;
            return true;
        }

        private bool StepReunion()
        {
            walkStatus = WalkStatus.WaitingForCompanion;
            bool ready = partner == null || !partner.IsEverydayWalker || partner.pairCrossing != walkLink
                || Time.time >= reunionUntil || DisasterDanger.Risk(walkLink.Meeting) >= 0.05f;
            if (ready && crossingMove != CrossingMove.ReunionReturn)
            {
                if (partner != null && partner.IsEverydayWalker && partner.pairCrossing != walkLink)
                    emotion?.ShowVisitArrival();
                crossingMove = CrossingMove.ReunionReturn;
            }
            if (crossingMove == CrossingMove.ToReunion)
            {
                var progress = MoveOnLink(walkLink.Meeting);
                if (progress == LinkStep.Reached) crossingMove = CrossingMove.ReunionWait;
                if (progress == LinkStep.Blocked)
                {
                    crossingMove = CrossingMove.ReunionReturn;
                    reunionBlocked = 0f;
                }
            }
            else if (crossingMove == CrossingMove.ReunionWait)
            {
                walkGoal = walkLink.Meeting;
                FaceLink(walkLink.Entry.Feet - body.position);
            }
            else
            {
                if (!network.PassageFree(walkLink.Exit.Route, this)) return true;
                var progress = MoveOnLink(walkLink.Exit.Feet);
                if (progress == LinkStep.Reached && network.TryEnterPassage(walkLink.Exit.Route, this)) FinishWalkLink(walkLink.Exit);
                else if (progress == LinkStep.Blocked && (reunionBlocked += Time.fixedDeltaTime) >= 2.5f)
                { FinishWalkLink(walkLink.Exit); }
                else if (progress != LinkStep.Blocked) reunionBlocked = 0f;
            }
            return true;
        }

        private void EndReunion()
        {
            if (reunionUntil <= 0f) return;
            if (network != null) network.StopLingering(this);
            reunionUntil = reunionBlocked = 0f;
        }
    }
}
