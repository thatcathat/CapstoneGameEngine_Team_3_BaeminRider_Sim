using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // The world-space warning for design doc 8.9: a low-poly meteor coming down from the north-west and an orange
    // line around the tested blocked footprint. Everything is made at runtime so the scene and prefabs stay untouched.
    // There is no collider or physics here; MeteorStrikeEvent owns the warning clock and destroys this object at impact.
    public sealed class MeteorWarningVisual : MonoBehaviour
    {
        private const string CurvedLitShader = "DeliveryRider/Curved Lit";
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly Color WarningOrange = new Color(1f, 0.46f, 0.08f, 1f);
        private static readonly Color RockBrown = new Color(0.17f, 0.14f, 0.11f, 1f);
        private static readonly Color SmokeGrey = new Color(0.22f, 0.2f, 0.18f, 1f);

        private MeteorStrikeSettings settings;
        private Transform meteor;
        private LineRenderer groundLine;
        private LineRenderer fireTrail;
        private LineRenderer smokeTrail;
        private LineRenderer beaconOuter;
        private LineRenderer beaconInner;
        private SpriteRenderer glow;
        private Sprite glowSprite;
        private Texture2D glowTexture;
        private Mesh rockMesh;
        private Material rockMaterial;
        private Material warningMaterial;
        private Material smokeMaterial;
        private Material beaconMaterial;
        private Material glowMaterial;
        private Vector3 start;
        private Vector3 target;
        private float duration;
        private float endsAt;
        private float pulse;
        private bool active;

        public void Begin(Vector3 centre, Vector2[] footprint, float seconds, MeteorStrikeSettings strikeSettings)
        {
            settings = strikeSettings;
            duration = Mathf.Max(0.1f, seconds);
            endsAt = Time.time + duration;
            target = new Vector3(centre.x, GroundY(new Vector2(centre.x, centre.z), centre.y), centre.z);
            Vector3 northWest = new Vector3(-1f, 0f, 1f).normalized;
            start = target + northWest * settings.WarningSkyApproach + Vector3.up * settings.WarningSkyHeight;

            rockMaterial = MakeMaterial(RockBrown, false);
            warningMaterial = MakeMaterial(WarningOrange, true);
            smokeMaterial = MakeMaterial(SmokeGrey, false);
            BuildMeteor();
            BuildGroundLine(footprint, centre.y);
            BuildTrails();
            BuildBeacon();
            BuildGlow();
            active = true;
            ApplyPosition(0f);
        }

        private void Update()
        {
            if (!active) return;
            float remaining = Mathf.Max(0f, endsAt - Time.time);
            if (remaining <= 0f)
            {
                active = false;
                return;
            }
            float progress = 1f - remaining / duration;
            ApplyPosition(progress);
            float period = remaining <= 2f ? settings.WarningFastPulseSeconds : settings.WarningPulseSeconds;
            pulse += Time.deltaTime / period * Mathf.PI * 2f;
            if (groundLine != null)
            {
                float width = settings.WarningLineWidth * (0.72f + 0.28f * (0.5f + 0.5f * Mathf.Sin(pulse)));
                groundLine.startWidth = width;
                groundLine.endWidth = width;
            }
            PulseBeacon();
        }

        private void ApplyPosition(float progress)
        {
            float eased = progress * progress * (3f - 2f * progress);
            if (meteor != null)
            {
                meteor.position = Vector3.LerpUnclamped(start, target, eased);
                meteor.Rotate(new Vector3(35f, 70f, 20f) * Time.deltaTime, Space.Self);
            }
            if (glow != null && meteor != null) glow.transform.position = meteor.position;
            UpdateTrails();
        }

        private void BuildMeteor()
        {
            var go = new GameObject("Meteor");
            go.transform.SetParent(transform, false);
            meteor = go.transform;
            meteor.localScale = Vector3.one * settings.WarningMeteorRadius;

            rockMesh = BuildRockMesh();
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = rockMesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = rockMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            AddCrack(new Vector3(0f, 0f, 0.92f), new Vector3(0f, 0f, 0f));
            AddCrack(new Vector3(0.72f, 0.18f, 0.56f), new Vector3(28f, 42f, 20f));
            AddCrack(new Vector3(-0.58f, -0.12f, 0.66f), new Vector3(-18f, -38f, 42f));
        }

        private void AddCrack(Vector3 localPosition, Vector3 localEuler)
        {
            var crack = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crack.name = "MeteorCrack";
            crack.transform.SetParent(meteor, false);
            crack.transform.localPosition = localPosition;
            crack.transform.localRotation = Quaternion.Euler(localEuler);
            crack.transform.localScale = new Vector3(0.055f, 0.62f, 0.055f);
            var collider = crack.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            var renderer = crack.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = warningMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private void BuildGroundLine(Vector2[] footprint, float fallbackY)
        {
            if (footprint == null || footprint.Length < 3) return;
            groundLine = MakeLine("MeteorWarningLine", warningMaterial, settings.WarningLineWidth);
            groundLine.loop = true;
            groundLine.positionCount = footprint.Length;
            for (int i = 0; i < footprint.Length; i++)
            {
                var point = footprint[i];
                groundLine.SetPosition(i, new Vector3(point.x, GroundY(point, fallbackY) + settings.WarningLineLift, point.y));
            }
        }

        private void BuildTrails()
        {
            // Wider than the first pass: the fall has to read from across the neighbourhood.
            fireTrail = MakeLine("MeteorFireTrail", warningMaterial, settings.WarningLineWidth * 4f);
            fireTrail.positionCount = 6;
            smokeTrail = MakeLine("MeteorSmokeTrail", smokeMaterial, settings.WarningLineWidth * 7f);
            smokeTrail.positionCount = 5;
        }

        // A tall, faint orange column at the impact point. It rises above the district's roofs, so the warning can be
        // found from anywhere on the map, while the enlarged glowing meteor stays the main sky signal.
        private void BuildBeacon()
        {
            beaconMaterial = MakeUnlitMaterial(Color.white);
            beaconOuter = MakeLine("MeteorBeaconOuter", beaconMaterial, settings.WarningBeaconWidth);
            beaconInner = MakeLine("MeteorBeaconInner", beaconMaterial, settings.WarningBeaconWidth * 0.32f);
            var basePoint = new Vector3(target.x, target.y + 0.08f, target.z);
            var top = basePoint + Vector3.up * settings.WarningBeaconHeight;
            foreach (var line in new[] { beaconOuter, beaconInner })
            {
                line.positionCount = 2;
                line.SetPosition(0, basePoint);
                line.SetPosition(1, top);
            }
            PulseBeacon();
        }

        private void PulseBeacon()
        {
            float strength = 0.65f + 0.35f * (0.5f + 0.5f * Mathf.Sin(pulse));
            if (beaconOuter != null)
            {
                float width = settings.WarningBeaconWidth * (0.85f + 0.15f * strength);
                beaconOuter.startWidth = beaconOuter.endWidth = width;
                beaconOuter.startColor = new Color(1f, 0.42f, 0.06f, 0.2f * strength);
                beaconOuter.endColor = new Color(1f, 0.3f, 0.03f, 0f);
            }
            if (beaconInner != null)
            {
                float width = settings.WarningBeaconWidth * 0.32f * (0.9f + 0.1f * strength);
                beaconInner.startWidth = beaconInner.endWidth = width;
                beaconInner.startColor = new Color(1f, 0.55f, 0.12f, 0.72f * strength);
                beaconInner.endColor = new Color(1f, 0.35f, 0.05f, 0f);
            }
            if (glow != null)
            {
                glow.color = new Color(1f, 0.5f, 0.12f, 0.55f + 0.35f * strength);
                glow.transform.localScale = Vector3.one * (settings.WarningGlowSize * (0.92f + 0.08f * strength));
            }
        }

        private void BuildGlow()
        {
            glowMaterial = MakeUnlitMaterial(Color.white);
            glowTexture = BuildGlowTexture();
            glowSprite = Sprite.Create(glowTexture, new Rect(0f, 0f, 64f, 64f), new Vector2(0.5f, 0.5f), 64f);
            glowSprite.hideFlags = HideFlags.DontSave;
            var go = new GameObject("MeteorGlow");
            go.transform.SetParent(transform, false);
            glow = go.AddComponent<SpriteRenderer>();
            glow.sprite = glowSprite;
            glow.color = new Color(1f, 0.5f, 0.12f, 0.8f);
            if (glowMaterial != null) glow.sharedMaterial = glowMaterial;
            glow.shadowCastingMode = ShadowCastingMode.Off;
            glow.receiveShadows = false;
            glow.sortingOrder = -1;
            glow.transform.localScale = Vector3.one * settings.WarningGlowSize;
            PulseBeacon();
        }

        private LineRenderer MakeLine(string name, Material material, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.useWorldSpace = true;
            line.alignment = LineAlignment.View;
            line.textureMode = LineTextureMode.Stretch;
            line.numCapVertices = 2;
            line.numCornerVertices = 2;
            line.startWidth = width;
            line.endWidth = width;
            line.startColor = Color.white;
            line.endColor = Color.white;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private void UpdateTrails()
        {
            if (meteor == null) return;
            Vector3 back = start - target;
            if (back.sqrMagnitude < 0.001f) back = Vector3.up;
            back.Normalize();
            float length = settings.WarningTrailLength;
            if (fireTrail != null)
            {
                for (int i = 0; i < fireTrail.positionCount; i++)
                    fireTrail.SetPosition(i, meteor.position + back * (length * i / (fireTrail.positionCount - 1f)));
            }
            if (smokeTrail != null)
            {
                for (int i = 0; i < smokeTrail.positionCount; i++)
                    smokeTrail.SetPosition(i, meteor.position + back * (length * 1.15f * i / (smokeTrail.positionCount - 1f))
                        + Vector3.up * (0.45f + i * 0.18f));
            }
        }

        private float GroundY(Vector2 point, float fallback)
        {
            if (settings == null) return fallback;
            var origin = new Vector3(point.x, 200f, point.y);
            float best = float.NegativeInfinity;
            float y = fallback;
            // Buildings have flat roofs (normal.y ~ 1) just like ground, so the normal filter alone cannot tell
            // them apart. The ground is the deepest horizontal surface along the ray, so pick the farthest hit.
            foreach (var hit in Physics.RaycastAll(origin, Vector3.down, 400f, settings.GroundMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.rigidbody != null || hit.normal.y < 0.7f || hit.distance <= best) continue;
                best = hit.distance;
                y = hit.point.y;
            }
            return y;
        }

        private static Material MakeUnlitMaterial(Color color)
        {
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return null;
            var material = new Material(shader) { hideFlags = HideFlags.DontSave };
            material.color = color;
            return material;
        }

        // A soft orange core for the wide halo sprite.
        private static Texture2D BuildGlowTexture()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "MeteorWarningGlow",
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float distance = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                    float alpha = Mathf.Pow(1f - distance, 2.4f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private Material MakeMaterial(Color color, bool emissive)
        {
            Material material;
            var baseMaterial = settings != null ? settings.SiteMaterial : null;
            if (baseMaterial != null && baseMaterial.shader != null)
            {
                material = new Material(baseMaterial);
            }
            else
            {
                var shader = Shader.Find(CurvedLitShader);
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                if (shader == null) return null;
                material = new Material(shader);
            }
            material.hideFlags = HideFlags.DontSave;
            if (material.HasProperty(BaseColor)) material.SetColor(BaseColor, color);
            else if (material.HasProperty(ColorId)) material.SetColor(ColorId, color);
            if (emissive && material.HasProperty(EmissionColor))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor(EmissionColor, color * 0.7f);
            }
            return material;
        }

        private static Mesh BuildRockMesh()
        {
            var mesh = new Mesh { name = "MeteorWarningRock" };
            var vertices = new[]
            {
                new Vector3(0f, 1f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 1f),
                new Vector3(-1f, 0f, 0f), new Vector3(0f, 0f, -1f), new Vector3(0f, -1f, 0f),
            };
            var triangles = new[]
            {
                0, 1, 2, 0, 2, 3, 0, 3, 4, 0, 4, 1,
                5, 2, 1, 5, 3, 2, 5, 4, 3, 5, 1, 4,
            };
            // Both windings keep the small warning rock visible whichever way the camera sees it. The normals are the
            // octahedron's own outward directions, so the lit material still shades the faces from outside.
            var bothSides = new int[triangles.Length * 2];
            triangles.CopyTo(bothSides, 0);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                bothSides[triangles.Length + i] = triangles[i];
                bothSides[triangles.Length + i + 1] = triangles[i + 2];
                bothSides[triangles.Length + i + 2] = triangles[i + 1];
            }
            mesh.vertices = vertices;
            mesh.triangles = bothSides;
            mesh.normals = vertices;
            mesh.RecalculateBounds();
            return mesh;
        }

        private void OnDestroy()
        {
            if (rockMesh != null) Destroy(rockMesh);
            if (rockMaterial != null) Destroy(rockMaterial);
            if (warningMaterial != null) Destroy(warningMaterial);
            if (smokeMaterial != null) Destroy(smokeMaterial);
            if (beaconMaterial != null) Destroy(beaconMaterial);
            if (glowMaterial != null) Destroy(glowMaterial);
            if (glowSprite != null) Destroy(glowSprite);
            if (glowTexture != null) Destroy(glowTexture);
        }
    }
}