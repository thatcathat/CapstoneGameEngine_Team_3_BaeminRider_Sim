using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    // Edit-mode checks for the zone unlock in both Myeongji scenes: the wall layer and masks, a rider-like and a
    // walker-like probe pushed at a real wall, and day by day the calls, hazard counts, open lanes and the
    // closed-zone return point that the runtime code would produce. Throws on a failure; otherwise returns a report.
    public static class ZoneUnlockChecks
    {
        private static readonly string[] Scenes = { GameScenes.Paths[1], GameScenes.Paths[2] };

        [MenuItem("Delivery Rider/Checks/Zone Unlock")]
        public static void RunMenu() => Debug.Log(Run());

        public static string Run()
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Use edit mode after compilation.");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new InvalidOperationException("Cancelled.");
            string previous = SceneManager.GetActiveScene().path;
            var report = new StringBuilder();
            var failures = new List<string>();
            foreach (string path in Scenes) CheckScene(EditorSceneManager.OpenScene(path, OpenSceneMode.Single), report, failures);
            if (!string.IsNullOrEmpty(previous) && previous != SceneManager.GetActiveScene().path) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
            if (failures.Count > 0) throw new InvalidOperationException("[ZoneUnlock] check failed: " + string.Join("; ", failures) + "\n" + report);
            return report.ToString();
        }

        private static void CheckScene(Scene scene, StringBuilder report, List<string> failures)
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(scene.path);
            void Fail(string message) => failures.Add(name + ": " + message);
            report.AppendLine("== " + name);
            T Find<T>() where T : Component => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).FirstOrDefault();
            var session = Find<DeliverySession>();
            var rider = Find<RiderMotor>();
            var traffic = Find<TrafficNetwork>();
            var planner = Find<HazardPlanner>();
            var recovery = Find<RiderSafeRecovery>();
            var ground = (RoadNetwork)new SerializedObject(planner).FindProperty("ground").objectReferenceValue;
            var zones = session.ZoneMap;
            if (zones == null) { Fail("session has no zone map"); return; }
            var economy = (DeliveryEconomySettings)new SerializedObject(session).FindProperty("economy").objectReferenceValue;

            // Layer and masks.
            int layer = LayerMask.NameToLayer(HazardPhysics.BarrierLayerName);
            if (layer < 0) { Fail("barrier layer missing"); return; }
            int bit = 1 << layer;
            for (int i = 0; i < 32; i++) if (!Physics.GetIgnoreLayerCollision(layer, i)) Fail("barrier layer collides with layer " + i);
            if ((rider.GetComponent<CapsuleCollider>().includeLayers.value & bit) == 0) Fail("rider capsule ignores the barrier layer");
            if ((HazardPhysics.Everything & bit) != 0) Fail("hazard queries see the barrier layer");
            if ((PrefabMask("Assets/_Game/Prefabs/Traffic/Pedestrian.prefab", typeof(TrafficPedestrian), "obstacleMask") & bit) != 0) Fail("walkers see the barrier");
            if ((PrefabMask("Assets/_Game/Prefabs/Hazards/RollingTire.prefab", typeof(RollingTireHazard), "collisionMask") & bit) != 0) Fail("tires see the barrier");
            var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "ZoneBarriers");
            if (root == null) { Fail("no ZoneBarriers root"); return; }
            var walls = root.GetComponentsInChildren<BoxCollider>(true);
            int barricades = root.GetComponentsInChildren<Transform>(true).Count(t => t.name.StartsWith("Barricade_"));
            if (walls.Any(w => w.gameObject.layer != layer)) Fail("a wall is on another layer");
            if (root.GetComponentsInChildren<Collider>(true).Length != walls.Length) Fail("a barricade has a collider");
            report.AppendLine($"walls {walls.Length} ({walls.Sum(w => w.size.z):F0} m), barricades {barricades}, groups {root.GetComponentsInChildren<ZoneBarrier>(true).Length}");

            // Probes on the main road at the A|B wall (x = 31).
            var mode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            float riderX = Push(bit, true), walkerX = Push(bit, false);
            Physics.simulationMode = mode;
            if (riderX > 30.8f) Fail($"rider-like probe passed the wall (x={riderX:F2})");
            if (walkerX < 32f) Fail($"walker-like probe stopped (x={walkerX:F2})");
            report.AppendLine($"probes: rider-like stops at x={riderX:F2}, walker-like reaches x={walkerX:F2}");

            // Day by day.
            var openField = typeof(DeliverySession).GetField("openZones", BindingFlags.Instance | BindingFlags.NonPublic);
            var refreshLanes = typeof(TrafficNetwork).GetMethod("RefreshOpenPaths", BindingFlags.Instance | BindingFlags.NonPublic);
            var table = session.RouteTable;
            var settings = (HazardSpawnSettings)new SerializedObject(planner).FindProperty("settings").objectReferenceValue;
            var candidates = (HazardCandidates)new SerializedObject(planner).FindProperty("candidates").objectReferenceValue;
            int allVehicles = new SerializedObject(traffic).FindProperty("vehicleCount").intValue;
            float allLanes = 0f;
            for (int i = 0; i < traffic.PathCount; i++) allLanes += traffic.Path(i).length;
            var probeClosed = new Vector3(0f, 0.5f, 0f); // zone A
            for (int day = 1; day <= 4; day++)
            {
                var open = economy.ZonesForDay(day);
                openField.SetValue(session, open);
                float minimum = economy.MinimumDistanceForOpenCount(open.Count);
                // Calls: from every open shop, toward the zones the candidate rule picks.
                int worstFar = int.MaxValue, rewardMin = int.MaxValue, rewardMax = 0;
                string worst = "";
                for (int shop = 0; shop < table.ShopCount; shop++)
                {
                    string shopZone = table.ShopZone(shop);
                    if (!open.Contains(shopZone)) continue;
                    foreach (string zone in DeliveryZoneRules.CandidateZones(open, shopZone, null, 2, n => 0))
                    {
                        var doors = Enumerable.Range(0, table.DoorCount).Where(d => table.DoorZone(d) == zone).ToList();
                        int far = doors.Count(d => table.ShopToDoor(shop, d) >= minimum);
                        if (far < worstFar) { worstFar = far; worst = $"{table.ShopName(shop)}({shopZone})->{zone}"; }
                        foreach (int d in doors.Where(d => table.ShopToDoor(shop, d) >= minimum || far == 0))
                        {
                            int reward = economy.Reward(table.ShopToDoor(shop, d));
                            rewardMin = Mathf.Min(rewardMin, reward);
                            rewardMax = Mathf.Max(rewardMax, reward);
                        }
                    }
                }
                if (worstFar == 0) report.AppendLine($"  note: day {day} {worst} has no door {minimum} m away; the two farthest are offered");
                // Hazards.
                var filter = new HazardZoneFilter(zones, session.IsZoneOpen);
                float share = filter.OpenRoadShare(ground.Roads);
                var hazards = new List<string>();
                foreach (var kind in settings.Kinds)
                {
                    if (kind.prefab == null || kind.unlockDay > day) continue;
                    int want = HazardZoneFilter.ScaleCount(kind.Count(day), share);
                    int spots = candidates.Candidates.Count(c => c.type == kind.type && filter.PointOpen(c.position)
                        && (c.type != "theft" || PigeonSnatchHazard.OpenEscapePoints(c, filter, PigeonSnatchHazard.MinimumEscapePoints) >= PigeonSnatchHazard.MinimumEscapePoints));
                    hazards.Add($"{kind.type} {want}/{kind.Count(day)}" + (spots < want ? $"(spots {spots}!)" : ""));
                    if (spots < want) Fail($"day {day} {kind.type}: {spots} open spots for {want}");
                }
                // Lanes.
                if (traffic.Session != session) Fail("traffic is not wired to the session");
                refreshLanes.Invoke(traffic, null);
                float openLength = 0f;
                int openLanes = 0;
                for (int i = 0; i < traffic.PathCount; i++)
                    if (traffic.IsPathOpen(i)) { openLanes++; openLength += traffic.Path(i).length; }
                int cars = Mathf.RoundToInt(allVehicles * openLength / allLanes);
                for (int i = 0; i < traffic.PathCount; i++)
                    if (traffic.IsPathOpen(i) && traffic.Path(i).next.Length > 0 && !traffic.Path(i).next.Any(traffic.IsPathOpen))
                        Fail($"day {day}: open lane {i} has no open exit");
                // Closed-zone return from the middle of zone A.
                string back = "-";
                if (!open.Contains("A"))
                {
                    if (!recovery.TryFindOpenRoad(probeClosed, filter, out var to)) Fail($"day {day}: no open road found from zone A");
                    else
                    {
                        back = $"({to.x:F0},{to.z:F0}) zone {zones.ZoneAt(to)}, {Vector3.Distance(probeClosed, to):F0} m";
                        if (!session.IsZoneOpen(zones.ZoneAt(to))) Fail($"day {day}: return point in closed zone {zones.ZoneAt(to)}");
                    }
                }
                report.AppendLine($"day {day} open {string.Join("", open)}: min {minimum} m, fewest far doors {worstFar} ({worst}), reward {rewardMin}~{rewardMax}; " +
                    $"road share {share:P0}; {string.Join(", ", hazards)}; lanes {openLanes}/{traffic.PathCount}, cars {cars}/{allVehicles}; return from A {back}");
            }
            openField.SetValue(session, Array.Empty<string>());
            report.AppendLine($"reward check: 120 m {economy.Reward(120f)}, 220 m {economy.Reward(220f)}, 300 m {economy.Reward(300f)}");
        }

        private static int PrefabMask(string path, Type component, string field)
            => new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent(component)).FindProperty(field).intValue;

        private static float Push(int barrierBit, bool likeRider)
        {
            var capsule = new GameObject("BarrierProbe");
            capsule.transform.position = new Vector3(27f, 1.4f, 0f);
            var collider = capsule.AddComponent<CapsuleCollider>();
            collider.radius = 0.4f;
            collider.height = 1.8f;
            if (likeRider) collider.includeLayers = barrierBit;
            var body = capsule.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.constraints = RigidbodyConstraints.FreezeRotation;
            body.linearVelocity = new Vector3(8f, 0f, 0f);
            Physics.SyncTransforms();
            for (int i = 0; i < 100; i++) Physics.Simulate(0.02f);
            float x = body.position.x;
            UnityEngine.Object.DestroyImmediate(capsule);
            return x;
        }
    }
}
