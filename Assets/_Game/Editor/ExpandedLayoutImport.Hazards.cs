using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

namespace DeliveryRider.Editor
{
    // The branch baked its hazard candidates for its own planner, which moves hydrants and manholes from their spot's
    // centre as it places them and also uses hydrants in alleys. Main's planner places every candidate where it is, so
    // on the wide map hydrants (and the monkeys copied from them) stood 1 m inside the carriageway. This holds the wide
    // map's candidates to main's own bake rules (HazardSlotInstaller, MusclemanInstaller): hydrants 0.6 m past the
    // carriageway on main roads only, alley melon piles just inside the alley edge, doors with a wall behind them,
    // musclemen with nothing solid where they stand, and none of the branch's own types. Changes the candidates asset
    // only; safe to run again.
    public static partial class ExpandedLayoutImport
    {
        private static readonly string[] BranchOnlyTypes = { "cat", "clone", "dog", "falling" };
        private const float HydrantPastKerb = 0.6f, FitJunctionMargin = 2f;

        // Entry point with the wide scene open (Apply runs the same steps after closing the branch scene).
        public static string FitHazards()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != Target) throw new InvalidOperationException("Open " + Target + " first.");
            var report = new StringBuilder("[ExpandedHazards] ");
            FitMainRules(scene, report);
            AddMainHazardTypes(report);
            report.Append($"wet mud candidates {WetMudInstaller.ApplyToScene(scene)}; ");
            report.Append($"flyer candidates {FlyerHazardInstaller.RefreshCandidates(scene)}; ");
            return report.ToString();
        }

        private static void FitMainRules(Scene scene, StringBuilder report)
        {
            var candidates = AssetDatabase.LoadAssetAtPath<HazardCandidates>(CandidatesPath) ?? throw new InvalidOperationException("Missing " + CandidatesPath);
            // The scene has more than one road network; the planner's own one is what places hazards.
            var network = (RoadNetwork)new SerializedObject(Find<HazardPlanner>(scene)).FindProperty("ground").objectReferenceValue
                ?? throw new InvalidOperationException("The hazard planner has no road network.");
            var terrain = new HashSet<Collider>();
            var ground = new SerializedObject(network).FindProperty("ground");
            for (int i = 0; i < ground.arraySize; i++)
                if (ground.GetArrayElementAtIndex(i).objectReferenceValue is Collider collider) terrain.Add(collider);
            var rider = Find<RiderMotor>(scene);
            float pileHalf = SlidingShellInstaller.PlacementHalfExtent(rider);
            var roads = network.Roads.Where(r => r.Container != null).ToArray();
            Physics.SyncTransforms();

            var spotRoads = new Dictionary<int, RoadSurface>();
            RoadSurface RoadAt(int spot)
            {
                if (!spotRoads.TryGetValue(spot, out var road))
                    spotRoads[spot] = road = roads.OrderBy(r => Lateral(r, candidates.Spots[spot].position)).First();
                return road;
            }
            // Inside another road's carriageway (a junction or crossing), as main's bake measures it.
            bool InJunction(Vector3 p, RoadSurface own) => roads.Any(r => r != own && Lateral(r, p) < r.HalfWidth + FitJunctionMargin);
            bool Clear(Vector3 feet) => Physics.OverlapCapsule(feet + Vector3.up * 0.5f, feet + Vector3.up * 1.5f, 0.5f, ~0, QueryTriggerInteraction.Ignore).All(terrain.Contains);
            bool ClearPile(Vector3 feet, Vector3 along) => Physics.OverlapBox(feet + Vector3.up * 1.2f, new Vector3(pileHalf, 1.1f, pileHalf),
                Quaternion.LookRotation(along), ~0, QueryTriggerInteraction.Ignore).All(terrain.Contains);
            bool Wall(Vector3 feet, Vector3 outward)
            {
                var origin = feet + Vector3.up * 1.2f - outward * 0.3f;
                return Physics.RaycastAll(origin, outward, 2.5f, ~0, QueryTriggerInteraction.Ignore).Any(h => !terrain.Contains(h.collider) && h.rigidbody == null);
            }

            var kept = new List<HazardCandidate>();
            int branchOnly = 0, hydrants = 0, hydrantsDropped = 0, melons = 0, melonsDropped = 0, doorsDropped = 0, musclemenDropped = 0;
            foreach (var source in candidates.Candidates)
            {
                var c = source;
                if (BranchOnlyTypes.Contains(c.type)) { branchOnly++; continue; }
                bool hasSpot = c.spot >= 0 && c.spot < candidates.Spots.Count;
                if (c.type == "hydrant" && hasSpot)
                {
                    var road = RoadAt(c.spot);
                    var centre = candidates.Spots[c.spot].position;
                    var outward = Outward(c, centre);
                    var p = network.OnGround(centre + outward * (road.HalfWidth + HydrantPastKerb), 0f);
                    if (road.Kind == RoadKind.Alley || !Clear(p) || InJunction(p, road)) { hydrantsDropped++; continue; }
                    c.position = p;
                    c.rotation = Quaternion.LookRotation(-outward);
                    c.halfWidth = road.HalfWidth;
                    c.alley = false;
                    hydrants++;
                }
                else if (c.type == "melon" && hasSpot && RoadAt(c.spot).Kind == RoadKind.Alley)
                {
                    // Main roads keep their sidewalk piles; an alley pile moves just inside the alley edge.
                    var road = RoadAt(c.spot);
                    var centre = candidates.Spots[c.spot].position;
                    var p = network.OnGround(centre + Outward(c, centre) * (road.HalfWidth - pileHalf - 0.05f), 0f);
                    var along = Vector3.ProjectOnPlane(c.rotation * Vector3.forward, Vector3.up).normalized;
                    if (road.HalfWidth < pileHalf + 0.05f || !ClearPile(p, along) || InJunction(p, road)) { melonsDropped++; continue; }
                    c.position = p;
                    c.halfWidth = road.HalfWidth;
                    c.alley = true;
                    melons++;
                }
                else if (c.type == "door") { doorsDropped++; continue; }
                else if (c.type == "muscleman" && Physics.OverlapCapsule(c.position + Vector3.up * 0.8f, c.position + Vector3.up * 2.2f, 0.75f, ~0, QueryTriggerInteraction.Ignore)
                    .Any(h => h.attachedRigidbody == null && !terrain.Contains(h))) { musclemenDropped++; continue; }
                kept.Add(c);
            }
            candidates.Configure(candidates.Spots.ToArray(), kept.ToArray());
            EditorUtility.SetDirty(candidates);
            AssetDatabase.SaveAssetIfDirty(candidates);
            report.Append($"hydrants {hydrants} on the sidewalk ({hydrantsDropped} dropped: alley, blocked or junction), alley melons {melons} inside the edge ({melonsDropped} dropped), ")
                .Append($"retired door candidates {doorsDropped}, blocked musclemen {musclemenDropped}, branch-only candidates {branchOnly} removed; ");
        }

        // Away from the road's centre line, towards the side the candidate is on.
        private static Vector3 Outward(HazardCandidate c, Vector3 centre)
        {
            var away = Vector3.ProjectOnPlane(c.position - centre, Vector3.up);
            if (away.sqrMagnitude > 0.04f) return away.normalized;
            return Vector3.ProjectOnPlane(c.rotation * Vector3.right * (c.side < 0 ? -1f : 1f), Vector3.up).normalized;
        }

        // Flat distance from a road's centre line.
        private static float Lateral(RoadSurface road, Vector3 point)
        {
            var container = road.Container;
            var local = (float3)container.transform.InverseTransformPoint(point);
            float best = float.PositiveInfinity;
            foreach (var spline in container.Splines)
            {
                SplineUtility.GetNearestPoint(spline, local, out float3 near, out float _);
                var world = container.transform.TransformPoint(near);
                best = Mathf.Min(best, Vector2.Distance(new Vector2(world.x, world.z), new Vector2(point.x, point.z)));
            }
            return best;
        }
    }
}
