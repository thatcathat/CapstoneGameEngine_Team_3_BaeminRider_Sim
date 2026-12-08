using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    // events-trial: builds every pack's prefabs, writes the pool asset and wires a VarietyEventPlanner next to the
    // scene's HazardPlanner. Batch: Unity -batchmode -executeMethod DeliveryRider.Editor.EventPackInstaller.Batch
    public static class EventPackInstaller
    {
        public const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        public const string PoolPath = "Assets/_Game/Settings/VarietyEventPool.asset";

        private static readonly (string name, Func<EventPackContext, IEnumerable<VarietyEventPool.Entry>> build)[] Packs =
        {
            ("Roll",   EventPackRoll.Build),
            ("Crowd",  EventPackCrowd.Build),
            ("Fall",   EventPackFall.Build),
            ("Ground", EventPackGround.Build),
            ("Day",    EventPackDay.Build),
        };

        [MenuItem("Delivery Rider/Apply Event Pack (events-trial)")]
        public static void Apply() => Debug.Log(ApplyToScene(GameScenes.RequireActive(), out _));

        public static void Batch()
        {
            int code = 1;
            try
            {
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                Debug.Log("[EventPack] " + ApplyToScene(scene, out bool ok));
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
                code = ok ? 0 : 1;
            }
            catch (Exception e) { Debug.LogError("[EventPack] FAILED " + e); }
            EditorApplication.Exit(code);
        }

        public static string ApplyToScene(Scene scene, out bool ok)
        {
            ok = true;
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Edit mode required.");
            var all = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Component>(true)).Where(c => c != null).ToArray();
            var planner = all.OfType<HazardPlanner>().Single();
            var plannerData = new SerializedObject(planner);
            var ctx = new EventPackContext
            {
                Scene = scene,
                Session = all.OfType<DeliverySession>().Single(),
                Rider = all.OfType<RiderMotor>().Single(),
                Ground = (RoadNetwork)plannerData.FindProperty("ground").objectReferenceValue,
                Pedestrians = all.OfType<PedestrianNetwork>().FirstOrDefault(),
                Traffic = all.OfType<TrafficNetwork>().FirstOrDefault(),
                Planner = planner,
                Candidates = (HazardCandidates)plannerData.FindProperty("candidates").objectReferenceValue,
            };
            var entries = new List<VarietyEventPool.Entry>();
            var lines = new List<string>();
            foreach (var (name, build) in Packs)
            {
                try
                {
                    var made = (build(ctx) ?? Enumerable.Empty<VarietyEventPool.Entry>()).Where(e => e != null).ToList();
                    entries.AddRange(made);
                    lines.Add($"pack {name}: {made.Count} entries");
                }
                catch (Exception e) { ok = false; lines.Add($"pack {name}: FAILED {e.GetType().Name}: {e.Message}"); Debug.LogException(e); }
            }
            var candidateTypes = new HashSet<string>(ctx.Candidates.Candidates.Select(c => c.type));
            foreach (var group in entries.GroupBy(e => e.type).Where(g => g.Count() > 1)) { ok = false; lines.Add($"DUPLICATE type {group.Key}"); }
            foreach (var e in entries)
            {
                string from = string.IsNullOrEmpty(e.candidateType) ? e.type : e.candidateType;
                if (!candidateTypes.Contains(from)) { ok = false; lines.Add($"BAD candidateType {from} for {e.type}"); }
                if (e.prefab == null) { ok = false; lines.Add($"NO prefab for {e.type}"); }
            }
            var pool = AssetDatabase.LoadAssetAtPath<VarietyEventPool>(PoolPath);
            if (pool == null) { pool = ScriptableObject.CreateInstance<VarietyEventPool>(); AssetDatabase.CreateAsset(pool, PoolPath); }
            pool.Configure(entries.ToArray());
            EditorUtility.SetDirty(pool);
            AssetDatabase.SaveAssetIfDirty(pool);

            var variety = all.OfType<VarietyEventPlanner>().FirstOrDefault();
            if (variety == null)
            {
                var host = new GameObject("VarietyEvents");
                host.transform.SetParent(planner.transform.parent, false);
                variety = host.AddComponent<VarietyEventPlanner>();
            }
            EventArt.Set(variety, ("session", ctx.Session), ("hazards", planner), ("ground", ctx.Ground), ("candidates", ctx.Candidates), ("pool", pool));
            EditorSceneManager.MarkSceneDirty(scene);
            lines.Add($"total {entries.Count} pool entries ({string.Join(", ", entries.GroupBy(e => e.archetype).Select(g => g.Key + " " + g.Count()))})");
            if (ctx.Report.Length > 0) lines.Add(ctx.Report.ToString().TrimEnd());
            return string.Join("\n[EventPack] ", lines);
        }
    }
}
