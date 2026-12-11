using System.Linq;
using UnityEditor;
using UnityEngine;
namespace DeliveryRider.Editor
{
    public static class RunningCrewInstaller
    {
        private const string PrefabPath = "Assets/_Game/Prefabs/Hazards/RunningCrew.prefab";

        [MenuItem("Delivery Rider/Apply Running Crew")]
        public static void Apply()
        {
            var prefab = EnsureFormationPrefab();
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
            Debug.Log($"Running crew installed: {RunningCrewHazard.RunnerCount} runners at {RunningCrewHazard.RunSpeed:0.0} m/s base speed, day 1, pool 4 (test count).");
        }

        public static GameObject EnsureFormationPrefab()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Edit mode only");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) return CreatePrefab();

            var data = new SerializedObject(prefab.GetComponent<RunningCrewHazard>());
            if (data.FindProperty("usePrefabFormation").boolValue) return prefab;

            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try { return SaveFormationPrefab(root); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static GameObject CreatePrefab()
        {
            var citizen=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Traffic/Pedestrian.prefab");
            var citizenData=new SerializedObject(citizen.GetComponent<TrafficPedestrian>());
            var variants=citizenData.FindProperty("modelVariants");
            if(variants==null || variants.arraySize==0) throw new System.InvalidOperationException("Citizen models missing");
            var root=new GameObject("RunningCrew");root.SetActive(false);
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
                return SaveFormationPrefab(root);
            }
            finally{Object.DestroyImmediate(root);}
        }

        private static GameObject SaveFormationPrefab(GameObject root)
        {
            var hazard = root.GetComponent<RunningCrewHazard>();
            var data = new SerializedObject(hazard);
            var array = data.FindProperty("runners");
            var runners = Enumerable.Range(0, array.arraySize)
                .Select(i => array.GetArrayElementAtIndex(i).objectReferenceValue as Transform).ToArray();
            if (runners.Length != RunningCrewHazard.RunnerCount || runners.Any(runner => runner == null))
                throw new System.InvalidOperationException("Running crew prefab needs 21 assigned runners.");

            if (runners.All(runner => runner.localPosition.x == 0f && runner.localPosition.z == 0f))
            {
                for (int i = 0; i < runners.Length; i++)
                {
                    var position = hazard.DefaultPrefabPosition(i);
                    position.y = runners[i].localPosition.y;
                    runners[i].localPosition = position;
                }
            }
            data.FindProperty("usePrefabFormation").boolValue = true;
            data.ApplyModifiedPropertiesWithoutUndo();
            root.SetActive(true); // Show the formation in Prefab Mode. HazardPlanner places it under inactive staging.
            return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath)
                ?? throw new System.InvalidOperationException("Could not save running crew formation.");
        }
    }
}
