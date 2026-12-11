using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider.Editor
{
    // Small props stop casting shadows (2026-12-11 measurement: 8,067 of the big map's 8,275 drawn parts cast shadows).
    // Small = the placed renderer's world box is at most 1.3 m tall and 3 m across. Big things (trees, lamps, vans,
    // shelves, buildings) keep theirs. Plan writes the list; Apply turns them off where the prop is defined: in the
    // prop's own prefab when every placed copy of that prefab part is small, otherwise on the placed copy.
    //   -executeMethod DeliveryRider.Editor.PropShadowTrim.Plan|Apply -quit
    public static class PropShadowTrim
    {
        private const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private const float MaxHeight = 1.3f, MaxWidth = 3f;
        private const string Report = @"C:\UnityWork\ucheck-logs\prop-shadow-trim.txt";

        public static void Plan() => Run(false);
        public static void Apply() => Run(true);

        // Characters, the rider and gameplay barriers keep their shadows: only scenery props.
        private static readonly string[] KeptRoots = { "Player", "People", "ZoneBarriers" };

        private static bool Prop(Renderer renderer)
        {
            if (KeptRoots.Contains(renderer.transform.root.name)) return false;
            var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(renderer);
            return source == null || !AssetDatabase.GetAssetPath(source).Contains("/Characters/");
        }

        private static bool Small(Renderer renderer)
        {
            var size = renderer.bounds.size;
            return size.y <= MaxHeight && Mathf.Max(size.x, size.z) <= MaxWidth;
        }

        private static void Run(bool apply)
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var all = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(r => r.shadowCastingMode == ShadowCastingMode.On && r.GetComponent<MeshFilter>()?.sharedMesh != null && Prop(r)).ToList();
            // Group placed renderers by the asset object that defines them (the prop prefab's part, or the scene object).
            var bySource = new Dictionary<Object, List<MeshRenderer>>();
            foreach (var renderer in all)
            {
                Object source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(renderer);
                if (source == null || !(AssetDatabase.GetAssetPath(source) is string p && p.EndsWith(".prefab"))) source = renderer;
                if (!bySource.TryGetValue(source, out var list)) bySource[source] = list = new List<MeshRenderer>();
                list.Add(renderer);
            }
            var text = new StringBuilder();
            int smallCount = 0, smallParts = 0, prefabEdits = 0, sceneEdits = 0, mixed = 0;
            var byMesh = new Dictionary<string, (int count, int parts)>();
            var editedPrefabs = new HashSet<GameObject>();
            var touched = new SortedSet<string>();
            foreach (var pair in bySource)
            {
                var small = pair.Value.Where(Small).ToList();
                if (small.Count == 0) continue;
                foreach (var r in small)
                {
                    smallCount++;
                    int parts = r.GetComponent<MeshFilter>().sharedMesh.subMeshCount;
                    smallParts += parts;
                    string name = r.GetComponent<MeshFilter>().sharedMesh.name;
                    var m = byMesh.TryGetValue(name, out var v) ? v : default;
                    byMesh[name] = (m.count + 1, m.parts + parts);
                }
                bool isPrefabPart = AssetDatabase.Contains(pair.Key);
                touched.Add(isPrefabPart ? AssetDatabase.GetAssetPath(pair.Key) : "(장면) " + pair.Value[0].transform.root.name);
                if (isPrefabPart && small.Count == pair.Value.Count)
                {
                    prefabEdits++;
                    if (apply)
                    {
                        var asset = (MeshRenderer)pair.Key;
                        asset.shadowCastingMode = ShadowCastingMode.Off;
                        EditorUtility.SetDirty(asset);
                        editedPrefabs.Add(asset.transform.root.gameObject);
                    }
                }
                else
                {
                    if (isPrefabPart) mixed++;
                    sceneEdits += small.Count;
                    if (apply)
                        foreach (var r in small)
                        {
                            r.shadowCastingMode = ShadowCastingMode.Off;
                            if (PrefabUtility.IsPartOfPrefabInstance(r)) PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                            EditorUtility.SetDirty(r);
                        }
                }
            }
            if (apply)
            {
                foreach (var prefab in editedPrefabs) PrefabUtility.SavePrefabAsset(prefab);
                AssetDatabase.SaveAssets();
                // Placed copies that override the prefab's value keep it: count them after the prefab edits.
                int stillOn = all.Count(r => r != null && Small(r) && r.shadowCastingMode == ShadowCastingMode.On);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                text.AppendLine($"적용 후 아직 켜진 작은 것: {stillOn}");
            }
            text.Insert(0, $"그림자 드리우는 렌더러 {all.Count}개 중 작은 것 {smallCount}개(조각 {smallParts}). 프리팹 부품 고침 {prefabEdits}종, 장면에서 고침 {sceneEdits}개(크기 섞인 프리팹 부품 {mixed}종). 수정 프리팹 {editedPrefabs.Count}개\n");
            text.AppendLine("-- 메시별(개수, 조각)");
            foreach (var e in byMesh.OrderByDescending(e => e.Value.parts)) text.AppendLine($"   {e.Value.count,5} {e.Value.parts,5}  {e.Key}");
            text.AppendLine("-- 작은 것이 정의된 곳");
            foreach (var path in touched) text.AppendLine("   " + path);
            File.WriteAllText(Report, text.ToString());
            Debug.Log("[PropShadowTrim] " + text.ToString().Split('\n')[0]);
        }
    }
}
