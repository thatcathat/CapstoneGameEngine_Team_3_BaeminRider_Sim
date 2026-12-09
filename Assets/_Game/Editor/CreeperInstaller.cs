using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    public static class CreeperInstaller
    {
        public const string PrefabPath = "Assets/_Game/Prefabs/Hazards/Creeper.prefab";
        private const string Source = "Assets/_Game/Art/Modeling/Character/Creeper";
        private const string AnimationFolder = "Assets/_Game/Art/Modeling/Animations/Animals/Creeper";
        private static readonly string[] Legs = { "FrontLeft", "BackRight", "FrontRight", "BackLeft" };
        [MenuItem("Delivery Rider/Apply Creeper Hazard (Both Myeongji Scenes)")]
        public static void ApplyBoth()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            var prefab = CreatePrefab(); RegisterAudio();
            foreach (var path in GameScenes.Paths.Skip(1))
            {
                var scene = SceneManager.GetSceneByPath(path); bool opened = !scene.IsValid() || !scene.isLoaded;
                if (opened) scene = EditorSceneManager.OpenPreviewScene(path);
                try
                {
                    var planner = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<HazardPlanner>(true)).Single();
                    var data = new SerializedObject(planner);
                    var candidates = (HazardCandidates)data.FindProperty("candidates").objectReferenceValue;
                    var settings = (HazardSpawnSettings)data.FindProperty("settings").objectReferenceValue;
                    var places = candidates.Candidates.ToList(); AppendCandidates(places);
                    candidates.Configure(candidates.Spots.ToArray(), places.ToArray());
                    EditorUtility.SetDirty(candidates); AssetDatabase.SaveAssetIfDirty(candidates);
                    var kinds = settings.Kinds.ToList(); var kind = kinds.FirstOrDefault(k => k.type == CreeperHazard.Type);
                    if (kind == null)
                    {
                        kind = new HazardSpawnSettings.Kind { type = CreeperHazard.Type, role = HazardRole.Object,
                            unlockDay = 3, countPerDay = new[] { 4 } }; kinds.Add(kind);
                    }
                    kind.prefab = prefab; settings.Configure(kinds.ToArray());
                    EditorUtility.SetDirty(settings); AssetDatabase.SaveAssetIfDirty(settings);
                }
                finally { if (opened) EditorSceneManager.ClosePreviewScene(scene); }
            }
        }
        public static void AppendCandidates(List<HazardCandidate> places)
        {
            places.RemoveAll(c => c.type == CreeperHazard.Type);
            var cells = new HashSet<Vector2Int>();
            foreach (var source in places.Where(c => c.type == "chicken").ToArray())
            {
                var cell = new Vector2Int(Mathf.FloorToInt(source.position.x/12f), Mathf.FloorToInt(source.position.z/12f));
                if (!cells.Add(cell)) continue;
                var copy = source; copy.type = CreeperHazard.Type; places.Add(copy);
            }
        }
        private static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = path.Substring(0, path.LastIndexOf('/')); Folder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(path.LastIndexOf('/')+1));
        }
        public static GameObject CreatePrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath); if (existing != null) return existing;
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Source + "/creeper.fbx");
            if (source == null) throw new InvalidOperationException("Import the supplied creeper.fbx and creeper.png first.");
            var mesh = source.GetComponent<MeshFilter>().sharedMesh;
            if (mesh.vertexCount != 144 || mesh.triangles.Length != 216) throw new InvalidOperationException("Expected the supplied six-cube creeper mesh.");
            Folder(Source + "/Meshes"); Folder(AnimationFolder);
            var skin = Skin();
            var root = new GameObject("Creeper"); root.SetActive(false);
            try
            {
                var body = root.AddComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false;
                var collider = root.AddComponent<CapsuleCollider>(); collider.isTrigger = true;
                collider.center = Vector3.up * 0.85f; collider.height = 1.7f; collider.radius = 0.35f;
                var visuals = new GameObject("Visual"); visuals.transform.SetParent(root.transform, false);
                var rig = new GameObject("Rig"); rig.transform.SetParent(visuals.transform, false);
                rig.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                var renderers = new List<Renderer>();
                var rotation = Quaternion.Euler(0f, 180f, 0f); // Mesh coordinates; the visual rig separately corrects the actual facing.
                var vertices = mesh.vertices.Select(v => rotation * source.transform.TransformPoint(v)).ToArray();
                var normals = mesh.normals.Select(n => rotation * source.transform.TransformDirection(n).normalized).ToArray();
                float floor = vertices.Min(v => v.y), scale = 1.7f / (vertices.Max(v => v.y) - floor);
                var indices = mesh.triangles;
                for (int part = 0; part < 6; part++)
                {
                    var bounds = new Bounds(vertices[part*24], Vector3.zero);
                    for (int v=part*24;v<(part+1)*24;v++) bounds.Encapsulate(vertices[v]);
                    bool leg = part >= 2;
                    string name = part == 0 ? "Body" : part == 1 ? "Head"
                        : (bounds.center.z > 0 ? "Front" : "Back") + (bounds.center.x > 0 ? "Right" : "Left");
                    var pivot = new Vector3(bounds.center.x, leg ? bounds.max.y : bounds.min.y, bounds.center.z);
                    pivot = (pivot - Vector3.up * floor) * scale;
                    var partVertices = new Vector3[24]; var partNormals = new Vector3[24]; var uv = new Vector2[24];
                    for (int v=0;v<24;v++)
                    {
                        int index=part*24+v;
                        partVertices[v] = (vertices[index] - Vector3.up * floor) * scale - pivot;
                        partNormals[v] = normals[index]; uv[v] = mesh.uv[index];
                    }
                    var triangles = new List<int>();
                    for (int i=0;i<indices.Length;i+=3)
                    {
                        if (indices[i]/24 != part || indices[i+1]/24 != part || indices[i+2]/24 != part) continue;
                        for (int t=0;t<3;t++) triangles.Add(indices[i+t] - part*24);
                    }
                    if (triangles.Count != 36) throw new InvalidOperationException("The cube's original triangles must stay together.");
                    var generated = new Mesh { name = "Creeper"+name, vertices = partVertices, normals = partNormals, uv = uv, triangles = triangles.ToArray() };
                    generated.RecalculateBounds(); generated.RecalculateTangents();
                    string path = Source+"/Meshes/"+name+".asset";
                    var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if (saved == null) { saved=generated; AssetDatabase.CreateAsset(saved,path); }
                    else { EditorUtility.CopySerialized(generated,saved); UnityEngine.Object.DestroyImmediate(generated); AssetDatabase.SaveAssetIfDirty(saved); }
                    var node = new GameObject(name); node.transform.SetParent(rig.transform,false); node.transform.localPosition=pivot;
                    node.AddComponent<MeshFilter>().sharedMesh = saved;
                    var renderer = node.AddComponent<MeshRenderer>(); renderer.sharedMaterial=skin; renderers.Add(renderer);
                }
                var animator = rig.AddComponent<Animator>(); animator.runtimeAnimatorController=Controller(); animator.applyRootMotion=false;
                var blast = new GameObject("Blast"); blast.transform.SetParent(visuals.transform,false); blast.transform.localPosition=Vector3.up*0.8f;
                var puffs = new Transform[10];
                for (int i=0;i<puffs.Length;i++)
                {
                    var puff=GameObject.CreatePrimitive(PrimitiveType.Sphere); puff.name="Smoke"+i; puff.transform.SetParent(blast.transform,false);
                    UnityEngine.Object.DestroyImmediate(puff.GetComponent<Collider>());
                    float angle=i*Mathf.PI*2f/puffs.Length;
                    puff.transform.localPosition=new Vector3(Mathf.Cos(angle),i%3*0.35f,Mathf.Sin(angle)).normalized;
                    var renderer=puff.GetComponent<Renderer>(); renderer.sharedMaterial=Smoke(i%2==0);
                    renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off; puffs[i]=puff.transform;
                }
                blast.SetActive(false);
                var visual=visuals.AddComponent<CreeperModelVisual>(); var data=new SerializedObject(visual);
                data.FindProperty("animator").objectReferenceValue=animator; data.FindProperty("rig").objectReferenceValue=rig.transform;
                data.FindProperty("blast").objectReferenceValue=blast.transform;
                var skins=data.FindProperty("skin"); skins.arraySize=renderers.Count;
                for(int i=0;i<renderers.Count;i++)skins.GetArrayElementAtIndex(i).objectReferenceValue=renderers[i];
                var clouds=data.FindProperty("puffs"); clouds.arraySize=puffs.Length;
                for(int i=0;i<puffs.Length;i++)clouds.GetArrayElementAtIndex(i).objectReferenceValue=puffs[i];
                data.ApplyModifiedPropertiesWithoutUndo();
                var hazard=root.AddComponent<CreeperHazard>(); data=new SerializedObject(hazard);
                data.FindProperty("model").objectReferenceValue=visual; data.ApplyModifiedPropertiesWithoutUndo();
                root.SetActive(true); return PrefabUtility.SaveAsPrefabAsset(root,PrefabPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        private static Material Skin()
        {
            string path=Source+"/Creeper.mat"; var material=AssetDatabase.LoadAssetAtPath<Material>(path); if(material!=null)return material;
            material=new Material(Shader.Find("DeliveryRider/Curved Lit")){name="Creeper"};
            material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Source+"/creeper.png"));
            material.SetColor("_BaseColor",Color.white); material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor",Color.black);
            material.SetFloat("_Smoothness",0f); AssetDatabase.CreateAsset(material,path); return material;
        }
        private static Material Smoke(bool light)
        {
            string path=Source+(light?"/SmokeWhite.mat":"/SmokeGrey.mat"); var material=AssetDatabase.LoadAssetAtPath<Material>(path); if(material!=null)return material;
            material=new Material(Shader.Find("DeliveryRider/Curved Lit")){name=light?"CreeperSmokeWhite":"CreeperSmokeGrey"};
            material.SetColor("_BaseColor",light?new Color(0.93f,0.93f,0.9f):new Color(0.35f,0.35f,0.34f));
            material.SetFloat("_Smoothness",0f); AssetDatabase.CreateAsset(material,path); return material;
        }
        private static RuntimeAnimatorController Controller()
        {
            string path=AnimationFolder+"/Creeper.controller"; var existing=AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(path); if(existing!=null)return existing;
            var idle=Clip(false); var walk=Clip(true); var controller=AnimatorController.CreateAnimatorControllerAtPath(path);
            controller.AddParameter("Walking",AnimatorControllerParameterType.Bool);
            var state=controller.layers[0].stateMachine; var resting=state.AddState("Idle"); resting.motion=idle;
            var walking=state.AddState("Walk"); walking.motion=walk; state.defaultState=resting;
            var start=resting.AddTransition(walking); start.hasExitTime=false; start.duration=0.08f; start.AddCondition(AnimatorConditionMode.If,0,"Walking");
            var stop=walking.AddTransition(resting); stop.hasExitTime=false; stop.duration=0.08f; stop.AddCondition(AnimatorConditionMode.IfNot,0,"Walking");
            EditorUtility.SetDirty(controller); AssetDatabase.SaveAssetIfDirty(controller); return controller;
        }
        private static AnimationClip Clip(bool walking)
        {
            string path=AnimationFolder+(walking?"/Walk.anim":"/Idle.anim"); var clip=AssetDatabase.LoadAssetAtPath<AnimationClip>(path); if(clip!=null)return clip;
            clip=new AnimationClip{name=walking?"CreeperWalk":"CreeperIdle",frameRate=30f};
            for(int leg=0;leg<Legs.Length;leg++)
            {
                var keys=new Keyframe[9];
                for(int k=0;k<keys.Length;k++)
                {
                    float t=k/8f,sign=leg<2?1f:-1f;
                    float angle=walking?Mathf.Cos(t*Mathf.PI*2f)*40f*sign:0f;
                    float tangent=walking?-Mathf.Sin(t*Mathf.PI*2f)*Mathf.PI*2f*40f*sign:0f;
                    keys[k]=new Keyframe(t,angle,tangent,tangent);
                }
                AnimationUtility.SetEditorCurve(clip,EditorCurveBinding.FloatCurve(Legs[leg],typeof(Transform),"localEulerAnglesRaw.x"),new AnimationCurve(keys));
            }
            var settings=AnimationUtility.GetAnimationClipSettings(clip); settings.loopTime=true; AnimationUtility.SetAnimationClipSettings(clip,settings);
            AssetDatabase.CreateAsset(clip,path); return clip;
        }
        private static void RegisterAudio()
        {
            var settings=Resources.Load<GameAudioSettings>(AudioManager.SettingsResource); if(settings==null)throw new InvalidOperationException("Audio settings missing.");
            var data=new SerializedObject(settings); var sounds=data.FindProperty("sfx");
            foreach(bool explosion in new[]{false,true})
            {
                string id=explosion?"creeper_explode":"creeper_fuse"; bool found=false;
                for(int i=0;i<sounds.arraySize;i++)if(sounds.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue==id)found=true;
                if(found)continue;
                var sound=sounds.GetArrayElementAtIndex(sounds.arraySize++);
                sound.FindPropertyRelative("id").stringValue=id; sound.FindPropertyRelative("clip").objectReferenceValue=Sound(id,explosion);
                sound.FindPropertyRelative("volume").floatValue=explosion?0.85f:0.6f; sound.FindPropertyRelative("pitch").floatValue=1f;
                sound.FindPropertyRelative("minDistance").floatValue=3f; sound.FindPropertyRelative("maxDistance").floatValue=explosion?45f:18f;
                sound.FindPropertyRelative("minimumInterval").floatValue=0f;
            }
            data.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssetIfDirty(settings);
        }
        private static AudioClip Sound(string id,bool explosion)
        {
            string path="Assets/_Game/Sound/SoundEffect/"+id+".wav";
            if(!File.Exists(path))
            {
                const int rate=22050; int samples=explosion?17640:22050; var random=new System.Random(623);
                using var file=new BinaryWriter(File.Create(path));
                file.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); file.Write(36+samples*2);
                file.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); file.Write(16); file.Write((short)1); file.Write((short)1);
                file.Write(rate); file.Write(rate*2); file.Write((short)2); file.Write((short)16); file.Write(System.Text.Encoding.ASCII.GetBytes("data")); file.Write(samples*2);
                double smooth=0;
                for(int i=0;i<samples;i++)
                {
                    double t=i/(double)(samples-1),noise=random.NextDouble()*2-1; smooth=smooth*0.86+noise*0.14;
                    double envelope=explosion?Math.Exp(-t*6)*Math.Min(1,t*200):Math.Sin(Math.PI*t)*0.7;
                    double value=explosion?(smooth*2.5+Math.Sin(i*0.015)*0.3):noise*0.65;
                    file.Write((short)(Math.Max(-1,Math.Min(1,value*envelope))*26000));
                }
            }
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport); return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }
    }
}
