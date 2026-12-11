using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // 건물 충돌 점검 (사용자 12/11 "집이 콜라이더가 없는게 몇개있는지 그냥 뚫어버리는 경우"): every building-sized mesh in
    // the Myeongji scenes, and whether anything solid stands inside it (a box at its middle, 60 % of its size). Report only.
    public static class BuildingColliderAudit
    {
        public static void Batch()
        {
            var report = new StringBuilder();
            foreach (string path in new[] { GameScenes.Paths[1], GameScenes.Paths[2] })
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                Physics.SyncTransforms();
                int checkedCount = 0;
                var hollow = new List<string>();
                var groups = new Dictionary<string, int>();
                foreach (var renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    var b = renderer.bounds;
                    if (b.size.y < 2.5f || b.size.x < 2f || b.size.z < 2f || b.size.x > 60f || b.size.z > 60f) continue;
                    if (renderer.GetComponentInParent<Rigidbody>() != null || renderer.GetComponentInParent<Canvas>() != null) continue;
                    string top = renderer.transform.root.name;
                    if (top.Contains("Distant") || top.Contains("Vista") || top == "BoundaryBuildings") continue;
                    bool building = false;
                    for (var node = renderer.transform.parent; node != null && !building; node = node.parent)
                        building = node.name.StartsWith("Building", System.StringComparison.OrdinalIgnoreCase) || node.name == "NeighborhoodBuildings";
                    if (!building) continue;
                    checkedCount++;
                    // From 1.5 m outside each side toward the middle at the rider's chest: a way in with nothing solid = 뚫림.
                    string open = "";
                    foreach (var way in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                    {
                        float reach = Mathf.Abs(Vector3.Dot(b.extents, way)) + 1.5f;
                        var from = new Vector3(b.center.x, b.min.y + 1.1f, b.center.z) - way * reach;
                        bool blocked = Physics.RaycastAll(from, way, reach, ~0, QueryTriggerInteraction.Ignore).Any(h => h.rigidbody == null);
                        if (!blocked) open += way == Vector3.right ? "서" : way == Vector3.left ? "동" : way == Vector3.forward ? "남" : "북";
                    }
                    if (open.Length == 0) continue;
                    var parts = string.Join(" ", renderer.transform.root.GetComponentsInChildren<Collider>().Where(c => c.transform.IsChildOf(renderer.transform) || renderer.transform.IsChildOf(c.transform) || c.transform.parent == renderer.transform.parent && c.bounds.Intersects(b))
                        .Take(6).Select(c => $"[{c.GetType().Name} {c.name} {(c is MeshCollider m ? (m.convex ? "볼록" : "면만") + " " + (m.sharedMesh != null ? m.sharedMesh.name : "메시없음") : "")} 범위 {c.bounds.min.x:0},{c.bounds.min.z:0}~{c.bounds.max.x:0},{c.bounds.max.z:0} 높이 {c.bounds.min.y:0.#}~{c.bounds.max.y:0.#}]"));
                    open += $" (메시 범위 {b.min.x:0},{b.min.z:0}~{b.max.x:0},{b.max.z:0} 높이 {b.min.y:0.#}~{b.max.y:0.#}) 콜라이더들 {parts}";
                    groups[top] = groups.TryGetValue(top, out int n) ? n + 1 : 1;
                    hollow.Add($"{Path(renderer.transform)} @({b.center.x:0},{b.center.z:0}) 크기 {b.size.x:0}×{b.size.y:0}×{b.size.z:0} 뚫린 쪽 {open} 콜라이더 {(renderer.GetComponentInChildren<Collider>() != null ? "자식에 있음" : renderer.GetComponentInParent<Collider>() != null ? "부모에 있음" : "없음")}");
                }
                report.AppendLine($"== {scene.name}: 건물 크기 메시 {checkedCount}개, 뚫리는 것 {hollow.Count}개");
                var edge = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Where(c => c.transform.root.name == "MapBoundary" || c.gameObject.layer == LayerMask.NameToLayer(HazardPhysics.BarrierLayerName)).ToArray();
                if (edge.Length > 0) report.AppendLine($"  경계·구역 벽 {edge.Length}개, 높이 {edge.Min(c => c.bounds.max.y):0.#}~{edge.Max(c => c.bounds.max.y):0.#}m, 범위 x {edge.Min(c => c.bounds.min.x):0}~{edge.Max(c => c.bounds.max.x):0}, z {edge.Min(c => c.bounds.min.z):0}~{edge.Max(c => c.bounds.max.z):0}");
                foreach (var g in groups.OrderByDescending(g => g.Value)) report.AppendLine($"  묶음 {g.Key}: {g.Value}개");
                foreach (var line in hollow) report.AppendLine("  " + line);
            }
            Debug.Log("[BuildingColliderAudit]\n" + report);
        }

        // 사용자 12/11 「1층 높이만 막기」: the B08 and E02 models have one ground-floor side with no wall, and their mesh
        // colliders take that shape. Every house of those two models gets a box over its ground-floor footprint (the
        // model's vertices up to 2.4 m), so the awnings over the pavement stay open. Run once; it skips houses already done.
        private static readonly string[] OpenModels = { "B08_Evening", "E02_Evening" };
        private const string BlockName = "GroundFloorBlock";
        private const float BlockHeight = 2.4f;

        public static void FixGroundFloor()
        {
            var report = new StringBuilder();
            foreach (string path in new[] { GameScenes.Paths[1], GameScenes.Paths[2] })
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                int added = 0;
                // The houses are found by their collider's model (the drawn model is named otherwise in the expanded map);
                // the decorations beyond the boundary wall are out of reach and left alone.
                foreach (var shape in Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    var mesh = shape.sharedMesh;
                    if (mesh == null || !OpenModels.Contains(mesh.name) || shape.transform.Find(BlockName) != null
                        || shape.transform.root.name == "BoundaryBuildings") continue;
                    var t = shape.transform;
                    float scaleY = Mathf.Max(0.0001f, Mathf.Abs(t.lossyScale.y));
                    float low = mesh.bounds.min.y, top = low + BlockHeight / scaleY;
                    var vertices = mesh.vertices.Where(v => v.y >= low + 0.1f / scaleY && v.y <= top).ToArray();
                    if (vertices.Length < 4) continue;
                    var min = new Vector3(vertices.Min(v => v.x), low, vertices.Min(v => v.z));
                    var max = new Vector3(vertices.Max(v => v.x), top, vertices.Max(v => v.z));
                    var block = new GameObject(BlockName) { layer = t.gameObject.layer, isStatic = t.gameObject.isStatic };
                    block.transform.SetParent(t, false);
                    var box = block.AddComponent<BoxCollider>();
                    box.center = (min + max) * 0.5f;
                    box.size = max - min;
                    added++;
                    report.AppendLine($"  {Path(t)} ({mesh.name}) 1층 막음 {box.size.x * t.lossyScale.x:0.#}×{BlockHeight}×{box.size.z * t.lossyScale.z:0.#}m");
                }
                if (added > 0) EditorSceneManager.SaveScene(scene);
                report.Insert(0, $"== {scene.name}: {added}채\n");
            }
            Debug.Log("[BuildingColliderAudit] 1층 막기\n" + report);
        }

        // The ground-floor boxes stay off the walkers' and cars' paths (a sample every metre, at knee height).
        public static void PathsClear()
        {
            var report = new StringBuilder();
            foreach (string path in new[] { GameScenes.Paths[1], GameScenes.Paths[2] })
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                Physics.SyncTransforms();
                var blocks = Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None).Where(b => b.name == BlockName).ToArray();
                int walkHits = 0, laneHits = 0;
                var walks = Object.FindFirstObjectByType<PedestrianNetwork>();
                var lanes = Object.FindFirstObjectByType<TrafficNetwork>();
                bool Inside(Vector3 p) => blocks.Any(b => (b.ClosestPoint(p + Vector3.up * 0.5f) - (p + Vector3.up * 0.5f)).sqrMagnitude < 0.0001f);
                if (walks != null) for (int i = 0; i < walks.PathCount; i++) for (float d = 0f; d <= walks.Path(i).length; d += 1f) { walks.Sample(i, d, out var p, out _); if (Inside(p)) walkHits++; }
                if (lanes != null) for (int i = 0; i < lanes.PathCount; i++) for (float d = 0f; d <= lanes.Path(i).length; d += 1f) { lanes.Sample(i, d, out var p, out _); if (Inside(p)) laneHits++; }
                report.AppendLine($"== {scene.name}: 1층 상자 {blocks.Length}개, 인도 길 위 점 {walkHits}개, 차로 위 점 {laneHits}개 (행인 길 {(walks != null ? walks.PathCount : -1)}, 차로 {(lanes != null ? lanes.PathCount : -1)})");
            }
            Debug.Log("[BuildingColliderAudit] 길 확인\n" + report);
        }

        private static string Path(Transform t)
        {
            var names = new List<string>();
            for (var node = t; node != null && names.Count < 4; node = node.parent) names.Insert(0, node.name);
            return string.Join("/", names);
        }
    }
}
