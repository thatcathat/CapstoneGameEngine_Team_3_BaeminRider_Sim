using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // The distant backdrop is 1,581 copies of 24 meshes with 10,379 material slots, one draw call each (2026-12-11
    // measurement: 40% of the big map's draw calls). When it is placed, each material's pieces are merged per 60 m cell,
    // so the same triangles draw in a few hundred calls and far cells still cull. Done at run time, so the repository
    // keeps the small prefab instead of ~100 MB of merged mesh files. The backdrop has no colliders or scripts.
    internal static class DistantBackdropMerge
    {
        private const float CellSize = 60f;

        private readonly struct Key
        {
            public readonly Material Material;
            public readonly int X, Z, Layer;
            public readonly ShadowCastingMode Cast;
            public readonly bool Receive;

            public Key(Material material, int x, int z, int layer, ShadowCastingMode cast, bool receive)
            { Material = material; X = x; Z = z; Layer = layer; Cast = cast; Receive = receive; }
        }

        private sealed class KeyComparer : IEqualityComparer<Key>
        {
            public bool Equals(Key a, Key b) => a.Material == b.Material && a.X == b.X && a.Z == b.Z && a.Layer == b.Layer && a.Cast == b.Cast && a.Receive == b.Receive;
            public int GetHashCode(Key k) => (k.Material != null ? k.Material.GetInstanceID() : 0) * 486187739 ^ k.X * 7919 ^ k.Z * 104729 ^ k.Layer * 31 ^ (int)k.Cast * 7 ^ (k.Receive ? 1 : 0);
        }

        internal static void Merge(GameObject root)
        {
            double started = Time.realtimeSinceStartupAsDouble;
            var toRoot = root.transform.worldToLocalMatrix;
            var groups = new Dictionary<Key, List<CombineInstance>>(new KeyComparer());
            var mergedRenderers = new List<MeshRenderer>();
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
            {
                if (!renderer.enabled || !renderer.TryGetComponent<MeshFilter>(out var filter)) continue;
                var mesh = filter.sharedMesh;
                if (mesh == null || !mesh.isReadable || mesh.subMeshCount == 0) continue;
                var materials = renderer.sharedMaterials;
                var center = renderer.bounds.center;
                int x = Mathf.FloorToInt(center.x / CellSize), z = Mathf.FloorToInt(center.z / CellSize);
                var matrix = toRoot * renderer.localToWorldMatrix;
                // More materials than sub-meshes draw the last sub-mesh again with each extra material, as Unity does.
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null) continue;
                    var key = new Key(materials[i], x, z, renderer.gameObject.layer, renderer.shadowCastingMode, renderer.receiveShadows);
                    if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<CombineInstance>();
                    list.Add(new CombineInstance { mesh = mesh, subMeshIndex = Mathf.Min(i, mesh.subMeshCount - 1), transform = matrix });
                }
                mergedRenderers.Add(renderer);
            }
            if (groups.Count == 0) return;

            var holder = new GameObject("Merged by material");
            holder.transform.SetParent(root.transform, false);
            long triangles = 0;
            foreach (var group in groups)
            {
                var mesh = new Mesh { name = $"{group.Key.Material.name} {group.Key.X},{group.Key.Z}", indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(group.Value.ToArray(), true, true);
                triangles += mesh.GetIndexCount(0) / 3;
                mesh.UploadMeshData(true);
                var part = new GameObject(mesh.name) { layer = group.Key.Layer };
                part.transform.SetParent(holder.transform, false);
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                var drawn = part.AddComponent<MeshRenderer>();
                drawn.sharedMaterial = group.Key.Material;
                drawn.shadowCastingMode = group.Key.Cast;
                drawn.receiveShadows = group.Key.Receive;
            }
            foreach (var renderer in mergedRenderers) renderer.enabled = false;
            Debug.Log($"[Backdrop] merged {mergedRenderers.Count} renderers into {groups.Count} by material and {CellSize:0} m cell, {triangles:N0} triangles, {(Time.realtimeSinceStartupAsDouble - started) * 1000:0} ms");
        }
    }
}
