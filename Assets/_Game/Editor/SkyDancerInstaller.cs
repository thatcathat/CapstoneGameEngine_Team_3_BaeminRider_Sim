using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Splines;
using Object = UnityEngine.Object;

namespace DeliveryRider.Editor
{
    // Sky dancers in front of pickup shops (user choice 2026-12-05). Builds the prefab from shapes, bakes each shop's
    // candidate spots into the open scene's candidate asset, registers the kind and its sound. Run it once in each
    // Myeongji scene: every scene has its own candidates. Safe to run again: old sky dancer candidates are replaced.
    public static class SkyDancerInstaller
    {
        private const string PrefabPath = "Assets/_Game/Prefabs/Hazards/SkyDancer.prefab";
        private const string AudioSettings = "Assets/_Game/Resources/GameAudioSettings.asset";
        // Search band around the pickup point (test values, 5 to 8 m since 2026-12-05); the reach rule below may raise
        // the inner edge.
        private const float NearestSpot = 5f, FarthestSpot = 8f, RingStep = 0.25f, AngleStep = 7.5f;
        // Nothing but the ground may be above a spot up to this height (buildings have hollow mesh colliders, so a spot
        // deep inside one touches no wall and only a look from above finds the roof).
        private const float SkyHeight = 15f;
        // Kept between the dancer's farthest reach and the pickup range, and the height a spot may differ by.
        private const float PickupMargin = 0.5f, HeightTolerance = 0.6f, KerbMargin = 0.3f, SpotSpacing = 1f;
        private const int SegmentCount = 5;

        [MenuItem("Delivery Rider/Apply Sky Dancer")]
        public static void ApplyMenu() => Debug.Log(Apply());

        public static string Apply()
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Use edit mode after compilation.");
            var scene = GameScenes.RequireActive();
            var planner = Object.FindFirstObjectByType<HazardPlanner>() ?? throw new InvalidOperationException("No hazard planner.");
            var data = new SerializedObject(planner);
            var settings = (HazardSpawnSettings)data.FindProperty("settings").objectReferenceValue;
            var candidates = (HazardCandidates)data.FindProperty("candidates").objectReferenceValue;
            var network = (RoadNetwork)data.FindProperty("ground").objectReferenceValue;
            var session = Object.FindFirstObjectByType<DeliverySession>();
            if (settings == null || candidates == null || network == null || session == null) throw new InvalidOperationException("Planner settings, candidates, roads and the delivery session are required.");
            var report = new StringBuilder($"[SkyDancer] {scene.name}: ");

            var prefab = BuildPrefab();
            // Sway and arms reach every way; folds never lean into the pickup circle (SkyDancerHazard.Place).
            float reach = prefab.GetComponent<SkyDancerHazard>().CalmReach;
            var places = candidates.Candidates.Where(c => c.type != SkyDancerHazard.Type).ToList();
            var baked = Bake(session, network, reach, report);
            places.AddRange(baked);
            candidates.Configure(candidates.Spots.ToArray(), places.ToArray());
            EditorUtility.SetDirty(candidates);

            var kinds = settings.Kinds.ToList();
            var kind = kinds.FirstOrDefault(k => k.type == SkyDancerHazard.Type);
            if (kind == null) { kind = new HazardSpawnSettings.Kind { type = SkyDancerHazard.Type, role = HazardRole.Object, unlockDay = 1 }; kinds.Add(kind); }
            kind.prefab = prefab;
            kind.role = HazardRole.Object;
            // Placed per shop, not by day counts (HazardPlanner.PlaceSkyDancers).
            kind.countPerDay = Array.Empty<int>();
            settings.Configure(kinds.ToArray());
            EditorUtility.SetDirty(settings);
            Audio(report);
            AssetDatabase.SaveAssets();
            return report.Append($"{baked.Count} candidates in {candidates.name}, reach {reach:0.00} m. Play Mode not started.").ToString();
        }

        // Each shop's spots: on the open ground near the pickup height (nothing overhead), off the carriageway, in plain
        // sight of the pickup point, clear of walls and props as far as sway and arms reach, and far enough from every
        // pickup point that those parts stay outside the pickup range plus a margin.
        private static List<HazardCandidate> Bake(DeliverySession session, RoadNetwork network, float reach, StringBuilder report)
        {
            var terrain = new HashSet<Collider>();
            var ground = new SerializedObject(network).FindProperty("ground");
            for (int i = 0; i < ground.arraySize; i++)
                if (ground.GetArrayElementAtIndex(i).objectReferenceValue is Collider collider) terrain.Add(collider);
            var roads = network.Roads.Where(r => r != null && r.Container != null).ToArray();
            var shops = session.ShopPoints;
            var table = session.RouteTable;
            float nearest = Mathf.Max(NearestSpot, session.PickupRange + PickupMargin + reach);
            if (nearest > FarthestSpot) report.Append($"(reach needs {nearest:0.0} m, beyond {FarthestSpot} m) ");
            float farthest = Mathf.Max(FarthestSpot, nearest);
            Physics.SyncTransforms();
            var result = new List<HazardCandidate>();
            var counts = new List<string>();
            for (int s = 0; s < shops.Count; s++)
            {
                var shop = shops[s];
                if (shop == null) { counts.Add($"#{s} missing"); continue; }
                var pickup = shop.position;
                var own = new List<HazardCandidate>();
                string reason = "";
                int onRoad = 0, blocked = 0, uneven = 0, nearOther = 0, roofed = 0, hidden = 0;
                for (float radius = nearest; radius <= farthest + 0.001f; radius += RingStep)
                    for (float angle = 0f; angle < 360f; angle += AngleStep)
                    {
                        float rad = angle * Mathf.Deg2Rad;
                        var feet = network.OnGround(pickup + new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad)) * radius, 0f);
                        if (Mathf.Abs(feet.y - pickup.y) > HeightTolerance) { uneven++; continue; }
                        if (roads.Any(r => Lateral(r, feet) < r.HalfWidth + KerbMargin)) { onRoad++; continue; }
                        if (shops.Any(other => other != null && other != shop && Flat(other.position - feet).magnitude < nearest)) { nearOther++; continue; }
                        if (!OpenSky(feet, terrain)) { roofed++; continue; }
                        if (!InSight(pickup, feet, terrain)) { hidden++; continue; }
                        if (!Clear(feet, reach, terrain)) { blocked++; continue; }
                        if (own.Any(c => Flat(c.position - feet).magnitude < SpotSpacing)) continue;
                        var facing = Flat(pickup - feet);
                        own.Add(new HazardCandidate
                        {
                            type = SkyDancerHazard.Type, spot = -1, position = feet,
                            rotation = facing.sqrMagnitude > 0.001f ? Quaternion.LookRotation(facing) : Quaternion.identity,
                        });
                    }
                if (own.Count == 0) reason = $" (none: road {onRoad}, under a roof {roofed}, out of sight {hidden}, walls/props {blocked}, slope {uneven}, other shop {nearOther})";
                string zone = table != null && table.IsValid && s < table.ShopCount ? table.ShopZone(s) : "?";
                counts.Add($"#{s} {zone} {own.Count}{reason}");
                result.AddRange(own);
            }
            report.Append("per shop [").Append(string.Join(", ", counts)).Append("]; ");
            return result;
        }

        // The first thing straight above the spot, looking down from SkyHeight, is the ground itself.
        private static bool OpenSky(Vector3 feet, HashSet<Collider> terrain)
        {
            if (!Physics.Raycast(feet + Vector3.up * SkyHeight, Vector3.down, out var hit, SkyHeight + 0.5f, ~0, QueryTriggerInteraction.Ignore)) return true;
            return terrain.Contains(hit.collider) || hit.point.y < feet.y + 0.3f;
        }

        // A clear line at chest height from the pickup point: the dancer stands on the shop's open side.
        private static bool InSight(Vector3 pickup, Vector3 feet, HashSet<Collider> terrain)
        {
            foreach (var hit in Physics.RaycastAll(pickup + Vector3.up * 1.2f, (feet - pickup).normalized, Vector3.Distance(pickup, feet), ~0, QueryTriggerInteraction.Ignore))
                if (!terrain.Contains(hit.collider) && hit.rigidbody == null) return false;
            return true;
        }

        // Nothing but the ground anywhere the body, arms and head may swing.
        private static bool Clear(Vector3 feet, float reach, HashSet<Collider> terrain)
        {
            foreach (var hit in Physics.OverlapCapsule(feet + Vector3.up * (0.4f + reach), feet + Vector3.up * 3.9f, reach, ~0, QueryTriggerInteraction.Ignore))
                if (!terrain.Contains(hit)) return false;
            foreach (var hit in Physics.OverlapBox(feet + Vector3.up * 0.5f, new Vector3(0.45f, 0.45f, 0.45f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                if (!terrain.Contains(hit)) return false;
            return true;
        }

        private static Vector3 Flat(Vector3 value) => new Vector3(value.x, 0f, value.z);

        private static float Lateral(RoadSurface road, Vector3 point)
        {
            var container = road.Container;
            var local = (float3)container.transform.InverseTransformPoint(point);
            float best = float.PositiveInfinity;
            foreach (var spline in container.Splines)
            {
                SplineUtility.GetNearestPoint(spline, local, out float3 near, out float _);
                var world = container.transform.TransformPoint(near);
                best = Mathf.Min(best, Vector2.Distance(new Vector2(world.x, world.z), new Vector2(point.x, point.z)));
            }
            return best;
        }

        // A blower box, five body segments chained so each bends on the one below, two arms of three segments each from
        // the third joint, a head with eyes and a mouth. A ball as wide as the tube sits on every joint, so bent joints
        // stay round and closed. No colliders: the hazard checks overlaps along its pose.
        private static GameObject BuildPrefab()
        {
            var root = new GameObject("SkyDancer");
            root.SetActive(false);
            try
            {
                var body = Material("SkyDancerBody", Color.white);
                var blower = Material("SkyDancerBlower", new Color(0.22f, 0.24f, 0.27f));
                var face = Material("SkyDancerFace", new Color(0.03f, 0.03f, 0.04f));
                Part(root.transform, "Blower", PrimitiveType.Cube, new Vector3(0f, 0.25f, 0f), new Vector3(0.7f, 0.5f, 0.7f), blower);
                // Must match SkyDancerHazard's shape values (segment 0.6, body 0.33 at the bottom, arm segment 2,
                // arm segments 0.5, arm radius 0.1, head 0.3).
                const float length = 0.6f, radius = 0.3f, armPiece = 0.5f, armRadius = 0.1f, headRadius = 0.3f;
                const int armSegment = 2, armPieces = 3;
                var segments = new Transform[SegmentCount];
                var tinted = new List<Renderer>();
                Transform parent = root.transform;
                for (int i = 0; i < SegmentCount; i++)
                {
                    var joint = new GameObject("Segment" + i).transform;
                    joint.SetParent(parent, false);
                    joint.localPosition = i == 0 ? new Vector3(0f, 0.5f, 0f) : new Vector3(0f, length, 0f);
                    segments[i] = joint;
                    // Slightly slimmer toward the top.
                    float r = radius * Mathf.Lerp(1.1f, 0.87f, i / (float)(SegmentCount - 1));
                    tinted.Add(Part(joint, "Tube", PrimitiveType.Cylinder, new Vector3(0f, length * 0.5f, 0f), new Vector3(r * 2f, length * 0.5f, r * 2f), body));
                    tinted.Add(Part(joint, "Joint", PrimitiveType.Sphere, Vector3.zero, Vector3.one * r * 2f, body));
                    parent = joint;
                }
                var top = segments[SegmentCount - 1];
                var head = Part(top, "Head", PrimitiveType.Sphere, new Vector3(0f, length + headRadius * 0.6f, 0f), Vector3.one * headRadius * 2f, body);
                tinted.Add(head);
                for (int side = -1; side <= 1; side += 2)
                    Part(head.transform, "Eye", PrimitiveType.Sphere, new Vector3(side * 0.18f, 0.1f, 0.44f), Vector3.one * 0.16f, face);
                Part(head.transform, "Mouth", PrimitiveType.Cube, new Vector3(0f, -0.17f, 0.45f), new Vector3(0.38f, 0.08f, 0.06f), face);
                // Arms hang from the third joint (about 1.7 m up), so their flapping sweeps through rider height. Each
                // piece bends on the one before it; the last ball is the hand.
                Transform[] Arm(string name, float side)
                {
                    var joints = new Transform[armPieces];
                    Transform at = segments[armSegment];
                    for (int j = 0; j < armPieces; j++)
                    {
                        var joint = new GameObject(name + j).transform;
                        joint.SetParent(at, false);
                        joint.localPosition = j == 0 ? new Vector3(side * radius, 0f, 0f) : new Vector3(0f, armPiece, 0f);
                        float r = armRadius * Mathf.Lerp(1f, 0.85f, j / (float)(armPieces - 1));
                        tinted.Add(Part(joint, "Tube", PrimitiveType.Cylinder, new Vector3(0f, armPiece * 0.5f, 0f), new Vector3(r * 2f, armPiece * 0.5f, r * 2f), body));
                        tinted.Add(Part(joint, "Joint", PrimitiveType.Sphere, Vector3.zero, Vector3.one * r * 2f, body));
                        joints[j] = joint;
                        at = joint;
                    }
                    tinted.Add(Part(at, "Hand", PrimitiveType.Sphere, new Vector3(0f, armPiece, 0f), Vector3.one * armRadius * 2.2f, body));
                    return joints;
                }
                var left = Arm("LeftArm", -1f);
                var right = Arm("RightArm", 1f);
                var hazard = root.AddComponent<SkyDancerHazard>();
                hazard.SetParts(segments, head.transform, left, right, tinted.ToArray());
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                if (prefab == null) throw new InvalidOperationException("Could not save " + PrefabPath);
                return prefab;
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static Renderer Part(Transform parent, string name, PrimitiveType shape, Vector3 position, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(shape);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        // CurvedLit like the other hazard shapes (BoxerCatInstaller); the body stays white and takes its colour per dancer.
        private static Material Material(string name, Color color)
        {
            string path = "Assets/_Game/Art/Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                var source = AssetDatabase.FindAssets("t:Material", new[] { "Assets/_Game/Art/Materials" })
                    .Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g)))
                    .FirstOrDefault(m => m != null && m.shader != null && m.shader.name.Contains("Curved"));
                material = source != null ? new Material(source) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.color = color;
            EditorUtility.SetDirty(material);
            return material;
        }

        // skydancer_hit borrows the soft bounce until a clip of its own exists. It borrowed the door hit until the door
        // hazard and its sound were removed on main (2026-12-05); an entry whose clip went missing is repointed.
        private const string BorrowedClip = "Assets/_Game/Sound/SoundEffect/bounce_soft.wav";

        private static void Audio(StringBuilder report)
        {
            var audio = AssetDatabase.LoadAssetAtPath<GameAudioSettings>(AudioSettings) ?? throw new InvalidOperationException("Missing " + AudioSettings);
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(BorrowedClip) ?? throw new InvalidOperationException("Missing " + BorrowedClip);
            var data = new SerializedObject(audio);
            var list = data.FindProperty("sfx");
            SerializedProperty Find(string id)
            {
                for (int i = 0; i < list.arraySize; i++)
                    if (list.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue == id) return list.GetArrayElementAtIndex(i);
                return null;
            }
            var entry = Find("skydancer_hit");
            if (entry != null && entry.FindPropertyRelative("clip").objectReferenceValue != null) { report.Append("skydancer_hit kept; "); return; }
            if (entry == null)
            {
                list.InsertArrayElementAtIndex(list.arraySize);
                entry = list.GetArrayElementAtIndex(list.arraySize - 1);
                entry.FindPropertyRelative("id").stringValue = "skydancer_hit";
                entry.FindPropertyRelative("volume").floatValue = 1f;
                entry.FindPropertyRelative("pitch").floatValue = 1f;
                entry.FindPropertyRelative("minDistance").floatValue = 2f;
                entry.FindPropertyRelative("maxDistance").floatValue = 35f;
                entry.FindPropertyRelative("minimumInterval").floatValue = 0.15f;
            }
            entry.FindPropertyRelative("clip").objectReferenceValue = clip;
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(audio);
            report.Append("skydancer_hit <- bounce_soft; ");
        }

        // Only the sound step, for when the clip it borrowed is gone (no scene, prefab or candidate changes).
        [MenuItem("Delivery Rider/Apply Sky Dancer Sound")]
        public static void ApplySoundMenu() => Debug.Log(ApplySound());

        public static string ApplySound()
        {
            var report = new StringBuilder("[SkyDancer] ");
            Audio(report);
            return report.ToString();
        }
    }
}
