using UnityEngine;

namespace DeliveryRider
{
    // 도둑 잡기 (spec section 2): rank 1 puts a marker on the pigeon or thief that took the food, and the punch that takes
    // it back says 「되찾음!」; rank 2 lets nothing take the food (the phone's alert tells it).
    public sealed partial class DeliverySession
    {
        // From TryLoseFood: true when the theft is refused.
        private bool ThiefCatchBlocks()
        {
            if (Growth.ThiefCatchRank < 2) return false;
            FoodTheftBlocked?.Invoke();
            return true;
        }

        private void MarkThief(Transform thief)
        {
            if (thief != null && Growth.ThiefCatchRank >= 1) ThiefMarker.Attach(this, thief);
        }

        private void NoteFoodRecovered()
        {
            if (Growth.ThiefCatchRank >= 1) GrowthCallouts.Show("되찾음!");
        }
    }
}
