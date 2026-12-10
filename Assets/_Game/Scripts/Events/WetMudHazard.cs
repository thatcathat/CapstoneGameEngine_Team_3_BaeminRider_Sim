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
        private const int Across = 24;
        internal const int Along = 48;
        private static readonly List<WetMudHazard> active = new List<WetMudHazard>();
        [SerializeField, Range(0.1f, 1f)] private float speedScale = 0.6f;
        [SerializeField] private Rigidbody barricadePrefab;
        private RoadNetwork ground;
        private WetMudTerrain terrain;
        private float halfWidth;
        private float visualRoadLift;
        private readonly float[] grade = new float[Along + 1];
        private readonly Vector2[] edges = new Vector2[Along + 1];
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
            float capLength = Mathf.Min(halfWidth * 0.65f, HalfLength * 0.55f);
            float phase = transform.position.x * 0.37f + transform.position.z * 0.61f;
            for (int i = 0; i <= Along; i++)
            {
                float z = RowZ(i);
                var centre = transform.TransformPoint(new Vector3(0f, 0f, z));
                grade[i] = transform.InverseTransformPoint(ground.OnGround(centre, 0f)).y;
                float cap = Mathf.Clamp01((Mathf.Abs(z) - (HalfLength - capLength)) / capLength);
                float rounded = i == 0 || i == Along ? 0f : Mathf.Sqrt(1f - cap * cap);
                // Independent waves on either bank keep the outline uneven and within the placement bounds.
                edges[i] = new Vector2(-halfWidth * rounded * EdgeScale(z, phase),
                    halfWidth * rounded * EdgeScale(z, phase + 2.7f));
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

        // Per mover; ramps a unitless surface multiplier, never the mover's current mode speed.
        internal struct GroundMotion
        {
            private const float EnterSeconds = 0.15f, ExitSeconds = 0.25f;
            private float value;
            private bool initialized;
            public float Scale => initialized ? value : 1f;

            public float AtFeet(Vector3 feet, float step) => Update(SpeedScaleAt(feet), step);

            public float AtAxles(Vector3 front, Vector3 rear, float step)
                => Update((SpeedScaleAt(front) + SpeedScaleAt(rear)) * 0.5f, step);

            private float Update(float target, float step)
            {
                float previous = Scale;
                initialized = true;
                float seconds = target < previous ? EnterSeconds : ExitSeconds;
                // 0.6 is the default mud strength. Other configured depths use the same rate.
                value = Mathf.MoveTowards(previous, target, 0.4f * Mathf.Max(0f, step) / seconds);
                return value;
            }
        }

        public static float SpeedScaleAt(Vector3 position)
        {
            float scale = 1f;
            foreach (var patch in active)
                if (patch.excavated && patch.speedScale < scale && patch.Contains(position)
                    && Mathf.Abs(position.y - patch.AtRoadHeight(position).y) <= 0.55f) scale = patch.speedScale;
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
            float row = Mathf.InverseLerp(-HalfLength, HalfLength, local.z) * Along;
            int before = Mathf.Min(Mathf.FloorToInt(row), Along - 1);
            var edge = Vector2.Lerp(edges[before], edges[before + 1], row - before);
            if (local.x < edge.x || local.x > edge.y) return false;
            float height = position.y - AtRoadHeight(position).y;
            return height >= -0.25f && height <= 1.5f;
        }

        internal static float RowZ(int row) => Mathf.Lerp(-HalfLength, HalfLength, row / (float)Along);

        internal float EdgeClearance(Vector3 point, int strip, int side)
        {
            float start = RowZ(strip), end = RowZ(strip + 1);
            float t = (point.z - start) / (end - start);
            return side switch
            {
                0 => point.z - start,
                1 => end - point.z,
                2 => point.x - Mathf.LerpUnclamped(edges[strip].x, edges[strip + 1].x, t),
                _ => Mathf.LerpUnclamped(edges[strip].y, edges[strip + 1].y, t) - point.x,
            };
        }

        private static float EdgeScale(float z, float phase) =>
            0.86f + 0.1f * Mathf.Sin(z * 1.6f + phase) + 0.04f * Mathf.Sin(z * 3.9f + phase * 0.7f);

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
            int topCount = stride * (Along - 1) + 2;
            int borderCount = 2 * Along;
            var vertices = new Vector3[topCount + 2 * borderCount];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[(Across * (Along - 1) + borderCount) * 6];
            int triangle = 0;
            for (int z = 0; z <= Along; z++)
            {
                float v = z / (float)Along;
                for (int x = 0; x <= Across; x++)
                {
                    if ((z == 0 || z == Along) && x != 0) continue;
                    float u = x / (float)Across;
                    int i = RowVertex(z, x);
                    float across = Mathf.Lerp(edges[z].x, edges[z].y, u);
                    vertices[i] = new Vector3(across, grade[z] + visualRoadLift + SurfaceClearance, RowZ(z));
                    uv[i] = new Vector2(Mathf.InverseLerp(-halfWidth, halfWidth, across), v);
                }
            }
            for (int z = 0; z < Along; z++)
                for (int x = 0; x < Across; x++)
                {
                    int a = RowVertex(z, x), b = RowVertex(z + 1, x);
                    int c = RowVertex(z, x + 1), d = RowVertex(z + 1, x + 1);
                    if (z > 0)
                    {
                        triangles[triangle++] = a;
                        triangles[triangle++] = b;
                        triangles[triangle++] = c;
                    }
                    if (z < Along - 1)
                    {
                        triangles[triangle++] = c;
                        triangles[triangle++] = b;
                        triangles[triangle++] = d;
                    }
                }

            // Close the cut edges up toward the original sidewalk surface.
            var border = new int[borderCount];
            int edge = 0;
            border[edge++] = RowVertex(0, 0);
            for (int z = 1; z < Along; z++) border[edge++] = RowVertex(z, Across);
            border[edge++] = RowVertex(Along, 0);
            for (int z = Along - 1; z > 0; z--) border[edge++] = RowVertex(z, 0);
            for (int i = 0; i < border.Length; i++)
            {
                int source = border[i];
                int top = topCount + i * 2;
                int bottom = top + 1;
                var floor = vertices[source];
                var tangent = vertices[border[(i + 1) % border.Length]] - vertices[border[(i + border.Length - 1) % border.Length]];
                var outside = floor + new Vector3(tangent.z, 0f, -tangent.x).normalized * 0.03f;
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

            int RowVertex(int row, int column) => row == 0 ? 0 : row == Along ? topCount - 1 : 1 + (row - 1) * stride + column;
        }
    }
}
