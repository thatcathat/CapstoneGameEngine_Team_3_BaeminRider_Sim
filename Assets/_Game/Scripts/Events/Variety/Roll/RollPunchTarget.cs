using UnityEngine;

namespace DeliveryRider
{
    // events-trial Roll pack: sits on a punchable actor (goose, boar, players, clones, hive, flyer man) next to its
    // solid collider and hands the rider's punch to the event that owns the actor.
    public sealed class RollPunchTarget : MonoBehaviour, IPunchable
    {
        [SerializeField] private RollActorHazard owner;
        [SerializeField] private int index;

        public bool ReceivePunch(Vector3 direction) => owner != null && owner.isActiveAndEnabled && owner.ReceiveActorPunch(index, direction);
    }
}
