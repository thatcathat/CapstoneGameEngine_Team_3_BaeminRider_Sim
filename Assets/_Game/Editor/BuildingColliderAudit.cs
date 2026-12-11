using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // 건물 충돌 점검 (사용자 12/11 "집이 콜라이더가 없는게 몇개있는지 그냥 뚫어버리는 경우"): in all three game scenes, which
    // walls the rider can see but walk through. Report only. (A first version shot one ray per side at the middle of each
    // house and took the ㄷ-shaped B08 and E02 houses' open light wells for holes; this one tests the faces themselves.)
    public static class BuildingColliderAudit
    {
        // Inside the map's edge: nothing of MapBoundary between the point and the middle of the map.
        private static bool Reachable(Vector3 point, Vector3 middle)
        {
            var toward = middle - point; toward.y = 0f;
            if (toward.sqrMagnitude < 1f) return true;
            return !Physics.RaycastAll(point, toward.normalized, toward.magnitude, ~0, QueryTriggerInteraction.Ignore).Any(h => h.collider.transform.root.name == "MapBoundary");
        }

        // Every wall face the player can see on a static mesh over 1.5 m tall, sampled about every 0.5 m between 0.3 m and
        // 2.2 m above the ground, gets a ray from 0.6 m in front of it back toward it (both faces count). A sample with
        // nothing solid there is wall the rider walks through; "경계 안쪽" counts only what lies on the map's side of MapBoundary.
        public static void Batch()
        {
            var report = new StringBuilder();
            bool backfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            foreach (string path in GameScenes.Paths)
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                Physics.SyncTransforms();
                int checkedCount = 0;
                float wallTotal = 0f, openTotal = 0f, reachTotal = 0f;
                var bad = new List<(float area, string line)>();
                var edges = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Where(c => c.transform.root.name == "MapBoundary").Select(c => c.bounds).ToList();
                var middle = edges.Count == 0 ? Vector3.zero : edges.Aggregate((x, y) => { x.Encapsulate(y); return x; }).center;
                report.AppendLine($"  경계 벽(MapBoundary) {edges.Count}개, 가운데 ({middle.x:0},{middle.z:0})");
                foreach (var renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    var bounds = renderer.bounds;
                    if (bounds.size.y < 1.5f || Mathf.Max(bounds.size.x, bounds.size.z) < 1f) continue;
                    if (renderer.GetComponentInParent<Rigidbody>() != null || renderer.GetComponentInParent<Canvas>() != null) continue;
                    if (renderer.sharedMaterials.Any(m => m != null && m.renderQueue >= 2450)) continue;
                    if (!renderer.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) continue;
                    string top = renderer.transform.root.name;
                    if (top.Contains("Distant") || top.Contains("Vista")) continue;
                    var mesh = filter.sharedMesh; var t = renderer.transform; var v = mesh.vertices; var tris = mesh.triangles;
                    // From the ground under it, so a tree crown or sign up in the air is not read as wall at the rider's height.
                    float baseY = Physics.Raycast(new Vector3(bounds.center.x, bounds.min.y + 0.05f, bounds.center.z), Vector3.down, out var ground, 50f, ~0, QueryTriggerInteraction.Ignore)
                        ? Mathf.Min(bounds.min.y, ground.point.y) : bounds.min.y;
                    float wall = 0f, open = 0f, reach = 0f;
                    var openAt = Vector3.zero;
                    for (int i = 0; i + 2 < tris.Length; i += 3)
                    {
                        Vector3 a = t.TransformPoint(v[tris[i]]), b = t.TransformPoint(v[tris[i + 1]]), c = t.TransformPoint(v[tris[i + 2]]);
                        var cross = Vector3.Cross(b - a, c - a);
                        float area = cross.magnitude * 0.5f;
                        if (area < 0.02f) continue;
                        var normal = cross.normalized;
                        if (Mathf.Abs(normal.y) > 0.3f) continue;
                        if (Mathf.Max(a.y, b.y, c.y) < baseY + 0.3f || Mathf.Min(a.y, b.y, c.y) > baseY + 2.2f) continue;
                        int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(area) * 2.8f), 1, 60);
                        float share = area / (n * (n + 1) * 0.5f);
                        for (int u = 0; u < n; u++)
                            for (int w = 0; w < n - u; w++)
                            {
                                var p = a + (b - a) * ((u + 1f / 3f) / n) + (c - a) * ((w + 1f / 3f) / n);
                                if (p.y < baseY + 0.3f || p.y > baseY + 2.2f) continue;
                                wall += share;
                                var from = p + normal * 0.6f;
                                if (Physics.Raycast(from, -normal, 1.2f, ~0, QueryTriggerInteraction.Ignore)) continue;
                                open += share; openAt += p * share;
                                if (Reachable(from, middle)) reach += share;
                            }
                    }
                    if (wall <= 0f) continue;
                    checkedCount++; wallTotal += wall; openTotal += open; reachTotal += reach;
                    if (open < 1f) continue;
                    openAt /= open;
                    string own = renderer.TryGetComponent<Collider>(out var collider) ? collider is MeshCollider mc ? $"MeshCollider {(mc.sharedMesh != null ? mc.sharedMesh.name : "메시없음")}" : collider.GetType().Name : "없음";
                    bad.Add((reach, $"{Path(renderer.transform)} 보이는 모형 {mesh.name} | 자기 콜라이더 {own} | 크기 {bounds.size.x:0.#}×{bounds.size.y:0.#}×{bounds.size.z:0.#} | 키 높이 벽 {wall:0}㎡ 중 안 막힘 {open:0.#}㎡, 그중 경계 안쪽 {reach:0.#}㎡ | 가운데 ({openAt.x:0},{openAt.y - baseY:0.#}m,{openAt.z:0})"));
                }
                report.AppendLine($"== {scene.name}: 1.5m 넘는 메시 {checkedCount}개, 키 높이 벽 {wallTotal:0}㎡ 중 안 막힘 {openTotal:0}㎡(경계 안쪽 {reachTotal:0}㎡), 1㎡ 넘게 안 막히는 것 {bad.Count}개");
                foreach (var g in bad.GroupBy(x => x.line.Split('/')[0]).OrderByDescending(g => g.Sum(x => x.area))) report.AppendLine($"  묶음 {g.Key}: {g.Count()}개, 경계 안쪽 {g.Sum(x => x.area):0}㎡");
                foreach (var item in bad.Where(x => x.area >= 0.5f).OrderByDescending(x => x.area)) report.AppendLine("  " + item.line);
            }
            Physics.queriesHitBackfaces = backfaces;
            Debug.Log("[BuildingColliderAudit]\n" + report);
        }

        private static string Path(Transform t)
        {
            var names = new List<string>();
            for (var node = t; node != null && names.Count < 4; node = node.parent) names.Insert(0, node.name);
            return string.Join("/", names);
        }
    }
}
