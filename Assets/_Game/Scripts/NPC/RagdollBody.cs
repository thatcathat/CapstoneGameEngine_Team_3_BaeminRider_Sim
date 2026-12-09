using UnityEngine;

namespace DeliveryRider
{
    // Physics bodies live outside the owner hierarchy. Forward existing punches, vehicle queries and chain contacts.
    public sealed class RagdollBody : MonoBehaviour, IPunchable, IVehicleHittable
    {
        private CharacterRagdoll ragdoll;
        public Component Owner => ragdoll != null ? ragdoll.Owner : null;
        public void Configure(CharacterRagdoll source) => ragdoll = source;
        public bool ReceivePunch(Vector3 direction) => Owner is IPunchable target && target.ReceivePunch(direction);
        public bool TryVehicleHit(Vector3 velocity) => Owner is IVehicleHittable target && target.TryVehicleHit(velocity);
        private void OnCollisionEnter(Collision collision) { if (ragdoll != null) ragdoll.ContactEnter(collision); }
        private void OnCollisionStay(Collision collision) { if (ragdoll != null) ragdoll.ContactStay(collision); }
    }
}
