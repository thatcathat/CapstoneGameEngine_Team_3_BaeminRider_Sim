using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DeliveryRider.EditorTools
{
    // A render-only extension of the real perimeter streets of expanded Myeongji.
    public static class MyeongjiVistaInstaller
    {
        private const string RootName = "MyeongjiDistantNeighborhood";
        private const string PrefabPath = "Assets/_Game/Resources/" + RootName + ".prefab";
        private const string MeshPath = "Assets/_Game/Art/Myeongji/Geometry/DistantNeighborhoodGround.asset";
        private const string ArtPath = "Assets/_Game/Art/Myeongji/";
        private const string GroundSourcePath = ArtPath + "Geometry/Ground_Expanded.asset";
        private const string TreePath = "Assets/_Game/Prefabs/Myeongji/StreetLife/TreeDetails/Tree_";
        private const float GroundMargin = 415f, WalkWidth = 1.7f;
        private const int ModelVertexLimit = 9000;

        // Named gateways mirror the authored layout: the regional cross streets continue outward, not every
        // alley and not the two corner segments at once. Plot depth staggers with the actual block lengths.
        private static readonly (string Name, Vector2 Outward, string[] Leads)[] Sides =
        {
            ("North", Vector2.up, new[] { "a_mid_n", "a_west_n2", "a_conn_n", "b_mid2", "b_east2" }),
            ("East", Vector2.right, new[] { "d_bot2", "d_top2", "b_main_e", "b_cross3", "b_top2" }),
            ("South", Vector2.down, new[] { "c_outer2", "c_mid2", "c_x0", "c_x64", "d_x117", "d_mid3" }),
            ("West", Vector2.left, new[] { "c_south_w2", "c_back_w", "a_main_w2", "a_cross2", "a_top" }),
        };

        private readonly struct Street
        {
            public readonly Vector2 A, B;
            public readonly float Width, Height;
            public readonly string Name;
            public Street(string name, Vector2 a, Vector2 b, float width, float height)
            { Name = name; A = a; B = b; Width = width; Height = height; }
        }

        private readonly struct Approach
        {
            public readonly Vector2 Entry, Edge, Course;
            public readonly float Width, Height;
            public readonly string Name;
            public Approach(string name, Vector2 entry, Vector2 edge, Vector2 course, float width, float height)
            { Name = name; Entry = entry; Edge = edge; Course = course; Width = width; Height = height; }
            public Vector2 At(float distance) => Edge + Course * distance;
        }

        [MenuItem("Delivery Rider/Rebuild Myeongji Distant Neighborhood")]
        public static void ApplyMenu() => Debug.Log(Apply());

        public static string Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("Rebuild the vista in Edit Mode after compilation.");

            var scene = EditorSceneManager.OpenPreviewScene(BackgroundLookInstaller.GameScene);
            var work = EditorSceneManager.NewPreviewScene();
            try
            {
                var roots = scene.GetRootGameObjects();
                var sourceGround = AssetDatabase.LoadAssetAtPath<Mesh>(GroundSourcePath);
                var ground = roots.Where(r => r.activeSelf && r.name.StartsWith("MyeongjiMap", StringComparison.Ordinal))
                    .SelectMany(r => r.GetComponentsInChildren<MeshFilter>())
                    .FirstOrDefault(f => sourceGround != null && f.sharedMesh == sourceGround);
                var boundary = roots.SingleOrDefault(r => r.name == "BoundaryBuildings");
                var routes = roots.SingleOrDefault(r => r.name == "MyeongjiRoutes");
                var limits = roots.SingleOrDefault(r => r.name == "MapBoundary");
                var expansion = roots.SingleOrDefault(r => r.activeSelf
                    && r.name.StartsWith("MyeongjiMapExpansion", StringComparison.Ordinal)
                    && r.transform.Find("Buildings_A") != null);
                if (ground == null || boundary == null || limits == null || routes == null || expansion == null)
                    throw new InvalidOperationException("Missing the expanded map ground, perimeter, buildings or road network.");

                var groundRenderer = ground.GetComponent<MeshRenderer>();
                var groundBounds = groundRenderer.bounds;
                var city = PlayableBounds(limits.transform, groundBounds);
                var boundaryMeshes = boundary.GetComponentsInChildren<MeshFilter>();
                var originalBuildings = boundary.GetComponentsInChildren<MeshRenderer>().Select(r => r.bounds).ToArray();
                var fullRoads = routes.GetComponentsInChildren<RoadSurface>(true).Where(r => r.Container.Spline.Count >= 2)
                    .Select(r => new Street(r.name, Xz((Vector3)r.Container.EvaluatePosition(0f)), Xz((Vector3)r.Container.EvaluatePosition(1f)), r.HalfWidth * 2f, 0f)).ToArray();
                var models = new[] { "A", "B", "C", "D" }.ToDictionary(id => id, id => ModelsFor(boundaryMeshes, expansion.transform, fullRoads, id));
                if (models.Values.Any(parts => parts.Length == 0))
                    throw new InvalidOperationException("Missing lightweight building models in an original district.");

                var asphalt = groundRenderer.sharedMaterials.First(m => m != null && m.name == "ST_Asphalt");
                var plot = groundRenderer.sharedMaterials.First(m => m != null && m.name == "ST_Plot");
                var pavement = LoadMaterial("Materials/ST_Pavement.mat");
                var marking = LoadMaterial("Materials/ST_Paint_White.mat");
                var vegetation = LoadMaterial("StreetDetails/Foliage_MutedGreen.mat");
                var trees = new[] { "RoundA", "OvalA", "Asymmetric" }.Select(shape =>
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TreePath + shape + ".prefab");
                    return prefab == null ? Array.Empty<MeshFilter>() : prefab.GetComponentsInChildren<MeshFilter>()
                        .Where(f => f.transform.parent == prefab.transform && f.sharedMesh != null
                            && f.GetComponent<MeshRenderer>() != null).ToArray();
                }).Where(parts => parts.Length != 0).ToArray();
                if (trees.Length < 2) throw new InvalidOperationException("Missing the existing tree assets.");

                var streets = new List<Street>();
                var approaches = new List<Approach>();
                float groundY = groundBounds.max.y - .023f;
                float streetY = groundBounds.max.y + .011f;
                var sides = new List<(string Name, Approach[] Leads)>();
                foreach (var side in Sides)
                {
                    var leads = side.Leads.Select(id => FitApproach(routes.transform, city, side.Outward, id)).ToArray();
                    var along = new Vector2(-side.Outward.y, side.Outward.x);
                    Array.Sort(leads, (a, b) => Vector2.Dot(a.Edge, along).CompareTo(Vector2.Dot(b.Edge, along)));
                    approaches.AddRange(leads);
                    LinkSide(side.Name, leads, streets, streetY);
                    sides.Add((side.Name, leads));
                }
                // Keep the authored seams and inner district streets; only connect new blocks beyond them.
                foreach (var (name, leads) in sides) ExtendSide(name, leads, streets, streetY);
                LinkCorners(city, sides, streets, streetY);

                var root = new GameObject(RootName);
                SceneManager.MoveGameObjectToScene(root, work);
                try
                {
                    var mesh = new GroundMesh(city);
                    var fullGround = groundBounds;
                    foreach (var b in originalBuildings) fullGround.Encapsulate(b);
                    mesh.Base(fullGround, groundY);
                    foreach (var street in streets) mesh.Street(street);
                    mesh.Junctions(streets);
                    var counts = Populate(root.transform, models, trees, city, originalBuildings, streets, mesh, groundY);
                    AddRenderer(root.transform, "Continuous Ground and Street Network", mesh.Save(),
                        new[] { plot, asphalt, pavement, vegetation, marking }, Vector3.zero, Quaternion.identity, Vector3.one);
                    if (PrefabUtility.SaveAsPrefabAsset(root, PrefabPath) == null)
                        throw new InvalidOperationException("Could not save the vista prefab.");
                    return $"Myeongji vista: {approaches.Count} actual street axes continued ({string.Join(", ", approaches.Select(x => x.Name))}); "
                        + $"{streets.Count} street sections, {counts.Buildings} district-matched buildings, {counts.Trees} trees, {counts.Greens} planted verges.";
                }
                finally { Object.DestroyImmediate(root); }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(work);
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static Material LoadMaterial(string path) => AssetDatabase.LoadAssetAtPath<Material>(ArtPath + path)
            ?? throw new InvalidOperationException("Missing existing vista material: " + path);

        private static Vector2 Xz(Vector3 point) => new Vector2(point.x, point.z);
        private static Vector3 At(Vector2 point, float height) => new Vector3(point.x, height, point.y);
        private static Vector2 Left(Vector2 forward) => new Vector2(-forward.y, forward.x);
        private static float Outside(Bounds b, Vector2 p) =>
            Mathf.Max(Mathf.Max(b.min.x - p.x, p.x - b.max.x), Mathf.Max(b.min.z - p.y, p.y - b.max.z));

        private readonly struct FacadeModel
        {
            public readonly MeshFilter Filter;
            public readonly Quaternion ModelToFront;
            public FacadeModel(MeshFilter filter, Quaternion modelToFront)
            { Filter = filter; ModelToFront = modelToFront; }
        }

        private static FacadeModel[] ModelsFor(MeshFilter[] boundary, Transform expansion, Street[] roads, string district)
        {
            // The extant background row already references the cheaper authored building variants.
            // Infer the reusable model's facade from its corresponding in-district lot rather than randomizing its yaw.
            var originals = expansion.Find("Buildings_" + district).GetComponentsInChildren<MeshRenderer>()
                .GroupBy(r => r.name).ToDictionary(g => g.Key, g => g.First());
            return boundary.Where(f => f.sharedMesh != null && AssetDatabase.Contains(f.sharedMesh)
                    && f.sharedMesh.vertexCount <= ModelVertexLimit && f.GetComponent<MeshRenderer>() != null)
                .Select(f => (f, localName: f.name.Substring(f.name.IndexOf('_') + 1)))
                .Where(item => item.localName.StartsWith(district + "_", StringComparison.Ordinal))
                .GroupBy(item => item.f.sharedMesh).Select(g => g.First()).OrderBy(item => item.localName, StringComparer.Ordinal)
                .Select(item =>
                {
                    var f = item.f;
                    if (!originals.TryGetValue(item.localName, out var original)) return new FacadeModel(f, Quaternion.identity);
                    Vector2 center = Xz(original.bounds.center);
                    Vector2 front = Vector2.zero;
                    float best = float.PositiveInfinity;
                    foreach (var road in roads)
                    {
                        var span = road.B - road.A;
                        float t = Mathf.Clamp01(Vector2.Dot(center - road.A, span) / Mathf.Max(.01f, span.sqrMagnitude));
                        Vector2 toRoad = road.A + span * t - center;
                        if (toRoad.sqrMagnitude < best && toRoad.sqrMagnitude > 1f)
                        { best = toRoad.sqrMagnitude; front = toRoad; }
                    }
                    if (front == Vector2.zero) return new FacadeModel(f, Quaternion.identity);
                    // Authored fronts are cardinal even when their nearest street is mildly diagonal.
                    if (Mathf.Abs(front.x) >= Mathf.Abs(front.y)) front = Vector2.right * Mathf.Sign(front.x);
                    else front = Vector2.up * Mathf.Sign(front.y);
                    return new FacadeModel(f, Quaternion.Inverse(Quaternion.LookRotation(At(front, 0f), Vector3.up))
                        * original.transform.rotation);
                }).ToArray();
        }

        private static Bounds PlayableBounds(Transform limits, Bounds ground)
        {
            float Face(string name, int axis, float inward)
            {
                var box = limits.Find(name)?.GetComponent<BoxCollider>()
                    ?? throw new InvalidOperationException("Missing the map edge: " + name);
                var center = box.transform.TransformPoint(box.center);
                return center[axis] + Mathf.Abs(box.transform.lossyScale[axis] * box.size[axis]) * .5f * inward;
            }
            var result = ground;
            result.SetMinMax(new Vector3(Face("West", 0, 1f), ground.min.y, Face("South", 2, 1f)),
                new Vector3(Face("East", 0, -1f), ground.max.y, Face("North", 2, -1f)));
            return result;
        }

        private static Approach FitApproach(Transform routes, Bounds city, Vector2 outward, string id)
        {
            var route = routes.Find(id)?.GetComponent<RoadSurface>()
                ?? throw new InvalidOperationException("Missing an authored perimeter street: " + id);
            var spline = route.Container;
            Vector3 first = (Vector3)spline.EvaluatePosition(0f), last = (Vector3)spline.EvaluatePosition(1f);
            bool useLast = Vector2.Dot(Xz(last - first), outward) > 0f;
            var end = useLast ? last : first;
            var before = (Vector3)spline.EvaluatePosition(useLast ? .95f : .05f);
            var course = Xz(end - before).normalized;
            float alignment = Vector2.Dot(course, outward);
            float edge = outward.x != 0f ? (outward.x > 0f ? city.max.x : -city.min.x)
                : (outward.y > 0f ? city.max.z : -city.min.z);
            float distance = (edge - Vector2.Dot(Xz(end), outward)) / Mathf.Max(.01f, alignment);
            if (alignment < .7f || distance < -3f || distance > 30f)
                throw new InvalidOperationException($"Route {id} does not approach the expected expanded-ground edge ({alignment:F2}, {distance:F1}m).");
            return new Approach(id, Xz(end), Xz(end) + course * distance, course, route.HalfWidth * 2f, end.y);
        }

        private static void LinkSide(string side, Approach[] leads, List<Street> streets, float streetY)
        {
            for (int i = 0; i < leads.Length; i++)
            {
                var lead = leads[i];
                float near = NearDepth(i), far = FarDepth(i);
                if ((lead.Edge - lead.Entry).sqrMagnitude > .01f)
                    streets.Add(new Street(lead.Name + " · seam", lead.Entry, lead.Edge, lead.Width, streetY));
                streets.Add(new Street(lead.Name + " · entry", lead.Edge, lead.At(near), lead.Width, streetY));
                streets.Add(new Street(lead.Name + " · block", lead.At(near), lead.At(far), lead.Width, streetY));
            }
            for (int i = 1; i < leads.Length; i++)
            {
                var a = leads[i - 1]; var b = leads[i];
                streets.Add(new Street(side + " · first cross street " + i, a.At(NearDepth(i - 1)), b.At(NearDepth(i)), 5.3f, streetY));
                if (i % 3 != 0)
                    streets.Add(new Street(side + " · second cross street " + i, a.At(FarDepth(i - 1)), b.At(FarDepth(i)), 4.5f, streetY));
            }
        }

        private static void ExtendSide(string side, Approach[] leads, List<Street> streets, float streetY)
        {
            for (int i = 0; i < leads.Length; i++)
            {
                var lead = leads[i];
                float middle = MiddleDepth(i), outer = OuterDepth(i);
                streets.Add(new Street(lead.Name + " – third block", lead.At(FarDepth(i)), lead.At(middle), lead.Width, streetY));
                streets.Add(new Street(lead.Name + " – fourth block", lead.At(middle), lead.At(outer), Mathf.Clamp(lead.Width, 4.8f, 6.5f), streetY));
            }
            for (int i = 1; i < leads.Length; i++)
            {
                var a = leads[i - 1]; var b = leads[i];
                // Shift the middle and outer blocks by route rank, and leave the odd outer break for a green edge.
                streets.Add(new Street(side + " – third cross street " + i, a.At(MiddleDepth(i - 1)), b.At(MiddleDepth(i)), i % 3 == 1 ? 6.1f : 4.8f, streetY));
                if (i % 3 != 2 || i == leads.Length - 1)
                    streets.Add(new Street(side + " – outer cross street " + i, a.At(OuterDepth(i - 1)), b.At(OuterDepth(i)), 4.8f, streetY));
            }
        }

        // Join the side districts around all four diagonals instead of running each frontage into a blank wedge.
        private static void LinkCorners(Bounds city, List<(string Name, Approach[] Leads)> sides,
            List<Street> streets, float streetY)
        {
            for (int i = 0; i < sides.Count; i++)
            {
                int next = (i + 1) % sides.Count;
                Vector2 outA = Sides[i].Outward, outB = Sides[next].Outward;
                Vector2 corner = Xz(city.center) + outA * (outA.x == 0f ? city.extents.z : city.extents.x)
                    + outB * (outB.x == 0f ? city.extents.z : city.extents.x);
                var a = sides[i].Leads;
                var b = sides[next].Leads;
                int j = Closest(a), k = Closest(b);
                string name = $"Corner {sides[i].Name}-{sides[next].Name}";
                var depthsA = new[] { NearDepth(j), FarDepth(j), MiddleDepth(j), OuterDepth(j) };
                var depthsB = new[] { NearDepth(k), FarDepth(k), MiddleDepth(k), OuterDepth(k) };
                Vector2 previous = Vector2.zero;
                for (int band = 0; band < depthsA.Length; band++)
                {
                    Vector2 start = a[j].At(depthsA[band]), end = b[k].At(depthsB[band]);
                    Vector2 bend = start + outB * Vector2.Dot(end - start, outB);
                    // A rounded-off corner made of short street sections leaves room for building lots.
                    float cut = Mathf.Min(17f + band * 2f, Vector2.Distance(start, bend) * .38f,
                        Vector2.Distance(end, bend) * .38f);
                    Vector2 entry = Vector2.MoveTowards(bend, start, cut);
                    Vector2 exit = Vector2.MoveTowards(bend, end, cut);
                    Vector2 middle = Vector2.Lerp((entry + exit) * .5f, bend, .24f);
                    float width = band == 1 ? 6.1f : 4.9f;
                    Add(start, entry, width); Add(entry, middle, width);
                    Add(middle, exit, width); Add(exit, end, width);
                    if (band > 0) Add(previous, middle, 4.6f);
                    previous = middle;

                    void Add(Vector2 from, Vector2 to, float size)
                    {
                        if ((to - from).sqrMagnitude > 1f)
                            streets.Add(new Street($"{name} / block {band + 1}", from, to, size, streetY));
                    }
                }

                int Closest(Approach[] leads) => Enumerable.Range(0, leads.Length)
                    .OrderBy(n => (leads[n].Edge - corner).sqrMagnitude).First();
            }
        }

        private static float MiddleDepth(int i) => 126f + i % 4 * 7f;
        private static float OuterDepth(int i) => 175f + i % 3 * 10f;

        private static float NearDepth(int i) => 29f + i % 3 * 5f;
        private static float FarDepth(int i) => 72f + i % 4 * 6f;

        private static string District(Vector2 p)
        {
            // Extend the edge portions of the authored zone map (Docs/MapLayout/Myeongji/zones.json),
            // including the staggered C/D divide down the southern frontage.
            if (p.y > 0f) return p.x < 31f ? "A" : "B";
            if (p.x > 119f) return p.y >= -6f ? "B" : "D";
            if (p.y >= -47.5f) return p.x < 31f ? "A" : "B";
            float boundaryX = Mathf.Lerp(93.2f, 69.9f, Mathf.InverseLerp(-47.5f, -103f, p.y));
            return p.x < boundaryX ? "C" : "D";
        }

        private static (int Buildings, int Trees, int Greens) Populate(Transform root, Dictionary<string, FacadeModel[]> models,
            MeshFilter[][] trees, Bounds city, Bounds[] existing, List<Street> streets, GroundMesh ground, float y)
        {
            var fronts = new[] { "A", "B", "C", "D" }.ToDictionary(id => id, id => AddGroup(root, "District " + id + " Frontages"));
            var green = AddGroup(root, "Pocket Parks and Street Trees");
            var cornerModels = models.ToDictionary(pair => pair.Key, pair => pair.Value
                .OrderBy(model => model.Filter.sharedMesh.vertexCount).Take(4).ToArray());
            var placed = new List<Rect>();
            var originalLots = existing.Select(b => MakeRect(Xz(b.center), Xz(b.extents) + Vector2.one)).ToArray();
            int buildings = 0, treeCount = 0, greenCount = 0;
            foreach (var (street, roadIndex) in streets.Select((s, i) => (s, i)))
            {
                var random = new System.Random(93731 + roadIndex * 607);
                bool corner = street.Name.StartsWith("Corner ", StringComparison.Ordinal);
                bool edge = corner && street.Name.EndsWith("/ block 4", StringComparison.Ordinal);
                if (street.Name.EndsWith(" · seam", StringComparison.Ordinal)) continue;
                Vector2 direction = (street.B - street.A).normalized, left = Left(direction);
                float length = Vector2.Distance(street.A, street.B);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 verge = left * side;
                    for (float along = 6f; along < length - 4f;)
                    {
                        var roadside = street.A + direction * along;
                        var district = District(roadside);
                        if (edge && Outside(city, roadside + verge * 8f) > Outside(city, roadside) + 1f)
                        { along += 8f; continue; }
                        var pool = (corner ? cornerModels : models)[district];
                        var model = pool[random.Next(pool.Length)];
                        var source = model.Filter;
                        var original = source.GetComponent<MeshRenderer>();
                        var sourceSize = original.bounds.size;
                        bool outer = Outside(city, roadside) >= 125f;
                        float targetSize = outer ? Range(random, 8.5f, 14f) : Range(random, 8.5f, 13.5f);
                        float scaleFactor = Mathf.Clamp(targetSize / Mathf.Max(sourceSize.x, sourceSize.z), .64f, 1.03f);
                        var mesh = source.sharedMesh;
                        Quaternion turn = Quaternion.LookRotation(At(-verge, 0f), Vector3.up) * model.ModelToFront;
                        Vector3 scale = source.transform.lossyScale * scaleFactor;
                        // Place like the nearby lots: a stable near-side building line with small setbacks,
                        // larger floorplates where the local source district already has them, no height stretch.
                        BoxFor(mesh.bounds, turn, scale, out Vector2 half, out float bottom);
                        float depth = Mathf.Abs(verge.x) * half.x + Mathf.Abs(verge.y) * half.y;
                        float frontage = Mathf.Abs(direction.x) * half.x + Mathf.Abs(direction.y) * half.y;
                        float lotPitch = Mathf.Clamp(frontage * 2f + Range(random, 1.2f, 2.6f), 6.5f, 19f);
                        if (corner) lotPitch *= 1.16f;
                        float shoulder = street.Width*.5f + WalkWidth;
                        var point = roadside + verge * (shoulder + depth + Range(random, 1.0f, 2.05f));
                        var bounds = MakeRect(point, half + Vector2.one * .38f);
                        if (Outside(city, point) < Mathf.Max(half.x, half.y) + 1f || InsidePlayArea(city, bounds)
                            || originalLots.Any(b => b.Overlaps(bounds))
                            || placed.Any(other => other.Overlaps(bounds))
                            || streets.Any(s => Touches(s, bounds)))
                        {
                            // A corner or previous frontage uses only this spot, not an entire empty lot.
                            along += 2.3f;
                            continue;
                        }

                        if (random.NextDouble() < (corner ? .075 : outer ? .13 : .065) && TryPocket(point, verge, random, outer))
                        {
                            placed.Add(bounds);
                            along += lotPitch;
                            continue;
                        }

                        var center = turn * Vector3.Scale(mesh.bounds.center, scale);
                        var at = At(point, y - bottom);
                        at.x -= center.x; at.z -= center.z;
                        AddRenderer(fronts[district], $"{street.Name} - {side:+0;-0} - {buildings:D3}", mesh, original.sharedMaterials,
                            at, turn, scale);
                        placed.Add(bounds);
                        buildings++;
                        along += lotPitch;

                        if (random.NextDouble() < (corner ? .12 : .28))
                        {
                            var tree = roadside + verge * (shoulder + .8f) + direction * (frontage + .6f);
                            if (Outside(city, tree) > 8f && !originalLots.Any(b => b.Contains(tree))
                                && !placed.Any(b => b.Contains(tree)) && !streets.Any(s => Touches(s, MakeRect(tree, Vector2.one * .42f), 0f)))
                                AddTree(green, trees, city, tree, y + .08f, random, ref treeCount);
                        }
                    }
                }
            }
            return (buildings, treeCount, greenCount);

            bool TryPocket(Vector2 point, Vector2 verge, System.Random random, bool outer)
            {
                float length = Range(random, 3.2f, 4.5f), width = Range(random, 2.8f, 3.8f);
                var tangent = Left(verge);
                var half = new Vector2(Mathf.Abs(tangent.x) * length + Mathf.Abs(verge.x) * width,
                    Mathf.Abs(tangent.y) * length + Mathf.Abs(verge.y) * width);
                var parkBounds = MakeRect(point, half + Vector2.one * .2f);
                if (InsidePlayArea(city, parkBounds) || originalLots.Any(p => p.Overlaps(parkBounds))
                    || streets.Any(s => Touches(s, parkBounds)) || placed.Any(p => p.Overlaps(parkBounds))) return false;
                ground.Quad(point - tangent * length - verge * width, point + tangent * length - verge * width,
                    point + tangent * (length - .8f) + verge * width, point - tangent * (length - .4f) + verge * width, y + .022f, 3);
                int copies = outer ? 3 : 2;
                for (int k = 0; k < copies; k++)
                    AddTree(green, trees, city, point + tangent * (k - (copies - 1) * .5f) * 2.7f + verge * Range(random, -.8f, .8f),
                        y + .025f, random, ref treeCount);
                greenCount++;
                return true;
            }
        }

        private static void AddTree(Transform root, MeshFilter[][] trees, Bounds city, Vector2 point, float y, System.Random random, ref int count)
        {
            var parts = trees[random.Next(trees.Length)];
            var anchor = AddGroup(root, $"Tree {count + 1:D3}");
            anchor.SetPositionAndRotation(At(point, y), Quaternion.Euler(0f, Range(random, 0f, 360f), 0f));
            anchor.localScale = Vector3.one * Range(random, .82f, 1.15f);
            foreach (var part in parts)
                AddRenderer(anchor, part.name, part.sharedMesh, part.GetComponent<MeshRenderer>().sharedMaterials,
                    anchor.TransformPoint(part.transform.localPosition), anchor.rotation * part.transform.localRotation, part.transform.localScale);
            if (anchor.GetComponentsInChildren<MeshRenderer>().Any(renderer =>
                InsidePlayArea(city, MakeRect(Xz(renderer.bounds.center), Xz(renderer.bounds.extents)))))
            {
                Object.DestroyImmediate(anchor.gameObject);
                return;
            }
            count++;
        }

        private static void BoxFor(Bounds bounds, Quaternion rotation, Vector3 scale, out Vector2 half, out float bottom)
        {
            var x = rotation * Vector3.Scale(new Vector3(bounds.extents.x, 0f, 0f), scale);
            var z = rotation * Vector3.Scale(new Vector3(0f, 0f, bounds.extents.z), scale);
            half = new Vector2(Mathf.Abs(x.x) + Mathf.Abs(z.x), Mathf.Abs(x.z) + Mathf.Abs(z.z));
            bottom = Mathf.Min(bounds.min.y * scale.y, bounds.max.y * scale.y);
        }

        private static Rect MakeRect(Vector2 point, Vector2 half) => new Rect(point - half, half * 2f);

        private static bool InsidePlayArea(Bounds city, Rect footprint) =>
            footprint.xMin < city.max.x && footprint.xMax > city.min.x
            && footprint.yMin < city.max.z && footprint.yMax > city.min.z;

        private static bool Touches(Street road, Rect box, float verge = WalkWidth)
        {
            // Separating axes for an oriented street strip and an upright building footprint.
            // Keeping the two surfaces disjoint even at a diagonal avoids houses on corners and cross streets.
            var heading = (road.B - road.A).normalized;
            var side = Left(heading);
            float length = Vector2.Distance(road.A, road.B) * .5f, width = road.Width * .5f + verge;
            var delta = box.center - (road.A + road.B) * .5f;
            var half = box.size * .5f;
            return Mathf.Abs(delta.x) < half.x + Mathf.Abs(heading.x) * length + Mathf.Abs(side.x) * width
                && Mathf.Abs(delta.y) < half.y + Mathf.Abs(heading.y) * length + Mathf.Abs(side.y) * width
                && Mathf.Abs(Vector2.Dot(delta, heading)) < length + half.x * Mathf.Abs(heading.x) + half.y * Mathf.Abs(heading.y)
                && Mathf.Abs(Vector2.Dot(delta, side)) < width + half.x * Mathf.Abs(side.x) + half.y * Mathf.Abs(side.y);
        }

        private static float Range(System.Random random, float min, float max) =>
            Mathf.Lerp(min, max, (float)random.NextDouble());

        private sealed class GroundMesh
        {
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<Vector3> normals = new List<Vector3>();
            private readonly List<Vector2> uv = new List<Vector2>();
            private readonly List<int>[] parts = Enumerable.Range(0, 5).Select(_ => new List<int>()).ToArray();

            private readonly Bounds city;

            public GroundMesh(Bounds city) => this.city = city;

            public void Base(Bounds full, float y)
            {
                // The authored world supplies the entire playable floor. Do not place an underlay below it.
                var farMin = Xz(full.min) - Vector2.one * GroundMargin;
                var farMax = Xz(full.max) + Vector2.one * GroundMargin;
                var low = Xz(city.min);
                var high = Xz(city.max);
                Tile(farMin, new Vector2(low.x, farMax.y), y);
                Tile(new Vector2(high.x, farMin.y), farMax, y);
                Tile(new Vector2(low.x, farMin.y), new Vector2(high.x, low.y), y);
                Tile(new Vector2(low.x, high.y), new Vector2(high.x, farMax.y), y);

            }

            private void Tile(Vector2 min, Vector2 max, float y)
            {
                // The curved-world shader bends vertices, so a large single quad wouldn't follow the camera-relative curve.
                int nx = Mathf.CeilToInt((max.x - min.x) / 18f), nz = Mathf.CeilToInt((max.y - min.y) / 18f);
                for (int iz = 0; iz < nz; iz++)
                for (int ix = 0; ix < nx; ix++)
                {
                    float x0 = Mathf.Lerp(min.x, max.x, ix / (float)nx), x1 = Mathf.Lerp(min.x, max.x, (ix + 1f) / nx);
                    float z0 = Mathf.Lerp(min.y, max.y, iz / (float)nz), z1 = Mathf.Lerp(min.y, max.y, (iz + 1f) / nz);
                    Quad(new Vector2(x0, z0), new Vector2(x1, z0), new Vector2(x1, z1), new Vector2(x0, z1), y, 0);
                }
            }

            public void Street(Street street)
            {
                var delta = street.B - street.A;
                float length = delta.magnitude;
                if (length < .1f) return;
                var direction = delta / length;
                var normal = Left(direction);
                float width = street.Width * .5f;
                float surface = street.Height;
                Ribbon(0f, length, width + WalkWidth, surface - .019f, 2);
                Ribbon(0f, length, width, surface, 1);
                if (street.Width < 6f || street.Name.EndsWith(" · seam", StringComparison.Ordinal)) return;
                for (float pos = 3.2f; pos + 5.2f < length; pos += 8f)
                    Ribbon(pos, pos + 2.7f, .105f, surface + .017f, 4);

                void Ribbon(float first, float last, float half, float y, int material)
                {
                    int divisions = Mathf.CeilToInt((last - first) / 7.5f);
                    for (int i = 0; i < divisions; i++)
                    {
                        var a = street.A + direction * Mathf.Lerp(first, last, i / (float)divisions);
                        var b = street.A + direction * Mathf.Lerp(first, last, (i + 1f) / divisions);
                        Quad(a - normal * half, b - normal * half, b + normal * half, a + normal * half, y, material);
                    }
                }
            }

            public void Junctions(List<Street> streets)
            {
                var arms = new Dictionary<Vector2, List<Street>>();
                foreach (var road in streets)
                {
                    Register(road.A, road);
                    Register(road.B, new Street(road.Name, road.B, road.A, road.Width, road.Height));
                }
                foreach (var (center, roads) in arms)
                {
                    if (roads.Count < 2) continue;
                    for (int i = 0; i < roads.Count; i++)
                    for (int j = i + 1; j < roads.Count; j++)
                    {
                        var a = (roads[i].B - center).normalized;
                        var b = (roads[j].B - center).normalized;
                        float dot = Vector2.Dot(a, b);
                        if (dot < -.60f || dot > .80f) continue;
                        float half = Mathf.Min(roads[i].Width, roads[j].Width) * .5f;
                        var diagonal = (a + b).normalized;
                        float level = roads[i].Height;
                        // Join the road ribbon ends through the angled intersection, without a round plaza at every corner.
                        Quad(center, center + a * (half + WalkWidth), center + diagonal * (half + WalkWidth),
                            center + b * (half + WalkWidth), level - .018f, 2);
                        Quad(center, center + a * half, center + diagonal * half, center + b * half, level + .001f, 1);
                    }
                }

                void Register(Vector2 point, Street road)
                {
                    if (!arms.TryGetValue(point, out var roads)) arms.Add(point, roads = new List<Street>());
                    roads.Add(road);
                }
            }

            public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float y, int material)
            {
                var low = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
                var high = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
                var footprint = Rect.MinMaxRect(low.x, low.y, high.x, high.y);
                if (!InsidePlayArea(city, footprint))
                {
                    WriteQuad(a, b, c, d, y, material);
                    return;
                }

                // Offset pavement and intersection triangles can cross the boundary even when their centerline does not.
                // Keep only the four nonoverlapping strips outside the playable rectangle, including the exterior seams.
                var quad = new[] { a, b, c, d };
                var left = Clip(quad, 0, city.min.x, true);
                var right = Clip(quad, 0, city.max.x, false);
                var middle = Clip(Clip(quad, 0, city.min.x, false), 0, city.max.x, true);
                WritePolygon(left, y, material);
                WritePolygon(right, y, material);
                WritePolygon(Clip(middle, 1, city.min.z, true), y, material);
                WritePolygon(Clip(middle, 1, city.max.z, false), y, material);
            }

            private static List<Vector2> Clip(IReadOnlyList<Vector2> polygon, int axis, float edge, bool low)
            {
                var clipped = new List<Vector2>(polygon.Count + 1);
                if (polygon.Count == 0) return clipped;
                var previous = polygon[polygon.Count - 1];
                bool before = low ? previous[axis] <= edge : previous[axis] >= edge;
                foreach (var point in polygon)
                {
                    bool inside = low ? point[axis] <= edge : point[axis] >= edge;
                    if (before != inside)
                    {
                        Vector2 hit = Vector2.LerpUnclamped(previous, point, (edge - previous[axis]) / (point[axis] - previous[axis]));
                        hit[axis] = edge;
                        clipped.Add(hit);
                    }
                    if (inside) clipped.Add(point);
                    previous = point;
                    before = inside;
                }
                return clipped;
            }

            private void WritePolygon(List<Vector2> polygon, float y, int material)
            {
                if (polygon.Count < 3) return;
                int index = vertices.Count;
                for (int i = 1; i + 1 < polygon.Count; i++)
                {
                    var a = polygon[i] - polygon[0]; var b = polygon[i + 1] - polygon[0];
                    float area = a.x * b.y - a.y * b.x;
                    if (Mathf.Abs(area) < .00001f) continue;
                    parts[material].Add(index);
                    parts[material].Add(index + (area > 0f ? i + 1 : i));
                    parts[material].Add(index + (area > 0f ? i : i + 1));
                }
                foreach (var p in polygon) { vertices.Add(At(p, y)); normals.Add(Vector3.up); uv.Add(p * .08f); }
            }

            private void WriteQuad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float y, int material)
            {
                int index = vertices.Count;
                Add(a); Add(b); Add(c); Add(d);
                bool ccw = (b.x - a.x) * (d.y - a.y) - (b.y - a.y) * (d.x - a.x) > 0f;
                parts[material].Add(index);
                parts[material].Add(index + (ccw ? 2 : 1));
                parts[material].Add(index + (ccw ? 1 : 2));
                parts[material].Add(index);
                parts[material].Add(index + (ccw ? 3 : 2));
                parts[material].Add(index + (ccw ? 2 : 3));

                void Add(Vector2 p) { vertices.Add(At(p, y)); normals.Add(Vector3.up); uv.Add(p * .08f); }
            }

            public Mesh Save()
            {
                var mesh = new Mesh { name = "DistantNeighborhoodGround", subMeshCount = parts.Length,
                    indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uv);
                for (int i = 0; i < parts.Length; i++) mesh.SetTriangles(parts[i], i, false);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
                if (existing == null)
                {
                    AssetDatabase.CreateAsset(mesh, MeshPath);
                    return mesh;
                }
                EditorUtility.CopySerialized(mesh, existing);
                Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                AssetDatabase.SaveAssetIfDirty(existing);
                return existing;
            }
        }

        private static Transform AddGroup(Transform parent, string name)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            return group;
        }

        private static void AddRenderer(Transform root, string name, Mesh mesh, Material[] materials,
            Vector3 position, Quaternion rotation, Vector3 scale)
        {
            var item = new GameObject(name);
            item.transform.SetParent(root, false);
            item.transform.SetPositionAndRotation(position, rotation);
            item.transform.localScale = scale;
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = item.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
    }
}
