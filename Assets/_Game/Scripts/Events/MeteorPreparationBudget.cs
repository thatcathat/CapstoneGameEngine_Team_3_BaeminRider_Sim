using System.Diagnostics;
using UnityEngine;

namespace DeliveryRider
{
    // One shared CPU allowance for the cloud pool, crater and fence, independent of the rendered frame rate.
    internal sealed class MeteorPreparationBudget
    {
        private readonly long ticks;
        private long deadline;
        private int frame;

        public MeteorPreparationBudget(float milliseconds)
        {
            ticks = (long)(Stopwatch.Frequency * milliseconds / 1000d);
            frame = Time.frameCount;
            deadline = Stopwatch.GetTimestamp() + ticks;
        }

        public bool Exhausted
        {
            get
            {
                long now = Stopwatch.GetTimestamp();
                if (frame != Time.frameCount)
                {
                    frame = Time.frameCount;
                    deadline = now + ticks;
                }
                return now >= deadline;
            }
        }
    }
}
