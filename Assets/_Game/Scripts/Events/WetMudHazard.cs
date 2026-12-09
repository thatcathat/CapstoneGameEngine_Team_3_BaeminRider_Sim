using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class WetMudHazard : MonoBehaviour, IPlacedHazard
    {
        public const string Type = "wetmud";
        public const float HalfLength = 8f;
        private const float SurfaceClearance = 0.012f;
        private const int Across = 24, Along = 32;
        private static readonly List<WetMudHazard> active = new List<WetMudHazard>();
        [SerializeField, Range(0.1f, 1f)] private float speedScale = 0.6f;
        [SerializeField] private Rigidbody barricadePrefab;
        private RoadNetwork ground;
        private WetMudTerrain terrain;
        private float halfWidth;
        private float visualRoadLift;
        private readonly float[] grade = new float[Along + 1];
        private Mesh mesh;
        private bool excavated;
        internal float HalfWidth => halfWidth;

        public void Place(DeliverySession owner, RoadNetwork roads, HazardCandidate spot)
        {
            ground = roads;
            halfWidth = spot.halfWidth;
        }

        private void Awake()
        {
            if (ground == null || halfWidth <= 0f) { enabled = false; return; }
            PlaceBarricades();
        }

        internal void PrepareSurface()
        {
            if (mesh != null) return;
            for (int i = 0; i <= Along; i++)
            {
                var centre = transform.TransformPoint(new Vector3(0f, 0f, Mathf.Lerp(-HalfLength, HalfLength, i / (float)Along)));
                grade[i] = transform.InverseTransformPoint(ground.OnGround(centre, 0f)).y;
            }
            // The legacy map draws its asphalt above its flat terrain collider. Imported roads already carry their grade.
            foreach (var collider in ground.TerrainColliders)
                if (collider != null && collider.name.StartsWith("DistrictGround"))
                { visualRoadLift = RoadSurface.AsphaltLift; break; }
            BuildSurface();
        }

        private void OnEnable()
        {
            GetComponent<MeshRenderer>().enabled = false;
            active.Add(this);
            terrain = ground.GetComponent<WetMudTerrain>();
            if (terrain == null) terrain = ground.gameObject.AddComponent<WetMudTerrain>();
            terrain.Add(this);
        }

        private void OnDisable()
        {
            active.Remove(this);
            excavated = false;
            if (terrain != null) terrain.Remove(this);
        }
        private void OnDestroy() { if (mesh != null) Destroy(mesh); }

        internal void ShowSurface()
        {
            GetComponent<MeshRenderer>().enabled = true;
            excavated = true;
        }

        internal static void HideUnderCrater(UnityEngine.SceneManagement.Scene scene, Vector3 centre, float radius, List<MeshRenderer> hidden)
        {
            foreach (var patch in active)
            {
                if (patch.gameObject.scene != scene || !patch.excavated) continue;
                var local = patch.transform.InverseTransformPoint(centre);
                float x = Mathf.Max(0f, Mathf.Abs(local.x) - patch.halfWidth);
                float z = Mathf.Max(0f, Mathf.Abs(local.z) - HalfLength);
                if (x * x + z * z > radius * radius) continue;
                var renderer = patch.GetComponent<MeshRenderer>();
                if (!renderer.enabled) continue;
                renderer.enabled = false;
                hidden.Add(renderer);
            }
        }

        internal Vector3 AtRoadHeight(Vector3 world)
        {
            var local = transform.InverseTransformPoint(world);
            float row = Mathf.InverseLerp(-HalfLength, HalfLength, local.z) * Along;
            int before = Mathf.Min(Mathf.FloorToInt(row), Along - 1);
            local.y = Mathf.Lerp(grade[before], grade[before + 1], row - before);
            return transform.TransformPoint(local);
        }

        public static float SpeedScaleAt(Vector3 position)
        {
            float scale = 1f;
            foreach (var patch in active)
                if (patch.excavated && patch.speedScale < scale && patch.Contains(position)) scale = patch.speedScale;
            return scale;
        }

        internal static Vector3 FollowRoadHeight(Vector3 position, UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var patch in active)
                if (patch.gameObject.scene == scene && patch.excavated && patch.Contains(position))
                    return patch.AtRoadHeight(position);
            return position;
        }

        public static bool FitsOpenZone(HazardCandidate spot, HazardZoneFilter open)
        {
            for (int z = -1; z <= 1; z++)
                for (int x = -1; x <= 1; x++)
                    if (!open.PointOpen(spot.position + spot.rotation * new Vector3(x * spot.halfWidth, 0f,
                        z * HalfLength))) return false;
            return true;
        }

        private bool Contains(Vector3 position)
        {
            var local = transform.InverseTransformPoint(position);
            if (Mathf.Abs(local.x) > halfWidth || Mathf.Abs(local.z) > HalfLength) return false;
            float height = position.y - AtRoadHeight(position).y;
            return height >= -0.25f && height <= 1.5f;
        }

        private void PlaceBarricades()
        {
            if (barricadePrefab == null) return;
            float spacingFromCentre = halfWidth * 0.55f;
            for (int end = -1; end <= 1; end += 2)
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side * spacingFromCentre;
                    float z = end * (HalfLength + 0.3f);
                    var position = ground.OnGround(transform.TransformPoint(new Vector3(x, 0f, z)), 0.025f);
                    var rotation = transform.rotation * Quaternion.Euler(0f, end * side * 8f, 0f);
                    Instantiate(barricadePrefab, position, rotation, transform);
                }
        }

        private void BuildSurface()
        {
            int stride = Across + 1;
            int topCount = stride * (Along + 1);
            int borderCount = 2 * (Across + Along);
            var vertices = new Vector3[topCount + 2 * borderCount];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[(Across * Along + borderCount) * 6];
            int triangle = 0;
            for (int z = 0; z <= Along; z++)
            {
                float v = z / (float)Along;
                for (int x = 0; x <= Across; x++)
                {
                    float u = x / (float)Across;
                    int i = z * stride + x;
                    vertices[i] = new Vector3(Mathf.Lerp(-halfWidth, halfWidth, u), grade[z] + visualRoadLift + SurfaceClearance,
                        Mathf.Lerp(-HalfLength, HalfLength, v));
                    uv[i] = new Vector2(u, v);
                    if (z == Along || x == Across) continue;
                    triangles[triangle++] = i;
                    triangles[triangle++] = i + stride;
                    triangles[triangle++] = i + 1;
                    triangles[triangle++] = i + 1;
                    triangles[triangle++] = i + stride;
                    triangles[triangle++] = i + stride + 1;
                }
            }

            // Close the cut edges up toward the original sidewalk surface.
            var border = new int[borderCount];
            int edge = 0;
            for (int x = 0; x < Across; x++) border[edge++] = x;
            for (int z = 0; z < Along; z++) border[edge++] = z * stride + Across;
            for (int x = Across; x > 0; x--) border[edge++] = Along * stride + x;
            for (int z = Along; z > 0; z--) border[edge++] = z * stride;
            for (int i = 0; i < border.Length; i++)
            {
                int source = border[i];
                int top = topCount + i * 2;
                int bottom = top + 1;
                var floor = vertices[source];
                var outside = floor + new Vector3(Mathf.Abs(floor.x) >= halfWidth - 0.001f ? Mathf.Sign(floor.x) * 0.03f : 0f,
                    0f, Mathf.Abs(floor.z) >= HalfLength - 0.001f ? Mathf.Sign(floor.z) * 0.03f : 0f);
                var pavement = transform.InverseTransformPoint(ground.OnGround(transform.TransformPoint(outside), 0f));
                vertices[top] = new Vector3(floor.x, Mathf.Max(pavement.y, floor.y), floor.z);
                vertices[bottom] = floor;
                uv[top] = uv[source];
                uv[bottom] = Vector2.Lerp(uv[source], Vector2.one * 0.5f, 0.08f);

                int nextTop = topCount + ((i + 1) % border.Length) * 2;
                triangles[triangle++] = top;
                triangles[triangle++] = bottom;
                triangles[triangle++] = nextTop;
                triangles[triangle++] = nextTop;
                triangles[triangle++] = bottom;
                triangles[triangle++] = nextTop + 1;
            }
            mesh = new Mesh { name = "Wet mud at road grade", vertices = vertices, uv = uv, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }
    }
}
