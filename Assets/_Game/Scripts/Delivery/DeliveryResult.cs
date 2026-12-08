namespace DeliveryRider
{
    // Snapshot completed deliveries so asset edits cannot rewrite historical earnings.
    public sealed class DeliveryResult
    {
        public int Stars { get; }
        public bool Doubled { get; }
        public int Number { get; }
        public string Restaurant { get; }
        public string Customer { get; }
        public double DurationSeconds { get; }
        public bool WasLate { get; }
        public int Reward { get; }

        public DeliveryResult(DeliveryOrderOffer order, double durationSeconds, bool wasLate, int reward, int stars = 0, bool doubled = false)
        {
            Number = order.Number;
            Restaurant = order.RestaurantName;
            Customer = order.CustomerName;
            DurationSeconds = durationSeconds;
            WasLate = wasLate;
            Reward = reward; Stars = stars; Doubled = doubled;
        }
    }
}
