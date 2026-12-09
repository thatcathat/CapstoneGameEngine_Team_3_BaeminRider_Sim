using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // Design doc 8.9: a dug junction with exposed strata, a broken rim, scorched asphalt and a partly buried meteor.
    // All terrain/road clones are restored with the site; permanent art never changes the closure or recovery rules.
    [DefaultExecutionOrder(1100)]
    public sealed class MeteorCrater : MonoBehaviour
    {
        private const int Segments = 48;
        private const int Rings = 12;
        // Matches MeteorSite's walls: only the rider collides with this layer.
        private const int RiderOnlyLayer = 8;
        private const int CrackCount = 10;
        private const float BowlLip = 0.16f;
        private const int VertexBatch = 8192;
        private const int IndexBatch = 12288;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly Color Dirt = new Color(0.19f, 0.14f, 0.10f, 1f);
        private static readonly Color Rock = new Color(0.30f, 0.24f, 0.18f, 1f);
        private static readonly Color Soot = new Color(0.06f, 0.05f, 0.04f, 1f);
        private static readonly Color Asphalt = new Color(0.16f, 0.17f, 0.18f, 1f);

        private sealed class Dug
        {
            public MeshFilter filter;
            public MeshCollider collider;
            public Mesh originalFilter;
            public Mesh originalCollider;
            public Mesh clone;
        }

        private struct BakeJob : IJob
        {
            public EntityId mesh;
            public bool convex;
            public MeshColliderCookingOptions options;

            public void Execute() => Physics.BakeMesh(mesh, convex, options);
        }

        // A small patch of the prepared ground, used to sample the exact deformed triangles without changing the
        // live collider during the warning. Buildings, cars and other scene colliders cannot affect these heights.
        private struct SurfaceTriangle
        {
            public Vector3 a, b, c;
            public Vector2 min, max;

            public bool Height(Vector2 point, out float y)
            {
                y = 0f;
                if (point.x < min.x || point.x > max.x || point.y < min.y || point.y > max.y) return false;
                float determinant = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(determinant) < 1e-6f) return false;
                float u = ((b.z - c.z) * (point.x - c.x) + (c.x - b.x) * (point.y - c.z)) / determinant;
                float v = ((c.z - a.z) * (point.x - c.x) + (a.x - c.x) * (point.y - c.z)) / determinant;
                if (u < -0.0001f || v < -0.0001f || u + v > 1.0001f) return false;
                y = u * a.y + v * b.y + (1f - u - v) * c.y;
                return true;
            }
        }

        private MeteorStrikeSettings settings;
        private Vector3 centre;
        private float groundY;
        private float radius;
        private float depth;
        private float rimWidth;
        private float rimHeight;
        private Mesh craterMesh;
        private MeshCollider bowlCollider;
        private MeteorGround ground;
        private MeteorPreparationBudget budget;
        private readonly MeteorMeshCopy meshCopy = new MeteorMeshCopy();
        private Material craterMaterial;
        private Material rockMaterial;
        private Material sootMaterial;
        private Material embeddedMaterial;
        private Mesh scorchMesh, rubbleMesh, embeddedMesh;
        private Vector2[] outline;
        private List<Vector3> profile;
        private float noiseOffset;
        private float coolingStartedAt;
        private bool cooling;
        private bool applied;
        private bool mudTerrainLocked;
        private readonly List<MeshRenderer> hiddenMud = new List<MeshRenderer>();
        private bool released;
        private bool baking;
        private JobHandle bakeHandle;
        private readonly List<SurfaceTriangle> preparedSurface = new List<SurfaceTriangle>();
        private readonly List<Renderer> curvedRenderers = new List<Renderer>(14);
        private readonly List<Dug> dug = new List<Dug>();

        internal IEnumerator Prepare(Vector3 siteCentre, Vector2[] blocked, MeteorStrikeSettings craterSettings, MeteorGround siteGround, MeteorPreparationBudget preparationBudget)
        {
            settings = craterSettings;
            WetMudTerrain.Lock(gameObject.scene);
            mudTerrainLocked = true;
            centre = siteCentre;
            outline = blocked;
            ground = siteGround;
            budget = preparationBudget;
            noiseOffset = Mathf.Repeat(centre.x * 0.173f + centre.z * 0.319f, 100f);
            radius = Mathf.Max(2f, settings.CraterRadius);
            if (blocked != null && blocked.Length >= 3)
                radius = Mathf.Min(radius, Mathf.Max(0.5f, DistanceToPolygon(Flat(centre), blocked) - 0.8f));
            depth = settings.CraterDepth;
            rimWidth = settings.CraterRimWidth;
            rimHeight = settings.CraterRimHeight;
            groundY = GroundY(new Vector2(centre.x, centre.z));
            BuildMaterials();
            if (budget.Exhausted) yield return null;
            yield return PrepareGroundAndRoads();
            // Sample the prepared triangles, so the art matches the future dug surface before it is applied.
            yield return BuildBowl();
            yield return BuildScorch();
            BuildDebris();
            if (budget.Exhausted) yield return null;
            BuildCracks();
            if (budget.Exhausted) yield return null;
            BuildEmbeddedMeteor();
            preparedSurface.Clear();
        }

        // Only swaps prepared references at impact: no vertex work, normal recalculation or mesh baking here.
        public void Apply()
        {
            if (applied || released) return;
            applied = true;
            WetMudHazard.HideUnderCrater(gameObject.scene, centre, radius + rimWidth, hiddenMud);
            foreach (var entry in dug)
            {
                if (entry.filter != null) entry.filter.sharedMesh = entry.clone;
                if (entry.collider != null) entry.collider.sharedMesh = entry.clone;
            }
            coolingStartedAt = Time.time;
            cooling = embeddedMaterial != null;
        }

        private void BuildMaterials()
        {
            craterMaterial = MakeMaterial(Color.white);
            rockMaterial = MakeMaterial(Color.white);
            sootMaterial = MakeMaterial(Color.white, true);
        }

        private Material MakeMaterial(Color color, bool transparent = false)
        {
            // MeteorSky already supports vertex colours, heat masks, transparency and the world's curvature.
            var material = new Material(settings.SkyMaterial) { hideFlags = HideFlags.DontSave };
            material.SetColor(BaseColor, color);
            material.SetColor(EmissionColor, Color.black);
            material.SetColor("_LeadingHeatColor", Color.black);
            material.SetFloat("_CurveShare", 1f);
            material.SetFloat("_VertexHeat", 0f);
            material.SetFloat("_Lit", transparent ? 0f : 1f);
            material.SetFloat("_TrailFeather", 0f);
            material.SetFloat("_RoundParticle", 0f);
            material.SetFloat("_SrcBlend", (float)(transparent ? BlendMode.SrcAlpha : BlendMode.One));
            material.SetFloat("_DstBlend", (float)(transparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            material.SetFloat("_ZWrite", transparent ? 0f : 1f);
            material.SetOverrideTag("RenderType", transparent ? "Transparent" : "Opaque");
            material.renderQueue = (int)(transparent ? RenderQueue.Transparent : RenderQueue.Geometry);
            return material;
        }

        private void Update()
        {
            if (!cooling) return;
            float heat = 1f - Mathf.Clamp01((Time.time - coolingStartedAt) / settings.CraterCoolingSeconds);
            embeddedMaterial.SetColor(EmissionColor, Color.white * (settings.CraterEmbeddedEmission * heat * heat));
            embeddedMaterial.SetColor(BaseColor, Color.Lerp(new Color(0.32f, 0.3f, 0.28f), Color.white, heat));
            if (heat <= 0f) cooling = false;
        }

        private void LateUpdate()
        {
            foreach (var renderer in curvedRenderers)
            {
                renderer.ResetBounds();
                var bounds = renderer.bounds;
                var min = bounds.min; var max = bounds.max;
                bounds.Encapsulate(CurvedWorld.Bend(new Vector3(min.x, min.y, min.z)));
                bounds.Encapsulate(CurvedWorld.Bend(new Vector3(min.x, min.y, max.z)));
                bounds.Encapsulate(CurvedWorld.Bend(new Vector3(max.x, min.y, min.z)));
                bounds.Encapsulate(CurvedWorld.Bend(new Vector3(max.x, min.y, max.z)));
                renderer.bounds = bounds;
            }
        }

        // The visible dirt follows the actual dug terrain, with exposed strata and a jagged rim meeting the road.
        private IEnumerator BuildBowl()
        {
            var vertices = new List<Vector3>((Rings + 4) * Segments + 1);
            var uvs = new List<Vector2>((Rings + 4) * Segments + 1);
            var colors = new List<Color>((Rings + 4) * Segments + 1);
            var triangles = new List<int>((Rings + 3) * Segments * 6);
            vertices.Add(new Vector3(0f, GroundY(Flat(centre)) - groundY + BowlLip, 0f));
            uvs.Add(new Vector2(0.5f, 0.5f));
            colors.Add(Soot);

            for (int ring = 1; ring <= Rings; ring++)
            {
                float r = radius * ring / Rings;
                for (int i = 0; i < Segments; i++)
                {
                    float angle = i * Mathf.PI * 2f / Segments;
                    float x = Mathf.Cos(angle) * r, z = Mathf.Sin(angle) * r;
                    float y = GroundY(new Vector2(centre.x + x, centre.z + z)) - groundY + BowlLip;
                    y += Noise(angle, 7f, ring) * settings.CraterRimRoughness * 0.12f * (1f - r / radius);
                    vertices.Add(new Vector3(x, y, z));
                    uvs.Add(new Vector2(0.5f + Mathf.Cos(angle) * 0.5f * r / radius, 0.5f + Mathf.Sin(angle) * 0.5f * r / radius));
                    colors.Add(SoilColor(r / radius, angle));
                }
                if (budget.Exhausted) yield return null;
            }

            // A raised, jagged lip just outside the bowl. It follows the original ground height at each vertex.
            AddGroundRing(vertices, uvs, colors, 0);
            if (budget.Exhausted) yield return null;
            // The outer edge sits at the surface; the skirt sinks slightly into it so no gap shows from a low angle.
            AddGroundRing(vertices, uvs, colors, 1);
            if (budget.Exhausted) yield return null;
            AddGroundRing(vertices, uvs, colors, 2);
            if (budget.Exhausted) yield return null;

            for (int i = 0; i < Segments; i++)
            {
                int j = (i + 1) % Segments;
                // Centre fan to ring 1.
                triangles.Add(0); triangles.Add(1 + j); triangles.Add(1 + i);
            }
            for (int ring = 1; ring <= Rings - 1; ring++)
            {
                int inner = 1 + (ring - 1) * Segments;
                int outer = inner + Segments;
                for (int i = 0; i < Segments; i++)
                {
                    int j = (i + 1) % Segments;
                    triangles.Add(inner + i); triangles.Add(outer + j); triangles.Add(outer + i);
                    triangles.Add(inner + i); triangles.Add(inner + j); triangles.Add(outer + j);
                }
            }
            // Rings 1..Rings are the bowl, then the three extra rings follow at the same stride.
            for (int ring = Rings; ring <= Rings + 2; ring++)
            {
                int inner = 1 + (ring - 1) * Segments;
                int outer = inner + Segments;
                if (outer + Segments - 1 >= vertices.Count) break;
                for (int i = 0; i < Segments; i++)
                {
                    int j = (i + 1) % Segments;
                    triangles.Add(inner + i); triangles.Add(outer + j); triangles.Add(outer + i);
                    triangles.Add(inner + i); triangles.Add(inner + j); triangles.Add(outer + j);
                }
            }
            profile = vertices;
            craterMesh = FlatMesh("MeteorCraterStrata", vertices, uvs, colors, triangles);
            var bowl = AddMesh("CraterBowl", craterMesh, craterMaterial);
            bowl.localPosition = new Vector3(0f, groundY - centre.y, 0f);
            // The bowl stays visible on the default layer, but its collider is rider-only (layer 8) like the site
            // walls, so traffic, walkers and hazards do not treat the crater as an obstacle. It turns on with the
            // walls after the reveal delay.
            var colliderObject = new GameObject("CraterBowlCollider");
            colliderObject.layer = RiderOnlyLayer;
            colliderObject.transform.SetParent(bowl, false);
            bowlCollider = colliderObject.AddComponent<MeshCollider>();
            bowlCollider.sharedMesh = craterMesh;
            bowlCollider.enabled = false;
        }

        private void AddGroundRing(List<Vector3> vertices, List<Vector2> uvs, List<Color> colors, int ring)
        {
            for (int i = 0; i < Segments; i++)
            {
                float angle = i * Mathf.PI * 2f / Segments;
                float edge = RimOuterRadius(angle);
                float r = ring == 0 ? Mathf.Lerp(radius, edge, 0.35f) : ring == 1 ? edge : Mathf.Min(edge + 0.35f, SiteReach(angle));
                float lift = ring == 0 ? rimHeight * (1f + (Noise(angle, 8f, 5f) * 2f - 1f) * settings.CraterRimRoughness * 2f)
                    : ring == 1 ? 0.04f : -0.1f;
                float x = Mathf.Cos(angle) * r;
                float z = Mathf.Sin(angle) * r;
                float y = GroundY(new Vector2(centre.x + x, centre.z + z)) - groundY + lift;
                vertices.Add(new Vector3(x, y, z));
                uvs.Add(new Vector2(0.5f + Mathf.Cos(angle) * 0.5f, 0.5f + Mathf.Sin(angle) * 0.5f));
                var color = Color.Lerp(Rock, Asphalt, Noise(angle, 5f, 11f));
                colors.Add(ring == 2 ? Asphalt : color);
            }
        }

        private Color SoilColor(float distance, float angle)
        {
            float band = distance + (Noise(angle, 3f, 14f) - 0.5f) * 0.1f;
            Color color = band < 0.28f ? Soot : band < 0.48f ? Dirt : band < 0.68f ? Rock : band < 0.86f
                ? new Color(0.39f, 0.29f, 0.19f) : Asphalt;
            color *= 0.85f + Noise(angle, 10f, distance * 8f) * 0.3f;
            color.a = 1f;
            return color;
        }

        private float Noise(float angle, float frequency, float salt)
            => Mathf.PerlinNoise(Mathf.Cos(angle) * frequency + noiseOffset, Mathf.Sin(angle) * frequency + noiseOffset + salt);

        private float RimOuterRadius(float angle)
            => Mathf.Min(radius + rimWidth * (1f + (Noise(angle, 5f, 2f) * 2f - 1f) * settings.CraterRimRoughness), SiteReach(angle));

        private float SiteReach(float angle)
        {
            if (outline == null || outline.Length < 3) return radius + rimWidth + settings.CraterScorchWidth + 7f;
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float reach = float.PositiveInfinity;
            for (int i = 0; i < outline.Length; i++)
            {
                var offset = outline[i] - Flat(centre);
                var edge = outline[(i + 1) % outline.Length] - outline[i];
                float cross = direction.x * edge.y - direction.y * edge.x;
                if (Mathf.Abs(cross) < 0.0001f) continue;
                float ray = (offset.x * edge.y - offset.y * edge.x) / cross;
                float along = (offset.x * direction.y - offset.y * direction.x) / cross;
                if (ray >= 0f && along >= 0f && along <= 1f) reach = Mathf.Min(reach, ray);
            }
            return float.IsInfinity(reach) ? radius + rimWidth : Mathf.Max(radius, reach - 0.2f);
        }

        private Transform AddMesh(string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            Register(renderer);
            return go.transform;
        }

        private void Register(Renderer renderer)
        {
            renderer.allowOcclusionWhenDynamic = false;
            curvedRenderers.Add(renderer);
        }

        private static Mesh FlatMesh(string name, List<Vector3> vertices, List<Vector2> uvs, List<Color> colors, List<int> triangles)
        {
            var flatVertices = new Vector3[triangles.Count];
            var flatUvs = new Vector2[triangles.Count];
            var flatColors = new Color[triangles.Count];
            var indices = new int[triangles.Count];
            for (int i = 0; i < triangles.Count; i++)
            {
                int source = triangles[i];
                flatVertices[i] = vertices[source]; flatUvs[i] = uvs[source]; flatColors[i] = colors[source]; indices[i] = i;
            }
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.vertices = flatVertices; mesh.uv = flatUvs; mesh.colors = flatColors; mesh.triangles = indices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private IEnumerator BuildScorch()
        {
            if (settings.CraterScorchWidth <= 0f) yield break;
            var vertices = new List<Vector3>(Segments * 3);
            var uvs = new List<Vector2>(Segments * 3);
            var colors = new List<Color>(Segments * 3);
            var triangles = new List<int>(Segments * 12);
            for (int ring = 0; ring < 3; ring++)
            {
                float t = ring * 0.5f;
                for (int i = 0; i < Segments; i++)
                {
                    float angle = i * Mathf.PI * 2f / Segments;
                    float inner = Mathf.Min(RimOuterRadius(angle) + 0.05f, SiteReach(angle));
                    float outer = Mathf.Min(inner + settings.CraterScorchWidth * (0.7f + Noise(angle, 4f, 25f) * 0.6f), SiteReach(angle));
                    float r = Mathf.Lerp(inner, outer, t);
                    var point = new Vector2(Mathf.Cos(angle) * r, Mathf.Sin(angle) * r);
                    vertices.Add(new Vector3(point.x, GroundY(Flat(centre) + point) - centre.y + 0.06f, point.y));
                    uvs.Add(new Vector2(t, i / (float)Segments));
                    var color = Soot;
                    color.a = (1f - t) * (0.55f + Noise(angle, 7f, 28f) * 0.25f);
                    colors.Add(color);
                }
                if (budget.Exhausted) yield return null;
            }
            for (int ring = 0; ring < 2; ring++) for (int i = 0; i < Segments; i++)
            {
                int a = ring * Segments + i, b = ring * Segments + (i + 1) % Segments;
                triangles.Add(a); triangles.Add(b + Segments); triangles.Add(a + Segments);
                triangles.Add(a); triangles.Add(b); triangles.Add(b + Segments);
            }
            scorchMesh = FlatMesh("MeteorScorch", vertices, uvs, colors, triangles);
            AddMesh("CraterScorch", scorchMesh, sootMaterial);
        }

        // Clones the visible ground mesh (and any separate road mesh over the site), then lowers their vertices into
        // the bowl profile. Only readable meshes are touched; the expanded map's roads are painted into its ground mesh.
        private IEnumerator PrepareGroundAndRoads()
        {
            var seen = new HashSet<Mesh>();
            // The visible map is the active Myeongji ground mesh (Ground_Expanded); the old DistrictGround chunks belong
            // to the inactive legacy world and must not be touched. Active-only finds the ground the player sees.
            foreach (var collider in FindObjectsByType<MeshCollider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (collider == null || !MeteorGround.IsGround(collider.name)) continue;
                var source = collider.sharedMesh;
                if (source == null || !source.isReadable || source.vertexCount == 0) continue;
                if (!Touches(source, collider.transform)) continue;
                if (!seen.Add(source)) continue;
                var filter = collider.GetComponent<MeshFilter>();
                var clone = NewClone(source);
                var entry = new Dug
                {
                    filter = filter, collider = collider, clone = clone,
                    originalFilter = filter != null ? filter.sharedMesh : null,
                    originalCollider = collider.sharedMesh,
                };
                dug.Add(entry);
                yield return meshCopy.Copy(source, clone, budget);
                if (budget.Exhausted) yield return null;
                var vertices = clone.vertices;
                var changedVertices = new bool[vertices.Length];
                var bounds = clone.bounds;
                var local = collider.transform.InverseTransformPoint(new Vector3(centre.x, 0f, centre.z));
                bool changed = false;
                for (int i = 0; i < vertices.Length; i++)
                {
                    if (i > 0 && i % VertexBatch == 0 && budget.Exhausted) yield return null;
                    float dx = vertices[i].x - local.x;
                    float dz = vertices[i].z - local.z;
                    float distance = Mathf.Sqrt(dx * dx + dz * dz);
                    if (distance >= radius) continue;
                    float t = 1f - distance / radius;
                    vertices[i].y -= depth * t * t + 0.4f * t;
                    changedVertices[i] = true;
                    bounds.Encapsulate(vertices[i]);
                    changed = true;
                }
                if (!changed) { dug.Remove(entry); Destroy(clone); continue; }
                clone.SetVertices(vertices, 0, vertices.Length, MeshUpdateFlags.DontRecalculateBounds);
                clone.bounds = bounds;
                var indices = clone.triangles;
                yield return FinishDeformedClone(clone, vertices, indices, changedVertices);
                if (collider == ground.Collider) yield return CollectPreparedSurface(indices, vertices, collider.transform);
                // Bake on a worker, keeping the exact live collider options so assignment can reuse the baked data.
                // The clone is owned by this component and is never changed or destroyed while the job is running.
                yield return Bake(clone, collider);
            }

            foreach (var road in FindObjectsByType<RoadSurface>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                var filter = road.GetComponent<MeshFilter>();
                var source = filter != null ? filter.sharedMesh : null;
                if (source == null || !source.isReadable || source.vertexCount == 0 || !seen.Add(source)) continue;
                if (!Touches(source, road.transform)) continue;
                var clone = NewClone(source);
                var entry = new Dug { filter = filter, originalFilter = filter.sharedMesh, clone = clone };
                dug.Add(entry);
                yield return meshCopy.Copy(source, clone, budget);
                if (budget.Exhausted) yield return null;
                var vertices = clone.vertices;
                var changedVertices = new bool[vertices.Length];
                var bounds = clone.bounds;
                var local = road.transform.InverseTransformPoint(new Vector3(centre.x, 0f, centre.z));
                bool changed = false;
                for (int i = 0; i < vertices.Length; i++)
                {
                    if (i > 0 && i % VertexBatch == 0 && budget.Exhausted) yield return null;
                    float dx = vertices[i].x - local.x;
                    float dz = vertices[i].z - local.z;
                    float distance = Mathf.Sqrt(dx * dx + dz * dz);
                    if (distance > radius + rimWidth) continue;
                    float drop;
                    if (distance < radius)
                    {
                        float t = 1f - distance / radius;
                        drop = depth * t * t + 0.9f * t;
                    }
                    else
                    {
                        // Lower the road under the raised lip so the dirt bowl always covers the asphalt.
                        float t = 1f - (distance - radius) / Mathf.Max(0.01f, rimWidth);
                        drop = 0.9f * t;
                    }
                    if (drop <= 0f) continue;
                    vertices[i].y -= drop;
                    changedVertices[i] = true;
                    bounds.Encapsulate(vertices[i]);
                    changed = true;
                }
                if (!changed) { dug.Remove(entry); Destroy(clone); continue; }
                clone.SetVertices(vertices, 0, vertices.Length, MeshUpdateFlags.DontRecalculateBounds);
                clone.bounds = bounds;
                yield return FinishDeformedClone(clone, vertices, clone.triangles, changedVertices);
            }

            yield return PrepareMarkings();
        }

        private IEnumerator Bake(Mesh mesh, MeshCollider collider)
        {
            bakeHandle = new BakeJob
            {
                mesh = mesh.GetEntityId(), convex = collider.convex, options = collider.cookingOptions,
            }.Schedule();
            baking = true;
            JobHandle.ScheduleBatchedJobs();
            while (!bakeHandle.IsCompleted) yield return null;
            bakeHandle.Complete();
            baking = false;
        }

        private IEnumerator CollectPreparedSurface(int[] indices, Vector3[] vertices, Transform groundTransform)
        {
            var matrix = groundTransform.localToWorldMatrix;
            float reach = radius + rimWidth + settings.CraterScorchWidth + 2f;
            var patchMin = Flat(centre) - Vector2.one * reach;
            var patchMax = Flat(centre) + Vector2.one * reach;
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                if (i > 0 && i % IndexBatch == 0 && budget.Exhausted) yield return null;
                var a = matrix.MultiplyPoint3x4(vertices[indices[i]]);
                var b = matrix.MultiplyPoint3x4(vertices[indices[i + 1]]);
                var c = matrix.MultiplyPoint3x4(vertices[indices[i + 2]]);
                var min = Vector2.Min(Flat(a), Vector2.Min(Flat(b), Flat(c)));
                var max = Vector2.Max(Flat(a), Vector2.Max(Flat(b), Flat(c)));
                if (max.x < patchMin.x || max.y < patchMin.y || min.x > patchMax.x || min.y > patchMax.y) continue;
                if (Vector3.Cross(b - a, c - a).y <= 0f) continue;
                preparedSurface.Add(new SurfaceTriangle { a = a, b = b, c = c, min = min, max = max });
            }
        }

        // Road paint is a separate mesh over the ground. Remove the paint triangles over the crater instead of
        // lowering them, so white lines do not lie across the dirt bowl.
        private IEnumerator PrepareMarkings()
        {
            foreach (var filter in FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (filter == null || filter.name.IndexOf("Marking", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var source = filter.sharedMesh;
                if (source == null || !source.isReadable || source.vertexCount == 0 || !Touches(source, filter.transform)) continue;
                var clone = NewClone(source);
                var entry = new Dug { filter = filter, originalFilter = filter.sharedMesh, clone = clone };
                dug.Add(entry);
                yield return meshCopy.Copy(source, clone, budget);
                if (budget.Exhausted) yield return null;
                var vertices = clone.vertices;
                var local = filter.transform.InverseTransformPoint(new Vector3(centre.x, 0f, centre.z));
                float paintRadius = radius + rimWidth * 0.5f;
                float paintRadiusSqr = paintRadius * paintRadius;
                int removed = 0;
                for (int submesh = 0; submesh < clone.subMeshCount; submesh++)
                {
                    var triangles = clone.GetTriangles(submesh);
                    var kept = new List<int>(triangles.Length);
                    for (int i = 0; i + 2 < triangles.Length; i += 3)
                    {
                        if (i > 0 && i % IndexBatch == 0 && budget.Exhausted) yield return null;
                        bool inside = false;
                        for (int corner = 0; corner < 3; corner++)
                        {
                            var vertex = vertices[triangles[i + corner]];
                            float dx = vertex.x - local.x;
                            float dz = vertex.z - local.z;
                            if (dx * dx + dz * dz < paintRadiusSqr) { inside = true; break; }
                        }
                        if (inside) { removed++; continue; }
                        kept.Add(triangles[i]); kept.Add(triangles[i + 1]); kept.Add(triangles[i + 2]);
                    }
                    clone.SetTriangles(kept, submesh, false);
                }
                if (removed == 0) { dug.Remove(entry); Destroy(clone); continue; }
                // Removing paint faces does not change their positions or normals.
                clone.name += "_Crater";
                clone.UploadMeshData(false);
                if (budget.Exhausted) yield return null;
            }
        }

        private bool Touches(Mesh mesh, Transform transform)
        {
            var local = transform.InverseTransformPoint(centre);
            var point = new Vector3(local.x, mesh.bounds.center.y, local.z);
            float reach = radius + rimWidth + 2f;
            return mesh.bounds.SqrDistance(point) <= reach * reach;
        }

        private static Mesh NewClone(Mesh source)
            => new Mesh { name = source.name, hideFlags = HideFlags.DontSave, indexFormat = source.indexFormat };

        private IEnumerator FinishDeformedClone(Mesh mesh, Vector3[] vertices, int[] indices, bool[] changed)
        {
            var normals = mesh.normals;
            var affected = new bool[vertices.Length];
            if (normals.Length != vertices.Length)
            {
                normals = new Vector3[vertices.Length];
                for (int i = 0; i < affected.Length; i++) affected[i] = true;
            }
            else
            {
                // Include all corners of changed faces, then sum their other neighbouring faces as well. Normals
                // elsewhere retain the original art instead of recalculating the entire neighbourhood mesh.
                for (int i = 0; i + 2 < indices.Length; i += 3)
                {
                    if (i > 0 && i % IndexBatch == 0 && budget.Exhausted) yield return null;
                    int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                    if (changed[a] || changed[b] || changed[c]) affected[a] = affected[b] = affected[c] = true;
                }
            }
            for (int i = 0; i < normals.Length; i++)
            {
                if (i > 0 && i % VertexBatch == 0 && budget.Exhausted) yield return null;
                if (affected[i]) normals[i] = Vector3.zero;
            }
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                if (i > 0 && i % IndexBatch == 0 && budget.Exhausted) yield return null;
                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                if (!affected[a] && !affected[b] && !affected[c]) continue;
                var normal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                if (affected[a]) normals[a] += normal;
                if (affected[b]) normals[b] += normal;
                if (affected[c]) normals[c] += normal;
            }
            for (int i = 0; i < normals.Length; i++)
            {
                if (i > 0 && i % VertexBatch == 0 && budget.Exhausted) yield return null;
                if (affected[i]) normals[i] = normals[i].normalized;
            }
            mesh.SetNormals(normals, 0, normals.Length, MeshUpdateFlags.DontRecalculateBounds);
            mesh.name += "_Crater";
            // Upload before impact, retaining readable data for the collision bake and restoration.
            mesh.UploadMeshData(false);
            if (budget.Exhausted) yield return null;
        }

        private void BuildDebris()
        {
            if (settings.DebrisCount <= 0) return;
            var random = new System.Random(Mathf.RoundToInt(centre.x * 31f + centre.z * 17f));
            var fragment = MeteorRockMesh.BuildFragment();
            var combine = new List<CombineInstance>(settings.DebrisCount);
            for (int i = 0; i < settings.DebrisCount; i++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float size = 0.3f + (float)random.NextDouble() * 0.65f;
                if (i % 6 == 0) size *= 1.9f;
                size = Mathf.Min(size, radius * 0.2f);
                float distance = i % 6 == 0 ? RimOuterRadius(angle) - rimWidth * 0.12f
                    : radius * (0.62f + 0.5f * (float)random.NextDouble());
                distance = Mathf.Min(distance, Mathf.Max(0f, SiteReach(angle) - size * 1.5f));
                float x = Mathf.Cos(angle) * distance;
                float z = Mathf.Sin(angle) * distance;
                if (outline != null && outline.Length >= 3)
                    size = Mathf.Min(size, Mathf.Max(0f, DistanceToPolygon(new Vector2(centre.x + x, centre.z + z), outline) - 0.15f) / 1.5f);
                if (size < 0.08f) continue;
                var rotation = Quaternion.Euler((float)random.NextDouble() * 40f - 20f, (float)random.NextDouble() * 360f, (float)random.NextDouble() * 40f - 20f);
                var position = new Vector3(x, SurfaceAt(new Vector2(x, z)) - centre.y + size * 0.1f, z);
                var scale = new Vector3(size, size * (i % 6 == 0 ? 0.28f : 0.55f), size * 1.15f);
                combine.Add(new CombineInstance { mesh = fragment, transform = Matrix4x4.TRS(position, rotation, scale) });
            }
            if (combine.Count == 0) { Destroy(fragment); return; }
            rubbleMesh = new Mesh { name = "MeteorCraterRubble", hideFlags = HideFlags.DontSave };
            rubbleMesh.CombineMeshes(combine.ToArray(), true, true);
            var vertices = rubbleMesh.vertices;
            var colors = rubbleMesh.colors;
            for (int i = 0; i < colors.Length; i++)
            {
                float distance = new Vector2(vertices[i].x, vertices[i].z).magnitude / radius;
                colors[i] *= Color.Lerp(Rock, Asphalt, Mathf.InverseLerp(0.78f, 1f, distance));
                colors[i].a = 1f;
            }
            rubbleMesh.colors = colors;
            AddMesh("CraterRubble", rubbleMesh, rockMaterial);
            Destroy(fragment);
        }

        // Interpolate the visible profile, rather than using a second, conflicting analytic bowl for prop placement.
        private float SurfaceAt(Vector2 point)
        {
            float angle = Mathf.Repeat(Mathf.Atan2(point.y, point.x), Mathf.PI * 2f) / (Mathf.PI * 2f) * Segments;
            int sector = Mathf.FloorToInt(angle);
            float mix = angle - sector;
            sector %= Segments;
            float distance = point.magnitude;
            var inner = profile[0];
            for (int ring = 1; ring <= Rings + 3; ring++)
            {
                int index = 1 + (ring - 1) * Segments;
                var outer = Vector3.Lerp(profile[index + sector], profile[index + (sector + 1) % Segments], mix);
                float outerRadius = new Vector2(outer.x, outer.z).magnitude;
                if (distance <= outerRadius)
                {
                    float innerRadius = new Vector2(inner.x, inner.z).magnitude;
                    return groundY + Mathf.Lerp(inner.y, outer.y, Mathf.InverseLerp(innerRadius, outerRadius, distance));
                }
                inner = outer;
            }
            return GroundY(Flat(centre) + point);
        }

        private void BuildEmbeddedMeteor()
        {
            float size = Mathf.Min(settings.CraterEmbeddedRadius, radius * 0.42f);
            if (size < 0.05f) return;
            int seed = Mathf.RoundToInt(centre.x * 100f) ^ (Mathf.RoundToInt(centre.z * 100f) * 397);
            embeddedMesh = MeteorRockMesh.Build(settings, seed);
            embeddedMaterial = MakeMaterial(Color.white);
            embeddedMaterial.SetFloat("_VertexHeat", 1f);
            embeddedMaterial.SetColor(EmissionColor, Color.white * settings.CraterEmbeddedEmission);
            var rock = AddMesh("EmbeddedMeteor", embeddedMesh, embeddedMaterial);
            var point = new Vector2(-radius * 0.08f, radius * 0.06f);
            rock.localPosition = new Vector3(point.x, SurfaceAt(point) - centre.y + size * 0.25f, point.y);
            rock.localRotation = Quaternion.Euler(24f, 37f, -18f);
            rock.localScale = Vector3.one * size;
        }

        private void BuildCracks()
        {
            if (sootMaterial == null) return;
            var random = new System.Random(Mathf.RoundToInt(centre.x * 13f + centre.z * 71f));
            for (int i = 0; i < CrackCount; i++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float start = RimOuterRadius(angle) + 0.05f;
                float length = Mathf.Min(2.5f + (float)random.NextDouble() * 4.5f, SiteReach(angle) - start);
                if (length < 0.35f) continue;
                var go = new GameObject("CraterCrack");
                go.transform.SetParent(transform, false);
                go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                var line = go.AddComponent<LineRenderer>();
                line.sharedMaterial = sootMaterial;
                line.useWorldSpace = true;
                line.positionCount = 3;
                line.alignment = LineAlignment.TransformZ;
                line.textureMode = LineTextureMode.Stretch;
                line.numCapVertices = 0;
                line.numCornerVertices = 0;
                line.startWidth = 0.18f;
                line.endWidth = 0.03f;
                line.startColor = new Color(Soot.r, Soot.g, Soot.b, 0.85f);
                line.endColor = new Color(Soot.r, Soot.g, Soot.b, 0f);
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                Register(line);
                float bend = ((float)random.NextDouble() - 0.5f) * 0.45f;
                for (int p = 0; p < 3; p++)
                {
                    float d = start + length * p / 2f;
                    float a = angle + bend * (p - 1);
                    d = Mathf.Min(d, SiteReach(a));
                    var point = new Vector2(centre.x + Mathf.Cos(a) * d, centre.z + Mathf.Sin(a) * d);
                    line.SetPosition(p, new Vector3(point.x, GroundY(point) + 0.05f, point.y));
                }
            }
        }

        private float GroundY(Vector2 point)
        {
            float preparedY = float.NegativeInfinity;
            foreach (var triangle in preparedSurface)
                if (triangle.Height(point, out float sampleY)) preparedY = Mathf.Max(preparedY, sampleY);
            if (!float.IsNegativeInfinity(preparedY)) return preparedY;
            return ground.Height(point, centre.y);
        }

        private static float DistanceToPolygon(Vector2 point, Vector2[] polygon)
        {
            float best = float.PositiveInfinity;
            for (int i = 0; i < polygon.Length; i++)
                best = Mathf.Min(best, DistanceToSegment(point, polygon[i], polygon[(i + 1) % polygon.Length]));
            return best;
        }

        private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
        {
            var delta = b - a;
            float length = delta.sqrMagnitude;
            if (length < 1e-6f) return Vector2.Distance(point, a);
            float t = Mathf.Clamp01(Vector2.Dot(point - a, delta) / length);
            return Vector2.Distance(point, a + delta * t);
        }

        private static Vector2 Flat(Vector3 value) => new Vector2(value.x, value.z);

        // The site turns this on with its walls, after the rider has had time to leave the intersection.
        public void SetSolid(bool solid)
        {
            if (bowlCollider != null) bowlCollider.enabled = solid;
        }

        // Put the original ground and road meshes back. Also callable by an editor probe before the component is
        // destroyed, so the dig/restore pair can be checked without entering play mode.
        public void Restore()
        {
            if (bowlCollider != null) bowlCollider.sharedMesh = null;
            if (!applied) return;
            foreach (var entry in dug)
            {
                if (entry.filter != null && entry.filter.sharedMesh == entry.clone) entry.filter.sharedMesh = entry.originalFilter;
                if (entry.collider != null && entry.collider.sharedMesh == entry.clone) entry.collider.sharedMesh = entry.originalCollider;
            }
            foreach (var renderer in hiddenMud)
                if (renderer != null) renderer.enabled = true;
            hiddenMud.Clear();
            applied = false;
        }

        public void Release()
        {
            if (released) return;
            released = true;
            // A cancelled warning can own an in-flight bake. Finish it before freeing any of its mesh data.
            if (baking) { bakeHandle.Complete(); baking = false; }
            meshCopy.Dispose();
            Restore();
            if (mudTerrainLocked)
            {
                WetMudTerrain.Unlock(gameObject.scene);
                mudTerrainLocked = false;
            }
            foreach (var entry in dug)
                if (entry.clone != null) Destroy(entry.clone);
            dug.Clear();
            preparedSurface.Clear();
            curvedRenderers.Clear();
            if (craterMesh != null) Destroy(craterMesh);
            if (craterMaterial != null) Destroy(craterMaterial);
            if (rockMaterial != null) Destroy(rockMaterial);
            if (sootMaterial != null) Destroy(sootMaterial);
            if (embeddedMaterial != null) Destroy(embeddedMaterial);
            if (scorchMesh != null) Destroy(scorchMesh);
            if (rubbleMesh != null) Destroy(rubbleMesh);
            if (embeddedMesh != null) Destroy(embeddedMesh);
        }

        private void OnDestroy() => Release();
    }
}
