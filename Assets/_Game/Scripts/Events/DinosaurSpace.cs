using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider
{
    // The same authored body capsules drive route clearance, visibility and contact effects.
    internal sealed class DinosaurSpace
    {
        internal enum Concealment { None, Horizon, Building, Offscreen }
        private readonly DinosaurModelVisual shape;
        private readonly RoadNetwork ground;
        private readonly Camera camera;
        private readonly CurvedWorld curve;
        private readonly PhysicsScene physics;
        private readonly float scale;
        private readonly Collider[] overlaps = new Collider[64];
        private readonly RaycastHit[] hits = new RaycastHit[32];
        internal float MouthReach => Vector3.ProjectOnPlane(shape.Mouth.position - shape.transform.position, Vector3.up).magnitude * scale;

        internal DinosaurSpace(DinosaurModelVisual shape, float height, RoadNetwork ground, Camera camera)
        {
            this.shape = shape; this.ground = ground; this.camera = camera;
            curve = camera != null ? camera.GetComponent<CurvedWorld>() : null;
            physics = ground.gameObject.scene.GetPhysicsScene();
            scale = height / shape.AuthoredHeight;
        }
        private Vector3 Bend(Vector3 point) => curve != null ? curve.BendPoint(point) : point;
        private Vector3 Unbend(Vector3 point) => curve != null ? curve.UnbendPoint(point) : point;

        internal bool Clear(Vector3 position, Vector3 heading)
        {
            if (shape.VolumeCount == 0) return false;
            var rotation = Quaternion.LookRotation(heading);
            for (int i = 0; i < shape.VolumeCount; i++)
            {
                shape.Capsule(i, position, rotation, scale, out var a, out var b, out float radius);
                int count = physics.OverlapCapsule(a, b, radius + 0.12f, overlaps, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
                if (count == overlaps.Length) return false;
                for (int j = 0; j < count; j++)
                    if (overlaps[j].attachedRigidbody == null && overlaps[j].bounds.max.y > position.y + 0.4f) return false;
            }
            return true;
        }
        internal bool CorridorClear(Vector3 from, Vector3 to)
        {
            var direction = Vector3.ProjectOnPlane(to - from, Vector3.up).normalized;
            if (direction.sqrMagnitude < 0.1f) return false;
            var right = Vector3.Cross(Vector3.up, direction);
            for (int offset = 0; offset <= 4; offset++)
            {
                float shift = offset == 0 ? 0f : ((offset + 1) / 2) * 1.2f * (offset % 2 == 1 ? 1f : -1f);
                var slide = right * shift;
                if (Clear(from + slide, direction) && Clear((from + to) * 0.5f + slide, direction) && Clear(to + slide, direction)) return true;
            }
            return false;
        }

        internal Concealment Hidden(Vector3 position, Vector3 heading, bool allowOffscreen = false)
        {
            if (camera == null || shape.VolumeCount == 0) return Concealment.None;
            bool building = false, inView = false;
            var rotation = Quaternion.LookRotation(heading);
            for (int i = 0; i < shape.VolumeCount; i++)
            {
                shape.Capsule(i, position, rotation, scale, out var a, out var b, out float radius);
                for (int p = 0; p < 9; p++)
                {
                    var point = SurfacePoint(a, b, radius, p);
                    var screen = camera.WorldToViewportPoint(Bend(point));
                    // Parts outside the image do not need a building in front of them.
                    // A margin keeps a small camera movement from exposing a spawn.
                    if (screen.z <= camera.nearClipPlane || screen.z >= camera.farClipPlane - 5f
                        || screen.x < -0.1f || screen.x > 1.1f || screen.y < -0.1f || screen.y > 1.1f) continue;
                    inView = true;
                    if (!Occluded(point, out bool byBuilding)) return Concealment.None;
                    building |= byBuilding;
                }
            }
            if (!inView) return allowOffscreen ? Concealment.Offscreen : Concealment.None;
            return building ? Concealment.Building : Concealment.Horizon;
        }
        internal bool Visible(Vector3 position, Vector3 heading)
        {
            if (camera == null) return false;
            var rotation = Quaternion.LookRotation(heading);
            for (int i = 0; i < shape.VolumeCount; i++)
            {
                shape.Capsule(i, position, rotation, scale, out var a, out var b, out float radius);
                for (int p = 0; p < 9; p++)
                {
                    var point = SurfacePoint(a, b, radius, p);
                    var screen = camera.WorldToViewportPoint(Bend(point));
                    if (screen.z <= camera.nearClipPlane || screen.z >= camera.farClipPlane
                        || screen.x < 0f || screen.x > 1f || screen.y < 0f || screen.y > 1f) continue;
                    if (!Occluded(point, out _)) return true;
                }
            }
            return false;
        }
        private static Vector3 SurfacePoint(Vector3 a, Vector3 b, float radius, int point)
        {
            var axis = (b - a).normalized;
            if (axis.sqrMagnitude < 0.1f) axis = Vector3.forward;
            var right = Vector3.Cross(axis, Vector3.up).normalized;
            if (right.sqrMagnitude < 0.1f) right = Vector3.right;
            var up = Vector3.Cross(right, axis).normalized;
            var center = (a + b) * 0.5f;
            switch (point)
            {
                case 0: return a - axis * radius;
                case 1: return b + axis * radius;
                case 2: return center + right * radius;
                case 3: return center - right * radius;
                case 4: return center + up * radius;
                case 5: return center - up * radius;
                case 6: return a + up * radius;
                case 7: return b + up * radius;
                default: return center;
            }
        }
        private bool Occluded(Vector3 point, out bool byBuilding)
        {
            byBuilding = false;
            var eye = camera.transform.position;
            var target = Bend(point);
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(eye, target) / 10f));
            var from = Unbend(eye);
            for (int i = 1; i <= steps; i++)
            {
                var to = Unbend(Vector3.Lerp(eye, target, i / (float)steps));
                var delta = to - from;
                int count = physics.Raycast(from, delta.normalized, hits, delta.magnitude, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
                if (count == hits.Length) return false;
                for (int h = 0; h < count; h++)
                {
                    var hit = hits[h];
                    if (hit.rigidbody != null) continue; // Vehicles and pedestrians are temporary occluders.
                    var size = hit.collider.bounds.size;
                    bool structure = size.y >= 2.5f && Mathf.Max(size.x, size.z) >= 2f;
                    bool floor = size.y < 2f && hit.normal.y > 0.5f && hit.point.y <= ground.OnGround(hit.point, 0.3f).y;
                    if (!structure && !floor) continue;
                    byBuilding = structure; return true;
                }
                from = to;
            }
            return false;
        }
    }
}
