using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeliveryRider.Editor
{
    // Cumulative comparison steps; never selects a quality or changes the platform defaults.
    public static class OptimizationQualityInstaller
    {
        private const string SourcePipeline = "Assets/Settings/PC_RPAsset.asset";
        private const string SourceRenderer = "Assets/Settings/PC_Renderer.asset";

        [MenuItem("Delivery Rider/Optimization/Create Quality Comparisons")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Create comparison assets in Edit Mode.");
            Create("PC_Shadow2048", "PC 절약 1 - 그림자", 4, false);
            Create("PC_Cascades2", "PC 절약 2 - 캐스케이드", 2, false);
            Create("PC_Balanced", "PC 절약", 2, true);
        }

        private static void Create(string stem, string qualityName, int cascades, bool downsample)
        {
            string pipelinePath = $"Assets/Settings/{stem}_RPAsset.asset";
            string rendererPath = $"Assets/Settings/{stem}_Renderer.asset";
            CopyIfMissing(SourceRenderer, rendererPath);
            CopyIfMissing(SourcePipeline, pipelinePath);
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            var source = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(SourcePipeline);
            var sourceRenderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(SourceRenderer);
            if (pipeline == null || renderer == null || source == null || sourceRenderer == null)
                throw new InvalidOperationException("PC pipeline/renderer is missing.");
            // CopyAsset clones subassets too. Refuse to edit a feature if it still belongs to the original.
            if (renderer.rendererFeatures.Count != sourceRenderer.rendererFeatures.Count)
                throw new InvalidOperationException("Renderer feature count differs from PC.");
            bool foundAo = false;
            for (int i = 0; i < renderer.rendererFeatures.Count; i++)
            {
                var feature = renderer.rendererFeatures[i];
                if (feature == null || feature == sourceRenderer.rendererFeatures[i]
                    || AssetDatabase.GetAssetPath(feature) != rendererPath)
                    throw new InvalidOperationException("Comparison renderer must own each feature.");
                if (feature.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
                var featureData = new SerializedObject(feature);
                var property = featureData.FindProperty("m_Settings.Downsample");
                if (property == null) throw new InvalidOperationException("SSAO Downsample field is missing.");
                property.boolValue = downsample;
                featureData.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssetIfDirty(feature);
                foundAo = true;
            }
            if (!foundAo) throw new InvalidOperationException("PC renderer has no SSAO feature.");
            var pipelineData = new SerializedObject(pipeline);
            var renderers = pipelineData.FindProperty("m_RendererDataList");
            if (renderers.arraySize != 1) throw new InvalidOperationException("Review additional renderer slots before cloning.");
            renderers.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
            pipelineData.ApplyModifiedPropertiesWithoutUndo();
            pipeline.mainLightShadowmapResolution = 2048;
            pipeline.shadowCascadeCount = cascades;
            // Preserve the existing valid 2-cascade split, distance, border and bias.
            if (source.cascade2Split <= 0f || source.cascade2Split >= 1f)
                throw new InvalidOperationException("PC cascade2Split is outside (0,1).");
            pipeline.cascade2Split = source.cascade2Split;
            EditorUtility.SetDirty(pipeline);
            AssetDatabase.SaveAssetIfDirty(pipeline);
            AddQuality(qualityName, pipeline);
        }

        private static void CopyIfMissing(string source, string destination)
        {
            if (AssetDatabase.LoadMainAssetAtPath(destination) != null) return;
            if (!AssetDatabase.CopyAsset(source, destination))
                throw new InvalidOperationException($"Could not copy {source} to {destination}.");
        }

        private static void AddQuality(string name, UniversalRenderPipelineAsset pipeline)
        {
            var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0];
            var data = new SerializedObject(asset);
            var levels = data.FindProperty("m_QualitySettings");
            int baseline = -1, target = -1;
            for (int i = 0; i < levels.arraySize; i++)
            {
                string label = levels.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue;
                if (label == "PC") baseline = i;
                if (label == name) target = i;
            }
            if (baseline < 0) throw new InvalidOperationException("PC quality level is missing.");
            if (target < 0)
            {
                // Duplicate PC then move only its copy to the end, preserving all existing quality indices.
                levels.InsertArrayElementAtIndex(baseline);
                target = levels.arraySize - 1;
                levels.MoveArrayElement(baseline, target);
            }
            var level = levels.GetArrayElementAtIndex(target);
            level.FindPropertyRelative("name").stringValue = name;
            level.FindPropertyRelative("customRenderPipeline").objectReferenceValue = pipeline;
            data.ApplyModifiedPropertiesWithoutUndo();
            UnityEditorInternal.InternalEditorUtility.SaveToSerializedFileAndForget(
                new[] { asset }, "ProjectSettings/QualitySettings.asset", true);
        }
    }
}
