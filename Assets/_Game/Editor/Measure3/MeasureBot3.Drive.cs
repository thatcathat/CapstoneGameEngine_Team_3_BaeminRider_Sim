using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // Steering: follow the phone map's road route to the current target, punch the recipient or a thief, walk to a
    // dropped bag or phone, wait out accidents and carries, sidestep when blocked and use the game's own safe
    // recovery (the R key's method) when stuck for 8 s or without progress for 25 s.
    public sealed partial class MeasureBot3
    {
        private enum Goal { None, Shop, Recipient, Thief, Food, Phone }

        private const float WaypointReach = 2.2f, CornerLook = 10f, PunchReach = 2.0f, ThiefPunchReach = 2.3f;
        private const float StuckWindow = 2f, StuckMove = 0.8f, StuckRecoverAfter = 8f, NoProgressRecoverAfter = 25f;
        private readonly List<Vector3> path = new List<Vector3>();
        private readonly RaycastHit[] lineHits = new RaycastHit[16];
        private int pathIndex;
        private Goal planKind;
        private Vector3 planGoal, heading, stuckFrom, dodgeDirection, phoneRetreat;
        private float replanAt, dodgeUntil, stuckClock, stuckRun, bestGoalDistance, noProgressClock, nextPunchAt;
        private float phoneNear, phoneRetreatUntil;
        private int dodgeSide;

        private void ResetNavigation()
        {
            path.Clear();
            pathIndex = 0;
            planKind = Goal.None;
            replanAt = dodgeUntil = nextPunchAt = phoneRetreatUntil = 0f;
            phoneNear = 0f;
            heading = rider.transform.forward;
            ResetStuck();
        }

        private void ResetStuck()
        {
            stuckClock = stuckRun = noProgressClock = 0f;
            stuckFrom = body.position;
            bestGoalDistance = float.PositiveInfinity;
        }

        // Called from the player loop before every script's FixedUpdate, so RiderMotor reads this step's input.
        public void OnFixedStep()
        {
            if (!Application.isPlaying || !driving || session == null || session.IsSettled) return;
            try
            {
                float dt = Time.fixedDeltaTime;
                Track(dt);
                UseSkills();
                Drive(dt);
            }
            catch (Exception failure) { BotError(failure); }
        }

        private void Drive(float dt)
        {
            SetInput(Vector2.zero, Vector2.zero);
            if (session.IsPaused || session.IsMapOpen) return;
            if (rider.IsCarried) { ResetStuck(); return; }
            if (rider.IsRecovering)
            {
                // Holding forward in the air steers toward the route, like a player keeping the key down.
                ResetStuck();
                replanAt = 0f;
                if (rider.ReactionState == RiderReactionState.Airborne && path.Count > 0)
                {
                    var toward = Flat(path[Mathf.Min(pathIndex, path.Count - 1)] - body.position);
                    if (toward.sqrMagnitude > 0.01f) { proxy.rotation = Quaternion.LookRotation(toward); SetInput(Vector2.zero, Vector2.up); }
                }
                return;
            }
            Goal kind;
            Vector3 goal;
            if (phone != null && !phone.IsAvailable) { kind = Goal.Phone; goal = phone.DroppedPosition; }
            else if (session.ActiveOrder == null || session.Target == null) { ResetStuck(); return; }
            else
            {
                goal = session.Target.position;
                kind = session.Stage == DeliveryStage.FoodDropped ? Goal.Food
                    : session.IsChasingFood ? Goal.Thief
                    : session.Stage == DeliveryStage.Pickup || session.IsRecoveringFood ? Goal.Shop
                    : Goal.Recipient;
            }
            Navigate(goal, kind, dt);
            JumpDogs();
        }

        private void Navigate(Vector3 goal, Goal kind, float dt)
        {
            var position = body.position;
            bool moved = kind != planKind || Flat(goal - planGoal).magnitude > (kind == Goal.Thief ? 4f : 2f);
            if (moved) ResetStuck();
            if (moved || Time.time >= replanAt || path.Count == 0) Plan(goal, kind);
            Advance(position);
            float toGoal = Flat(goal - position).magnitude;
            float rise = Mathf.Abs(goal.y - position.y);

            if ((kind == Goal.Recipient && toGoal < PunchReach || kind == Goal.Thief && toGoal < ThiefPunchReach) && rise < 2.2f)
            {
                // Face the target and punch; creep in slowly (below the 4 m/s knock that angers a recipient).
                Aim(goal - position, kind == Goal.Thief ? 1f : toGoal > 1.1f ? 0.15f : 0f);
                Punch();
                CheckStuck(position, goal, toGoal, kind, dt);
                return;
            }
            var next = pathIndex < path.Count ? path[pathIndex] : goal;
            float throttle = 1f;
            if (kind == Goal.Recipient && toGoal < 7f) throttle = Mathf.Clamp((toGoal - 1.2f) / 6f, 0.25f, 1f);
            if ((kind == Goal.Food || kind == Goal.Phone) && toGoal < 4f) throttle = Mathf.Clamp(toGoal / 4f, 0.3f, 1f);
            if (kind == Goal.Phone) PhoneApproach(goal, toGoal, dt);
            if (Time.time < phoneRetreatUntil) Aim(phoneRetreat, 1f);
            else if (Time.time < dodgeUntil) Aim(dodgeDirection, 1f);
            else Aim(next - position, throttle);
            CheckStuck(position, goal, toGoal, kind, dt);
        }

        // A phone that lands under the rider must be left and approached again before it can be picked up.
        private void PhoneApproach(Vector3 goal, float toGoal, float dt)
        {
            if (toGoal > 0.8f) { phoneNear = 0f; return; }
            phoneNear += dt;
            if (phoneNear < 0.8f) return;
            phoneNear = 0f;
            var away = Flat(body.position - goal);
            phoneRetreat = away.sqrMagnitude > 0.01f ? away : -heading;
            phoneRetreatUntil = Time.time + 0.4f;
        }

        private void Plan(Vector3 goal, Goal kind)
        {
            planGoal = goal;
            planKind = kind;
            replanAt = Time.time + 3f;
            var blocked = meteor != null && meteor.HasMapMark ? meteor.MapFootprint : null;
            if (!route.Find(body.position, goal, blocked, path)) { path.Clear(); path.Add(goal); }
            pathIndex = 0;
            // Already beside the first road point and heading along it: do not walk back to it.
            if (path.Count >= 3)
            {
                var along = Flat(path[1] - path[0]);
                float t = Vector3.Dot(Flat(body.position - path[0]), along) / Mathf.Max(0.001f, along.sqrMagnitude);
                if (t > 0f && t < 1f) pathIndex = 1;
            }
        }

        private void Advance(Vector3 position)
        {
            while (pathIndex < path.Count - 1 && Flat(path[pathIndex] - position).magnitude < WaypointReach) pathIndex++;
            // Cut the corner when the point after the next one is in plain view, as a player running a line would.
            if (pathIndex < path.Count - 1 && Flat(path[pathIndex] - position).magnitude < CornerLook && ClearLine(position, path[pathIndex + 1]))
                pathIndex++;
        }

        private bool ClearLine(Vector3 from, Vector3 to)
        {
            var origin = capsule != null ? capsule.bounds.center : from + Vector3.up;
            var delta = Flat(to - from);
            float length = delta.magnitude;
            if (length < 0.1f) return true;
            int count = Physics.SphereCastNonAlloc(origin, 0.45f, delta / length, lineHits, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = lineHits[i];
                if (hit.rigidbody != null || hit.collider.attachedRigidbody == body) continue;
                return false;
            }
            return count < lineHits.Length;
        }

        private void CheckStuck(Vector3 position, Vector3 goal, float toGoal, Goal kind, float dt)
        {
            stuckClock += dt;
            if (stuckClock >= StuckWindow)
            {
                if (Flat(position - stuckFrom).magnitude < StuckMove)
                {
                    if (stuckRun <= 0f) { record.stuckEvents++; if (call != null) call.stuckEvents++; }
                    stuckRun += stuckClock;
                    record.stuckSeconds += stuckClock;
                    // Step round what blocks the way (a parked car, a corner), alternating sides.
                    var forward = Flat((pathIndex < path.Count ? path[pathIndex] : goal) - position);
                    dodgeSide++;
                    dodgeDirection = Vector3.Cross(Vector3.up, forward.sqrMagnitude > 0.01f ? forward.normalized : heading) * (dodgeSide % 2 == 0 ? 1f : -1f);
                    dodgeUntil = Time.time + 1.2f;
                    replanAt = 0f;
                }
                else stuckRun = 0f;
                stuckClock = 0f;
                stuckFrom = position;
                if (stuckRun >= StuckRecoverAfter) { SafeRecover("stuck", kind, goal, toGoal); return; }
            }
            if (kind == Goal.Thief) return;
            if (toGoal < bestGoalDistance - 1f) { bestGoalDistance = toGoal; noProgressClock = 0f; return; }
            noProgressClock += dt;
            if (noProgressClock >= NoProgressRecoverAfter)
            {
                record.noProgressRecoveries++;
                SafeRecover("noProgress", kind, goal, toGoal);
            }
        }

        // The R key's own method: back to the nearest safe open road point.
        private void SafeRecover(string reason, Goal kind, Vector3 goal, float toGoal)
        {
            var position = body.position;
            if (rider.CanLook)
            {
                RestoreMethod.Invoke(rider, null);
                record.safeRecoveries++;
                if (call != null) call.safeRecoveries++;
            }
            string note = $"t{session.DayElapsedSeconds:0} {reason} {kind} at ({position.x:0.0},{position.z:0.0}) goal ({goal.x:0.0},{goal.z:0.0}) d{toGoal:0.0}";
            if (record.stuckNotes.Count < 40) record.stuckNotes.Add(note);
            Debug.Log("[Measure3] safe recovery " + note);
            replanAt = 0f;
            ResetStuck();
        }

        private void Aim(Vector3 direction, float throttle)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) return;
            heading = direction.normalized;
            proxy.rotation = Quaternion.LookRotation(heading);
            SetInput(Vector2.up * Mathf.Clamp01(throttle), Vector2.zero);
        }

        // Same gates as the punch key in RiderMotor.Update; RiderMotor keeps its own cooldown too.
        private void Punch()
        {
            if (Time.time < nextPunchAt || !session.CanMove || rider.IsCarried || rider.IsSlipping) return;
            nextPunchAt = Time.time + 0.36f;
            PunchMethod.Invoke(rider, null);
            record.punches++;
        }

        private void SetInput(Vector2 move, Vector2 air)
        {
            // 검문 (police on): the officer holds the rider as the keys would be blocked for a player.
            if (police != null && police.IsInspecting) move = air = Vector2.zero;
            MovementField.SetValue(rider, move);
            AirMovementField.SetValue(rider, air);
        }

        // A player turns the camera toward where they run; the dinosaur's entry and other view checks use it.
        private void SteerCamera()
        {
            if (followCamera == null || CameraYawField == null || heading.sqrMagnitude < 0.01f || rider.IsRecovering || rider.IsCarried) return;
            float yaw = (float)CameraYawField.GetValue(followCamera);
            float wanted = Quaternion.LookRotation(heading).eulerAngles.y;
            CameraYawField.SetValue(followCamera, Mathf.MoveTowardsAngle(yaw, wanted, 540f * Time.deltaTime));
        }
    }
}
