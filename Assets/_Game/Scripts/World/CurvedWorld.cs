using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // Curved-world look: the rendered world drops away with the squared horizontal distance from the pivot (the rider).
    // Rendering only; physics, AI and gameplay stay flat. Materials using DeliveryRider/Curved Lit bend in the shader;
    // things drawn with other shaders (TextMeshPro, the destination ring) are placed with Bend/Tilt instead.
    // Active in Play Mode only, so the Scene view stays flat while editing.
    [RequireComponent(typeof(Camera))]
    public sealed class CurvedWorld : MonoBehaviour
    {
        private static readonly int PivotId = Shader.PropertyToID("_CurvedWorldPivot");
        private static readonly int CurvatureId = Shader.PropertyToID("_CurvedWorldCurvature");
        private static CurvedWorld active;

        [Tooltip("Centre of the bend. Usually the rider; the camera itself when empty.")]
        [SerializeField] private Transform pivot;
        [Tooltip("Drop per squared metre of horizontal distance (test value). 0.001 lowers the world 2.5 m at 50 m and 10 m at 100 m; 0 turns the look off.")]
        [SerializeField, Range(0f, 0.005f)] private float curvature = 0.001f;
        [Tooltip("Extra field of view for culling. The bend pulls distant objects toward the screen centre, so objects just outside the normal view would pop in late.")]
        [SerializeField, Range(0f, 30f)] private float cullingFovMargin = 10f;
        private Camera lens;
        private bool hasGroundFloor;
        private float groundFloor;
        private int visibilityFrame = -1;
        private Vector3 visibilityCamera;
        private float visibilityCameraY, visibilityCurvature, visibilityShadowDistance;

        // Use the lowest authored terrain, with extra clearance, rather than treating the rider's current
        // height as the ground. This stays conservative on slopes and while the rider/camera is airborne.
        internal static bool HiddenBeyondGround(Bounds bounds, float minimumDistance, float margin, float groundClearance)
        {
            var world = active;
            if (world == null || !world.isActiveAndEnabled || !world.hasGroundFloor || world.curvature <= 0f) return false;
            world.CacheVisibilityFrame();
            var offset = bounds.center - world.visibilityCamera;
            float x = Mathf.Max(0f, Mathf.Abs(offset.x) - bounds.extents.x);
            float z = Mathf.Max(0f, Mathf.Abs(offset.z) - bounds.extents.z);
            float distanceSquared = x * x + z * z;
            float minimum = Mathf.Max(minimumDistance, world.visibilityShadowDistance) + margin;
            if (distanceSquared <= minimum * minimum) return false;
            float floor = world.groundFloor - groundClearance;
            if (world.visibilityCameraY <= floor) return false;
            float cameraHeight = Mathf.Max(0f, world.visibilityCameraY - floor);
            float topHeight = Mathf.Max(0f, bounds.max.y - floor);
            // Tangents to y = floor - curvature * distance^2 bound the visible ground horizon.
            float horizon = (Mathf.Sqrt(cameraHeight) + Mathf.Sqrt(topHeight)) / Mathf.Sqrt(world.visibilityCurvature) + margin;
            return distanceSquared > horizon * horizon;
        }

        private void CacheVisibilityFrame()
        {
            if (visibilityFrame == Time.frameCount) return;
            visibilityFrame = Time.frameCount;
            visibilityCamera = lens.transform.position;
            visibilityCurvature = curvature;
            var center = Center;
            float x = visibilityCamera.x - center.x, z = visibilityCamera.z - center.z;
            visibilityCameraY = visibilityCamera.y + (x * x + z * z) * curvature;
            var pipeline = GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            visibilityShadowDistance = pipeline != null ? pipeline.shadowDistance : QualitySettings.shadowDistance;
        }

        // Same bend as CurvedWorld.hlsl, for objects placed or projected by hand.
        public static Vector3 Bend(Vector3 position)
        {
            return active != null ? active.BendPoint(position) : position;
        }

        public Vector3 BendPoint(Vector3 position)
        {
            var center = Center;
            float x = position.x - center.x, z = position.z - center.z;
            position.y -= (x * x + z * z) * curvature;
            return position;
        }

        // Convert a ray sampled in rendered space back into the flat physics world.
        public Vector3 UnbendPoint(Vector3 position)
        {
            var center = Center;
            float x = position.x - center.x, z = position.z - center.z;
            position.y += (x * x + z * z) * curvature;
            return position;
        }

        // Rotation that lays a flat object (rotation identity) along the bent ground at this position.
        public static Quaternion Tilt(Vector3 position)
        {
            if (active == null) return Quaternion.identity;
            var center = active.Center;
            float slope = 2f * active.curvature;
            return Quaternion.FromToRotation(Vector3.up, new Vector3(slope * (position.x - center.x), 1f, slope * (position.z - center.z)));
        }

        private Vector3 Center => pivot != null ? pivot.position : transform.position;

        private void Awake()
        {
            lens = GetComponent<Camera>();
            foreach (var network in FindObjectsByType<RoadNetwork>(FindObjectsSortMode.None))
            {
                if (network.gameObject.scene != gameObject.scene) continue;
                foreach (var ground in network.TerrainColliders)
                {
                    if (ground == null || !ground.enabled || !ground.gameObject.activeInHierarchy) continue;
                    float bottom = ground.bounds.min.y;
                    groundFloor = hasGroundFloor ? Mathf.Min(groundFloor, bottom) : bottom;
                    hasGroundFloor = true;
                }
            }
        }
        private void OnEnable()
        {
            active = this;
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }
        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            if (active == this) active = null;
            // Shader globals outlive Play Mode and the scene; leave the world flat behind.
            Shader.SetGlobalFloat(CurvatureId, 0f);
            lens.ResetCullingMatrix();
        }

        // After every LateUpdate, so the camera and the pivot have reached their final pose for this frame.
        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera != lens) return;
            Shader.SetGlobalVector(PivotId, Center);
            Shader.SetGlobalFloat(CurvatureId, curvature);
            lens.cullingMatrix = Matrix4x4.Perspective(Mathf.Min(lens.fieldOfView + cullingFovMargin, 170f), lens.aspect,
                lens.nearClipPlane, lens.farClipPlane) * lens.worldToCameraMatrix;
        }
    }
}
