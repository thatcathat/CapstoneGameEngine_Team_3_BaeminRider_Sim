namespace DeliveryRider
{
    // events-trial pack Day (#91 정전): the neighbourhood's evening lights (windows, lamps, street lights) stay dark all
    // day. Switching the team's lighting component off makes it restore the original materials and turn every street
    // light off; switching it back on brings the evening back.
    public sealed class DayStreetLightsOff : UnityEngine.MonoBehaviour, IDayEffectPart
    {
        private NeighborhoodEveningLights lights;

        public void Begin(DayContext context)
        {
            lights = context.EveningLights;
            if (lights != null) lights.enabled = false;
        }

        private void OnDisable()
        {
            if (lights != null) lights.enabled = true;
        }
    }
}
