using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // 검문소 (user 12/10: "안 건드릴 것 같아서" — the police stand where the rider has to go). The line crosses the street
    // 25~40 m ahead on the way to the delivery target (ahead of the camera without a delivery): the car parked across
    // the lane, an officer on each side near the wall, barriers between. Three ways past: a detour round the block, a
    // slow pass by an officer (검문: held 2.5 s, no star, then the officer steps back), or ramming (★). A rider thrown
    // into the police by anything else gets the star as well (억울한 수배).
    public sealed partial class PoliceCrackdownEvent
    {
        public const string InspectHead = "검문 중", InspectBody = "면허증 좀 보여 주세요", UnfairText = "억울한 수배!";
        private const string CurvedLitShader = "DeliveryRider/Curved Lit";
        private readonly List<GameObject> barriers = new List<GameObject>();
        private PoliceOfficer inspecting;
        private float inspectEnd, inspectAgainAt;
        private Material barrierLook;
        private bool launchedCounted;

        public bool IsInspecting => inspecting != null;
        public float InspectRemaining => inspecting != null ? Mathf.Max(0f, inspectEnd - Time.time) : 0f;
        public int Inspections { get; private set; }
        public float UnfairAt { get; private set; } = float.NegativeInfinity;
        public Vector3 CheckpointCenter { get; private set; }
        public float LineLength { get; private set; }

        // The standing line for the traffic (TrafficCar.Police.cs): the barriers and the parked car are not on the lanes'
        // books, so without it the oncoming lane drove through them. One crackdown at a time.
        private static bool lineUp;
        private static Vector3 lineCenter, lineAlong;
        private static float lineHalfWidth;
        // Half the depth along the street: the parked car's width with a margin.
        public const float LineHalfDepth = 1.6f;

        public static bool TryGetLine(out Vector3 center, out Vector3 along, out float halfWidth)
        {
            center = lineCenter; along = lineAlong; halfWidth = lineHalfWidth;
            return lineUp;
        }

        // The lane point 25~40 m away that brings the rider closest to the target (or lies most ahead), nothing in it.
        private bool FindCheckpoint(out int lane, out float distance, out Vector3 center, out Vector3 along)
            => FindLane(settings.CheckpointDistance, session.Target, out lane, out distance, out center, out along);

        // A lane point in range, nothing in it: closest to the target if there is one, otherwise most ahead of the camera.
        // Also where the car stops when the police come for a misdeed (PoliceCrackdownEvent.Report.cs).
        private bool FindLane(Vector2 range, Transform target, out int lane, out float distance, out Vector3 center, out Vector3 along)
        {
            lane = -1; distance = 0f; center = along = Vector3.zero;
            var at = rider.transform.position;
            var camera = Camera.main;
            var ahead = Flat(camera != null ? camera.transform.forward : rider.transform.forward).normalized;
            float best = float.NegativeInfinity;
            for (int p = 0; p < traffic.PathCount; p++)
            {
                var path = traffic.Path(p);
                if (path.IsConnector || traffic.IsPathClosed(p) || path.length < 12f) continue;
                for (float d = 5f; d + 5f < path.length; d += 4f)
                {
                    traffic.Sample(p, d, out var point, out var forward);
                    var offset = Flat(point - at);
                    float away = offset.magnitude;
                    if (away < range.x || away > range.y || !OpenAt(point)) continue;
                    // Toward the target first, ahead of the camera next; a spot with a car or walker in it last.
                    float score = (target != null ? 2f * (Flat(at - target.position).magnitude - Flat(point - target.position).magnitude) : 0f)
                        + Vector3.Dot(offset / away, ahead) * away - (NothingMovingAt(point) ? 0f : 100f);
                    if (score <= best) continue;
                    best = score; lane = p; distance = d; center = point; along = Flat(forward).normalized;
                }
            }
            return lane >= 0;
        }

        private void BuildLine(Vector3 center, Vector3 cross, Vector3 facing)
        {
            ClearLine();
            CheckpointCenter = center;
            LineLength = 0f;
            float carHalf = cruiser != null ? cruiser.Car.Length * 0.5f + 0.15f : 2.3f;
            int number = 1;
            float widest = carHalf;
            foreach (float side in new[] { 1f, -1f })
            {
                var way = cross * side;
                float wall = Mathf.Min(WallAlong(center, way, 16f), 16f);
                float post = Mathf.Clamp(wall - 1.4f, carHalf + 1.2f, 11f);
                if (number <= settings.OfficerCount) SpawnOfficer(Ground(center + way * post), facing, number++);
                Barrier(center, way, carHalf, post - 0.75f);
                Barrier(center, way, post + 0.75f, wall - 0.1f);
                LineLength += wall;
                widest = Mathf.Max(widest, wall);
            }
            lineUp = true;
            lineCenter = center;
            lineAlong = Flat(facing).normalized;
            lineHalfWidth = widest;
        }

        private void Barrier(Vector3 center, Vector3 way, float from, float to)
        {
            if (to - from < 0.3f) return;
            var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
            piece.name = "PoliceBarrier";
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(piece, gameObject.scene);
            var middle = Ground(center + way * ((from + to) * 0.5f));
            float height = settings.BarrierHeight;
            piece.transform.SetPositionAndRotation(middle + Vector3.up * (height * 0.5f), Quaternion.LookRotation(way));
            piece.transform.localScale = new Vector3(0.25f, height, to - from);
            if (barrierLook == null)
            {
                // The street is drawn bent (CurvedWorld): on plain URP Lit the barriers kept their flat height and floated
                // over the dropping road further off (팀 메모 12/10). Curved Lit takes URP Lit's properties.
                var shader = Shader.Find(CurvedLitShader);
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
                barrierLook = new Material(shader) { name = "PoliceBarrier" };
                barrierLook.SetColor("_BaseColor", new Color(0.95f, 0.38f, 0.12f));
            }
            piece.GetComponent<Renderer>().sharedMaterial = barrierLook;
            barriers.Add(piece);
        }

        private void ClearLine()
        {
            foreach (var piece in barriers) if (piece != null) Destroy(piece);
            barriers.Clear();
            lineUp = false;
        }

        private float WallAlong(Vector3 center, Vector3 way, float length)
        {
            int count = Physics.RaycastNonAlloc(center + Vector3.up * 1f, way, throwHits, length, ~0, QueryTriggerInteraction.Ignore);
            float wall = length;
            for (int i = 0; i < count; i++)
                if (throwHits[i].rigidbody == null && throwHits[i].normal.y < 0.6f && !throwHits[i].collider.name.StartsWith("PoliceBarrier"))
                    wall = Mathf.Min(wall, throwHits[i].distance);
            return wall;
        }

        // From just above the street (a balcony or awning over the pavement is not the ground: a barrier stood on one).
        private Vector3 Ground(Vector3 point)
        {
            int count = Physics.RaycastNonAlloc(point + Vector3.up * 1.2f, Vector3.down, throwHits, 6f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.PositiveInfinity;
            var result = point;
            for (int i = 0; i < count; i++)
                if (throwHits[i].rigidbody == null && throwHits[i].normal.y > 0.7f && throwHits[i].distance < best
                    && !throwHits[i].collider.name.StartsWith("PoliceBarrier"))
                { best = throwHits[i].distance; result = throwHits[i].point; }
            return result;
        }

        // Every physics step with no stars: a slow rider next to a posted officer is held for inspection.
        private void InspectionStep()
        {
            if (inspecting != null)
            {
                if (Time.time >= inspectEnd || Stars > 0 || inspecting == null) EndInspection(true);
                return;
            }
            if (Stars > 0 || Time.time < inspectAgainAt || rider.IsStarActive || rider.IsCarried || rider.ReactionState != RiderReactionState.Normal
                || rider.HorizontalSpeed >= rider.Speed * settings.InspectSpeedShare) return;
            foreach (var officer in officers)
            {
                if (officer == null || !officer.Posted || officer.Chasing || officer.Walker.IsFlying) continue;
                if (Flat(rider.transform.position - officer.transform.position).magnitude > settings.InspectReach) continue;
                inspecting = officer;
                inspectEnd = Time.time + settings.InspectSeconds;
                Inspections++;
                rider.SetInputBlocked(true);
                Announced?.Invoke(InspectHead, InspectBody);
                return;
            }
        }

        private void EndInspection(bool stepAside)
        {
            if (inspecting == null) return;
            if (rider != null) rider.SetInputBlocked(false);
            if (stepAside && Stars == 0) inspecting.StepAside(-inspecting.Facing * 1.4f, settings.AsideSeconds);
            inspecting = null;
            inspectAgainAt = Time.time + settings.AsideSeconds + 1f;
        }

        // A rider flying or rolling from another accident that ends up against an officer knocks into them.
        private void LaunchedStep()
        {
            if (!rider.IsRecovering) { launchedCounted = false; return; }
            if (Caught || launchedCounted || rider.ReactionState != RiderReactionState.Airborne && rider.ReactionState != RiderReactionState.Rolling) return;
            foreach (var officer in officers)
                if (officer != null && !officer.Walker.IsFlying
                    && Flat(rider.transform.position - officer.transform.position).magnitude <= settings.LaunchedReach)
                { launchedCounted = true; officer.ReportHit(); return; }
        }
    }
}
