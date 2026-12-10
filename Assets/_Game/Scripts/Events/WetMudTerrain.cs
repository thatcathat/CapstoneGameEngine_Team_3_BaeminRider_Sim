using System.Collections.Generic;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DeliveryRider
{
    // Owns the temporary cuts for one road network. Authored meshes are never modified.
    internal sealed class WetMudTerrain : MonoBehaviour
    {
        private sealed class Surface
        {
            internal MeshFilter Filter;
            internal MeshCollider Collider;
            internal Transform Transform;
            internal Mesh Source, Cut;
            internal Mesh Prepared;
        }

        private struct BakeJob : IJob
        {
            public EntityId mesh;
            public bool convex;
            public MeshColliderCookingOptions options;

            public void Execute() => Physics.BakeMesh(mesh, convex, options);
        }

        private static readonly Dictionary<int, int> sceneLocks = new Dictionary<int, int>();
        private readonly List<WetMudHazard> patches = new List<WetMudHazard>();
        private readonly List<Surface> surfaces = new List<Surface>();
        private readonly MudMeshCut meshCut = new MudMeshCut();
        private bool dirty;

        internal static void Lock(Scene scene)
        {
            sceneLocks.TryGetValue(scene.handle, out int count);
            sceneLocks[scene.handle] = count + 1;
        }

        internal static void Unlock(Scene scene)
        {
            if (!sceneLocks.TryGetValue(scene.handle, out int count)) return;
            if (count == 1) sceneLocks.Remove(scene.handle);
            else sceneLocks[scene.handle] = count - 1;
        }

        internal void Add(WetMudHazard patch) { patches.Add(patch); dirty = true; }
        internal void Remove(WetMudHazard patch) { patches.Remove(patch); dirty = true; }

        private void LateUpdate()
        {
            if (!dirty || sceneLocks.ContainsKey(gameObject.scene.handle)) return;
            dirty = false;
            if (patches.Count == 0) { Restore(); return; }
            if (surfaces.Count == 0) CollectSurfaces();
            foreach (var surface in surfaces)
                if (surface.Cut != null) Assign(surface, surface.Source);
            foreach (var patch in patches) if (patch != null) patch.PrepareSurface();
            var bakeHandle = default(JobHandle);
            try
            {
                foreach (var surface in surfaces)
                {
                    if (surface.Transform == null) continue;
                    surface.Prepared = meshCut.Build(surface.Source, surface.Transform, patches, surface.Collider != null);
                    if (surface.Prepared == null || surface.Collider == null) continue;
                    var handle = new BakeJob
                    {
                        mesh = surface.Prepared.GetEntityId(), convex = surface.Collider.convex, options = surface.Collider.cookingOptions,
                    }.Schedule();
                    bakeHandle = JobHandle.CombineDependencies(bakeHandle, handle);
                    // Cook completed meshes while the main thread cuts the remaining road/marking meshes.
                    JobHandle.ScheduleBatchedJobs();
                }
                bakeHandle.Complete();
                foreach (var surface in surfaces)
                {
                    if (surface.Transform == null) continue;
                    Assign(surface, surface.Prepared != null ? surface.Prepared : surface.Source);
                    if (surface.Cut != null) Destroy(surface.Cut);
                    surface.Cut = surface.Prepared;
                    surface.Prepared = null;
                }
                foreach (var patch in patches) if (patch != null) patch.ShowSurface();
            }
            finally
            {
                // A failed cut must not leave a cook reading a mesh that is about to be destroyed.
                bakeHandle.Complete();
                foreach (var surface in surfaces)
                    if (surface.Prepared != null)
                    {
                        Destroy(surface.Prepared);
                        surface.Prepared = null;
                    }
            }
        }

        private void CollectSurfaces()
        {
            var seen = new HashSet<MeshFilter>();
            foreach (var ground in GetComponent<RoadNetwork>().TerrainColliders)
            {
                if (!(ground is MeshCollider collider) || !CanCut(collider.sharedMesh)) continue;
                var filter = collider.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh == collider.sharedMesh) seen.Add(filter);
                surfaces.Add(new Surface
                {
                    Collider = collider,
                    Filter = seen.Contains(filter) ? filter : null,
                    Transform = collider.transform,
                    Source = collider.sharedMesh,
                });
                AddVisual(filter, seen);
            }
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
                    if (filter.GetComponent<RoadSurface>() != null || filter.name.Contains("Marking"))
                        AddVisual(filter, seen);
        }

        private void AddVisual(MeshFilter filter, HashSet<MeshFilter> seen)
        {
            if (filter == null || !CanCut(filter.sharedMesh) || !seen.Add(filter)) return;
            if (!filter.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled) return;
            surfaces.Add(new Surface { Filter = filter, Transform = filter.transform, Source = filter.sharedMesh });
        }

        private static bool CanCut(Mesh mesh) => mesh != null && mesh.isReadable && mesh.vertexCount > 0;

        private static void Assign(Surface surface, Mesh mesh)
        {
            if (surface.Filter != null) surface.Filter.sharedMesh = mesh;
            if (surface.Collider != null) surface.Collider.sharedMesh = mesh;
        }

        private void Restore()
        {
            foreach (var surface in surfaces)
            {
                if (surface.Cut == null) continue;
                if (surface.Filter != null && surface.Filter.sharedMesh == surface.Cut)
                    surface.Filter.sharedMesh = surface.Source;
                if (surface.Collider != null && surface.Collider.sharedMesh == surface.Cut)
                    surface.Collider.sharedMesh = surface.Source;
                Destroy(surface.Cut);
            }
            surfaces.Clear();
        }

        private void OnDestroy() => Restore();
    }

    internal sealed class MudMeshCut
    {
        // One scratch set per terrain: retain capacity across surfaces and rebuilds, without mesh getter arrays.
        private readonly List<Vector3> positions = new List<Vector3>();
        private readonly List<Vector3> normals = new List<Vector3>();
        private readonly List<Vector4> tangents = new List<Vector4>();
        private readonly List<Color> colors = new List<Color>();
        private readonly List<Vector3> local = new List<Vector3>();
        private readonly List<Vector4>[] uvs =
        {
            new List<Vector4>(), new List<Vector4>(), new List<Vector4>(), new List<Vector4>(),
            new List<Vector4>(), new List<Vector4>(), new List<Vector4>(), new List<Vector4>(),
        };
        private readonly List<List<int>> indices = new List<List<int>>();
        private List<int> output = new List<int>();
        private List<int> pending = new List<int>();
        private List<int> remaining = new List<int>();
        private List<int> inside = new List<int>(8);
        private readonly List<int> outer = new List<int>(8);
        private List<int> inner = new List<int>(8);

        internal Mesh Build(Mesh source, Transform surface, List<WetMudHazard> patches, bool level)
        {
            Matrix4x4 toWorld = surface.localToWorldMatrix, toMesh = surface.worldToLocalMatrix;
            bool touches = false;
            foreach (var patch in patches)
                if (patch != null && Touches(source.bounds, patch.transform.worldToLocalMatrix * toWorld, patch.HalfWidth))
                { touches = true; break; }
            if (!touches) return null;
            source.GetVertices(positions);
            source.GetNormals(normals);
            source.GetTangents(tangents);
            source.GetColors(colors);
            for (int i = 0; i < uvs.Length; i++)
                source.GetUVs(i, uvs[i]);
            int subMeshCount = source.subMeshCount;
            while (indices.Count < subMeshCount) indices.Add(new List<int>());
            for (int i = 0; i < subMeshCount; i++) source.GetTriangles(indices[i], i);
            bool changed = false;
            foreach (var patch in patches)
            {
                if (patch == null) continue;
                var toPatch = patch.transform.worldToLocalMatrix * toWorld;
                if (!Touches(source.bounds, toPatch, patch.HalfWidth)) continue;
                local.Clear();
                if (local.Capacity < positions.Count) local.Capacity = positions.Count;
                foreach (var point in positions) local.Add(toPatch.MultiplyPoint3x4(point));
                for (int submesh = 0; submesh < subMeshCount; submesh++)
                {
                    var previous = indices[submesh];
                    output.Clear();
                    if (output.Capacity < previous.Count) output.Capacity = previous.Count;
                    pending.Clear();
                    for (int i = 0; i < previous.Count; i += 3)
                    {
                        int a = previous[i], b = previous[i + 1], c = previous[i + 2];
                        var target = Touches(local[a], local[b], local[c], patch.HalfWidth) ? pending : output;
                        target.Add(a); target.Add(b); target.Add(c);
                    }

                    // Each pair of outline rows is convex, including the rounded tips. Cut their union
                    // so inward dents in the bank remain intact instead of taking a convex hull.
                    for (int strip = 0; strip < WetMudHazard.Along && pending.Count > 0; strip++)
                    {
                        remaining.Clear();
                        if (remaining.Capacity < pending.Count) remaining.Capacity = pending.Count;
                        float start = WetMudHazard.RowZ(strip), end = WetMudHazard.RowZ(strip + 1);
                        for (int i = 0; i < pending.Count; i += 3)
                        {
                            int a = pending[i], b = pending[i + 1], c = pending[i + 2];
                            if (!Touches(local[a], local[b], local[c], patch.HalfWidth, start, end))
                            {
                                remaining.Add(a); remaining.Add(b); remaining.Add(c);
                                continue;
                            }

                            inside.Clear();
                            inside.Add(a); inside.Add(b); inside.Add(c);
                            for (int side = 0; side < 4 && inside.Count >= 3; side++)
                            {
                                inner.Clear();
                                outer.Clear();
                                int last = inside[inside.Count - 1];
                                float d1 = patch.EdgeClearance(local[last], strip, side);
                                foreach (int next in inside)
                                {
                                    float d2 = patch.EdgeClearance(local[next], strip, side);
                                    if ((d1 < 0f && d2 > 0f) || (d1 > 0f && d2 < 0f))
                                    {
                                        float t = d1 / (d1 - d2);
                                        int intersection = AddVertex(last, next, t, Vector3.Lerp(positions[last], positions[next], t));
                                        local.Add(Vector3.Lerp(local[last], local[next], t));
                                        outer.Add(intersection);
                                        inner.Add(intersection);
                                    }
                                    if (d2 <= 0f) outer.Add(next);
                                    if (d2 >= 0f) inner.Add(next);
                                    last = next;
                                    d1 = d2;
                                }
                                AddTriangles(outer, remaining);
                                (inside, inner) = (inner, inside);
                            }
                            if (inside.Count < 3) continue;
                            changed = true;
                            if (!level) continue;
                            for (int j = 0; j < inside.Count; j++)
                            {
                                int vertex = inside[j];
                                var flat = toMesh.MultiplyPoint3x4(patch.AtRoadHeight(toWorld.MultiplyPoint3x4(positions[vertex])));
                                int index = AddVertex(vertex, vertex, 0f, flat);
                                local.Add(toPatch.MultiplyPoint3x4(flat));
                                if (normals.Count != 0) normals[index] = toMesh.MultiplyVector(Vector3.up).normalized;
                                inside[j] = index;
                            }
                            AddTriangles(inside, output);
                        }
                        (pending, remaining) = (remaining, pending);
                    }
                    output.AddRange(pending);
                    indices[submesh] = output;
                    output = previous;
                }
            }
            if (!changed) return null;
            var mesh = new Mesh { name = source.name + "_Mud", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(positions);
            if (normals.Count != 0) mesh.SetNormals(normals);
            if (tangents.Count != 0) mesh.SetTangents(tangents);
            if (colors.Count != 0) mesh.SetColors(colors);
            for (int i = 0; i < uvs.Length; i++) if (uvs[i].Count != 0) mesh.SetUVs(i, uvs[i]);
            mesh.subMeshCount = subMeshCount;
            for (int i = 0; i < subMeshCount; i++) mesh.SetTriangles(indices[i], i, false);
            mesh.RecalculateBounds();
            return mesh;

            int AddVertex(int a, int b, float t, Vector3 position)
            {
                int index = positions.Count;
                positions.Add(position);
                if (normals.Count != 0) normals.Add(Vector3.Lerp(normals[a], normals[b], t).normalized);
                if (tangents.Count != 0) tangents.Add(Vector4.Lerp(tangents[a], tangents[b], t));
                if (colors.Count != 0) colors.Add(Color.Lerp(colors[a], colors[b], t));
                foreach (var uv in uvs) if (uv.Count != 0) uv.Add(Vector4.Lerp(uv[a], uv[b], t));
                return index;
            }
        }

        private static void AddTriangles(List<int> polygon, List<int> output)
        {
            for (int i = 1; i + 1 < polygon.Count; i++)
            {
                output.Add(polygon[0]);
                output.Add(polygon[i]);
                output.Add(polygon[i + 1]);
            }
        }

        private static bool Touches(Vector3 a, Vector3 b, Vector3 c, float half,
            float start = -WetMudHazard.HalfLength, float end = WetMudHazard.HalfLength)
        {
            return Mathf.Min(a.x, Mathf.Min(b.x, c.x)) < half && Mathf.Max(a.x, Mathf.Max(b.x, c.x)) > -half
                && Mathf.Min(a.z, Mathf.Min(b.z, c.z)) < end && Mathf.Max(a.z, Mathf.Max(b.z, c.z)) > start;
        }

        private static bool Touches(Bounds bounds, Matrix4x4 transform, float half)
        {
            var centre = transform.MultiplyPoint3x4(bounds.center);
            var size = bounds.extents;
            float x = Mathf.Abs(transform.m00) * size.x + Mathf.Abs(transform.m01) * size.y + Mathf.Abs(transform.m02) * size.z;
            float z = Mathf.Abs(transform.m20) * size.x + Mathf.Abs(transform.m21) * size.y + Mathf.Abs(transform.m22) * size.z;
            return Mathf.Abs(centre.x) < x + half && Mathf.Abs(centre.z) < z + WetMudHazard.HalfLength;
        }
    }
}
