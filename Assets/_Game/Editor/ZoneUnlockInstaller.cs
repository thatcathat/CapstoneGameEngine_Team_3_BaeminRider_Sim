using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    // Day-by-day zone unlock (design doc 11) for the Myeongji scenes: wires the zone map into the session and builds the
    // zone walls and barricades from Docs/MapLayout/Myeongji/zones.json. Walls follow every shared zone border, because
    // the rider can cut across the open plots between buildings; barricades only mark where a road meets a wall. The
    // expanded scene has the map zones.json was drawn on and keeps them all; the smaller base map keeps the ones that
    // stand on one of its game roads (the road network the hazards use). The wall layer collides with nothing except the
    // rider's capsule, which asks for it, so cars, walkers and loose hazards pass through closed zones.
    // Safe to run again: the barrier root is rebuilt and the economy asset keeps its tuned values.
    public static class ZoneUnlockInstaller
    {
        private const string ZonesJson = "Docs/MapLayout/Myeongji/zones.json";
        private const string ZoneMapPath = "Assets/_Game/Settings/MyeongjiZoneMap.asset";
        private const string PedestrianPrefab = "Assets/_Game/Prefabs/Traffic/Pedestrian.prefab";
        private const string TirePrefab = "Assets/_Game/Prefabs/Hazards/RollingTire.prefab";
        private const string BarMaterial = "Assets/_Game/Art/Myeongji/Materials/ST_Paint_Yellow.mat";
        private const string PostMaterial = "Assets/_Game/Art/Myeongji/Materials/ST_Pole.mat";
        private const string RootName = "ZoneBarriers";
        private const float WallHeight = 8f, WallThickness = 0.6f, WallBottom = -0.5f;
        private const float BarricadeHeight = 1.1f, BarThickness = 0.12f, PostThickness = 0.14f, BarricadeBase = -0.14f;
        // A barricade stays when its middle is within this distance of a road's paved edge (sidewalk included).
        private const float RoadReach = 1.5f;
        // A road crossing a wall with no barricade this close is listed in the report: the wall still blocks it.
        private const float CrossingCover = 8f;
        private static readonly string[] Scenes = { GameScenes.Paths[1], GameScenes.Paths[2] };

        [Serializable] private class Border { public string[] zones; public float[] from, to; }
        [Serializable] private class Spot { public string id, road; public string[] zones; public float[] position, roadDirection; public float span; }
        [Serializable] private class Layout { public Border[] borders; public Spot[] barriers; }

        [MenuItem("Delivery Rider/Apply Zone Unlock")]
        public static void Apply()
        {
            var scene = SceneManager.GetActiveScene();
            if (Array.IndexOf(Scenes, scene.path) < 0) throw new InvalidOperationException("Open a Myeongji scene: " + string.Join(", ", Scenes));
            Debug.Log(Install(scene));
        }

        // Both Myeongji scenes, then back to the scene that was open.
        public static string InstallBoth()
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Use edit mode after compilation.");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new InvalidOperationException("Cancelled.");
            string previous = SceneManager.GetActiveScene().path;
            var report = new StringBuilder();
            foreach (string path in Scenes) report.AppendLine(Install(EditorSceneManager.OpenScene(path, OpenSceneMode.Single)));
            if (!string.IsNullOrEmpty(previous) && previous != SceneManager.GetActiveScene().path) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
            return report.ToString();
        }

        public static string Install(Scene scene)
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Use edit mode after compilation.");
            var report = new StringBuilder($"[ZoneUnlock] {Path.GetFileNameWithoutExtension(scene.path)}: ");
            int layer = EnsureLayer();
            int bit = 1 << layer;
            ExcludeFromMask(PedestrianPrefab, typeof(TrafficPedestrian), "obstacleMask", bit);
            ExcludeFromMask(TirePrefab, typeof(RollingTireHazard), "collisionMask", bit);

            // Assets are loaded after the scene opened: switching scenes unloads unused ones.
            var zoneMap = AssetDatabase.LoadAssetAtPath<ZoneMap>(ZoneMapPath) ?? throw new InvalidOperationException("Missing " + ZoneMapPath);
            var bar = AssetDatabase.LoadAssetAtPath<Material>(BarMaterial) ?? throw new InvalidOperationException("Missing " + BarMaterial);
            var post = AssetDatabase.LoadAssetAtPath<Material>(PostMaterial) ?? throw new InvalidOperationException("Missing " + PostMaterial);
            var session = InScene<DeliverySession>(scene);
            var rider = InScene<RiderMotor>(scene);
            // Scenes also hold the team map's switched-off road network; the hazards' network is the one in use.
            var ground = new SerializedObject(InScene<HazardPlanner>(scene)).FindProperty("ground").objectReferenceValue as RoadNetwork;
            if (ground == null) throw new InvalidOperationException("The hazard planner has no road network.");
            var roads = ground.Roads.Where(r => r != null).ToArray();
            bool keepAll = scene.path == Scenes[1];

            var sessionData = new SerializedObject(session);
            sessionData.FindProperty("zoneMap").objectReferenceValue = zoneMap;
            sessionData.ApplyModifiedPropertiesWithoutUndo();
            // New economy fields get their code defaults; dirtying writes them into the asset so they show in diffs.
            var economy = sessionData.FindProperty("economy").objectReferenceValue;
            if (economy != null) EditorUtility.SetDirty(economy);
            var capsule = rider.GetComponent<CapsuleCollider>();
            if (capsule == null) throw new InvalidOperationException("The rider has no capsule collider.");
            capsule.includeLayers |= bit;
            EditorUtility.SetDirty(capsule);

            foreach (var old in scene.GetRootGameObjects().Where(g => g.name == RootName).ToArray()) UnityEngine.Object.DestroyImmediate(old);
            var layout = JsonUtility.FromJson<Layout>(File.ReadAllText(ZonesJson));
            var root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            var groups = new Dictionary<string, Transform>();
            Transform Group(string[] pair)
            {
                string key = pair[0] + pair[1];
                if (groups.TryGetValue(key, out var found)) return found;
                var go = new GameObject("Barrier_" + key);
                go.transform.SetParent(root.transform, false);
                var data = new SerializedObject(go.AddComponent<ZoneBarrier>());
                data.FindProperty("session").objectReferenceValue = session;
                var required = data.FindProperty("requiredZones");
                required.arraySize = 2;
                required.GetArrayElementAtIndex(0).stringValue = pair[0];
                required.GetArrayElementAtIndex(1).stringValue = pair[1];
                data.ApplyModifiedPropertiesWithoutUndo();
                return groups[key] = go.transform;
            }

            int walls = 0;
            foreach (var border in layout.borders) AddWall(Group(border.zones), Flat(border.from), Flat(border.to), layer, walls++);
            var kept = new List<Vector2>();
            var skipped = new List<string>();
            foreach (var spot in layout.barriers)
            {
                var at = Flat(spot.position);
                if (!keepAll && !OnRoad(roads, at)) { skipped.Add(spot.id); continue; }
                AddBarricade(Group(spot.zones), spot.road, at, Flat(spot.roadDirection), spot.span, bar, post);
                kept.Add(at);
            }
            var uncovered = UncoveredCrossings(roads, zoneMap, kept);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + scene.path);
            AssetDatabase.SaveAssets();
            report.Append($"layer {layer}, {groups.Count} groups, {walls} walls, {kept.Count}/{layout.barriers.Length} barricades");
            if (skipped.Count > 0) report.Append($" (off this map's roads: {string.Join(", ", skipped)})");
            report.Append(uncovered.Count == 0 ? ", every road crossing has a barricade." : $", road crossings without a barricade: {string.Join(" ", uncovered)}.");
            return report.ToString();
        }

        private static T InScene<T>(Scene scene) where T : Component
            => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).FirstOrDefault()
               ?? throw new InvalidOperationException($"No {typeof(T).Name} in {scene.path}.");

        private static int EnsureLayer()
        {
            var manager = new SerializedObject(AssetDatabase.LoadMainAssetAtPath("ProjectSettings/TagManager.asset"));
            var layers = manager.FindProperty("layers");
            int layer = -1;
            for (int i = 8; i < layers.arraySize && layer < 0; i++) if (layers.GetArrayElementAtIndex(i).stringValue == HazardPhysics.BarrierLayerName) layer = i;
            for (int i = 8; i < layers.arraySize && layer < 0; i++)
                if (string.IsNullOrEmpty(layers.GetArrayElementAtIndex(i).stringValue))
                {
                    layers.GetArrayElementAtIndex(i).stringValue = HazardPhysics.BarrierLayerName;
                    manager.ApplyModifiedPropertiesWithoutUndo();
                    layer = i;
                }
            if (layer < 0) throw new InvalidOperationException("No free layer for " + HazardPhysics.BarrierLayerName);
            for (int i = 0; i < 32; i++) Physics.IgnoreLayerCollision(layer, i, true);
            EditorUtility.SetDirty(AssetDatabase.LoadMainAssetAtPath("ProjectSettings/DynamicsManager.asset"));
            return layer;
        }

        // Walkers steer and tires bounce by casting against these masks; a closed-zone wall must not stop either.
        private static void ExcludeFromMask(string prefabPath, Type component, string field, int bit)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) ?? throw new InvalidOperationException("Missing " + prefabPath);
            var data = new SerializedObject(prefab.GetComponent(component));
            var mask = data.FindProperty(field);
            if ((mask.intValue & bit) == 0) return;
            mask.intValue &= ~bit;
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(prefab);
        }

        private static bool OnRoad(RoadSurface[] roads, Vector2 at)
        {
            var world = new Vector3(at.x, 0f, at.y);
            return roads.Any(r => r.DistanceToCentre(world) <= r.HalfWidth + r.SidewalkWidth + RoadReach);
        }

        // Walks each road's centre line and lists where it changes zone with no barricade nearby.
        private static List<string> UncoveredCrossings(RoadSurface[] roads, ZoneMap zones, List<Vector2> barricades)
        {
            var result = new List<string>();
            foreach (var road in roads)
            {
                var line = road.Container;
                float length = line.CalculateLength();
                int steps = Mathf.Max(2, Mathf.CeilToInt(length));
                var last = (Vector3)line.EvaluatePosition(0f);
                string lastZone = zones.ZoneAt(last);
                for (int i = 1; i <= steps; i++)
                {
                    var p = (Vector3)line.EvaluatePosition(i / (float)steps);
                    string zone = zones.ZoneAt(p);
                    if (zone != null && lastZone != null && zone != lastZone)
                    {
                        var middle = new Vector2((p.x + last.x) * 0.5f, (p.z + last.z) * 0.5f);
                        if (!barricades.Any(b => Vector2.Distance(b, middle) <= CrossingCover))
                            result.Add($"{road.name}@({middle.x:F0},{middle.y:F0}) {lastZone}{zone}");
                    }
                    if (zone != null) lastZone = zone;
                    last = p;
                }
            }
            return result;
        }

        private static void AddWall(Transform parent, Vector2 a, Vector2 b, int layer, int index)
        {
            var wall = new GameObject("Wall_" + index) { layer = layer };
            wall.transform.SetParent(parent, false);
            var middle = (a + b) * 0.5f;
            var along = b - a;
            wall.transform.SetPositionAndRotation(new Vector3(middle.x, WallBottom + WallHeight * 0.5f, middle.y), Quaternion.LookRotation(new Vector3(along.x, 0f, along.y)));
            wall.AddComponent<BoxCollider>().size = new Vector3(WallThickness, WallHeight, along.magnitude);
        }

        private static void AddBarricade(Transform parent, string road, Vector2 position, Vector2 direction, float span, Material bar, Material post)
        {
            var barricade = new GameObject("Barricade_" + road);
            barricade.transform.SetParent(parent, false);
            barricade.transform.SetPositionAndRotation(new Vector3(position.x, BarricadeBase, position.y), Quaternion.LookRotation(new Vector3(direction.x, 0f, direction.y)));
            foreach (float height in new[] { BarricadeHeight * 0.55f, BarricadeHeight * 0.9f })
                AddPart(barricade.transform, "Bar", new Vector3(0f, height, 0f), new Vector3(span, BarThickness, BarThickness), bar);
            foreach (float x in new[] { -span * 0.5f, 0f, span * 0.5f })
                AddPart(barricade.transform, "Post", new Vector3(x, BarricadeHeight * 0.5f, 0f), new Vector3(PostThickness, BarricadeHeight, PostThickness), post);
        }

        private static void AddPart(Transform parent, string name, Vector3 local, Vector3 size, Material material)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            UnityEngine.Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.SetLocalPositionAndRotation(local, Quaternion.identity);
            part.transform.localScale = size;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        private static Vector2 Flat(float[] xz) => new Vector2(xz[0], xz[1]);
    }
}
