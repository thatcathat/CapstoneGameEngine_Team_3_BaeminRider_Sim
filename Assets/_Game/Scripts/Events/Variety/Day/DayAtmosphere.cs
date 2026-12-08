using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day: how the sky, light and haze look today (rain, fog, blackout, heat). DaySky sets the sun,
    // ambient light, sky colours and fog every LateUpdate; this runs after it (order 200) and bends those values each
    // frame, so nothing is stored and the team's sky settings and scene stay untouched. Off = DaySky's own look next frame.
    [DefaultExecutionOrder(200)]
    public sealed class DayAtmosphere : MonoBehaviour, IDayEffectPart
    {
        private static readonly int ZenithId = Shader.PropertyToID("_ZenithColor");
        private static readonly int HorizonId = Shader.PropertyToID("_HorizonColor");
        private static readonly int CoverageId = Shader.PropertyToID("_CloudCoverage");
        private static readonly int SkyZenithId = Shader.PropertyToID("_DaySkyZenith");
        private static readonly int FogId = Shader.PropertyToID("_DayFog");

        [Header("Sun and ambient (test values)")]
        [SerializeField, Min(0f)] private float sunIntensityScale = 1f;
        [SerializeField, Min(0f)] private float shadowStrengthScale = 1f;
        [SerializeField] private Color sunTint = Color.white;
        [SerializeField, Range(0f, 1f)] private float sunTintAmount;
        [SerializeField, Min(0f)] private float ambientScale = 1f;
        [SerializeField] private Color ambientTint = Color.white;
        [SerializeField, Range(0f, 1f)] private float ambientTintAmount;
        [Header("Sky (test values)")]
        [SerializeField] private Color skyTint = new Color(0.62f, 0.66f, 0.7f);
        [SerializeField, Range(0f, 1f)] private float skyTintAmount;
        [Tooltip("Negative keeps the day's own cloud cover.")]
        [SerializeField, Range(-1f, 1f)] private float cloudCoverage = -1f;
        [Header("Haze (test values)")]
        [SerializeField] private bool overrideFogDistance;
        [SerializeField, Min(0f)] private float fogStart = 10f;
        [SerializeField, Min(1f)] private float fogEnd = 170f;
        [Tooltip("0 = the haze is as thick high up as on the ground.")]
        [SerializeField, Range(0f, 1f)] private float fogHeightShare = 0.5f;
        [SerializeField] private Color fogTint = new Color(0.8f, 0.82f, 0.84f);
        [SerializeField, Range(0f, 1f)] private float fogTintAmount;

        private DaySky sky;

        public void Begin(DayContext context) => sky = context.Sky;

        private void LateUpdate()
        {
            // Without DaySky refreshing them each frame, scaling would pile up; do nothing then.
            if (sky == null || !sky.isActiveAndEnabled || sky.Sun == null || sky.Settings == null) return;
            var sun = sky.Sun;
            sun.intensity *= sunIntensityScale;
            sun.shadowStrength = Mathf.Clamp01(sun.shadowStrength * shadowStrengthScale);
            sun.color = Color.Lerp(sun.color, sunTint, sunTintAmount);
            RenderSettings.ambientLight = Color.Lerp(RenderSettings.ambientLight, ambientTint, ambientTintAmount) * ambientScale;
            RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, fogTint, fogTintAmount);
            // Work on a copy: RenderSettings.skybox is the shared asset, and changing it in the editor would rewrite the file.
            var skybox = RenderSettings.skybox != null ? new Material(RenderSettings.skybox) : null;
            if (skybox != null) RenderSettings.skybox = skybox;
            if (skybox != null)
            {
                if (skyTintAmount > 0f)
                {
                    if (skybox.HasProperty(ZenithId)) skybox.SetColor(ZenithId, Color.Lerp(skybox.GetColor(ZenithId), skyTint, skyTintAmount));
                    if (skybox.HasProperty(HorizonId)) skybox.SetColor(HorizonId, RenderSettings.fogColor);
                }
                if (cloudCoverage >= 0f && skybox.HasProperty(CoverageId)) skybox.SetFloat(CoverageId, cloudCoverage);
            }
            if (skyTintAmount > 0f)
            {
                // The town's haze reads the sky overhead from this global (alpha is a weight, keep it).
                var zenith = Shader.GetGlobalColor(SkyZenithId);
                var tinted = Color.Lerp(zenith, Linear(skyTint), skyTintAmount);
                Shader.SetGlobalColor(SkyZenithId, new Color(tinted.r, tinted.g, tinted.b, zenith.a));
            }
            if (overrideFogDistance && RenderSettings.fog)
            {
                var fog = Shader.GetGlobalVector(FogId);
                float end = Mathf.Max(fogEnd, fogStart + 1f);
                Shader.SetGlobalVector(FogId, new Vector4(fogStart, 1f / (end - fogStart), fogHeightShare, fog.w));
            }
        }

        private static Color Linear(Color color) => QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
    }
}
