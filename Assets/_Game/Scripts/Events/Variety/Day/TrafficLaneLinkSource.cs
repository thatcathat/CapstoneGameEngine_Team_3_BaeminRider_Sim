using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day: publishes the scene's TrafficNetwork to a TrafficLaneLink asset while this scene runs.
    // Awake, so the link is ready before any placed hazard starts.
    public sealed class TrafficLaneLinkSource : MonoBehaviour
    {
        [SerializeField] private TrafficLaneLink link;
        [SerializeField] private TrafficNetwork network;

        private void Awake() { if (link != null && network != null) link.Set(network); }
        private void OnDestroy() { if (link != null) link.Clear(network); }
    }
}
