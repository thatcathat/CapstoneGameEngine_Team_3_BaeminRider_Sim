using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    // What a pack installer may use from the game scene (FourDistrictPrototype_MyeongjiExpanded).
    public sealed class EventPackContext
    {
        public Scene Scene;
        public DeliverySession Session;
        public RiderMotor Rider;
        public RoadNetwork Ground;
        public PedestrianNetwork Pedestrians;
        public TrafficNetwork Traffic;
        public HazardPlanner Planner;
        public HazardCandidates Candidates;
        public System.Text.StringBuilder Report = new System.Text.StringBuilder();
    }
}
