using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;
using UnityEngine.UI;

namespace DeliveryRider.Editor
{
    // Gives the wide Myeongji scene the html-tuning branch's gameplay layout for that map: shop and door spots, the
    // rider's home start, lookup road splines for the new streets, the route table, traffic lanes and signal stops,
    // walker paths and count, hazard candidates and the map view's picture and bounds. The branch already baked all of
    // it, so this copies the baked data from a temporary copy of the branch scene instead of rerunning its bakers
    // (the original walker paths are hand-corrected and must not be rebaked). Tuned values (rider, economy, hazard
    // counts) stay as they are in main; the small Myeongji scene and its shared assets are not touched.
    //   git show origin/html-tuning:Assets/_Game/Scenes/FourDistrictPrototype_Myeongji.unity > Assets/HtmlTuningReference.unity
    public static partial class ExpandedLayoutImport
    {
        private const string Target = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private const string Reference = "Assets/HtmlTuningReference.unity";
        private const string DataFolder = "Docs/MapLayout/Myeongji/";
        private const string RouteTablePath = "Assets/_Game/Settings/MyeongjiRouteTableExpanded.asset";
        private const string CandidatesPath = "Assets/_Game/Settings/MyeongjiHazardCandidatesExpanded.asset";
        private const string MapImagePath = "Assets/_Game/Art/Myeongji/Map/MyeongjiMap_Expanded.png";
        private const string SharedMapImagePath = "Assets/_Game/Art/Myeongji/Map/MyeongjiMap.png";
        private const float RoadSurfaceHeight = -0.14f, MainRoadWidth = 5f;
        // The branch counted 60 cars with every zone open; main scales this by the open lane length.
        private const int VehicleCount = 60;

        [Serializable] private class Road { public string id; public float[] a, b; public float width; }
        [Serializable] private class Layout { public int existingRoadCount; public Road[] roads; }

        public static string Apply()
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Use edit mode after compilation.");
            if (!File.Exists(Reference)) throw new InvalidOperationException("Make the branch scene copy first: " + Reference);
            var active = SceneManager.GetActiveScene();
            if (active.isDirty) throw new InvalidOperationException("Save or discard the open scene first: " + active.path);
            var scene = EditorSceneManager.OpenScene(Target, OpenSceneMode.Single);
            var reference = EditorSceneManager.OpenScene(Reference, OpenSceneMode.Additive);
            var report = new StringBuilder("[ExpandedLayout] ");
            try
            {
                CopyLocations(scene, reference, report);
                CopyStart(scene, reference, report);
                AddRoads(scene, reference, report);
                var table = RouteTable(report);
                var session = new SerializedObject(Find<DeliverySession>(scene));
                session.FindProperty("routeTable").objectReferenceValue = table;
                session.ApplyModifiedPropertiesWithoutUndo();
                CopyTraffic(scene, reference, report);
                CopyWalkers(scene, reference, report);
                var candidates = AddMainHazardTypes(report);
                var planner = new SerializedObject(Find<HazardPlanner>(scene));
                planner.FindProperty("candidates").objectReferenceValue = candidates;
                planner.ApplyModifiedPropertiesWithoutUndo();
                CopyMap(scene, reference, report);
                CheckZones(scene, table, report);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + Target);
                AssetDatabase.SaveAssets();
            }
            finally
            {
                if (reference.IsValid()) EditorSceneManager.CloseScene(reference, true);
            }
            // Only once the branch scene is closed: its colliders would fail every clearance check.
            FitMainRules(scene, report);
            AddMainHazardTypes(report);
            report.Append($"wet mud candidates {WetMudInstaller.ApplyToScene(scene)}; ");
            report.Append($"flyer candidates {FlyerHazardInstaller.RefreshCandidates(scene)}; ");
            return report.ToString();
        }

        // Every transform under MyeongjiLocations (shops, doors, home and their stands and signs) takes the branch's
        // local placement, matched by its path under the root.
        private static void CopyLocations(Scene scene, Scene reference, StringBuilder report)
        {
            var mine = Root(scene, "MyeongjiLocations").transform;
            var theirs = Root(reference, "MyeongjiLocations").transform;
            int moved = 0;
            var missing = new List<string>();
            foreach (var target in mine.GetComponentsInChildren<Transform>(true))
            {
                if (target == mine) continue;
                string path = AnimationUtility.CalculateTransformPath(target, mine);
                var source = theirs.Find(path);
                if (source == null) { missing.Add(path); continue; }
                if (target.localPosition == source.localPosition && target.localRotation == source.localRotation && target.localScale == source.localScale) continue;
                target.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
                target.localScale = source.localScale;
                moved++;
            }
            var extra = theirs.GetComponentsInChildren<Transform>(true).Where(t => t != theirs && mine.Find(AnimationUtility.CalculateTransformPath(t, theirs)) == null)
                .Select(t => AnimationUtility.CalculateTransformPath(t, theirs)).ToList();
            report.Append($"locations moved {moved}");
            if (missing.Count > 0) report.Append($" (not in branch: {string.Join(", ", missing)})");
            if (extra.Count > 0) report.Append($" (only in branch: {string.Join(", ", extra)})");
            report.Append("; ");
        }

        // The rider starts at the branch's home, and the first camera frames it the same way.
        private static void CopyStart(Scene scene, Scene reference, StringBuilder report)
        {
            foreach (string name in new[] { "Player", "Main Camera" })
            {
                var source = Root(reference, name).transform;
                Root(scene, name).transform.SetPositionAndRotation(source.position, source.rotation);
            }
            var at = Root(scene, "Player").transform.position;
            report.Append($"start ({at.x:F1},{at.z:F1}); ");
        }

        // New streets become lookup-only road splines, as the original routes are: the road you see is the ground mesh.
        private static void AddRoads(Scene scene, Scene reference, StringBuilder report)
        {
            var layout = JsonUtility.FromJson<Layout>(File.ReadAllText(DataFolder + "layout_expanded.json"));
            var routes = Root(scene, "MyeongjiRoutes").transform;
            var theirs = Root(reference, "MyeongjiRoutes").transform;
            int added = 0;
            for (int i = 0; i < layout.roads.Length; i++)
            {
                var road = layout.roads[i];
                if (routes.Find(road.id) != null) continue;
                if (i < layout.existingRoadCount) throw new InvalidOperationException("Original road missing: " + road.id);
                var go = new GameObject(road.id);
                go.transform.SetParent(routes, false);
                var container = go.AddComponent<SplineContainer>();
                container.Spline = new Spline();
                foreach (var point in new[] { road.a, road.b })
                    container.Spline.Add(new BezierKnot(new float3(point[0], RoadSurfaceHeight, point[1])), TangentMode.Linear);
                var surface = go.AddComponent<RoadSurface>();
                surface.Configure(road.width >= MainRoadWidth ? RoadKind.Main : RoadKind.Alley, road.width, 0f);
                surface.enabled = false;
                go.GetComponent<MeshRenderer>().enabled = false;
                added++;
            }
            // Same ends, width and kind as the branch's own splines.
            var wrong = new List<string>();
            foreach (var surface in routes.GetComponentsInChildren<RoadSurface>(true))
            {
                var other = theirs.Find(surface.name)?.GetComponent<RoadSurface>();
                if (other == null) { wrong.Add(surface.name + " not in branch"); continue; }
                Vector3 a = surface.Container.EvaluatePosition(0f), b = surface.Container.EvaluatePosition(1f);
                Vector3 c = other.Container.EvaluatePosition(0f), d = other.Container.EvaluatePosition(1f);
                if ((a - c).sqrMagnitude > 0.0025f || (b - d).sqrMagnitude > 0.0025f || !Mathf.Approximately(surface.HalfWidth, other.HalfWidth) || surface.Kind != other.Kind)
                    wrong.Add(surface.name);
            }
            int total = routes.GetComponentsInChildren<RoadSurface>(true).Length;
            if (total != theirs.GetComponentsInChildren<RoadSurface>(true).Length || wrong.Count > 0)
                throw new InvalidOperationException($"Road splines differ from the branch ({total}): {string.Join(", ", wrong)}");
            report.Append($"roads added {added}, total {total}; ");
        }

        private static DeliveryRouteTable RouteTable(StringBuilder report)
        {
            var table = AssetDatabase.LoadAssetAtPath<DeliveryRouteTable>(RouteTablePath);
            if (table == null)
            {
                table = ScriptableObject.CreateInstance<DeliveryRouteTable>();
                AssetDatabase.CreateAsset(table, RouteTablePath);
            }
            JsonUtility.FromJsonOverwrite(File.ReadAllText(DataFolder + "route_table_expanded.json"), table);
            if (!table.IsValid || table.ShopCount != 12 || table.DoorCount != 32) throw new InvalidOperationException("Route table does not match 12 shops and 32 doors.");
            EditorUtility.SetDirty(table);
            report.Append($"route table {table.ShopCount}x{table.DoorCount}; ");
            return table;
        }

        // Lanes, junctions and signal stops come over whole; a stop's signal is the one of the same name in this scene.
        private static void CopyTraffic(Scene scene, Scene reference, StringBuilder report)
        {
            var mine = new SerializedObject(Find<TrafficNetwork>(scene));
            var theirs = new SerializedObject(Find<TrafficNetwork>(reference));
            foreach (string field in new[] { "paths", "junctions", "signalStops" }) mine.CopyFromSerializedProperty(theirs.FindProperty(field));
            var signals = Root(scene, "MyeongjiSignals").transform;
            var stops = mine.FindProperty("signalStops");
            for (int i = 0; i < stops.arraySize; i++)
            {
                var signal = stops.GetArrayElementAtIndex(i).FindPropertyRelative("signal");
                var theirSignal = signal.objectReferenceValue as Component;
                var own = theirSignal == null ? null : signals.Find(theirSignal.name)?.GetComponent<PedestrianCrossingSignal>();
                if (theirSignal != null && own == null) throw new InvalidOperationException("No signal " + theirSignal.name + " in " + Target);
                signal.objectReferenceValue = own;
            }
            mine.FindProperty("vehicleCount").intValue = VehicleCount;
            mine.ApplyModifiedPropertiesWithoutUndo();
            report.Append($"traffic lanes {mine.FindProperty("paths").arraySize}, junctions {mine.FindProperty("junctions").arraySize}, stops {stops.arraySize}, cars {VehicleCount}; ");
        }

        private static void CopyWalkers(Scene scene, Scene reference, StringBuilder report)
        {
            var mine = new SerializedObject(Find<PedestrianNetwork>(scene));
            var theirs = new SerializedObject(Find<PedestrianNetwork>(reference));
            mine.CopyFromSerializedProperty(theirs.FindProperty("paths"));
            mine.CopyFromSerializedProperty(theirs.FindProperty("population"));
            mine.ApplyModifiedPropertiesWithoutUndo();
            report.Append($"walker paths {mine.FindProperty("paths").arraySize}, walkers {mine.FindProperty("population").intValue}; ");
        }

        // The branch has no monkeys and calls its boxer cat "cat". Main's own rules make those places: a monkey on every
        // hydrant spot (MonkeyInstaller), a boxer cat on every chicken spot (BoxerCatInstaller). Their installers would
        // also rebuild the prefabs, so only the candidate rule is repeated here. Safe to run again.
        public static HazardCandidates AddMainHazardTypes(StringBuilder report = null)
        {
            var candidates = AssetDatabase.LoadAssetAtPath<HazardCandidates>(CandidatesPath) ?? throw new InvalidOperationException("Missing " + CandidatesPath);
            var places = candidates.Candidates.Where(c => c.type != "monkey" && c.type != "boxercat" && c.type != "dog").ToList();
            int monkeys = 0, cats = 0;
            foreach (var source in places.ToArray())
            {
                var copy = source;
                if (source.type == "hydrant") { copy.type = "monkey"; places.Add(copy); monkeys++; }
                else if (source.type == "chicken") { copy.type = "boxercat"; places.Add(copy); cats++; }
            }
            DogInstaller.AppendCandidates(places);
            BananaPeelInstaller.AppendCandidates(places);
            UfoInstaller.AppendCandidates(places);
            CreeperInstaller.AppendCandidates(places);
            DeliveryRobotInstaller.AppendCandidates(places);
            candidates.Configure(candidates.Spots.ToArray(), places.ToArray());
            EditorUtility.SetDirty(candidates);
            AssetDatabase.SaveAssetIfDirty(candidates);
            report?.Append($"hazard candidates {places.Count} (monkey {monkeys}, boxercat {cats} added); ");
            return candidates;
        }

        // The wide map gets its own picture, imported like the shared one, so the small scene keeps its map.
        private static void CopyMap(Scene scene, Scene reference, StringBuilder report)
        {
            var shared = (TextureImporter)AssetImporter.GetAtPath(SharedMapImagePath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(MapImagePath) ?? throw new InvalidOperationException("Missing " + MapImagePath);
            var settings = new TextureImporterSettings();
            shared.ReadTextureSettings(settings);
            importer.SetTextureSettings(settings);
            importer.maxTextureSize = shared.maxTextureSize;
            importer.textureCompression = shared.textureCompression;
            importer.SaveAndReimport();
            var picture = AssetDatabase.LoadAssetAtPath<Texture2D>(MapImagePath);

            var view = new SerializedObject(Find<DeliveryMapView>(scene));
            var theirView = new SerializedObject(Find<DeliveryMapView>(reference));
            var minimum = theirView.FindProperty("worldMinimum").vector2Value;
            var size = theirView.FindProperty("worldSize").vector2Value;
            view.FindProperty("worldMinimum").vector2Value = minimum;
            view.FindProperty("worldSize").vector2Value = size;
            view.ApplyModifiedPropertiesWithoutUndo();
            var area = (RectTransform)view.FindProperty("mapArea").objectReferenceValue;
            var fitter = area.GetComponent<AspectRatioFitter>();
            if (fitter != null) { fitter.aspectRatio = size.x / size.y; EditorUtility.SetDirty(fitter); }
            var background = area.Find("MapGeometryBackground")?.GetComponent<RawImage>() ?? throw new InvalidOperationException("Map background missing.");
            background.texture = picture;
            EditorUtility.SetDirty(background);
            report.Append($"map {minimum} size {size}; ");
        }

        // Each shop and door must stand in the zone the route table gives it, or calls and walls disagree.
        private static void CheckZones(Scene scene, DeliveryRouteTable table, StringBuilder report)
        {
            var session = Find<DeliverySession>(scene);
            var zones = session.ZoneMap ?? throw new InvalidOperationException("The session has no zone map.");
            var data = new SerializedObject(session);
            var wrong = new List<string>();
            void Check(string field, int count, Func<int, string> zone)
            {
                var array = data.FindProperty(field);
                for (int i = 0; i < count; i++)
                {
                    var point = array.GetArrayElementAtIndex(i).objectReferenceValue as Transform;
                    string at = point == null ? null : zones.ZoneAt(point.position);
                    if (at != zone(i)) wrong.Add($"{field}[{i}] {(point == null ? "empty" : point.name)} in {at ?? "none"}, table {zone(i)}");
                }
            }
            Check("shopPoints", table.ShopCount, table.ShopZone);
            Check("doorPoints", table.DoorCount, table.DoorZone);
            string home = zones.ZoneAt(Root(scene, "Player").transform.position);
            if (wrong.Count > 0) throw new InvalidOperationException("Anchors outside their zone: " + string.Join("; ", wrong));
            report.Append($"all 44 anchors in their zones, home in {home}.");
        }

        private static T Find<T>(Scene scene) where T : Component
            => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).FirstOrDefault()
               ?? throw new InvalidOperationException($"No {typeof(T).Name} in {scene.path}.");

        private static GameObject Root(Scene scene, string name)
            => scene.GetRootGameObjects().FirstOrDefault(g => g.name == name) ?? throw new InvalidOperationException($"No root {name} in {scene.path}.");
    }
}
