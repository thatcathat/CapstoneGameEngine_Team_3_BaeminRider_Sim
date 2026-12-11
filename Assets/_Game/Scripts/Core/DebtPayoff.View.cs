using UnityEngine;

namespace DeliveryRider
{
    // The ending's camera, and the sunset it looks into.
    public sealed partial class DebtPayoff
    {
        private static readonly int ZenithId = Shader.PropertyToID("_ZenithColor"), HorizonId = Shader.PropertyToID("_HorizonColor");
        private static readonly int SunColorId = Shader.PropertyToID("_SunColor"), SunDirectionId = Shader.PropertyToID("_SunDirection"), SunSizeId = Shader.PropertyToID("_SunSize");
        private static readonly int DuskId = Shader.PropertyToID("_Dusk"), SkyLitId = Shader.PropertyToID("_CloudLit"), SkyShadeId = Shader.PropertyToID("_CloudShade");
        private static readonly int CloudLitId = Shader.PropertyToID("_DayCloudLit"), CloudShadeId = Shader.PropertyToID("_DayCloudShade"), CloudSunId = Shader.PropertyToID("_DayCloudSun");
        private static readonly int FogZenithId = Shader.PropertyToID("_DaySkyZenith"), FogGlowId = Shader.PropertyToID("_DaySkyGlow");
        private static readonly Color Zenith = new Color(.56f, .47f, .66f), Horizon = new Color(1f, .72f, .52f), Glow = new Color(1f, .72f, .42f, 0f);
        private static readonly Color CloudLight = new Color(1f, .84f, .7f), CloudDark = new Color(.79f, .62f, .68f), Ambient = new Color(.74f, .62f, .59f);

        private static float Hit(float at, float now, float fade) => now >= at ? Mathf.Exp(-(now - at) * fade) : 0f;

        private void PoseCamera()
        {
            static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
            static Vector3 L(Vector3 a, Vector3 b, float k) => Vector3.Lerp(a, b, k);
            Vector3 from, to;
            float t = time, fov = 42f, shake = 0f;
            if (phase == Phase.Card)
            {
                // Drifts slowly behind the card.
                float k = Mathf.Min(t - End, 40f);
                from = V(5.6f + k * .03f, 2.1f + k * .02f, 6.9f);
                to = V(-6f, 1.5f, 2.9f);
                fov = 44f;
            }
            else if (t < Feet)
            {
                float k = Smooth(0f, 2.6f, t);
                from = L(V(-1.5f, 1.7f, 10.6f), V(-.9f, 1.5f, 9.7f), k);
                to = L(V(.7f, 1.15f, 5.6f), V(.75f, 1.05f, 5.6f), k);
            }
            else if (t < Come)
            {
                from = V(-2.35f, .2f, 6.25f);
                to = L(V(-5f, .42f, 5.55f), V(-5f, .62f, 5.5f), (t - Feet) / (Come - Feet));
                fov = 34f;
            }
            else if (t < Gun)
            {
                // Comes closer to the sunglasses in one move, never back.
                float k = Smooth(Come, 5.9f, t), j = Smooth(5.7f, 6.9f, t), z = Smooth(6.9f, Gun, t);
                from = L(L(L(V(1.1f, .42f, 6.2f), V(.85f, .7f, 6.15f), k), V(-.12f, 1.24f, 6.22f), j), V(-.2f, 1.26f, 6.2f), z);
                to = L(L(V(-2.4f, 1.15f, 5.6f), V(-1.75f, 1.02f, 5.6f), k), V(-1.75f, 1.4f, 5.6f), j);
                fov = Mix(40f, 34f, j);
            }
            else if (t < Fire)
            {
                float k = Smooth(8.8f, 9.35f, t);
                from = L(V(-.5f, 1.2f, 9.6f), V(-.1f, 1.25f, 8.9f), k);
                to = L(V(-.7f, 1.05f, 5.6f), V(-.05f, 1.1f, 5.6f), k);
                shake = .05f * Hit(9.35f, t, 9f);
            }
            else if (t < Blast)
            {
                from = L(V(0f, 1.35f, 10.3f), V(.25f, 1.6f, 9.7f), Smooth(Fire, Blast, t));
                to = V(.1f, 1.2f, 5.6f);
                shake = .028f;
            }
            else if (t < Face)
            {
                from = L(V(3.3f, 1.85f, 6.75f), V(2.95f, 1.75f, 6.65f), Smooth(Blast, Face, t));
                to = V(-1.6f, 1.1f, 5.55f);
                fov = 44f;
                shake = .03f;
            }
            else if (t < Daze)
            {
                from = L(V(-.35f, 1.35f, 7.1f), V(-.1f, 1.35f, 6.9f), Smooth(Face, Daze, t));
                to = V(1.75f, 1.32f, 5.6f);
                fov = 36f;
                shake = .022f * (1f - Smooth(Last, Daze, t));
            }
            else if (t < Coin)
            {
                float j = Smooth(16.2f, 17.7f, t);
                from = L(L(V(-.1f, 1.4f, 6.35f), V(.1f, 1.4f, 6.3f), Smooth(15f, 16f, t)), V(-.75f, 1.5f, 6.75f), j);
                to = L(V(1.75f, 1.42f, 5.6f), V(1.75f, 1.84f, 5.6f), j);
                fov = 36f;
            }
            else if (t < Flip + .05f)
            {
                from = L(V(.35f, 1.25f, 7.5f), V(.2f, 1.3f, 7.3f), Smooth(Coin, Flip, t));
                to = V(-1.5f, 1.15f, 5.55f);
                fov = 38f;
            }
            else if (t < Leave)
            {
                float k = Smooth(Flip + .05f, Land - .1f, t), j = Smooth(Land + .2f, Paid + .4f, t);
                from = L(L(V(-.5f, 1.1f, 10.2f), V(.35f, 1.25f, 9.9f), k), V(.1f, 1.4f, 9.2f), j);
                to = L(L(V(-.5f, 1.7f, 5.6f), V(1.1f, 1.45f, 5.6f), k), V(.45f, 1.3f, 5.6f), j);
                shake = .03f * Hit(Land, t, 9f) + .09f * Hit(Stamp, t, 8f);
            }
            else
            {
                float k = Smooth(Leave, End, t);
                from = L(V(5.3f, 1.05f, 7.3f), V(5.7f, 1.25f, 7.5f), k);
                to = L(V(-1.2f, 1.15f, 5.5f), V(-1.6f, 1.3f, 5.5f), k);
                fov = 40f;
                shake = .05f * Hit(Fall + .5f, t, 7f);
            }
            shake *= GameSettings.ShakeScale;
            from.x += Mathf.Sin(t * 113f) * shake;
            from.y += Mathf.Sin(t * 157f + 1f) * shake;
            lens.transform.SetPositionAndRotation(P(from), Quaternion.LookRotation(P(to) - P(from)));
            SetFov(fov);
        }

        // The sun goes down at the end of the street. DaySky writes the same values every frame, right before this.
        private void SetSunset()
        {
            var way = D(-26f, 5.4f, 4.5f).normalized;
            var sun = sky.Sun;
            sun.transform.rotation = Quaternion.LookRotation(-way);
            sun.color = Hex(0xff9d57);
            sun.intensity = 1.1f;
            sun.shadowStrength = .75f;
            sun.cookie = null; // No cloud shadows.
            RenderSettings.ambientLight = Ambient;
            RenderSettings.fogColor = Horizon;
            // Global colours are passed as they are, material colours are converted by Unity (DaySky.ShaderColor).
            Shader.SetGlobalVector(CloudSunId, new Vector4(way.x, way.y, way.z, 0f));
            Shader.SetGlobalColor(CloudLitId, CloudLight.linear);
            Shader.SetGlobalColor(CloudShadeId, CloudDark.linear);
            Shader.SetGlobalColor(FogZenithId, Zenith.linear);
            Shader.SetGlobalColor(FogGlowId, Glow.linear); // Alpha 0: the haze stays warm.
            var skybox = RenderSettings.skybox;
            // Only DaySky's own copy, never the project's material.
            if (skybox == null || (skybox.hideFlags & HideFlags.DontSave) == 0 || !skybox.HasProperty(HorizonId)) return;
            skybox.SetColor(ZenithId, Zenith);
            skybox.SetColor(HorizonId, Horizon);
            skybox.SetColor(SunColorId, Glow);
            skybox.SetVector(SunDirectionId, way);
            skybox.SetFloat(SunSizeId, 6f);
            skybox.SetFloat(DuskId, 0f);
            skybox.SetColor(SkyLitId, CloudLight);
            skybox.SetColor(SkyShadeId, CloudDark);
        }
    }
}
