using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day: lets a pool prefab (which cannot reference scene objects) reach the scene's traffic lanes.
    // A TrafficLaneLinkSource in the game scene fills it while that scene runs; the value is never saved.
    [CreateAssetMenu(menuName = "Delivery Rider/Traffic Lane Link")]
    public sealed class TrafficLaneLink : ScriptableObject
    {
        [System.NonSerialized] private TrafficNetwork network;

        public TrafficNetwork Network => network;
        public void Set(TrafficNetwork lanes) => network = lanes;
        public void Clear(TrafficNetwork lanes) { if (network == lanes) network = null; }
    }
}
