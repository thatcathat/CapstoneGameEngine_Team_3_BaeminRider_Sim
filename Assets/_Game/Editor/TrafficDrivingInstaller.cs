using System;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DeliveryRider.Editor
{
    // Faster, varied traffic that overtakes and sometimes crashes head-on (user choice 2026-12-05; numbers are test
    // proposals). Writes the driving values below onto the four vehicle prefabs, builds the head-on crash effect and
    // hooks it to them, and registers the crash sound. Scenes and lanes are not touched. Safe to run again.
    public static class TrafficDrivingInstaller
    {
        public struct Driving
        {
            public string name;
            public float cruise, acceleration, braking, slope, overtake;
        }

        // Shared with TrafficNetworkInstaller.Vehicle, so rebuilding the prefabs there keeps these values.
        public static readonly Driving[] Values =
        {
            new Driving { name = "Car", cruise = 18f, acceleration = 4.5f, braking = 10f, slope = 13f, overtake = 1f },
            new Driving { name = "Taxi", cruise = 20f, acceleration = 4.5f, braking = 10f, slope = 13f, overtake = 1f },
            new Driving { name = "Van", cruise = 15f, acceleration = 4.5f, braking = 10f, slope = 13f, overtake = 1f },
            new Driving { name = "Bus", cruise = 12f, acceleration = 2.8f, braking = 7f, slope = 13f, overtake = 0f },
        };

        public static Driving For(string name) => Values.First(v => v.name == name);

        // Every kind changes lanes this fast (0.7 s proposed, 0.5 s since the pass rule was relaxed on 2026-12-05).
        public const float LaneChangeSeconds = 0.5f;

        private const string Folder = "Assets/_Game/Prefabs/Traffic";
        private const string EffectPath = Folder + "/HeadOnCrashEffect.prefab";
        private const string AudioSettings = "Assets/_Game/Resources/GameAudioSettings.asset";

        [MenuItem("Delivery Rider/Apply Traffic Driving")]
        public static void ApplyMenu() => Debug.Log(Apply());

        public static string Apply()
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Use edit mode after compilation.");
            var report = new StringBuilder("[TrafficDriving] ");
            var effect = Effect(report);
            foreach (var values in Values) Vehicle(values, effect, report);
            Sound(report);
            AssetDatabase.SaveAssets();
            return report.Append("Play Mode not started.").ToString();
        }

        private static void Vehicle(Driving values, CarCrashEffect effect, StringBuilder report)
        {
            string path = $"{Folder}/{values.name}.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var car = root.GetComponent<TrafficCar>() ?? throw new InvalidOperationException("No TrafficCar in " + path);
                var data = new SerializedObject(car);
                var changes = new StringBuilder();
                void Set(string field, float value)
                {
                    var property = data.FindProperty(field);
                    if (Mathf.Approximately(property.floatValue, value)) return;
                    changes.Append($" {field} {property.floatValue:0.##}->{value:0.##}");
                    property.floatValue = value;
                }
                Set("cruiseSpeed", values.cruise);
                Set("acceleration", values.acceleration);
                Set("braking", values.braking);
                Set("slopeSpeed", values.slope);
                Set("overtakeChance", values.overtake);
                Set("laneChangeSeconds", LaneChangeSeconds);
                var effectProperty = data.FindProperty("crashEffect");
                if (effectProperty.objectReferenceValue != effect) { effectProperty.objectReferenceValue = effect; changes.Append(" crashEffect"); }
                if (changes.Length == 0) { report.Append(values.name).Append(" unchanged; "); return; }
                data.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                report.Append(values.name).Append(':').Append(changes).Append("; ");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // Shapes in CurvedLit like the other hazard effects; made once, then only its materials are checked.
        private static CarCrashEffect Effect(StringBuilder report)
        {
            var debris = Material("CrashDebris", Color.white);
            var smoke = Material("CrashSmoke", new Color(0.55f, 0.55f, 0.57f));
            var existing = AssetDatabase.LoadAssetAtPath<CarCrashEffect>(EffectPath);
            if (existing != null)
            {
                var data = new SerializedObject(existing);
                if (data.FindProperty("debrisMaterial").objectReferenceValue == debris && data.FindProperty("smokeMaterial").objectReferenceValue == smoke)
                {
                    report.Append("HeadOnCrashEffect kept; ");
                    return existing;
                }
            }
            var root = existing != null ? PrefabUtility.LoadPrefabContents(EffectPath) : new GameObject("HeadOnCrashEffect");
            try
            {
                var effect = root.GetComponent<CarCrashEffect>() ?? root.AddComponent<CarCrashEffect>();
                effect.SetMaterials(debris, smoke);
                var saved = PrefabUtility.SaveAsPrefabAsset(root, EffectPath) ?? throw new InvalidOperationException("Could not save " + EffectPath);
                report.Append(existing != null ? "HeadOnCrashEffect materials set; " : "HeadOnCrashEffect created; ");
                return saved.GetComponent<CarCrashEffect>();
            }
            finally
            {
                if (existing != null) PrefabUtility.UnloadPrefabContents(root);
                else Object.DestroyImmediate(root);
            }
        }

        private static Material Material(string name, Color color)
        {
            string path = "Assets/_Game/Art/Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            var source = AssetDatabase.FindAssets("t:Material", new[] { "Assets/_Game/Art/Materials" })
                .Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g)))
                .FirstOrDefault(m => m != null && m.shader != null && m.shader.name.Contains("Curved"));
            material = source != null ? new Material(source) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.color = color;
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        // car_head_on borrows the car crash (vehicle_hit's clip), lower and full volume, until a sound of its own exists.
        private static void Sound(StringBuilder report)
        {
            var audio = AssetDatabase.LoadAssetAtPath<GameAudioSettings>(AudioSettings) ?? throw new InvalidOperationException("Missing " + AudioSettings);
            var data = new SerializedObject(audio);
            var list = data.FindProperty("sfx");
            SerializedProperty Find(string id)
            {
                for (int i = 0; i < list.arraySize; i++)
                    if (list.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue == id) return list.GetArrayElementAtIndex(i);
                return null;
            }
            if (Find("car_head_on") != null) { report.Append("car_head_on kept; "); return; }
            var crash = Find("vehicle_hit") ?? throw new InvalidOperationException("No sfx vehicle_hit");
            list.InsertArrayElementAtIndex(list.arraySize);
            var entry = list.GetArrayElementAtIndex(list.arraySize - 1);
            entry.FindPropertyRelative("id").stringValue = "car_head_on";
            entry.FindPropertyRelative("clip").objectReferenceValue = crash.FindPropertyRelative("clip").objectReferenceValue;
            entry.FindPropertyRelative("volume").floatValue = 1f;
            entry.FindPropertyRelative("pitch").floatValue = 0.8f;
            entry.FindPropertyRelative("minDistance").floatValue = 2f;
            entry.FindPropertyRelative("maxDistance").floatValue = 35f;
            entry.FindPropertyRelative("minimumInterval").floatValue = 0.2f;
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(audio);
            report.Append("car_head_on <- vehicle_hit (pitch 0.8); ");
        }

        // Edit-mode check (2026-12-05): opens both Myeongji scenes without saving them and logs how the lanes pair up, on
        // how many lanes the default values allow a pass (a 21 m/s car right behind a 14 m/s one at the lane start), in
        // the lane or across a straight junction, and how many junction connector pairs may be driven at the same time.
        [MenuItem("Delivery Rider/Check Traffic Overtaking")]
        public static void CheckMenu() => Debug.Log(Check());

        public static string Check()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Edit mode only.");
            var active = SceneManager.GetActiveScene();
            if (active.isDirty) throw new InvalidOperationException("Save or discard the open scene first: " + active.path);
            string start = active.path;
            var report = new StringBuilder("[TrafficOvertaking] ");
            var car = AssetDatabase.LoadAssetAtPath<TrafficCar>($"{Folder}/Car.prefab");
            var carData = new SerializedObject(car);
            float follow = carData.FindProperty("followGap").floatValue, laneChange = carData.FindProperty("laneChangeSeconds").floatValue;
            float boost = carData.FindProperty("overtakeBoost").floatValue, returnGap = carData.FindProperty("returnGap").floatValue;
            float braking = carData.FindProperty("braking").floatValue, length = car.GetComponent<BoxCollider>().size.z;
            try
            {
                foreach (var scene in new[] { "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity", "Assets/_Game/Scenes/FourDistrictPrototype_Myeongji.unity" })
                {
                    var opened = EditorSceneManager.OpenScene(scene, OpenSceneMode.Single);
                    var network = Object.FindFirstObjectByType<TrafficNetwork>();
                    if (network == null) { report.Append(opened.name).Append(": no traffic; "); continue; }
                    var lanes = Enumerable.Range(0, network.PathCount).Select(network.Path).ToArray();
                    var pairs = new int[lanes.Length];
                    var gaps = new float[lanes.Length];
                    TrafficNetwork.FindPairs(lanes, pairs, gaps);
                    var laneIndices = Enumerable.Range(0, lanes.Length).Where(i => !lanes[i].IsConnector).ToArray();
                    int paired = laneIndices.Count(i => pairs[i] >= 0);
                    int straights = Enumerable.Range(0, lanes.Length).Count(i => lanes[i].IsConnector && TrafficNetwork.IsStraight(lanes[i]));
                    int straightPairs = Enumerable.Range(0, lanes.Length).Count(i => lanes[i].IsConnector && pairs[i] >= 0);
                    var unpaired = laneIndices.Where(i => pairs[i] < 0).ToArray();
                    float averageGap = paired > 0 ? laneIndices.Where(i => pairs[i] >= 0).Average(i => gaps[i]) : 0f;
                    var connectorData = new SerializedObject(network);
                    float connectorScale = connectorData.FindProperty("connectorSpeedScale").floatValue;
                    int Feasible(float laneChangeSeconds) => laneIndices.Count(i =>
                    {
                        if (pairs[i] < 0) return false;
                        float pass = Mathf.Min(21f * boost, lanes[i].speedLimit);
                        float gain = pass - 14f;
                        float from = length * 0.5f + 2f;
                        // Same rule as TrafficCar.TryStartOvertake: only the move back adds distance.
                        float end = from + pass * ((follow + length + length + returnGap) / gain) + laneChangeSeconds * pass;
                        float stopZone = lanes[i].length - length * 0.5f - TrafficCar.JunctionStopMargin - (pass * pass / (2f * braking) + 4f);
                        return end <= stopZone && !network.HasSignalStop(i, from, end);
                    });
                    // Same rule as TrafficCar.TryPlanAcross: through a paired straight connector onto a paired lane, at the
                    // lowest cap on the way, out until on the next lane, back before its stop zone.
                    int Across(float laneChangeSeconds) => laneIndices.Count(i =>
                    {
                        if (pairs[i] < 0) return false;
                        float from = length * 0.5f + 2f;
                        foreach (int c in lanes[i].next)
                        {
                            if (c < 0 || !lanes[c].IsConnector || pairs[c] < 0 || lanes[c].next.Length != 1) continue;
                            int exit = lanes[c].next[0];
                            if (pairs[exit] < 0) continue;
                            float pass = Mathf.Min(21f * boost, Mathf.Min(lanes[i].speedLimit, Mathf.Min(lanes[c].speedLimit * connectorScale, lanes[exit].speedLimit)));
                            float gain = pass - 14f;
                            if (gain < 0.5f) continue;
                            float before = lanes[i].length + lanes[c].length;
                            float onExit = Mathf.Max(from + pass * ((follow + length + length + returnGap) / gain), before) + laneChangeSeconds * pass - before;
                            float stopZone = lanes[exit].length - length * 0.5f - TrafficCar.JunctionStopMargin - (pass * pass / (2f * braking) + 4f);
                            if (onExit <= stopZone && !network.HasSignalStop(i, from, lanes[i].length) && !network.HasSignalStop(exit, 0f, onExit)) return true;
                        }
                        return false;
                    });
                    report.Append($"{opened.name}: lanes {laneIndices.Length}, connectors {lanes.Length - laneIndices.Length}, paired {paired}/{laneIndices.Length}")
                        .Append(unpaired.Length > 0 ? $" (unpaired {string.Join(",", unpaired)})" : "")
                        .Append($", mean gap {averageGap:0.00} m, longest lane {laneIndices.Max(i => lanes[i].length):0.0} m, connector scale {connectorScale:0.##}; ")
                        .Append($"lanes allowing a pass (21 behind 14 m/s, lane change {laneChange:0.##} s): {Feasible(laneChange)}")
                        .Append($" (0.7 s: {Feasible(0.7f)}, 0.4 s: {Feasible(0.4f)}); ")
                        .Append($"straight connectors {straights}, paired {straightPairs}; lanes allowing a pass across a straight junction: {Across(laneChange)}; ");
                    TrafficNetwork.VehicleFootprint(network.Kinds, out float footWidth, out float footLength);
                    float margin = connectorData.FindProperty("conflictMargin").floatValue;
                    TrafficNetwork.BuildConflicts(lanes, footWidth, footLength, margin, out int pairCount, out int freeCount);
                    report.Append($"junction connector pairs {pairCount}, may run together {freeCount} (footprint {footWidth:0.0}x{footLength:0.0} m, margin {margin:0.##}); ");
                }
            }
            finally
            {
                if (!string.IsNullOrEmpty(start)) EditorSceneManager.OpenScene(start, OpenSceneMode.Single);
            }
            return report.ToString();
        }
    }
}
