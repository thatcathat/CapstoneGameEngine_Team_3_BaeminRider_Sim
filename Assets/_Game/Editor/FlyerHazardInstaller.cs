using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEngine.Splines;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeliveryRider.Editor
{
    public static class FlyerHazardInstaller
    {
        private const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private const string PrefabPath = "Assets/_Game/Prefabs/Hazards/Flyer.prefab";
        private const string SettingsPath = "Assets/_Game/Settings/MyeongjiHazardSpawnSettingsExpanded.asset";
        private const string PaperMaterialPath = "Assets/_Game/Art/UI/FlyerWorldPaper.mat";
        private const string SpritePath = "Assets/_Game/Art/UI/FlyerPrototype.png";
        private const float PaperPixelsPerUnit = 1760f; // The 1024 x 1440 picture is a .58 x .82 m sheet.
        private const string AudioPath = "Assets/_Game/Resources/GameAudioSettings.asset";
        private const string HazardName = "FlyerHazard_C_Alley";
        private const string OverlayName = "FlyerOcclusion";
        private const string StandMaterialPath = "Assets/_Game/Art/Props/RecoveryPhone/PhoneBezel.mat";

        [MenuItem("Tools/Delivery Rider/Apply Expanded Flyer Hazard")]
        public static void Install() => Debug.Log(Apply());

        public static string Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode required.");
            var importer = AssetImporter.GetAtPath(SpritePath) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Flyer art is missing.");
            if (importer.textureType != TextureImporterType.Sprite || importer.spritePixelsPerUnit != PaperPixelsPerUnit)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = PaperPixelsPerUnit;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(SpritePath);
            if (sprite == null) throw new InvalidOperationException("Could not import flyer sprite.");
            var standMaterial = AssetDatabase.LoadAssetAtPath<Material>(StandMaterialPath);
            if (standMaterial == null) throw new InvalidOperationException("Flyer stand material is missing.");

            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                if (scene.isDirty) throw new InvalidOperationException("Save the expanded Myeongji scene before installing the flyer.");
                var roots = scene.GetRootGameObjects();
                var session = roots.SelectMany(x => x.GetComponentsInChildren<DeliverySession>(true)).Single();
                var hud = roots.Single(x => x.name == "UI").GetComponent<Canvas>();
                if (hud == null || hud.renderMode != RenderMode.ScreenSpaceCamera)
                    throw new InvalidOperationException("Expected the expanded map HUD canvas.");
                var planner = roots.SelectMany(x => x.GetComponentsInChildren<HazardPlanner>(true)).Single();
                var plannerData = new SerializedObject(planner);
                var network = (RoadNetwork)plannerData.FindProperty("ground").objectReferenceValue;
                var candidates = (HazardCandidates)plannerData.FindProperty("candidates").objectReferenceValue;
                var baseSettings = (HazardSpawnSettings)plannerData.FindProperty("settings").objectReferenceValue;
                if (network == null || candidates == null || baseSettings == null)
                    throw new InvalidOperationException("The expanded hazard planner is not wired.");
                var baked = BakeFlyerCandidates(session, network, candidates);
                if (baked.Count == 0) throw new InvalidOperationException("No safe flyer sites found; the scene was not replaced.");

                LinkAudio();
                var paperMaterial = GetOrCreatePaperMaterial();
                var prefab = BuildPrefab(scene, sprite, standMaterial, paperMaterial);
                var settings = RegisterFlyer(baseSettings, prefab);
                plannerData.FindProperty("settings").objectReferenceValue = settings;
                plannerData.ApplyModifiedPropertiesWithoutUndo();
                foreach (var dev in roots.SelectMany(x => x.GetComponentsInChildren<DevTools>(true)))
                {
                    var data = new SerializedObject(dev);
                    data.FindProperty("hazardSettings").objectReferenceValue = settings;
                    data.ApplyModifiedPropertiesWithoutUndo();
                }

                ReplaceCandidates(candidates, baked);
                var pilot = roots.SingleOrDefault(x => x.name == HazardName && x.GetComponent<FlyerHazard>() != null);
                if (pilot != null) UnityEngine.Object.DestroyImmediate(pilot);

                var overlay = hud.transform.Find(OverlayName) as RectTransform;
                if (overlay == null)
                {
                    overlay = new GameObject(OverlayName, typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
                    overlay.SetParent(hud.transform, false);
                }
                overlay.SetAsFirstSibling(); // Below the watch, order HUD and menu controls.
                overlay.anchorMin = Vector2.zero; overlay.anchorMax = Vector2.one;
                overlay.offsetMin = overlay.offsetMax = Vector2.zero;
                var group = overlay.GetComponent<CanvasGroup>();
                group.alpha = 0f; group.interactable = group.blocksRaycasts = false;
                var pic = overlay.Find("Paper")?.GetComponent<Image>();
                if (pic == null)
                {
                    pic = new GameObject("Paper", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                    pic.transform.SetParent(overlay, false);
                }
                pic.sprite = sprite; pic.preserveAspect = true; pic.raycastTarget = false;
                pic.rectTransform.anchorMin = pic.rectTransform.anchorMax = Vector2.one * .5f;
                var ui = overlay.GetComponent<FlyerOverlay>();
                if (ui == null) ui = overlay.gameObject.AddComponent<FlyerOverlay>();
                var overlayData = new SerializedObject(ui);
                overlayData.FindProperty("session").objectReferenceValue = session;
                overlayData.FindProperty("paper").objectReferenceValue = pic;
                overlayData.ApplyModifiedPropertiesWithoutUndo();

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save flyer wiring.");
                return $"Flyer: {baked.Count} candidates ({string.Join(", ", baked.GroupBy(c => session.ZoneMap.ZoneAt(c.position)).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}"))}); pool {settings.Kinds.Single(k => k.type == FlyerHazard.Type).poolSize}; HUD index {overlay.GetSiblingIndex()}.";
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        public static int RefreshCandidates(Scene scene)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) return 0;
            var roots = scene.GetRootGameObjects();
            var session = roots.SelectMany(x => x.GetComponentsInChildren<DeliverySession>(true)).Single();
            var planner = roots.SelectMany(x => x.GetComponentsInChildren<HazardPlanner>(true)).Single();
            var data = new SerializedObject(planner);
            var network = (RoadNetwork)data.FindProperty("ground").objectReferenceValue;
            var candidates = (HazardCandidates)data.FindProperty("candidates").objectReferenceValue;
            var baked = BakeFlyerCandidates(session, network, candidates);
            ReplaceCandidates(candidates, baked);
            return baked.Count;
        }

        private static List<HazardCandidate> BakeFlyerCandidates(DeliverySession session, RoadNetwork network, HazardCandidates candidates)
        {
            const float approach = 7.4f;
            const float keepOut = 10f;
            const float sampleGap = 6f;
            var roads = network.Roads.Where(r => r != null).ToArray();
            foreach (var road in roads) road.UpdateFootprint();
            var keepClear = session.ShopPoints.Concat(session.DoorPoints).Append(session.Player)
                .Where(t => t != null).Select(t => t.position).ToArray();
            var result = new List<HazardCandidate>();
            Physics.SyncTransforms();
            for (int i = 0; i < candidates.Spots.Count; i++)
            {
                var spot = candidates.Spots[i];
                if (spot.routes == null || spot.routes.Length == 0) continue;
                var position = network.OnGround(spot.position, .075f);
                string zone = session.ZoneMap.ZoneAt(position);
                if (string.IsNullOrEmpty(zone) || keepClear.Any(p => FlatDistanceSq(p, position) < keepOut * keepOut)
                    || result.Any(p => FlatDistanceSq(p.position, position) < sampleGap * sampleGap)) continue;

                RoadSurface best = null;
                float bestDistance = .65f;
                foreach (var road in roads)
                {
                    if (!road.FootprintContains(position, 0f)) continue;
                    float distance = road.DistanceToCentre(position);
                    if (distance >= bestDistance) continue;
                    best = road;
                    bestDistance = distance;
                }
                if (best == null || best.HalfWidth < 1.49f || best.HalfWidth > 3.01f) continue;
                var container = best.Container;
                SplineUtility.GetNearestPoint(container.Spline, (float3)container.transform.InverseTransformPoint(position),
                    out _, out float t, 4, 2);
                var forward = Vector3.ProjectOnPlane((Vector3)container.EvaluateTangent(t), Vector3.up).normalized;
                if (forward.sqrMagnitude < .5f) continue;
                var near = position - forward * approach;
                var far = position + forward * approach;
                if (best.DistanceToCentre(near) > 1f || best.DistanceToCentre(far) > 1f
                    || session.ZoneMap.ZoneAt(near) != zone || session.ZoneMap.ZoneAt(far) != zone) continue;
                if (HasJunction(roads, best, position) || HasJunction(roads, best, position + forward * 4f)
                    || HasJunction(roads, best, position - forward * 4f)) continue;

                var rotation = Quaternion.LookRotation(forward);
                var sign = position + rotation * new Vector3(-best.HalfWidth + .22f, .73f, -.85f);
                if (Physics.Linecast(network.OnGround(near, 1.75f), sign, ~0, QueryTriggerInteraction.Ignore)
                    || Physics.Linecast(network.OnGround(far, 1.75f), sign, ~0, QueryTriggerInteraction.Ignore)) continue;
                var launch = position + rotation * new Vector3(-best.HalfWidth + .38f, 1.33f, -.85f);
                var crossing = position + Vector3.up * 1.12f;
                if (Enumerable.Range(0, 5).Any(step => Physics.CheckSphere(Vector3.Lerp(launch, crossing, step * .25f),
                        .31f, ~0, QueryTriggerInteraction.Ignore))) continue;

                result.Add(new HazardCandidate
                {
                    type = FlyerHazard.Type, spot = i, position = position, rotation = rotation,
                    halfWidth = best.HalfWidth, side = -1, alley = best.Kind == RoadKind.Alley
                });
            }
            return result;
        }

        private static bool HasJunction(RoadSurface[] roads, RoadSurface self, Vector3 point)
            => roads.Any(road => road != self && road.FootprintContains(point, 0f)
                && road.DistanceToCentre(point) < road.HalfWidth + .15f);

        private static float FlatDistanceSq(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x, z = a.z - b.z;
            return x * x + z * z;
        }

        private static void ReplaceCandidates(HazardCandidates asset, IEnumerable<HazardCandidate> baked)
        {
            asset.Configure(asset.Spots.ToArray(), asset.Candidates.Where(c => c.type != FlyerHazard.Type).Concat(baked).ToArray());
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }

        private static GameObject BuildPrefab(Scene scene, Sprite sprite, Material standMaterial, Material paperMaterial)
        {
            var root = new GameObject("Flyer");
            SceneManager.MoveGameObjectToScene(root, scene);
            try
            {
                var hazard = root.AddComponent<FlyerHazard>();
                var child = GetOrCreateChild(root.transform, "Flyer");
                child.localPosition = new Vector3(-1.12f, 1.48f, -.85f);
                var sheet = child.gameObject.AddComponent<SpriteRenderer>();
                sheet.sprite = sprite;
                sheet.sharedMaterial = paperMaterial;
                sheet.enabled = false;
                PlaceStand(root.transform, 1.5f, sprite, standMaterial, paperMaterial);
                var data = new SerializedObject(hazard);
                data.FindProperty("sheet").objectReferenceValue = sheet;
                data.FindProperty("stand").objectReferenceValue = root.transform.Find("FlyerStand");
                data.FindProperty("halfWidth").floatValue = 1.5f;
                data.FindProperty("triggerHalfLength").floatValue = 7.4f;
                data.ApplyModifiedPropertiesWithoutUndo();
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath)
                    ?? throw new InvalidOperationException("Could not save flyer prefab.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static HazardSpawnSettings RegisterFlyer(HazardSpawnSettings source, GameObject prefab)
        {
            var asset = AssetDatabase.LoadAssetAtPath<HazardSpawnSettings>(SettingsPath);
            if (asset == null)
            {
                asset = UnityEngine.Object.Instantiate(source);
                asset.name = "MyeongjiHazardSpawnSettingsExpanded";
                AssetDatabase.CreateAsset(asset, SettingsPath);
            }

            var kinds = asset.Kinds.ToList();
            var kind = kinds.SingleOrDefault(k => k.type == FlyerHazard.Type);
            if (kind == null)
            {
                kind = new HazardSpawnSettings.Kind
                {
                    type = FlyerHazard.Type, role = HazardRole.Trigger, unlockDay = 1, poolSize = 10
                };
                kinds.Add(kind);
            }
            kind.prefab = prefab;
            asset.Configure(kinds.ToArray());
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            return asset;
        }

        private static void PlaceStand(Transform hazard, float halfWidth, Sprite sprite, Material frame, Material paperMaterial)
        {
            var stand = GetOrCreateChild(hazard, "FlyerStand");
            stand.localPosition = new Vector3(-halfWidth + .22f, 0f, -.85f);
            // One printed face per approach; the scenery never blocks the rider or the flyer.
            for (int sign = -1; sign <= 1; sign += 2)
            {
                string name = sign > 0 ? "NorthPanel" : "SouthPanel";
                var panel = stand.Find(name);
                if (panel == null)
                {
                    var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    cube.name = name;
                    panel = cube.transform;
                    panel.SetParent(stand, false);
                    UnityEngine.Object.DestroyImmediate(cube.GetComponent<BoxCollider>());
                }
                panel.localPosition = new Vector3(0f, .73f, sign * .22f);
                panel.localRotation = Quaternion.Euler(-17f, sign > 0 ? 0f : 180f, 0f);
                panel.GetComponent<MeshRenderer>().sharedMaterial = frame;
                panel.localScale = new Vector3(1.02f, 1.36f, .055f);
                var paper = GetOrCreateChild(panel, "PrintedFlyer");
                paper.localPosition = new Vector3(0f, 0f, .56f);
                paper.localRotation = Quaternion.identity;
                paper.localScale = new Vector3(1.55f / 1.02f, 1.55f / 1.36f, 1f);
                var print = paper.GetComponent<SpriteRenderer>();
                if (print == null) print = paper.gameObject.AddComponent<SpriteRenderer>();
                print.sprite = sprite;
                print.sharedMaterial = paperMaterial;
            }
        }

        private static Transform GetOrCreateChild(Transform parent, string name)
        {
            var child = parent.Find(name);
            if (child != null) return child;
            child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        private static Material GetOrCreatePaperMaterial()
        {
            var shader = Shader.Find("DeliveryRider/Curved Sprite");
            if (shader == null) throw new InvalidOperationException("Curved Sprite shader is missing.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(PaperMaterialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, PaperMaterialPath);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
            }
            return material;
        }

        private static void LinkAudio()
        {
            var settings = AssetDatabase.LoadAssetAtPath<GameAudioSettings>(AudioPath);
            if (settings == null) throw new InvalidOperationException("Audio settings missing.");
            var data = new SerializedObject(settings);
            var entries = data.FindProperty("sfx");
            foreach (var (id, volume) in new[] { ("flyer_rustle", .70f), ("flyer_slap", .80f) })
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/_Game/Sound/SoundEffect/{id}.wav");
                if (clip == null) throw new InvalidOperationException($"Missing {id}.");
                if (Enumerable.Range(0, entries.arraySize).Any(i => entries.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue == id)) continue;
                var entry = entries.GetArrayElementAtIndex(entries.arraySize++);
                entry.FindPropertyRelative("id").stringValue = id;
                entry.FindPropertyRelative("clip").objectReferenceValue = clip;
                entry.FindPropertyRelative("volume").floatValue = volume;
                entry.FindPropertyRelative("pitch").floatValue = 1f;
                entry.FindPropertyRelative("minDistance").floatValue = 3f;
                entry.FindPropertyRelative("maxDistance").floatValue = 20f;
                entry.FindPropertyRelative("minimumInterval").floatValue = .15f;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(settings);
        }
    }
}
