using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeliveryRider.Editor
{
    // Separate meshes preserve the FBX, its UVs and the existing character prefabs.
    public static class CharacterEyesInstaller
    {
        private const string MeshFolder = "Assets/_Game/Art/Modeling/Character/EyeMeshes";
        private const string VisualFolder = "Assets/_Game/Prefabs/Characters/";
        private static readonly string[] Characters = { "Npc1", "Npc2", "Npc3", "Npc4", "Npc5", "Doll_Anim", "Muscle", "CatBoxer_Anim" };

        [MenuItem("Delivery Rider/Correct NPC Eyes")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            foreach (string name in Characters)
            {
                string path = VisualFolder + name + "Visual.prefab";
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    Correct(root, name, name == "Muscle" ? 3f : name == "CatBoxer_Anim" ? 1.4f : 1.8f);
                    PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                    if (!saved) throw new InvalidOperationException("Could not save " + path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
        }

        internal static void Correct(GameObject root, string name, float height)
        {
            CorrectPart(root, name, height, "Eyes", false);
            if (name == "Npc3")
            {
                CorrectPart(root, name, height, "Beard", false);
                CorrectPart(root, name, height, "Hair", true);
            }
        }

        private static void CorrectPart(GameObject root, string name, float height, string partName, bool scalp)
        {
            // Always start from the FBX mesh, so applying again cannot accumulate an offset.
            var original = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Modeling/Character/" + name + ".fbx")
                .GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == partName);
            var source = original.sharedMesh;
            var part = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == partName);
            var head = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == "Head");
            string folder = scalp || partName == "Beard" ? "Assets/_Game/Art/Modeling/Character/FaceMeshes" : MeshFolder;
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder("Assets/_Game/Art/Modeling/Character", System.IO.Path.GetFileName(folder));

            var scene = EditorSceneManager.NewPreviewScene();
            GameObject preview = null;
            var faceMesh = new Mesh(); var eyeMesh = new Mesh(); Mesh corrected = null;
            try
            {
                preview = Object.Instantiate(root);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(preview, scene);
                var animator = preview.GetComponentInChildren<Animator>();
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.Rebind(); animator.Play("Base Layer.Idle", 0, 0f); animator.Update(0f);
                var previewPart = preview.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == partName);
                var previewHead = preview.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == "Head");
                var bone = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head)
                    : previewPart.bones.Single(b => b != null && b.name == "mixamorig:Head");
                int boneIndex = Array.IndexOf(previewPart.bones, bone);
                if (boneIndex < 0 || source.blendShapeCount != 0) throw new InvalidOperationException(name + " has an unsupported face-part binding.");
                previewPart.sharedMesh = source;
                previewPart.BakeMesh(eyeMesh, true); previewHead.BakeMesh(faceMesh, true);
                var partToBone = bone.worldToLocalMatrix * previewPart.transform.localToWorldMatrix;
                var faceToBone = bone.worldToLocalMatrix * previewHead.transform.localToWorldMatrix;
                var points = eyeMesh.vertices.Select(p => partToBone.MultiplyPoint3x4(p)).ToArray();
                var face = faceMesh.vertices.Select(p => faceToBone.MultiplyPoint3x4(p)).ToArray();
                var direction = bone.InverseTransformVector(preview.transform.forward).normalized;
                float scale = bone.TransformVector(direction).magnitude;
                float margin = height * (scalp ? 0.003f : 0.001f) / scale;
                var bounds = new Bounds(face[0], Vector3.zero);
                foreach (var point in face) bounds.Encapsulate(point);
                float reach = bounds.size.magnitude * 2f;
                var triangles = eyeMesh.triangles; var faceTriangles = faceMesh.triangles;
                float offset = 0f;
                if (!scalp) for (int i = 0; i < triangles.Length; i += 3)
                {
                    var a = points[triangles[i]]; var b = points[triangles[i+1]]; var c = points[triangles[i+2]];
                    if (Vector3.Dot(Vector3.Cross(b-a, c-a).normalized, direction) < 0.1f) continue;
                    offset = Mathf.Max(offset, SurfaceOffset(a), SurfaceOffset(b), SurfaceOffset(c), SurfaceOffset((a+b+c)/3f));
                }

                float SurfaceOffset(Vector3 point)
                {
                    var origin = point - direction * reach; float furthest = -1f;
                    for (int i = 0; i < faceTriangles.Length; i += 3)
                        furthest = Mathf.Max(furthest, RayTriangle(origin, direction, face[faceTriangles[i]], face[faceTriangles[i+1]], face[faceTriangles[i+2]]));
                    return furthest < 0f ? 0f : Mathf.Max(0f, furthest - reach + margin);
                }

                var fitted = points.Select(p => p + direction * offset).ToArray();
                if (scalp)
                {
                    // Preserve the hairline's angular coverage and fit only buried points to the cranium.
                    int headIndex = Array.IndexOf(previewHead.bones, bone);
                    var faceWeights = previewHead.sharedMesh.boneWeights;
                    bool found = false; var crown = new Bounds();
                    for (int i = 0; i < face.Length; i++)
                    {
                        var w = faceWeights[i];
                        float weight = (w.boneIndex0 == headIndex ? w.weight0 : 0f) + (w.boneIndex1 == headIndex ? w.weight1 : 0f)
                            + (w.boneIndex2 == headIndex ? w.weight2 : 0f) + (w.boneIndex3 == headIndex ? w.weight3 : 0f);
                        if (weight < 0.9f) continue;
                        if (!found) { crown = new Bounds(face[i], Vector3.zero); found = true; } else crown.Encapsulate(face[i]);
                    }
                    if (!found) throw new InvalidOperationException(name + " has no head-weighted cranium.");
                    for (int i = 0; i < points.Length; i++)
                    {
                        var delta = points[i] - crown.center; var radial = delta.normalized; float surface = 0f;
                        for (int j = 0; j < faceTriangles.Length; j += 3)
                            surface = Mathf.Max(surface, RayTriangle(crown.center, radial, face[faceTriangles[j]], face[faceTriangles[j+1]], face[faceTriangles[j+2]]));
                        fitted[i] = crown.center + radial * Mathf.Max(delta.magnitude, surface + margin);
                        offset = Mathf.Max(offset, Vector3.Distance(points[i], fitted[i]));
                    }
                    // A wide low-poly face can still cut through the head between fitted vertices.
                    // Give the outer scalp faces enough room while keeping the hidden underside inside the head.
                    var up = bone.InverseTransformVector(preview.transform.up).normalized;
                    float scalpScale = 1f;
                    for (int i = 0; i < triangles.Length; i += 3)
                    {
                        var a = fitted[triangles[i]]; var b = fitted[triangles[i+1]]; var c = fitted[triangles[i+2]];
                        var middle = (a+b+c)/3f; var normal = Vector3.Cross(b-a, c-a).normalized;
                        if (Vector3.Dot(normal, (middle-crown.center).normalized) < 0.1f || Vector3.Dot(normal, up) < -0.25f) continue;
                        scalpScale = Mathf.Max(scalpScale, RequiredScale(middle), RequiredScale((a+b)*0.5f),
                            RequiredScale((a+c)*0.5f), RequiredScale((b+c)*0.5f));
                    }
                    float RequiredScale(Vector3 point)
                    {
                        var delta = point-crown.center; var radial = delta.normalized; float surface = 0f;
                        for (int i = 0; i < faceTriangles.Length; i += 3)
                            surface = Mathf.Max(surface, RayTriangle(crown.center, radial, face[faceTriangles[i]], face[faceTriangles[i+1]], face[faceTriangles[i+2]]));
                        return (surface+margin)/Mathf.Max(0.0001f, delta.magnitude);
                    }
                    for (int i = 0; i < fitted.Length; i++)
                    {
                        fitted[i] = crown.center + (fitted[i]-crown.center)*scalpScale;
                        offset = Mathf.Max(offset, Vector3.Distance(points[i], fitted[i]));
                    }
                }

                // Bake the correction into head-bone space. Moving only the skinned object's Transform is insufficient.
                var inverseBind = source.bindposes[boneIndex].inverse;
                var vertices = new Vector3[points.Length]; var weights = new BoneWeight[points.Length];
                for (int i = 0; i < points.Length; i++)
                {
                    vertices[i] = inverseBind.MultiplyPoint3x4(fitted[i]);
                    weights[i] = new BoneWeight { boneIndex0 = boneIndex, weight0 = 1f };
                }
                corrected = Object.Instantiate(source); corrected.name = name + partName;
                corrected.vertices = vertices; corrected.boneWeights = weights;
                corrected.RecalculateNormals(); corrected.RecalculateTangents(); corrected.RecalculateBounds();
                string path = folder + "/" + name + partName + ".asset";
                var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved == null) { saved = corrected; AssetDatabase.CreateAsset(saved, path); corrected = null; }
                else
                {
                    EditorUtility.CopySerialized(corrected, saved);
                    // Refresh native mesh buffers as well as serialized fields on an existing asset.
                    saved.vertices = corrected.vertices; saved.boneWeights = corrected.boneWeights;
                    saved.normals = corrected.normals; saved.tangents = corrected.tangents; saved.bounds = corrected.bounds;
                    EditorUtility.SetDirty(saved); AssetDatabase.SaveAssetIfDirty(saved);
                }
                part.sharedMesh = saved;
                // The face's animation bounds also cover the corrected eye surface.
                var culling = original.localBounds;
                if (part.rootBone == head.rootBone) culling.Encapsulate(head.localBounds);
                culling.Expand(offset * 2f + margin * 2f);
                part.localBounds = culling;
            }
            finally
            {
                if (corrected != null) Object.DestroyImmediate(corrected);
                Object.DestroyImmediate(faceMesh); Object.DestroyImmediate(eyeMesh);
                if (preview != null) Object.DestroyImmediate(preview);
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static float RayTriangle(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, Vector3 c)
        {
            var edge1 = b-a; var edge2 = c-a; var p = Vector3.Cross(direction, edge2);
            float determinant = Vector3.Dot(edge1, p);
            if (Mathf.Abs(determinant) < 0.0000001f) return -1f;
            float inverse = 1f / determinant; var t = origin-a;
            float u = Vector3.Dot(t, p) * inverse; if (u < 0f || u > 1f) return -1f;
            var q = Vector3.Cross(t, edge1);
            float v = Vector3.Dot(direction, q) * inverse; if (v < 0f || u+v > 1f) return -1f;
            float distance = Vector3.Dot(edge2, q) * inverse;
            return distance >= 0f ? distance : -1f;
        }
    }
}
