using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // RiderVehicleInstaller's import side: the riding clips, the vehicle and prop models with their materials, the two
    // riding states on RiderDefault.controller and the jetpack flame's mesh and material.
    public static partial class RiderVehicleInstaller
    {
        // README section 3: Humanoid with the rider's avatar; the root stays where the clip has it (Original), so the
        // hips sit on the seat; no compression, so the hands stay on the grips. The avatar is the drawn rider's
        // (Rider_Default since 12/10 d86de49): its hips stand lower than the inline rider's the clips were made on, so
        // read with that one the retargeted hips sank 4~5 cm (model units) into the seat.
        private static void ImportRideClip(string path, string take)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            var avatar = AssetDatabase.LoadAllAssetsAtPath(RiderPath).OfType<Avatar>().Single();
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            importer.sourceAvatar = avatar;
            importer.importAnimation = true;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importCameras = importer.importLights = false;
            var clips = importer.defaultClipAnimations.Where(c => c.takeName.EndsWith(take, StringComparison.Ordinal)).ToArray();
            if (clips.Length != 1) throw new InvalidOperationException($"{path}: take {take} not found");
            foreach (var c in clips)
            {
                c.name = take;
                c.loopTime = true; c.loopPose = false;
                c.lockRootRotation = true; c.keepOriginalOrientation = true;
                c.lockRootHeightY = true; c.keepOriginalPositionY = true; c.heightFromFeet = false;
                c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = true;
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        // Vehicles and props: meshes only, the named flat colours on the project's curved-world shader (README: "Unity에서
        // 이름으로 다시 입힌다"). A material made once keeps its values when this runs again.
        private static string ImportModel(string path)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = false;
            importer.importCameras = importer.importLights = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.SaveAndReimport();
            var embedded = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().ToArray();
            foreach (var source in embedded)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), source.name), MaterialFor(source));
            if (embedded.Length > 0) importer.SaveAndReimport();
            var names = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<Renderer>(true)
                .SelectMany(r => r.sharedMaterials).Select(m => m == null ? "(없음)" : m.name).Distinct();
            return $"{System.IO.Path.GetFileNameWithoutExtension(path)} 재질 {string.Join(",", names)}";
        }

        private static Material MaterialFor(Material source)
        {
            string path = $"{MaterialFolder}/{source.name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder(Root + "Materials", "Vehicles");
            material = new Material(CurvedLit);
            material.CopyPropertiesFromMaterial(source);
            material.shader = CurvedLit;
            material.SetFloat("_Smoothness", Mathf.Min(material.GetFloat("_Smoothness"), .35f));
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static Shader CurvedLit => Shader.Find("DeliveryRider/Curved Lit") ?? throw new InvalidOperationException("Curved Lit shader missing");

        private static void AddRideStates()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            var machine = controller.layers[0].stateMachine;
            foreach (var (path, take) in RideClips)
            {
                var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Single(c => c.name == take);
                var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == take) ?? machine.AddState(take);
                state.motion = clip;
                state.writeDefaultValues = true;
            }
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssetIfDirty(controller);
        }

        private static Mesh FlameMesh()
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(FlameMeshPath);
            if (mesh != null) return mesh;
            const int sides = 12;
            const float radius = .024f, length = .17f;
            var vertices = new Vector3[sides + 2];
            var triangles = new int[sides * 6];
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                vertices[i] = new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f);
                int next = (i + 1) % sides;
                triangles[i * 6] = i; triangles[i * 6 + 1] = next; triangles[i * 6 + 2] = sides;
                triangles[i * 6 + 3] = i; triangles[i * 6 + 4] = sides + 1; triangles[i * 6 + 5] = next;
            }
            vertices[sides] = new Vector3(0f, 0f, length);
            vertices[sides + 1] = Vector3.zero;
            mesh = new Mesh { name = "JetFlame_Cone", vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, FlameMeshPath);
            return mesh;
        }

        private static Material FlameMaterial()
        {
            string path = MaterialFolder + "/Jet_Flame.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder(Root + "Materials", "Vehicles");
            material = new Material(CurvedLit) { name = "Jet_Flame" };
            material.SetColor("_BaseColor", new Color(1f, .62f, .16f));
            material.SetColor("_EmissionColor", new Color(1f, .55f, .12f) * 3f);
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            material.SetFloat("_Smoothness", 0f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
