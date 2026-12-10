using UnityEngine;

namespace DeliveryRider
{
    public sealed partial class TrafficPedestrian
    {
        private enum CrossingMove { None, ToBay, Waiting, Crossing, Exit, Visit, VisitReturn, Linger, ToReunion, ReunionWait, ReunionReturn }
        private enum LinkStep { Moving, Reached, Blocked }
        private CrossingMove crossingMove;
        private PedestrianNetwork.WalkLink walkLink;
        private float nextWalkLinkAt, revisitAt, linkBlockedSeconds;
        private int crossingPoint;
        private enum EverydayProfile { Destination, Stroll, Browse, Phone, Companion }
        private enum EverydayStop { None, Rest, Browse, Phone }
        [SerializeField] private EverydayProfile everydayProfile;
        private EverydayStop everydayStop;
        private float stopElapsed, stopDuration;
        private System.Random everydayRandom;

        internal bool IsEverydayWalker => isActiveAndEnabled && !crowdMember && !flying
            && !returning && !chasing && !needsSidewalk && !evacuating
            && (anger == null || !anger.IsAngry);

        private void InitializeEverydayProfile(int seed)
        {
            // Independent of both the model choice and the numbers used by attacks/routing.
            everydayRandom = new System.Random(unchecked(seed ^ (int)0x9e3779b9u));
            int roll = everydayRandom.Next(100);
            everydayProfile = roll < 56 ? EverydayProfile.Destination : roll < 78 ? EverydayProfile.Stroll
                : roll < 89 ? EverydayProfile.Browse : EverydayProfile.Phone;
            neutralSpeed = speed;
            if (everydayProfile == EverydayProfile.Stroll) speed *= 0.87f;
        }

        private bool StartEverydayStop()
        {
            if (!IsEverydayWalker || everydayRandom == null || everydayProfile == EverydayProfile.Destination || everydayProfile == EverydayProfile.Companion
                || !network.TryLinger(walkLink, this)) return false;
            everydayStop = everydayProfile == EverydayProfile.Phone ? EverydayStop.Phone
                : everydayProfile == EverydayProfile.Browse ? EverydayStop.Browse : EverydayStop.Rest;
            float roll = (float)everydayRandom.NextDouble();
            stopDuration = everydayStop == EverydayStop.Browse ? Mathf.Lerp(2f, 4f, roll)
                : everydayStop == EverydayStop.Phone ? Mathf.Lerp(1.7f, 2.8f, roll) : Mathf.Lerp(1.2f, 2.3f, roll);
            stopElapsed = 0f;
            return true;
        }

        internal bool TryGetEverydayExpression(out IncidentFx.Emote mark, out bool phone, out float age, out float duration)
        {
            phone = everydayStop == EverydayStop.Phone;
            mark = phone ? IncidentFx.Emote.Question : everydayStop == EverydayStop.Browse
                ? IncidentFx.Emote.Love : IncidentFx.Emote.Sleepy;
            age = stopElapsed;
            duration = stopDuration;
            return everydayStop != EverydayStop.None && IsEverydayWalker;
        }

        private void EndEverydayStop()
        {
            if (everydayStop == EverydayStop.None) return;
            if (network != null) network.StopLingering(this);
            everydayStop = EverydayStop.None;
        }

        // The signal owns admission timing, not movement. A walker keeps its entry
        // until it reaches a sidewalk or its existing hit/disable handlers release it.
        internal bool WantsCrossing(PedestrianCrossingSignal signal) => isActiveAndEnabled && !flying
            && walkLink != null && walkLink.Signal == signal && crossingMove == CrossingMove.Waiting;
        internal bool HoldsCrossing(PedestrianCrossingSignal signal) => isActiveAndEnabled && !flying
            && walkLink != null && walkLink.Signal == signal && crossingMove == CrossingMove.Crossing;
        internal bool OwnsWalkBay(PedestrianNetwork.WalkLink other)
        {
            if (!isActiveAndEnabled || flying || walkLink == null) return false;
            return other.Signal == null
                ? walkLink.Signal == null && walkLink.Destination == other.Destination
                : walkLink.Signal == other.Signal && walkLink.Side == other.Side
                    && (crossingMove == CrossingMove.ToBay || crossingMove == CrossingMove.Waiting);
        }

        private bool TryStartWalkLink()
        {
            if (Time.time < nextWalkLinkAt || avoidPhase != AvoidPhase.None) return false;
            nextWalkLinkAt = Time.time + 0.15f;
            var candidate = PairCrossingPlan();
            if (candidate == null)
            {
                if (Time.time < revisitAt || (partner != null && !leadsPair)) return false;
                candidate = network.WalkPlan(path, distance, 0.75f, this, partner != null);
            }
            if (candidate == null) return false;
            var goal = candidate.Signal != null ? candidate.Bay : candidate.Destination;
            if (!network.StaticClear(body.position, goal) || !ClearMove(body.position, goal)
                || !network.ClaimWalkLink(candidate, this)) return false;
            walkLink = candidate;
            if (candidate.Signal != null) SharePairCrossing(candidate);
            crossingMove = candidate.Signal != null ? CrossingMove.ToBay : CrossingMove.Visit;
            revisitAt = Time.time + 24f + (GetInstanceID() & 15) * 0.6f;
            linkBlockedSeconds = 0f;
            return true;
        }

        private bool StepWalkLink()
        {
            if (walkLink == null) return false;
            bool reuniting = crossingMove == CrossingMove.ToReunion || crossingMove == CrossingMove.ReunionWait
                || crossingMove == CrossingMove.ReunionReturn;
            if (crossingMove != CrossingMove.Crossing && crossingMove != CrossingMove.Exit && !reuniting
                && !network.WalkLinkOpen(walkLink)) { CancelWalkLink(); return false; }
            switch (crossingMove)
            {
                case CrossingMove.ToBay:
                    walkStatus = WalkStatus.ToCrossing;
                    if (MoveBeforeEntry(walkLink.Bay) == LinkStep.Reached) crossingMove = CrossingMove.Waiting;
                    return true;
                case CrossingMove.Waiting:
                    walkStatus = WalkStatus.SignalWait;
                    walkGoal = walkLink.Entry.Feet;
                    FaceLink(walkLink.Entry.Feet - body.position);
                    float required = PedestrianNetwork.CrossingSeconds(walkLink, PairBaseSpeed());
                    walkLink.Signal.WaitToCross(this, required);
                    if (ClearMove(body.position, walkLink.Points[0])
                        && walkLink.Signal.TryEnterCrossing(this, required))
                    {
                        crossingPoint = 0;
                        crossingMove = CrossingMove.Crossing;
                        network.ReleaseWalkLink(walkLink, this);
                    }
                    return true;
                case CrossingMove.Crossing:
                    walkStatus = WalkStatus.Crossing;
                    var point = walkLink.Points[crossingPoint];
                    var result = MoveOnLink(point);
                    if (result == LinkStep.Blocked) MoveAroundCrossingBlock(point);
                    if (result == LinkStep.Reached && ++crossingPoint >= walkLink.Points.Length)
                    {
                        crossingMove = CrossingMove.Exit;
                        walkLink.Signal?.LeaveCrossing(this);
                    }
                    return true;
                case CrossingMove.Exit:
                    walkStatus = WalkStatus.CrossingExit;
                    if (!network.PassageFree(walkLink.Exit.Route, this)) return true;
                    if (TryStartReunion(walkLink)) return true;
                    FinishWalkLink(walkLink.Exit);
                    network.TryEnterPassage(path, this);
                    return true;
                case CrossingMove.ToReunion:
                case CrossingMove.ReunionWait:
                case CrossingMove.ReunionReturn:
                    return StepReunion();
                case CrossingMove.Visit:
                    walkStatus = WalkStatus.Visiting;
                    if (MoveBeforeEntry(walkLink.Destination) == LinkStep.Reached)
                    {
                        if (StartEverydayStop()) crossingMove = CrossingMove.Linger;
                        else
                        {
                            if (everydayProfile == EverydayProfile.Destination) emotion?.ShowVisitArrival();
                            crossingMove = CrossingMove.VisitReturn;
                        }
                    }
                    return true;
                case CrossingMove.Linger:
                    walkStatus = everydayStop == EverydayStop.Phone ? WalkStatus.CheckingPhone
                        : everydayStop == EverydayStop.Browse ? WalkStatus.Browsing : WalkStatus.Resting;
                    walkGoal = walkLink.Destination;
                    if (everydayStop == EverydayStop.Browse) FaceLink(walkLink.Interest - body.position);
                    stopElapsed += Time.fixedDeltaTime;
                    if (!IsEverydayWalker || stopElapsed >= stopDuration)
                    {
                        EndEverydayStop();
                        crossingMove = CrossingMove.VisitReturn;
                    }
                    return true;
                case CrossingMove.VisitReturn:
                    walkStatus = WalkStatus.Visiting;
                    if (!network.PassageFree(walkLink.Exit.Route, this)) return true;
                    if (MoveBeforeEntry(walkLink.Exit.Feet) == LinkStep.Reached
                        && network.TryEnterPassage(walkLink.Exit.Route, this)) FinishWalkLink(walkLink.Exit);
                    return true;
                default:
                    CancelWalkLink();
                    return false;
            }
        }

        private LinkStep MoveBeforeEntry(Vector3 point)
        {
            var result = MoveOnLink(point);
            if (result != LinkStep.Blocked) linkBlockedSeconds = 0f;
            else if ((linkBlockedSeconds += Time.fixedDeltaTime) >= 2.5f) CancelWalkLink();
            return result;
        }

        private LinkStep MoveOnLink(Vector3 point)
        {
            walkGoal = point;
            var delta = point - body.position;
            if (delta.sqrMagnitude <= 0.007f) return LinkStep.Reached;
            float dt = Time.fixedDeltaTime;
            float step = PairBaseSpeed() * mudMotion.AtFeet(body.position, dt) * dt;
            var next = Vector3.MoveTowards(body.position, point, step);
            if (!ClearMove(body.position, next)) return LinkStep.Blocked;
            body.MovePosition(next);
            FaceLink(delta);
            lastForwardAt = Time.time;
            return LinkStep.Moving;
        }

        private void MoveAroundCrossingBlock(Vector3 point)
        {
            var heading = Vector3.ProjectOnPlane(point - body.position, Vector3.up).normalized;
            if (heading.sqrMagnitude < 0.01f || walkLink.Signal == null) return;
            var axis = walkLink.Signal.transform.right;
            var line = Vector3.ProjectOnPlane(walkLink.Exit.Feet - walkLink.Entry.Feet, Vector3.up).normalized;
            for (int sign = 1; sign >= -1; sign -= 2)
            {
                var sidestep = body.position + axis * (sign * 0.28f) + line * 0.1f;
                float offset = Mathf.Abs(Vector3.Dot(sidestep - walkLink.Signal.transform.position, axis));
                if (offset > walkLink.Signal.CrossingHalfSize.x - 0.32f || !network.StaticClear(body.position, sidestep)
                    || !ClearMove(body.position, sidestep)) continue;
                float step = PairBaseSpeed() * mudMotion.Scale * Time.fixedDeltaTime;
                body.MovePosition(Vector3.MoveTowards(body.position, sidestep, step));
                FaceLink(line);
                return;
            }
        }

        private void FaceLink(Vector3 direction)
        {
            direction = Vector3.ProjectOnPlane(direction, Vector3.up);
            if (direction.sqrMagnitude > 0.001f)
                body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(direction), turnSpeed * Time.fixedDeltaTime));
        }

        private void FinishWalkLink(PedestrianNetwork.WalkAnchor anchor)
        {
            if (walkLink == pairCrossing && crossingMove == CrossingMove.Exit) pairCrossing = null;
            path = anchor.Route;
            distance = anchor.Along;
            plannedFrom = plannedExit = walkRepairPath = -1;
            ResetAvoidance();
            CancelWalkLink();
        }

        private void CancelWalkLink()
        {
            EndEverydayStop();
            EndReunion();
            if (walkLink == null) return;
            walkLink.Signal?.LeaveCrossing(this);
            if (network != null) network.ReleaseWalkLink(walkLink, this);
            walkLink = null;
            crossingMove = CrossingMove.None;
            linkBlockedSeconds = 0f;
        }
    }
}
