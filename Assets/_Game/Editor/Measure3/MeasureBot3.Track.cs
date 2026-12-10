using System.Linq;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // Counting: calls (accept, pickup, deliver), accidents and the time spent in them, carries, food and phone drops,
    // thefts, hazard sources, distance. Session and rider events give the exact moments; the rest is sampled per step.
    public sealed partial class MeasureBot3
    {
        private MeasureCall3 call;
        private DeliveryOrderOffer trackedOrder;
        private DeliveryStage lastStage;
        private RiderReactionState lastReaction;
        private int lastCompleted, steps;
        private bool hadPhone, wasCarried;
        private Vector3 lastPosition;

        private void BeginTracking()
        {
            call = null;
            trackedOrder = null;
            lastStage = session.Stage;
            lastReaction = rider.ReactionState;
            lastCompleted = session.CompletedCount;
            hadPhone = phone == null || phone.IsAvailable;
            wasCarried = rider.IsCarried;
            lastPosition = body.position;
            steps = 0;
            session.Changed += OnSessionChanged;
            session.PigeonFlockObscured += OnPigeons;
            rider.HazardHit += OnHazardHit;
            rider.Mishap += OnMishap;
            rider.ReactionChanged += OnReaction;
            BeginSkills();
        }

        private void EndTracking()
        {
            EndSkills();
            if (session != null)
            {
                session.Changed -= OnSessionChanged;
                session.PigeonFlockObscured -= OnPigeons;
                record.dayLength = session.DayLengthSeconds;
                record.dayElapsed = session.IsSettled ? session.SettlementElapsedSeconds : session.DayElapsedSeconds;
                record.completed = session.CompletedCount;
                record.onTime = session.OnTimeCount;
                record.late = session.LateCount;
                record.money = session.Cash;
                record.bonusMoney = session.BonusMoney;
                if (police != null) { record.policeCatches = police.CatchCount; record.policeInspections = police.Inspections; record.policeAppearances = police.AppearancesToday; }
                record.moneyOnTime = session.Results.Where(r => !r.WasLate).Sum(r => (long)r.Reward);
                record.moneyLate = session.Results.Where(r => r.WasLate).Sum(r => (long)r.Reward);
                var progress = session.Progress;
                record.stars = progress.Stars - startStars;
                record.livingCost = progress.DayClosed ? progress.LivingCostPaid + progress.DebtAddedToday
                    : session.Economy != null ? session.Economy.LivingCost : 0;
                record.debtAdded = progress.DebtAddedToday;
            }
            if (rider != null)
            {
                rider.HazardHit -= OnHazardHit;
                rider.Mishap -= OnMishap;
                rider.ReactionChanged -= OnReaction;
            }
            if (rider != null) record.riderSpeedEnd = rider.Speed;
            record.gameSeconds = Time.timeAsDouble - runStartedGame;
            record.realSeconds = Time.realtimeSinceStartupAsDouble - runStartedReal;
        }

        private void Track(float dt)
        {
            steps++;
            var position = body.position;
            float step = Flat(position - lastPosition).magnitude;
            // Teleports (safe recovery, carries snapping) are not distance run.
            if (step < 3f)
            {
                record.distance += step;
                if (session.Stage == DeliveryStage.Carrying) record.carriedDistance += step;
            }
            lastPosition = position;

            var state = rider.ReactionState;
            if (ZoneHopping) record.zoneHopSeconds += dt;
            else if (state == RiderReactionState.Airborne || state == RiderReactionState.Rolling || state == RiderReactionState.GettingUp)
            {
                record.accidentSeconds += dt;
                if (call != null) call.accidentSeconds += dt;
            }
            else if (state == RiderReactionState.Sliding)
            {
                record.slipSeconds += dt;
                if (call != null) call.slipSeconds += dt;
            }
            bool carried = rider.IsCarried;
            if (carried)
            {
                record.carriedSeconds += dt;
                if (call != null) call.carriedSeconds += dt;
                if (!wasCarried)
                {
                    record.carries++;
                    var owner = MonkeyOwnerField?.GetValue(rider) as Object;
                    MeasureDayRecord3.Count(record.carriedBy, rider.IsDinosaurCarried ? "dinosaur" : owner != null ? owner.GetType().Name : "unknown");
                }
            }
            wasCarried = carried;

            if (session.Stage == DeliveryStage.FoodDropped) record.foodDroppedSeconds += dt;
            if (session.Stage == DeliveryStage.FoodLost) record.theftSeconds += dt;
            bool hasPhone = phone == null || phone.IsAvailable;
            if (!hasPhone)
            {
                record.phoneMissingSeconds += dt;
                if (hadPhone) { record.phoneDrops++; if (call != null) call.phoneDrops++; }
            }
            hadPhone = hasPhone;
            if (session.ActiveOrder == null && session.HasDayStarted) record.idleSeconds += dt;

            if (steps % 1500 == 0)
                Debug.Log($"[Measure3] beat day{record.day}/s{record.seed} t{session.DayElapsedSeconds:0} phase {session.DayPhase} stage {session.Stage} " +
                          $"state {state} done {session.CompletedCount} at ({position.x:0},{position.z:0}) goal {planKind} path {pathIndex}/{path.Count} " +
                          $"accidents {record.accidents} stuck {record.stuckEvents} R {record.safeRecoveries} real {Time.realtimeSinceStartupAsDouble - runStartedReal:0}s");
        }

        private void OnSessionChanged()
        {
            if (!driving || session == null) return;
            double now = Time.timeAsDouble;
            var order = session.ActiveOrder;
            if (order != null && order != trackedOrder)
            {
                trackedOrder = order;
                call = new MeasureCall3
                {
                    number = order.Number, acceptAt = now, acceptDayElapsed = session.DayElapsedSeconds,
                    distance = order.Distance, timeLimit = order.TimeLimitSeconds,
                    onTimeReward = order.OnTimeReward, lateReward = order.LateReward,
                    pickupZone = order.PickupZone, destinationZone = order.DestinationZone,
                };
                record.calls.Add(call);
                record.accepted++;
            }
            if (call != null && call.pickupAt < 0 && order == trackedOrder && session.HasPickedUp) call.pickupAt = now;
            if (session.Stage != lastStage)
            {
                if (session.Stage == DeliveryStage.FoodDropped) { record.foodDrops++; if (call != null) call.foodDrops++; }
                if (session.Stage == DeliveryStage.FoodLost) { record.thefts++; if (call != null) call.thefts++; }
                lastStage = session.Stage;
            }
            if (session.CompletedCount > lastCompleted)
            {
                lastCompleted = session.CompletedCount;
                var result = session.LastResult;
                if (call != null && result != null)
                {
                    call.deliverAt = now;
                    call.late = result.WasLate;
                    call.reward = result.Reward;
                    call.stars = result.Stars;
                    call.overtime = session.IsDayClosed;
                }
                call = null;
                trackedOrder = null;
            }
        }

        private void OnReaction(RiderReactionState state)
        {
            if (!driving) { lastReaction = state; return; }
            bool accident = state == RiderReactionState.Airborne || state == RiderReactionState.Rolling || state == RiderReactionState.GettingUp;
            bool calm = lastReaction == RiderReactionState.Normal || lastReaction == RiderReactionState.Sliding;
            if (accident && calm)
            {
                if (ZoneHopping) record.zoneHops++;
                else { record.accidents++; if (call != null) call.accidents++; }
            }
            if (state == RiderReactionState.Sliding && lastReaction == RiderReactionState.Normal) record.slips++;
            lastReaction = state;
        }

        private bool ZoneHopping => ZoneHopField != null && (bool)ZoneHopField.GetValue(rider);

        private void OnHazardHit(Object source) { if (driving) MeasureDayRecord3.Count(record.hits, SourceName(source)); }
        private void OnMishap(Object source) { if (driving) MeasureDayRecord3.Count(record.mishaps, SourceName(source)); }
        private void OnPigeons(float seconds) { if (driving) record.pigeonFlocks++; }

        private static string SourceName(Object source)
        {
            if (source == null) return "none";
            var target = source is Component component ? component.gameObject : source as GameObject;
            var slot = target != null ? target.GetComponentInParent<HazardSlot>(true) : null;
            return slot != null && !string.IsNullOrEmpty(slot.Type) ? slot.Type : source.GetType().Name;
        }
    }
}
