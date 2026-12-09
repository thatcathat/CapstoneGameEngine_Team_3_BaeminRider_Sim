using UnityEngine;

namespace DeliveryRider
{
    // ◆ 연쇄 펀치 (growth plan v1, section 5): a walker the rider punched sets off what its flight touches. A car is
    // thrown, a manhole or hydrant bursts. onward is how many more links what was set off may pass on (rank 2 gives one).
    public interface IChainTriggerable
    {
        // origin is the flier, so a burst can throw it on; false when this cannot go off now.
        bool TryChainTrigger(Vector3 velocity, int onward, Component origin);
    }

    // A flier that something it set off can throw on, keeping what is left of the chain.
    public interface IChainCarrier
    {
        void ContinueChain(Vector3 velocity, int onward, Object from);
    }

    public static class ChainLinks
    {
        private static readonly Collider[] hits = new Collider[32];

        // The first thing within the shape that takes the chain, other than the flier and what it last set off.
        public static IChainTriggerable PassCapsule(Vector3 a, Vector3 b, float radius, Vector3 velocity, int onward, Component origin, Object exclude)
            => Pass(Physics.OverlapCapsuleNonAlloc(a, b, radius, hits, HazardPhysics.Everything, QueryTriggerInteraction.Collide),
                velocity, onward, origin, exclude);

        public static IChainTriggerable PassBox(Vector3 center, Vector3 halfExtents, Quaternion rotation, Vector3 velocity, int onward, Component origin, Object exclude)
            => Pass(Physics.OverlapBoxNonAlloc(center, halfExtents, hits, rotation, HazardPhysics.Everything, QueryTriggerInteraction.Collide),
                velocity, onward, origin, exclude);

        private static IChainTriggerable Pass(int count, Vector3 velocity, int onward, Component origin, Object exclude)
        {
            for (int i = 0; i < count; i++)
            {
                var target = hits[i].GetComponentInParent<IChainTriggerable>();
                if (target == null || ReferenceEquals(target, origin) || exclude != null && ReferenceEquals(target, exclude)) continue;
                if (target.TryChainTrigger(velocity, onward, origin)) return target;
            }
            return null;
        }
    }
}
