using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // Presentation only: the original mesh and all food pickup/drop collision dimensions stay unchanged.
    internal sealed class DeliveryBagReadability : IDisposable
    {
        private const float RingSize = .54f;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        private static readonly int ReceiveShadows = Shader.PropertyToID("_ReceiveShadows");

        private readonly Renderer bagRenderer;
        private readonly Material original, bagMaterial, accent;
        private readonly Mesh stripeMesh, ringMesh;
        private readonly GameObject stripe;
        private static readonly Color BagAmber = new Color(.91f, .38f, .10f);
        private static readonly Color LabelCream = new Color(1f, .86f, .56f);

        private DeliveryBagReadability(Renderer renderer, Bounds bounds, Shader shader)
        {
            bagRenderer = renderer;
            original = renderer.sharedMaterial;
            bagMaterial = new Material(original) { name = "Delivery Bag Amber", hideFlags = HideFlags.DontSave };
            accent = new Material(shader) { name = "Delivery Readability Accent", hideFlags = HideFlags.DontSave };
            bagMaterial.shader = shader;
            ApplyMatteColor(bagMaterial, BagAmber, .19f);
            bagMaterial.EnableKeyword("_RIDER_SKY_FILL");
            ApplyMatteColor(accent, LabelCream, .36f);
            // The thin marking keeps its level in street shadow without adding an actual light.
            accent.SetFloat(ReceiveShadows, 0f);
            accent.EnableKeyword("_RECEIVE_SHADOWS_OFF");
            renderer.sharedMaterial = bagMaterial;
            stripeMesh = BuildStripes(bounds);
            stripe = AddMesh(renderer.transform, "Delivery Bag Tape", stripeMesh);
            ringMesh = BuildRing();
        }

        internal static DeliveryBagReadability Create(GameObject bag)
        {
            if (bag == null || !bag.TryGetComponent<MeshRenderer>(out var renderer)
                || !bag.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null
                || renderer.sharedMaterial == null) return null;
            var shader = Shader.Find("DeliveryRider/Curved Lit");
            return shader != null ? new DeliveryBagReadability(renderer, filter.sharedMesh.bounds, shader) : null;
        }

        internal void MarkDropped(GameObject bag, Vector3 position, Vector3 groundNormal)
        {
            var mark = AddMesh(bag.transform, "Dropped Food Ground Mark", ringMesh);
            mark.transform.SetPositionAndRotation(position + groundNormal * .024f,
                Quaternion.FromToRotation(Vector3.up, groundNormal));
            // The cue is world-sized even if the carrier scales its bag asymmetrically.
            var scale = bag.transform.lossyScale;
            mark.transform.localScale = new Vector3(
                RingSize / Mathf.Max(.001f, Mathf.Abs(scale.x)), 1f,
                RingSize / Mathf.Max(.001f, Mathf.Abs(scale.z)));
        }

        private GameObject AddMesh(Transform parent, string label, Mesh mesh)
        {
            var go = new GameObject(label) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = go.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = accent;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            return go;
        }

        private static void ApplyMatteColor(Material material, Color color, float lift)
        {
            material.SetColor(BaseColor, color);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", .17f);
            material.SetColor(Emission, color * lift);
            material.EnableKeyword("_EMISSION");
        }

        private static Mesh BuildStripes(Bounds bounds)
        {
            var vertices = new Vector3[16];
            var triangles = new int[24];
            Vector3 p = bounds.center;
            Vector3 e = bounds.extents * 1.018f;
            float mid = p.y + e.y * .22f, half = e.y * .12f;
            var corners = new[]
            {
                new Vector3(p.x-e.x, mid, p.z-e.z), new Vector3(p.x-e.x, mid, p.z+e.z),
                new Vector3(p.x+e.x, mid, p.z+e.z), new Vector3(p.x+e.x, mid, p.z-e.z),
            };
            for (int i = 0; i < 4; i++)
            {
                int v = i * 4, t = i * 6;
                Vector3 a = corners[i], b = corners[(i + 1) % 4];
                vertices[v] = a - Vector3.up * half; vertices[v+1] = a + Vector3.up * half;
                vertices[v+2] = b + Vector3.up * half; vertices[v+3] = b - Vector3.up * half;
                triangles[t] = v; triangles[t+1] = v+2; triangles[t+2] = v+1;
                triangles[t+3] = v; triangles[t+4] = v+3; triangles[t+5] = v+2;
            }
            return BuildMesh("Delivery Bag Tape Mesh", vertices, triangles);
        }

        private static Mesh BuildRing()
        {
            const int arcs = 4, segments = 6;
            var vertices = new Vector3[arcs * (segments + 1) * 2];
            var triangles = new int[arcs * segments * 6];
            for (int i = 0; i < arcs; i++)
                for (int k = 0; k <= segments; k++)
                {
                    float rad = (i * 90f + 10f + 70f * k / segments) * Mathf.Deg2Rad;
                    Vector3 direction = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
                    int v = 2 * (i * (segments + 1) + k);
                    vertices[v] = direction * .84f;
                    vertices[v+1] = direction;
                    if (k == segments) continue;
                    int t = (i * segments + k) * 6;
                    triangles[t] = v; triangles[t+1] = v+3; triangles[t+2] = v+1;
                    triangles[t+3] = v; triangles[t+4] = v+2; triangles[t+5] = v+3;
                }
            return BuildMesh("Dropped Food Ground Mark Mesh", vertices, triangles);
        }

        private static Mesh BuildMesh(string label, Vector3[] vertices, int[] triangles)
        {
            var mesh = new Mesh { name = label, hideFlags = HideFlags.DontSave, vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Dispose()
        {
            if (bagRenderer != null && bagRenderer.sharedMaterial == bagMaterial) bagRenderer.sharedMaterial = original;
            UnityEngine.Object.Destroy(stripe);
            UnityEngine.Object.Destroy(stripeMesh);
            UnityEngine.Object.Destroy(ringMesh);
            UnityEngine.Object.Destroy(accent);
            UnityEngine.Object.Destroy(bagMaterial);
        }
    }
}
