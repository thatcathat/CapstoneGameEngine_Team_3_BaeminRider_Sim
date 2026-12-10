using UnityEngine;

namespace DeliveryRider
{
    // The three pay nodes (spec section 4-1), counted only while the food is carried and capped per call:
    //   퇴치 수당  won for each car, animal or hazard object the rider knocks away (walkers and the recipient do not count)
    //   체공 수당  won for each whole second of one time up in the air (the rider reports them, RiderMotor.Moves2)
    //   위험 수당  won for each accident of the call (up to RiskPayMaxAccidents), paid when the call is delivered in time
    // Each pay goes into today's cash (settled with the deliveries) and pops up as 「+60 퇴치 수당」.
    public sealed partial class DeliverySession
    {
        public int BonusMoney { get; private set; }
        public int KnockPayToday { get; private set; }
        public int AirPayToday { get; private set; }
        public int RiskPayToday { get; private set; }
        // This call's sums so far (they start again at each call's first pickup).
        public int CallKnockPay { get; private set; }
        public int CallAirPay { get; private set; }
        public int CallRiskAccidents { get; private set; }
        private bool CarryingFood => Stage == DeliveryStage.Carrying && ActiveOrder != null && !IsSettled;

        // Pay into today's cash with its words; refused at the settlement.
        public void AddBonus(int won, string label)
        {
            if (won <= 0 || IsSettled) return;
            Cash += won;
            BonusMoney += won;
            GrowthCallouts.Show($"+{won} {label}");
            Notify();
        }

        private void ResetCallPay() => CallKnockPay = CallAirPay = CallRiskAccidents = 0;

        // 퇴치 수당 for one thing knocked away; false when nothing was paid.
        public bool TryPayKnock(Object target)
        {
            int perHit = Growth.KnockPayPerHit;
            if (perHit <= 0 || !CarryingFood || !IsNuisance(target)) return false;
            int won = Mathf.Min(perHit, GrowthSettings.KnockPayMaxPerCall - CallKnockPay);
            if (won <= 0) return false;
            CallKnockPay += won;
            KnockPayToday += won;
            AddBonus(won, "퇴치 수당");
            return true;
        }

        // A walker or the recipient (or a ragdoll part of one) is not a nuisance to be paid for.
        private static bool IsNuisance(Object target)
        {
            if (target == null) return false;
            var owner = target is RagdollBody part && part.Owner != null ? part.Owner : target;
            return !(owner is TrafficPedestrian) && !(owner is DeliveryResident);
        }

        // 체공 수당 for one more whole second in the air; false when nothing was paid.
        public bool PayAirSecond()
        {
            int perSecond = Growth.AirPayPerSecond;
            if (perSecond <= 0 || !CarryingFood) return false;
            int won = Mathf.Min(perSecond, GrowthSettings.AirPayMaxPerCall - CallAirPay);
            if (won <= 0) return false;
            CallAirPay += won;
            AirPayToday += won;
            AddBonus(won, "체공 수당");
            return true;
        }

        // An accident while carrying the food, counted for 위험 수당 (the rider calls it as it is thrown).
        public void CountRiskAccident()
        {
            if (CarryingFood) CallRiskAccidents++;
        }

        // At the delivery (CompleteDelivery): in time, the call's accidents up to the cap are paid. The call is over
        // either way.
        private void PayRisk(bool late)
        {
            int accidents = Mathf.Min(CallRiskAccidents, GrowthSettings.RiskPayMaxAccidents);
            int won = late ? 0 : accidents * Growth.RiskPayPerAccident;
            ResetCallPay();
            if (won <= 0) return;
            RiskPayToday += won;
            AddBonus(won, "위험 수당");
        }
    }
}
