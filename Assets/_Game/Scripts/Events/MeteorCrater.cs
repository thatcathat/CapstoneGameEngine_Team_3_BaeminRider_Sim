using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // C of design doc 8.9, second pass: a crater that really digs into the junction. The terrain chunks and the road
    // meshes above them are cloned and lowered around the site, then a dirt bowl with a raised, broken rim, debris and
    // cracks is laid over the hole. The original meshes are put back when the site is cleared (the next day's scene
    // reload or the site's own destruction), so nothing stays dug for the rest of the run.
    public sealed class MeteorCrater : MonoBehaviour
    {
        private const int Segments = 48;
        private const int Rings = 12;
        // Matches MeteorSite's walls: only the rider collides with this layer.
        private const int RiderOnlyLayer = 8;
        private const int CrackCount = 10;
        private const float BowlLip = 0.16f;
        private const string CurvedLitShader = "DeliveryRider/Curved Lit";
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly Color Dirt = new Color(0.19f, 0.14f, 0.10f, 1f);
        private static readonly Color Rock = new Color(0.30f, 0.24f, 0.18f, 1f);
        private static readonly Color Soot = new Color(0.06f, 0.05f, 0.04f, 1f);

        private sealed class Dug
        {
            public MeshFilter filter;
            public MeshCollider collider;
            public Mesh originalFilter;
            public Mesh originalCollider;
            public Mesh clone;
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
        private MeshCollider groundCollider;
        private Material craterMaterial;
        private Material rockMaterial;
        private Material sootMaterial;
        private readonly List<Dug> dug = new List<Dug>();

        public void Build(Vector3 siteCentre, Vector2[] blocked, MeteorStrikeSettings craterSettings)
        {
            settings = craterSettings;
            centre = siteCentre;
            radius = Mathf.Max(2f, settings.CraterRadius);
            if (blocked != null && blocked.Length >= 3)
                radius = Mathf.Min(radius, Mathf.Max(2f, DistanceToPolygon(Flat(centre), blocked) - 0.8f));
            depth = settings.CraterDepth;
            rimWidth = settings.CraterRimWidth;
            rimHeight = settings.CraterRimHeight;
            FindGroundCollider();
            groundY = GroundY(new Vector2(centre.x, centre.z));
            BuildMaterials();
            // Sample the intact ground for the bowl before the meshes are lowered.
            BuildBowl();
            DigGroundAndRoads();
            BuildDebris();
            BuildCracks();
        }

        private void BuildMaterials()
        {
            craterMaterial = MakeMaterial(Dirt);
            rockMaterial = MakeMaterial(Rock);
            sootMaterial = MakeUnlitMaterial(Soot);
        }

        private Material MakeMaterial(Color color)
        {
            Material material;
            var baseMaterial = settings.SiteMaterial;
            if (baseMaterial != null && baseMaterial.shader != null)
            {
                material = new Material(baseMaterial) { hideFlags = HideFlags.DontSave };
            }
            else
            {
                var shader = Shader.Find(CurvedLitShader);
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                if (shader == null) return null;
                material = new Material(shader) { hideFlags = HideFlags.DontSave };
            }
            if (material.HasProperty(BaseColor)) material.SetColor(BaseColor, color);
            else if (material.HasProperty(ColorId)) material.SetColor(ColorId, color);
            return material;
        }

        private static Material MakeUnlitMaterial(Color color)
        {
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return null;
            var material = new Material(shader) { hideFlags = HideFlags.DontSave };
            material.color = color;
            return material;
        }

        // The visible dirt surface. Its outer rings follow the intact ground so the lip meets the road instead of
        // floating over it; the inner rings are the bowl profile, deepest at the centre.
        private void BuildBowl()
        {
            var vertices = new List<Vector3>((Rings + 4) * Segments + 1);
            var uvs = new List<Vector2>((Rings + 4) * Segments + 1);
            var triangles = new List<int>((Rings + 3) * Segments * 6);
            vertices.Add(new Vector3(0f, -depth + BowlLip, 0f));
            uvs.Add(new Vector2(0.5f, 0.5f));

            for (int ring = 1; ring <= Rings; ring++)
            {
                float r = radius * ring / Rings;
                float y = -depth * (1f - (r / radius) * (r / radius)) + BowlLip;
                for (int i = 0; i < Segments; i++)
                {
                    float angle = i * Mathf.PI * 2f / Segments;
                    vertices.Add(new Vector3(Mathf.Cos(angle) * r, y, Mathf.Sin(angle) * r));
                    uvs.Add(new Vector2(0.5f + Mathf.Cos(angle) * 0.5f * r / radius, 0.5f + Mathf.Sin(angle) * 0.5f * r / radius));
                }
            }

            // A raised, jagged lip just outside the bowl. It follows the original ground height at each vertex.
            AddGroundRing(vertices, uvs, radius + rimWidth * 0.35f, rimHeight, true, 0.55f);
            // The outer edge sits at the surface; the skirt sinks slightly into it so no gap shows from a low angle.
            AddGroundRing(vertices, uvs, radius + rimWidth, 0.04f, false, 0f);
            AddGroundRing(vertices, uvs, radius + rimWidth + 1f, -0.15f, false, 0f);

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
            craterMesh = new Mesh { name = "MeteorCraterBowl" };
            craterMesh.SetVertices(vertices);
            craterMesh.SetUVs(0, uvs);
            craterMesh.SetTriangles(triangles, 0);
            craterMesh.RecalculateNormals();
            craterMesh.RecalculateBounds();

            var bowl = new GameObject("CraterBowl");
            bowl.transform.SetParent(transform, false);
            bowl.transform.localPosition = new Vector3(0f, groundY - centre.y, 0f);
            var filter = bowl.AddComponent<MeshFilter>();
            filter.sharedMesh = craterMesh;
            var renderer = bowl.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = craterMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            // The bowl stays visible on the default layer, but its collider is rider-only (layer 8) like the site
            // walls, so traffic, walkers and hazards do not treat the crater as an obstacle. It turns on with the
            // walls after the reveal delay.
            var colliderObject = new GameObject("CraterBowlCollider");
            colliderObject.layer = RiderOnlyLayer;
            colliderObject.transform.SetParent(bowl.transform, false);
            bowlCollider = colliderObject.AddComponent<MeshCollider>();
            bowlCollider.sharedMesh = craterMesh;
            bowlCollider.enabled = false;
        }

        private void AddGroundRing(List<Vector3> vertices, List<Vector2> uvs, float r, float lift, bool jagged, float noise)
        {
            for (int i = 0; i < Segments; i++)
            {
                float angle = i * Mathf.PI * 2f / Segments;
                float wave = jagged ? 1f + (Mathf.PerlinNoise(i * 0.37f, 4.2f) - 0.5f) * noise : 1f;
                float scale = jagged ? 1f + (Mathf.PerlinNoise(i * 0.21f, 8.7f) - 0.5f) * 0.16f : 1f;
                float x = Mathf.Cos(angle) * r * scale;
                float z = Mathf.Sin(angle) * r * scale;
                float y = GroundY(new Vector2(centre.x + x, centre.z + z)) - groundY + lift * wave;
                vertices.Add(new Vector3(x, y, z));
                uvs.Add(new Vector2(0.5f + Mathf.Cos(angle) * 0.5f, 0.5f + Mathf.Sin(angle) * 0.5f));
            }
        }

        // Clones the visible ground mesh (and any separate road mesh over the site), then lowers their vertices into
        // the bowl profile. Only readable meshes are touched; the expanded map's roads are painted into its ground mesh.
        private void DigGroundAndRoads()
        {
            var seen = new HashSet<Mesh>();
            // The visible map is the active Myeongji ground mesh (Ground_Expanded); the old DistrictGround chunks belong
            // to the inactive legacy world and must not be touched. Active-only finds the ground the player sees.
            foreach (var collider in FindObjectsByType<MeshCollider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (collider == null || !IsGround(collider.name)) continue;
                var source = collider.sharedMesh;
                if (source == null || !source.isReadable || source.vertexCount == 0 || !seen.Add(source)) continue;
                if (!Touches(source, collider.transform)) continue;
                var filter = collider.GetComponent<MeshFilter>();
                var clone = Instantiate(source);
                var vertices = clone.vertices;
                var local = collider.transform.InverseTransformPoint(new Vector3(centre.x, 0f, centre.z));
                bool changed = false;
                for (int i = 0; i < vertices.Length; i++)
                {
                    float dx = vertices[i].x - local.x;
                    float dz = vertices[i].z - local.z;
                    float distance = Mathf.Sqrt(dx * dx + dz * dz);
                    if (distance >= radius) continue;
                    float t = 1f - distance / radius;
                    vertices[i].y -= depth * t * t + 0.4f * t;
                    changed = true;
                }
                if (!changed) { Destroy(clone); continue; }
                clone.SetVertices(vertices);
                FinishClone(clone);
                var originalFilter = filter != null ? filter.sharedMesh : null;
                if (filter != null) filter.sharedMesh = clone;
                var originalCollider = collider.sharedMesh;
                collider.sharedMesh = clone;
                dug.Add(new Dug
                {
                    filter = filter,
                    collider = collider,
                    originalFilter = originalFilter,
                    originalCollider = originalCollider,
                    clone = clone,
                });
            }

            foreach (var road in FindObjectsByType<RoadSurface>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                var filter = road.GetComponent<MeshFilter>();
                var source = filter != null ? filter.sharedMesh : null;
                if (source == null || !source.isReadable || source.vertexCount == 0 || !seen.Add(source)) continue;
                if (!Touches(source, road.transform)) continue;
                var clone = Instantiate(source);
                var vertices = clone.vertices;
                var local = road.transform.InverseTransformPoint(new Vector3(centre.x, 0f, centre.z));
                bool changed = false;
                for (int i = 0; i < vertices.Length; i++)
                {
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
                    changed = true;
                }
                if (!changed) { Destroy(clone); continue; }
                clone.SetVertices(vertices);
                FinishClone(clone);
                var originalFilter = filter.sharedMesh;
                filter.sharedMesh = clone;
                dug.Add(new Dug { filter = filter, originalFilter = originalFilter, clone = clone });
            }

            DigMarkings();
        }

        // Road paint is a separate mesh over the ground. Remove the paint triangles over the crater instead of
        // lowering them, so white lines do not lie across the dirt bowl.
        private void DigMarkings()
        {
            foreach (var filter in FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (filter == null || filter.name.IndexOf("Marking", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var source = filter.sharedMesh;
                if (source == null || !source.isReadable || source.vertexCount == 0 || !Touches(source, filter.transform)) continue;
                var clone = Instantiate(source);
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
                if (removed == 0) { Destroy(clone); continue; }
                FinishClone(clone);
                var originalFilter = filter.sharedMesh;
                filter.sharedMesh = clone;
                dug.Add(new Dug { filter = filter, originalFilter = originalFilter, clone = clone });
            }
        }

        private static bool IsGround(string name)
        {
            return name == "Ground" || name.StartsWith("DistrictGround");
        }

        // Height samples must not hit a car roof or a building: raycast only the active ground mesh when one is
        // available, and fall back to the settings mask otherwise.
        private void FindGroundCollider()
        {
            foreach (var collider in FindObjectsByType<MeshCollider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (collider == null || !IsGround(collider.name)) continue;
                var mesh = collider.sharedMesh;
                if (mesh == null || mesh.vertexCount == 0 || !Touches(mesh, collider.transform)) continue;
                groundCollider = collider;
                return;
            }
        }

        private bool Touches(Mesh mesh, Transform transform)
        {
            var local = transform.InverseTransformPoint(centre);
            var point = new Vector3(local.x, mesh.bounds.center.y, local.z);
            float reach = radius + rimWidth + 2f;
            return mesh.bounds.SqrDistance(point) <= reach * reach;
        }

        private static void FinishClone(Mesh mesh)
        {
            mesh.name += "_Crater";
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        private void BuildDebris()
        {
            var random = new System.Random(Mathf.RoundToInt(centre.x * 31f + centre.z * 17f));
            for (int i = 0; i < settings.DebrisCount; i++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float distance = radius * (0.35f + 0.9f * Mathf.Sqrt((float)random.NextDouble()));
                float x = Mathf.Cos(angle) * distance;
                float z = Mathf.Sin(angle) * distance;
                float ground = DebrisGround(distance, new Vector2(centre.x + x, centre.z + z));
                float size = 0.3f + (float)random.NextDouble() * 0.65f;
                if (i % 6 == 0) size *= 1.9f;
                var rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rock.name = "CraterDebris";
                rock.transform.SetParent(transform, false);
                rock.transform.localPosition = new Vector3(x, ground - centre.y + size * 0.3f, z);
                rock.transform.localRotation = Quaternion.Euler((float)random.NextDouble() * 360f, (float)random.NextDouble() * 360f, (float)random.NextDouble() * 360f);
                rock.transform.localScale = new Vector3(size, size * 0.65f, size);
                StripCollider(rock);
                Paint(rock, rockMaterial);
            }
        }

        private float DebrisGround(float distance, Vector2 point)
        {
            if (distance <= radius) return BowlY(distance);
            if (distance <= radius + rimWidth) return groundY + rimHeight * 0.8f;
            return GroundY(point);
        }

        private float BowlY(float distance)
        {
            float t = 1f - Mathf.Clamp01(distance / radius);
            return groundY - depth * t * t + BowlLip;
        }

        private void BuildCracks()
        {
            if (sootMaterial == null) return;
            var random = new System.Random(Mathf.RoundToInt(centre.x * 13f + centre.z * 71f));
            for (int i = 0; i < CrackCount; i++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float start = radius + rimWidth;
                float length = 2.5f + (float)random.NextDouble() * 4.5f;
                var go = new GameObject("CraterCrack");
                go.transform.SetParent(transform, false);
                var line = go.AddComponent<LineRenderer>();
                line.sharedMaterial = sootMaterial;
                line.useWorldSpace = true;
                line.positionCount = 3;
                line.alignment = LineAlignment.View;
                line.textureMode = LineTextureMode.Stretch;
                line.numCapVertices = 0;
                line.numCornerVertices = 0;
                line.startWidth = 0.18f;
                line.endWidth = 0.03f;
                line.startColor = new Color(Soot.r, Soot.g, Soot.b, 0.85f);
                line.endColor = new Color(Soot.r, Soot.g, Soot.b, 0f);
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                float bend = ((float)random.NextDouble() - 0.5f) * 0.45f;
                for (int p = 0; p < 3; p++)
                {
                    float d = start + length * p / 2f;
                    float a = angle + bend * (p - 1);
                    var point = new Vector2(centre.x + Mathf.Cos(a) * d, centre.z + Mathf.Sin(a) * d);
                    line.SetPosition(p, new Vector3(point.x, GroundY(point) + 0.05f, point.y));
                }
            }
        }

        private float GroundY(Vector2 point)
        {
            var origin = new Vector3(point.x, centre.y + 100f, point.y);
            if (groundCollider != null && groundCollider.Raycast(new Ray(origin, Vector3.down), out var groundHit, 200f) && groundHit.normal.y >= 0.7f)
                return groundHit.point.y;
            // Building roofs also have normal.y ~ 1; pick the deepest horizontal hit (the ground).
            float best = float.NegativeInfinity;
            float y = centre.y;
            foreach (var hit in Physics.RaycastAll(origin, Vector3.down, 200f, settings.GroundMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.normal.y < 0.7f || hit.distance <= best) continue;
                best = hit.distance;
                y = hit.point.y;
            }
            return y;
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

        private static void StripCollider(GameObject go)
        {
            var collider = go.GetComponent<Collider>();
            if (collider == null) return;
            collider.enabled = false;
            Destroy(collider);
        }

        private static void Paint(GameObject go, Material material)
        {
            if (material == null) return;
            var renderer = go.GetComponent<Renderer>();
            if (renderer != null) renderer.sharedMaterial = material;
        }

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
            foreach (var entry in dug)
            {
                if (entry.filter != null) entry.filter.sharedMesh = entry.originalFilter;
                if (entry.collider != null) entry.collider.sharedMesh = entry.originalCollider;
            }
        }

        private void OnDestroy()
        {
            Restore();
            foreach (var entry in dug)
                if (entry.clone != null) Destroy(entry.clone);
            dug.Clear();
            if (craterMesh != null) Destroy(craterMesh);
            if (craterMaterial != null) Destroy(craterMaterial);
            if (rockMaterial != null) Destroy(rockMaterial);
            if (sootMaterial != null) Destroy(sootMaterial);
        }
    }
}
