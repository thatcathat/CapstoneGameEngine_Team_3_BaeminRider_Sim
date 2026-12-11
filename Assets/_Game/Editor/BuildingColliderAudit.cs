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
                                        // The lowest face under it, so a crown over a trunk or a box on a roof is measured from the street.
                    var under = Physics.RaycastAll(new Vector3(bounds.center.x, bounds.min.y + 0.05f, bounds.center.z), Vector3.down, 50f, ~0, QueryTriggerInteraction.Ignore);
                    float baseY = under.Length > 0 ? Mathf.Min(bounds.min.y, under.Min(h => h.point.y)) : bounds.min.y;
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
                                // Blocked by a face there, or the point in front is already inside a solid box (a windscreen set
                                // back inside a van's box cannot be reached).
                                if (Physics.Raycast(from, -normal, 1.2f, ~0, QueryTriggerInteraction.Ignore)
                                    || Physics.CheckSphere(from, 0.05f, ~0, QueryTriggerInteraction.Ignore)) continue;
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

        // 사용자 12/11 결정: the edge houses of the large map (BoundaryBuildings, no colliders, fronts 1-3 m inside MapBoundary)
        // get a collider of exactly their shown mesh, like the houses inside the map; the parked van module gets a box of its
        // body. Run once; anything that already has a collider is skipped.
        private const string VanPrefab = "Assets/_Game/Prefabs/Myeongji/StreetLife/LivingDetails/Modules/StreetScenes/ParkedNeighborhoodVan.prefab";

        public static void FixEdgeHousesAndVans()
        {
            var report = new StringBuilder();
            var van = PrefabUtility.LoadPrefabContents(VanPrefab);
            if (van.GetComponentInChildren<Collider>(true) == null)
            {
                var b = new Bounds();
                bool any = false;
                foreach (var filter in van.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (filter.sharedMesh == null) continue;
                    var m = filter.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = m.center + Vector3.Scale(m.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                        var local = van.transform.InverseTransformPoint(filter.transform.TransformPoint(corner));
                        if (!any) { b = new Bounds(local, Vector3.zero); any = true; } else b.Encapsulate(local);
                    }
                }
                var box = van.AddComponent<BoxCollider>();
                box.center = b.center; box.size = b.size;
                PrefabUtility.SaveAsPrefabAsset(van, VanPrefab);
                report.AppendLine($"승합차 프리팹: 상자 가운데 {b.center} 크기 {b.size}");
            }
            else report.AppendLine("승합차 프리팹: 이미 충돌체 있음");
            PrefabUtility.UnloadPrefabContents(van);
            foreach (string path in GameScenes.Paths)
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                int added = 0;
                foreach (var root in scene.GetRootGameObjects().Where(r => r.name == "BoundaryBuildings"))
                    foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (filter.sharedMesh == null || filter.GetComponent<MeshRenderer>() == null || filter.GetComponent<Collider>() != null) continue;
                        filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                        added++;
                    }
                if (added > 0) { EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); }
                report.AppendLine($"== {scene.name}: 가장자리 장식 집에 모양 그대로 충돌체 {added}개");
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[BuildingColliderAudit] 충돌체 넣기\n" + report);
        }

        // 사용자 12/11 「줄기만 가는 기둥 넣기」: the street-life trees (DetailedTreeBody, in the six Tree_* prefabs and as the
        // curb trees' body inside the district prefabs) get a thin capsule over the trunk only, up to 2.6 m; crowns, tree
        // beds and the other street props stay decoration. Tree_* first, so the districts' copies of them already have it.
        private const string StreetLife = "Assets/_Game/Prefabs/Myeongji/StreetLife";
        private const string TrunkMesh = "Assets/_Game/Art/Myeongji/TreeDetails/Meshes/DetailedTreeBody.asset";

        public static void FixStreetTrees()
        {
            var report = new StringBuilder();
            var trunk = AssetDatabase.LoadAssetAtPath<Mesh>(TrunkMesh);
            var v = trunk.vertices;
            float low = v.Min(x => x.y), top = v.Max(x => x.y);
            // Measured where the mesh is cut at chest height (1.2 m), where the trunk is plain: the foot flares out into roots.
            float cut = low + 1.2f;
            var tris = trunk.triangles;
            var section = new List<Vector3>();
            for (int i = 0; i + 2 < tris.Length; i += 3)
                for (int e = 0; e < 3; e++)
                {
                    Vector3 a = v[tris[i + e]], b = v[tris[i + (e + 1) % 3]];
                    if ((a.y - cut) * (b.y - cut) < 0f) section.Add(Vector3.Lerp(a, b, (cut - a.y) / (b.y - a.y)));
                }
            var middle = new Vector3(section.Average(x => x.x), 0f, section.Average(x => x.z));
            var spread = section.Select(x => new Vector2(x.x - middle.x, x.z - middle.z).magnitude).OrderBy(x => x).ToArray();
            float radius = Mathf.Clamp(spread[(int)(spread.Length * 0.9f)], 0.1f, 0.35f);
            float height = Mathf.Max(radius * 2f, Mathf.Min(2.6f, top - low));
            report.AppendLine($"줄기 모양: 1.2m 단면 점 {section.Count}개, 가운데 ({middle.x:0.##},{middle.z:0.##}), 반지름 {radius:0.##}m(가장 먼 점 {spread[spread.Length - 1]:0.##}m), 높이 {height:0.#}m (모형 높이 {top - low:0.#}m)");
            var paths = AssetDatabase.FindAssets("t:Prefab", new[] { StreetLife + "/TreeDetails" }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(x => x)
                .Concat(AssetDatabase.FindAssets("t:Prefab", new[] { StreetLife + "/LivingDetails/Districts" }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(x => x)).ToList();
            foreach (string path in paths)
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                int added = 0, had = 0;
                foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh == trunk))
                {
                    var capsule = filter.GetComponent<CapsuleCollider>();
                    if (capsule == null && filter.GetComponent<Collider>() != null) { had++; continue; }
                    if (capsule != null && !PrefabUtility.IsAddedComponentOverride(capsule) && PrefabUtility.IsPartOfPrefabInstance(capsule)) { had++; continue; }
                    if (capsule == null) capsule = filter.gameObject.AddComponent<CapsuleCollider>();
                    capsule.direction = 1; capsule.radius = radius; capsule.height = height;
                    capsule.center = new Vector3(middle.x, low + height * 0.5f, middle.z);
                    added++;
                }
                if (added > 0) PrefabUtility.SaveAsPrefabAsset(root, path);
                PrefabUtility.UnloadPrefabContents(root);
                if (added + had > 0) report.AppendLine($"  {System.IO.Path.GetFileNameWithoutExtension(path)}: 넣음 {added}, 이미 있음 {had}");
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[BuildingColliderAudit] 가로수 줄기\n" + report);
        }

        // After the fix: no pedestrian or traffic path, shop or door point runs into the new colliders.
        public static void NewCollidersClear()
        {
            var report = new StringBuilder();
            foreach (string path in GameScenes.Paths)
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                Physics.SyncTransforms();
                var trunk = AssetDatabase.LoadAssetAtPath<Mesh>(TrunkMesh);
                bool Tree(Collider c) => c is CapsuleCollider && c.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh == trunk;
                var added = new HashSet<Collider>(Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)
                    .Where(c => c.transform.root.name == "BoundaryBuildings" || c.name.EndsWith("ParkedNeighborhoodVan") || Tree(c)));
                int vans = added.Count(c => c.name.EndsWith("ParkedNeighborhoodVan")), trees = added.Count(Tree);
                var hits = new List<string>();
                void Probe(string what, Vector3 p, float radius)
                {
                    var touching = Physics.OverlapCapsule(p + Vector3.up * (radius + 0.1f), p + Vector3.up * 1.6f, radius, ~0, QueryTriggerInteraction.Ignore).Where(added.Contains).ToList();
                    if (touching.Count > 0) hits.Add($"{what} ({p.x:0.#},{p.z:0.#}) → {string.Join(", ", touching.Select(c => Path(c.transform)))}");
                }
                var walks = Object.FindFirstObjectByType<PedestrianNetwork>();
                var lanes = Object.FindFirstObjectByType<TrafficNetwork>();
                int squeezed = 0, walled = 0;
                if (walks != null) for (int i = 0; i < walks.PathCount; i++) for (float d = 0f; d <= walks.Path(i).length; d += 0.5f)
                {
                    walks.Sample(i, d, out var p, out var forward);
                    int before = hits.Count;
                    Probe($"인도 길 {i}", p, 0.35f);
                    if (hits.Count == before) continue;
                    // A walker steps aside within the path's width (half width less 0.35 m): is there a spot that clears everything solid?
                    float limit = Mathf.Max(0f, walks.Path(i).halfWidth - 0.35f);
                    var right = Vector3.Cross(Vector3.up, forward).normalized;
                    bool room = false;
                    for (float o = -limit; o <= limit + 0.001f && !room; o += 0.1f)
                    {
                        var spot = p + right * o;
                        room = !Physics.OverlapCapsule(spot + Vector3.up * 0.35f, spot + Vector3.up * 1.45f, 0.28f, ~0, QueryTriggerInteraction.Ignore).Any(c => c.attachedRigidbody == null);
                    }
                    if (room) squeezed++; else { walled++; hits[hits.Count - 1] += $" [비킬 틈 없음, 길 반폭 {walks.Path(i).halfWidth:0.##}m]"; }
                }
                if (squeezed + walled > 0) report.AppendLine($"  인도 위 겹침 중 옆으로 비켜 갈 틈 있음 {squeezed}점, 없음 {walled}점");
                if (lanes != null) for (int i = 0; i < lanes.PathCount; i++) for (float d = 0f; d <= lanes.Path(i).length; d += 0.5f) { lanes.Sample(i, d, out var p, out _); Probe($"차로 {i}", p, 1.3f); }
                var session = Object.FindFirstObjectByType<DeliverySession>();
                if (session != null)
                    foreach (var point in session.ShopPoints.Concat(session.DoorPoints).Where(x => x != null)) Probe($"가게·문 {point.name}", point.position, 0.6f);
                report.AppendLine($"== {scene.name}: 새 충돌체 {added.Count}개(승합차 {vans}, 가로수 {trees}), 겹침 {hits.Count}곳 (인도 길 {(walks != null ? walks.PathCount : -1)}, 차로 {(lanes != null ? lanes.PathCount : -1)})");
                foreach (var line in hits.GroupBy(h => h.Split(" → ")[1]).Select(g => $"  {g.Count()}점: {g.First()}")) report.AppendLine(line);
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
