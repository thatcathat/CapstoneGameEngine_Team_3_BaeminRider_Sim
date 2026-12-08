using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day: hands a prop to some of the town's walkers for the day (#88 소나기: umbrellas). The prop is
    // a visual child of the walker, so it tumbles with them when they are bowled over; it goes when the effect ends.
    // Walkers that appear later (respawned, fans) are covered by a slow re-check.
    public sealed class DayWalkerProps : MonoBehaviour, IDayEffectPart
    {
        [Tooltip("Inactive child used as the template.")]
        [SerializeField] private GameObject prop;
        [SerializeField, Range(0f, 1f)] private float share = 0.7f;
        [SerializeField] private Vector3 mount = new Vector3(0.25f, 1.95f, 0.05f);
        [SerializeField] private Color[] colors = System.Array.Empty<Color>();
        [SerializeField, Min(0.5f)] private float recheckSeconds = 4f;

        private readonly HashSet<TrafficPedestrian> seen = new HashSet<TrafficPedestrian>();
        private readonly List<GameObject> made = new List<GameObject>();
        private PedestrianNetwork pedestrians;
        private System.Random random;
        private float nextCheckAt;

        public void Begin(DayContext context)
        {
            pedestrians = context.Pedestrians;
            random = context.Random ?? new System.Random();
            if (prop != null) prop.SetActive(false);
            Hand();
        }

        private void Update()
        {
            if (Time.time < nextCheckAt) return;
            Hand();
        }

        private void Hand()
        {
            nextCheckAt = Time.time + recheckSeconds;
            if (pedestrians == null || prop == null) return;
            foreach (var walker in pedestrians.Pedestrians)
            {
                if (walker == null || !seen.Add(walker) || random.NextDouble() >= share) continue;
                var copy = Instantiate(prop, walker.transform, false);
                copy.name = prop.name;
                copy.transform.localPosition = mount;
                copy.transform.localRotation = Quaternion.Euler(0f, (float)random.NextDouble() * 360f, (float)random.NextDouble() * 10f - 5f);
                if (colors.Length > 0) Paint(copy, colors[random.Next(colors.Length)]);
                copy.SetActive(true);
                made.Add(copy);
            }
        }

        // The canopy (first renderer) takes the colour through a property block, so the shared material stays as is.
        private static void Paint(GameObject copy, Color color)
        {
            var renderer = copy.GetComponentInChildren<Renderer>();
            if (renderer == null) return;
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            block.SetColor("_BaseColor", color);
            renderer.SetPropertyBlock(block);
        }

        private void OnDisable()
        {
            foreach (var copy in made) if (copy != null) Destroy(copy);
            made.Clear();
            seen.Clear();
        }
    }
}
