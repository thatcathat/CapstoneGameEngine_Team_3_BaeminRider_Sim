using System.Linq;
using UnityEditor;
using UnityEngine;
namespace DeliveryRider.Editor
{
    public static class RunningCrewInstaller
    {
        [MenuItem("Delivery Rider/Apply Running Crew")]
        public static void Apply()
        {
            if(EditorApplication.isPlaying)throw new System.InvalidOperationException("Edit mode only");
            var citizen=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Traffic/Pedestrian.prefab");
            var citizenData=new SerializedObject(citizen.GetComponent<TrafficPedestrian>());
            var variants=citizenData.FindProperty("modelVariants");
            if(variants==null || variants.arraySize==0) throw new System.InvalidOperationException("Citizen models missing");
            var root=new GameObject("RunningCrew");root.SetActive(false);
            GameObject prefab;
            try
            {
                var hazard=root.AddComponent<RunningCrewHazard>();
                var collider=root.GetComponent<BoxCollider>();collider.isTrigger=true;collider.center=Vector3.up*2.5f;collider.size=new Vector3(12,5,2);
                var data=new SerializedObject(hazard);var array=data.FindProperty("runners");array.arraySize=RunningCrewHazard.RunnerCount;
                for(int i=0;i<array.arraySize;i++)
                {
                    var runner=new GameObject("Runner_"+i);runner.transform.SetParent(root.transform,false);
                    var source=(GameObject)variants.GetArrayElementAtIndex(i%variants.arraySize).objectReferenceValue;
                    if(source==null)throw new System.InvalidOperationException("Citizen model reference missing");
                    var visual=Object.Instantiate(source,runner.transform);visual.name="Visual";
                    visual.SetActive(true);
                    array.GetArrayElementAtIndex(i).objectReferenceValue=runner.transform;
                }
                data.ApplyModifiedPropertiesWithoutUndo();
                prefab=PrefabUtility.SaveAsPrefabAsset(root,"Assets/_Game/Prefabs/Hazards/RunningCrew.prefab");
            }
            finally{Object.DestroyImmediate(root);}
            var settings=AssetDatabase.LoadAssetAtPath<HazardSpawnSettings>("Assets/_Game/Settings/MyeongjiHazardSpawnSettings.asset");
            var kinds=settings.Kinds.ToList();var kind=kinds.FirstOrDefault(k=>k.type=="runningcrew");
            if(kind==null){kind=new HazardSpawnSettings.Kind{type="runningcrew",role=HazardRole.Trigger,unlockDay=1,poolSize=4};kinds.Add(kind);}
            kind.prefab=prefab;settings.Configure(kinds.ToArray());EditorUtility.SetDirty(settings);AssetDatabase.SaveAssetIfDirty(settings);
            foreach(string path in new[]{"Assets/_Game/Settings/MyeongjiHazardCandidatesExpanded.asset","Assets/_Game/Settings/MyeongjiHazardCandidates.asset"})
            {
                var candidates=AssetDatabase.LoadAssetAtPath<HazardCandidates>(path);if(candidates==null)continue;
                var places=candidates.Candidates.Where(c=>c.type!="runningcrew").ToList();
                foreach(var spot in places.Where(c=>c.type=="manhole"&&!c.alley).ToArray()){var copy=spot;copy.type="runningcrew";places.Add(copy);}
                candidates.Configure(candidates.Spots.ToArray(),places.ToArray());EditorUtility.SetDirty(candidates);AssetDatabase.SaveAssetIfDirty(candidates);
            }
            Debug.Log($"Running crew installed: {RunningCrewHazard.RunnerCount} runners; base walking speed 1.2x; day 1, pool 4 (test count).");
        }
    }
}
