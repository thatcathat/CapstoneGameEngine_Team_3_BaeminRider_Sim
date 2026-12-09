using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using Object=UnityEngine.Object;

namespace DeliveryRider.Editor
{
    public static class MonkeyModelInstaller
    {
        private const string Model="Assets/_Game/Art/Modeling/Animals/Monkey.fbx";
        private const string Visual="Assets/_Game/Prefabs/Animals/MonkeyVisual.prefab";
        private const string Controller="Assets/_Game/Art/Modeling/Animations/Animals/Monkey.controller";
        [MenuItem("Delivery Rider/Apply Monkey Model")]
        public static void Apply()=>Debug.Log(Install());
        public static string Install()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Use Edit Mode");
            Build();
            var path=MonkeyInstaller.PrefabPath;var source=PrefabUtility.LoadPrefabContents(path);
            try{
                var hazard=source.GetComponent<MonkeyHazard>();var data=new SerializedObject(hazard);
                var model=data.FindProperty("model").objectReferenceValue as Transform;
                var old=model.Find("ImportedModel");if(old!=null)Object.DestroyImmediate(old.gameObject);
                foreach(var r in model.GetComponentsInChildren<Renderer>(true))r.enabled=false;
                var imported=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Visual),source.scene);
                imported.transform.SetParent(model,false);imported.name="ImportedModel";
                data.FindProperty("modelVisual").objectReferenceValue=imported.GetComponent<MonkeyModelVisual>();
                data.FindProperty("leftArm").objectReferenceValue=null;data.FindProperty("rightArm").objectReferenceValue=null;
                data.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(source,path,out bool saved);if(!saved)throw new InvalidOperationException("Monkey prefab save failed");
            }finally{PrefabUtility.UnloadPrefabContents(source);}
            return "Monkey model with Idle, Walk, Jump and Carry connected to the existing hazard prefab; event tuning unchanged.";
        }
        private static void Build()
        {
            var importer=(ModelImporter)AssetImporter.GetAtPath(Model);
            importer.animationType=ModelImporterAnimationType.Generic;
            importer.avatarSetup=ModelImporterAvatarSetup.CreateFromThisModel;
            importer.motionNodeName="Armature";importer.importCameras=false;importer.importLights=false;
            var importedClips=importer.clipAnimations.Length>0?importer.clipAnimations:importer.defaultClipAnimations;
            foreach(var c in importedClips){c.loopTime=!c.name.Contains("Jump");c.loopPose=c.loopTime;c.lockRootRotation=true;c.keepOriginalOrientation=true;c.lockRootPositionXZ=true;c.keepOriginalPositionXZ=true;c.lockRootHeightY=true;c.keepOriginalPositionY=true;}
            importer.clipAnimations=importedClips;importer.SaveAndReimport();
            var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>(Controller)??AnimatorController.CreateAnimatorControllerAtPath(Controller);
            var names=new[]{"Idle","Walk","Jump","Carry"};var clips=AssetDatabase.LoadAllAssetsAtPath(Model).OfType<AnimationClip>().Where(c=>!c.name.StartsWith("__")).ToArray();
            var machine=controller.layers[0].stateMachine;
            for(int i=0;i<names.Length;i++){string name=names[i];var state=machine.states.Select(s=>s.state).FirstOrDefault(s=>s.name==name)??machine.AddState(name);state.motion=clips.Single(c=>c.name.EndsWith("Monkey_"+name));state.writeDefaultValues=true;if(i==0)machine.defaultState=state;}
            EditorUtility.SetDirty(controller);AssetDatabase.SaveAssetIfDirty(controller);
            var root=new GameObject("MonkeyVisual");GameObject preview=null;
            try{
                var alignment=new GameObject("Alignment");alignment.transform.SetParent(root.transform,false);
                var model=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model));model.name="Model";model.transform.SetParent(alignment.transform,false);
                var animator=model.GetComponent<Animator>()??model.AddComponent<Animator>();
                animator.avatar=AssetDatabase.LoadAllAssetsAtPath(Model).OfType<Avatar>().FirstOrDefault();animator.runtimeAnimatorController=controller;animator.applyRootMotion=false;animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                preview=Object.Instantiate(root);preview.hideFlags=HideFlags.HideAndDontSave;Sample(preview,"Idle",0);
                var head=preview.GetComponentsInChildren<Renderer>().Single(r=>r.name=="Head");var nose=preview.GetComponentsInChildren<Renderer>().Single(r=>r.name=="Nose");
                var facing=ActorModelInstaller.BoundsOf(nose.gameObject).center-ActorModelInstaller.BoundsOf(head.gameObject).center;facing.y=0;
                alignment.transform.localRotation=Quaternion.Euler(0,-Mathf.Atan2(facing.x,facing.z)*Mathf.Rad2Deg,0);
                Object.DestroyImmediate(preview);preview=null;ActorModelInstaller.Fit(alignment,Vector3.up*1.30f);
                var offsets=new Vector3[4];var targets=new Vector3[4];var levels=new float[4];var baseline=alignment.transform.localPosition;
                preview=Object.Instantiate(root);preview.hideFlags=HideFlags.HideAndDontSave;
                var previewAlign=preview.transform.Find("Alignment");var previewHips=preview.GetComponentsInChildren<Transform>().Single(t=>t.name=="mixamorig:Hips");
                var previewFeet=new[]{"mixamorig:LeftToeBase","mixamorig:RightToeBase"}.Select(n=>preview.GetComponentsInChildren<Transform>().Single(t=>t.name==n)).ToArray();
                for(int i=0;i<4;i++){previewAlign.localPosition=baseline;Sample(preview,names[i],0);var bounds=ActorModelInstaller.BoundsOf(preview);offsets[i]=baseline-Vector3.up*bounds.min.y;previewAlign.localPosition=offsets[i];targets[i]=preview.transform.InverseTransformPoint(previewHips.position);levels[i]=previewFeet.Min(t=>preview.transform.InverseTransformPoint(t.position).y);}
                alignment.transform.localPosition=offsets[0];
                var hips=root.GetComponentsInChildren<Transform>().Single(t=>t.name=="mixamorig:Hips");var feet=new[]{"mixamorig:LeftToeBase","mixamorig:RightToeBase"}.Select(n=>root.GetComponentsInChildren<Transform>().Single(t=>t.name==n)).ToArray();root.AddComponent<MonkeyModelVisual>().Configure(animator,alignment.transform,hips,offsets,targets,feet,levels);
                PrefabUtility.SaveAsPrefabAsset(root,Visual,out bool saved);if(!saved)throw new InvalidOperationException("Monkey visual save failed");
            }finally{if(preview!=null)Object.DestroyImmediate(preview);Object.DestroyImmediate(root);}
        }
        private static void Sample(GameObject root,string state,float progress){var a=root.GetComponentInChildren<Animator>();a.Rebind();a.Play("Base Layer."+state,0,progress);a.Update(0);}
    }
}
