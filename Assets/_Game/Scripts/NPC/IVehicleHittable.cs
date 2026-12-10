using UnityEngine;

namespace DeliveryRider
{
    // People a passing car throws (walkers, crowd members, the delivery recipient). The car keeps driving.
    public interface IVehicleHittable
    {
        // Returns false when the person cannot be thrown now (already flying, time stopped).
        bool TryVehicleHit(Vector3 velocity);
    }

    internal enum ImpactKind { Traffic, Trap, Disaster, PlayerPunch, PlayerBody, Chain, Shell, CreeperBlast }

    internal readonly struct WorldImpact
    {
        public readonly Component Source;
        public readonly ImpactKind Kind;
        public readonly Vector3 Point, Velocity;
        public readonly int AttackId, ChainDepth;
        public readonly bool PlayerResponsible;
        public Vector3 Direction => Velocity.normalized;

        public WorldImpact(Component source, ImpactKind kind, Vector3 point, Vector3 velocity,
            int attackId, bool playerResponsible, int chainDepth)
        {
            Source = source; Kind = kind; Point = point; Velocity = velocity;
            AttackId = attackId; PlayerResponsible = playerResponsible; ChainDepth = chainDepth;
        }
    }

    internal interface IWorldImpactReceiver { bool TryImpact(in WorldImpact impact); }

    // The producer owns the attack lifetime (one swing, rush, explosion or collision sweep).
    // Different producers and distinct pulses never share a rejection latch.
    internal sealed class ImpactAttack
    {
        private readonly System.Collections.Generic.HashSet<Component> contacted = new System.Collections.Generic.HashSet<Component>();
        private static int nextId;
        private int id;

        public void Begin() { contacted.Clear(); id = unchecked(++nextId); }

        public static Component Owner(Collider collider)
            => collider == null ? null : Owner(collider.attachedRigidbody)
                ?? collider.GetComponentInParent<IWorldImpactReceiver>() as Component;

        public static Component Owner(Rigidbody body)
        {
            if (body == null) return null;
            return body.TryGetComponent<RagdollBody>(out var limb) ? limb.Owner : body;
        }

        public bool TryHit(Component source, Component target, ImpactKind kind, Vector3 point,
            Vector3 velocity, bool playerResponsible = false, int depth = 0)
        {
            if (target == null || target == source) return false;
            if (target is RagdollBody limb) target = limb.Owner;
            if (target == null || target == source) return false;
            if (id == 0) Begin();
            var impact = new WorldImpact(source, kind, point, velocity, id, playerResponsible, depth);
            if (kind == ImpactKind.PlayerPunch && target is IPunchable punchable)
                return contacted.Add(target) && punchable.ReceivePunch(impact.Direction);
            var receiver = target as IWorldImpactReceiver ?? target.GetComponent<IWorldImpactReceiver>();
            var owner = receiver as Component;
            return owner != null && owner != source && contacted.Add(owner) && receiver.TryImpact(impact);
        }

        public static bool CanReceive(Rigidbody body)
        {
            var owner = Owner(body);
            return owner != null && owner.TryGetComponent<IWorldImpactReceiver>(out _);
        }
    }
}
