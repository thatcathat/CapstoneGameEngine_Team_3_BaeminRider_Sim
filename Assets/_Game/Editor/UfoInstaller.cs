using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    public static class UfoInstaller
    {
        public const string PrefabPath = "Assets/_Game/Prefabs/Hazards/Ufo.prefab";
        private const string Art = "Assets/_Game/Art/Props/Ufo";
        [MenuItem("Delivery Rider/Apply UFO Hazard (Both Myeongji Scenes)")]
        public static void ApplyBoth()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            CreatePrefab(); RegisterAudio();
            foreach (var path in GameScenes.Paths.Skip(1))
            {
                var scene = SceneManager.GetSceneByPath(path);
                bool opened = !scene.IsValid() || !scene.isLoaded;
                if (opened) scene = EditorSceneManager.OpenPreviewScene(path);
                try { ApplyToScene(scene); }
                finally { if (opened) EditorSceneManager.ClosePreviewScene(scene); }
            }
        }
        public static void ApplyToScene(Scene scene)
        {
            var planner = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<HazardPlanner>(true)).Single();
            var data = new SerializedObject(planner);
            var settings = (HazardSpawnSettings)data.FindProperty("settings").objectReferenceValue;
            var candidates = (HazardCandidates)data.FindProperty("candidates").objectReferenceValue;
            var places = candidates.Candidates.ToList(); AppendCandidates(places);
            candidates.Configure(candidates.Spots.ToArray(), places.ToArray());
            EditorUtility.SetDirty(candidates); AssetDatabase.SaveAssetIfDirty(candidates);
            var kinds = settings.Kinds.ToList();
            var kind = kinds.FirstOrDefault(k => k.type == UfoHazard.Type);
            if (kind == null)
            {
                kind = new HazardSpawnSettings.Kind { type = UfoHazard.Type, role = HazardRole.Trigger, unlockDay = 3, poolSize = 3 };
                kinds.Add(kind);
            }
            kind.prefab = CreatePrefab();
            settings.Configure(kinds.ToArray()); EditorUtility.SetDirty(settings); AssetDatabase.SaveAssetIfDirty(settings);
        }
        public static void AppendCandidates(List<HazardCandidate> places)
        {
            places.RemoveAll(c => c.type == UfoHazard.Type);
            var occupied = new HashSet<Vector2Int>();
            foreach (var source in places.Where(c => c.type == "chicken").ToArray())
            {
                var cell = new Vector2Int(Mathf.FloorToInt(source.position.x / 12f), Mathf.FloorToInt(source.position.z / 12f));
                if (!occupied.Add(cell)) continue;
                var copy = source; copy.type = UfoHazard.Type; places.Add(copy);
            }
        }
        public static GameObject CreatePrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing != null)
            {
                var visual = existing.GetComponentInChildren<UfoVisual>(true);
                if (new SerializedObject(visual).FindProperty("pullAudio").objectReferenceValue == null)
                {
                    var contents = PrefabUtility.LoadPrefabContents(PrefabPath);
                    try { AddPullAudio(contents.GetComponentInChildren<UfoVisual>(true)); PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath); }
                    finally { PrefabUtility.UnloadPrefabContents(contents); }
                }
                return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            }
            if (!AssetDatabase.IsValidFolder(Art)) AssetDatabase.CreateFolder("Assets/_Game/Art/Props", "Ufo");
            var hull = Material("Hull", "DeliveryRider/Curved Lit", new Color(0.23f, 0.31f, 0.38f));
            var dome = Material("Dome", "DeliveryRider/Curved Lit", new Color(0.17f, 0.8f, 0.66f));
            var glow = Material("Glow", "DeliveryRider/UfoBeam", new Color(0.3f, 1.8f, 1.2f, 0.85f));
            var beamMat = Material("Beam", "DeliveryRider/UfoBeam", new Color(0.25f, 1f, 0.75f, 0.2f));
            var floorMat = Material("Footprint", "DeliveryRider/UfoBeam", new Color(0.25f, 1.5f, 0.9f, 0.65f));
            floorMat.SetFloat("_Mode", 1f); EditorUtility.SetDirty(floorMat); AssetDatabase.SaveAssetIfDirty(floorMat);
            var root = new GameObject("Ufo"); root.SetActive(false);
            try
            {
                var visuals = new GameObject("Visual"); visuals.transform.SetParent(root.transform, false);
                var saucer = new GameObject("Saucer"); saucer.transform.SetParent(visuals.transform, false);
                Primitive("Hull", PrimitiveType.Sphere, saucer.transform, Vector3.zero, new Vector3(6f, 0.85f, 6f), hull);
                Primitive("Dome", PrimitiveType.Sphere, saucer.transform, Vector3.up * 0.45f, new Vector3(2.7f, 1.6f, 2.7f), dome);
                Primitive("Emitter", PrimitiveType.Cylinder, saucer.transform, Vector3.down * 0.45f, new Vector3(1.1f, 0.1f, 1.1f), dome);
                var ring = new GameObject("RotatingLights"); ring.transform.SetParent(saucer.transform, false);
                for (int i = 0; i < 10; i++)
                {
                    float angle = i * Mathf.PI * 0.2f;
                    Primitive("Lamp" + i, PrimitiveType.Sphere, ring.transform, new Vector3(Mathf.Cos(angle) * 2.65f, 0.05f, Mathf.Sin(angle) * 2.65f), Vector3.one * 0.32f, glow);
                }
                var beam = MeshObject("Beam", visuals.transform, Cone(), beamMat);
                var footprint = MeshObject("Footprint", visuals.transform, Disc(), floorMat);
                var visual = visuals.AddComponent<UfoVisual>(); var visualData = new SerializedObject(visual);
                visualData.FindProperty("saucer").objectReferenceValue = saucer.transform;
                visualData.FindProperty("ring").objectReferenceValue = ring.transform;
                visualData.FindProperty("beam").objectReferenceValue = beam.transform;
                visualData.FindProperty("footprint").objectReferenceValue = footprint.transform;
                visualData.FindProperty("beamRenderer").objectReferenceValue = beam.GetComponent<Renderer>();
                visualData.FindProperty("footprintRenderer").objectReferenceValue = footprint.GetComponent<Renderer>();
                visualData.ApplyModifiedPropertiesWithoutUndo();
                AddPullAudio(visual);
                var hazard = root.AddComponent<UfoHazard>(); var hazardData = new SerializedObject(hazard);
                hazardData.FindProperty("visual").objectReferenceValue = visual; hazardData.ApplyModifiedPropertiesWithoutUndo();
                root.SetActive(true);
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        private static void AddPullAudio(UfoVisual visual)
        {
            var child = visual.transform.Find("PullAudio");
            if (child == null) { child = new GameObject("PullAudio").transform; child.SetParent(visual.transform, false); }
            var audio = child.GetComponent<AudioSource>();
            if (audio == null) audio = child.gameObject.AddComponent<AudioSource>();
            audio.clip = Tone("ufo_pull", 220f, 220f);
            audio.playOnAwake = false; audio.loop = true; audio.volume = 0f;
            audio.spatialBlend = 1f; audio.dopplerLevel = 0f; audio.minDistance = 3f; audio.maxDistance = 28f;
            audio.rolloffMode = AudioRolloffMode.Linear;
            var data = new SerializedObject(visual); data.FindProperty("pullAudio").objectReferenceValue = audio;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
        private static Material Material(string name, string shader, Color colour)
        {
            string path = Art + "/" + name + ".mat";
            var value = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (value != null) return value;
            var found = Shader.Find(shader);
            if (found == null) throw new InvalidOperationException("Missing shader: " + shader);
            value = new Material(found) { name = "Ufo" + name };
            if (value.HasProperty("_BaseColor")) value.SetColor("_BaseColor", colour);
            if (value.HasProperty("_Tint")) value.SetColor("_Tint", colour);
            AssetDatabase.CreateAsset(value, path);
            return value;
        }
        private static void Primitive(string name, PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            var obj = GameObject.CreatePrimitive(type); obj.name = name; obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position; obj.transform.localScale = scale;
            UnityEngine.Object.DestroyImmediate(obj.GetComponent<Collider>());
            var renderer = obj.GetComponent<Renderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
        }
        private static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material material)
        {
            string path = Art + "/" + name + ".asset";
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved == null) { saved = mesh; AssetDatabase.CreateAsset(saved, path); }
            else UnityEngine.Object.DestroyImmediate(mesh);
            var obj = new GameObject(name); obj.transform.SetParent(parent, false);
            obj.AddComponent<MeshFilter>().sharedMesh = saved;
            var renderer = obj.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return obj;
        }
        private static Mesh Cone()
        {
            const int sides = 40, rows = 12;
            var points = new Vector3[(sides + 1) * (rows + 1)]; var uv = new Vector2[points.Length];
            var triangles = new int[sides * rows * 6]; int at = 0;
            for (int row = 0; row <= rows; row++) for (int side = 0; side <= sides; side++)
            {
                float y = row / (float)rows, a = side / (float)sides * Mathf.PI * 2f, r = Mathf.Lerp(1f, 0.15f, y);
                int i = row * (sides + 1) + side; points[i] = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); uv[i] = new Vector2(side / (float)sides, y);
                if (row == rows || side == sides) continue;
                triangles[at++] = i; triangles[at++] = i + sides + 1; triangles[at++] = i + 1;
                triangles[at++] = i + 1; triangles[at++] = i + sides + 1; triangles[at++] = i + sides + 2;
            }
            var mesh = new Mesh { name = "UfoBeam", vertices = points, uv = uv, triangles = triangles };
            mesh.RecalculateBounds(); return mesh;
        }
        private static Mesh Disc()
        {
            var mesh = new Mesh { name = "UfoFootprint", vertices = new[] { new Vector3(-1,0,-1), new Vector3(1,0,-1), new Vector3(-1,0,1), new Vector3(1,0,1) },
                uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one }, triangles = new[] { 0,2,1,1,2,3 } };
            mesh.RecalculateBounds(); return mesh;
        }
        private static void RegisterAudio()
        {
            var settings = Resources.Load<GameAudioSettings>(AudioManager.SettingsResource);
            if (settings == null) throw new InvalidOperationException("Audio settings missing.");
            var data = new SerializedObject(settings); var sounds = data.FindProperty("sfx");
            foreach (var item in new[]
            {
                (id: "ufo_arrive", low: 650f, high: 180f, volume: .65f, min: 5f, max: 45f, interval: .2f),
                (id: "ufo_capture", low: 180f, high: 850f, volume: .65f, min: 5f, max: 45f, interval: .2f),
                (id: "ufo_release", low: 900f, high: 120f, volume: .65f, min: 5f, max: 45f, interval: .2f),
                (id: "ufo_pull", low: 220f, high: 220f, volume: .35f, min: 3f, max: 28f, interval: 0f)
            })
            {
                bool exists = false;
                for (int i = 0; i < sounds.arraySize; i++) if (sounds.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue == item.id) exists = true;
                if (exists) continue;
                var clip = Tone(item.id, item.low, item.high);
                var entry = sounds.GetArrayElementAtIndex(sounds.arraySize++);
                entry.FindPropertyRelative("id").stringValue = item.id; entry.FindPropertyRelative("clip").objectReferenceValue = clip;
                entry.FindPropertyRelative("volume").floatValue = item.volume; entry.FindPropertyRelative("pitch").floatValue = 1f;
                entry.FindPropertyRelative("minDistance").floatValue = item.min; entry.FindPropertyRelative("maxDistance").floatValue = item.max;
                entry.FindPropertyRelative("minimumInterval").floatValue = item.interval;
                entry.FindPropertyRelative("persistAcrossScenes").boolValue = false;
            }
            data.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssetIfDirty(settings);
        }
        private static AudioClip Tone(string id, float low, float high)
        {
            string path = "Assets/_Game/Sound/SoundEffect/" + id + ".wav";
            if (!File.Exists(path))
            {
                const int rate = 22050, count = 15435;
                using var file = new BinaryWriter(File.Create(path));
                file.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); file.Write(36 + count * 2);
                file.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); file.Write(16); file.Write((short)1); file.Write((short)1);
                file.Write(rate); file.Write(rate * 2); file.Write((short)2); file.Write((short)16);
                file.Write(System.Text.Encoding.ASCII.GetBytes("data")); file.Write(count * 2);
                double phase = 0;
                for (int i = 0; i < count; i++)
                {
                    float t = i / (float)(count - 1); phase += 2 * Math.PI * Mathf.Lerp(low, high, t) / rate;
                    double envelope = Math.Pow(Math.Sin(Math.PI * t), 2);
                    double wave = Math.Sin(phase + Math.Sin(phase * 0.25) * 1.4) * (0.75 + 0.25 * Math.Sin(i * 0.004));
                    file.Write((short)(wave * envelope * 10000));
                }
            }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }
    }
}
