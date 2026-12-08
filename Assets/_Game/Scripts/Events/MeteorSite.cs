using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Stage 2 of the meteor strike (design doc 8.9): the crater, debris and barricade at the chosen junction.
    // The whole intersection and its sidewalks, plus the configured margin, are fenced off for the rider (layer 8);
    // traffic, walkers and hazards ignore it. The walls come on after the dust delay; anyone still inside is hopped out.
    // If no standable spot exists, the walls stay off and the check retries, so the rider and loose items are not trapped.
    public sealed class MeteorSite : MonoBehaviour
    {
        private const int RiderOnlyLayer = 8;
        private const float PostSpacing = 3f;
        private const float SearchStep = 0.75f;
        private const float CornerEpsilon = 0.001f;
        private const string CurvedLitShader = "DeliveryRider/Curved Lit";
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private DeliverySession session;
        private MeteorStrikeSettings settings;
        private RiderMotor rider;
        private RiderPhoneRecovery phone;
        private CapsuleCollider riderCapsule;
        private Vector3 centre;
        private Vector2[] blocked = Array.Empty<Vector2>();
        private readonly List<Collider> walls = new List<Collider>();
        private readonly Collider[] overlaps = new Collider[8];
        private readonly RaycastHit[] groundHits = new RaycastHit[16];
        private Material postMaterial;
        private Material tapeMaterial;
        private MeteorCrater crater;
        private float nextCheckAt;
        private float outwardSign = 1f;
        private bool ready;
        private bool impacted;
        private double impactAt;

        public IReadOnlyList<Vector2> BlockedFootprint => blocked;
        public Vector3 Centre => centre;

        // The warning map uses the same tested outline as the site that appears at impact.
        public static Vector2[] BlockedOutline(Vector2[] footprint, float margin)
        {
            if (footprint == null || footprint.Length < 3) return Array.Empty<Vector2>();
            return Offset(footprint, Mathf.Max(0f, margin), SignedArea(footprint) >= 0f ? 1f : -1f);
        }

        // Driven by MeteorStrikeEvent while this root is inactive: no art or collider is exposed before impact.
        public IEnumerator Prepare(Vector3 siteCentre, Vector2[] footprint, MeteorStrikeSettings siteSettings, DeliverySession deliverySession)
        {
            centre = siteCentre;
            settings = siteSettings;
            session = deliverySession;
            transform.SetPositionAndRotation(centre, Quaternion.identity);
            if (settings == null || footprint == null || footprint.Length < 3)
            {
                Debug.LogWarning("Meteor site needs a footprint and settings.", this);
                enabled = false;
                yield break;
            }

            outwardSign = SignedArea(footprint) >= 0f ? 1f : -1f;
            blocked = BlockedOutline(footprint, settings.FootprintMargin);
            var player = session != null ? session.Player : null;
            rider = player != null ? player.GetComponent<RiderMotor>() : null;
            phone = player != null ? player.GetComponent<RiderPhoneRecovery>() : null;
            riderCapsule = player != null ? player.GetComponent<CapsuleCollider>() : null;
            BuildMaterials();
            var craterObject = new GameObject("MeteorCrater");
            craterObject.transform.SetParent(transform, false);
            crater = craterObject.AddComponent<MeteorCrater>();
            yield return crater.Prepare(centre, blocked, settings);
            BuildBarricade();
            yield return null;
            BuildWalls();
            SetWalls(false);
            ready = true;
            if (impacted) Reveal();
        }

        public void Show(double impactTime)
        {
            impacted = true;
            impactAt = impactTime;
            if (ready) Reveal();
        }

        private void Reveal()
        {
            nextCheckAt = (float)impactAt + settings.RevealSeconds;
            crater.Apply();
            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (Time.time < nextCheckAt) return;
            nextCheckAt = Time.time + settings.ReturnCheckSeconds;
            RelocateInside();
            SetWalls(!AnyInside());
        }

        private void RelocateInside()
        {
            RelocateRider();
            RelocatePhone();
            RelocateFood();
        }

        private void RelocateRider()
        {
            if (rider == null || rider.IsRecovering || !rider.IsGroundedForHazards) return;
            if (!Contains(rider.transform.position)) return;
            if (TryFindOutside(rider.transform.position, out var target)) rider.TryHopTo(target);
        }

        private void RelocatePhone()
        {
            if (phone == null) return;
            var dropped = phone.DroppedPhone;
            if (dropped == null || !Contains(dropped.position)) return;
            if (TryFindOutside(dropped.position, out var target)) phone.TryMoveDroppedPhone(target);
        }

        private void RelocateFood()
        {
            if (session == null) return;
            var food = session.DroppedFood;
            if (food == null || !Contains(food.position)) return;
            if (TryFindOutside(food.position, out var target)) food.position = target;
        }

        // Walls stay off while anything is inside: a failed relocation must never trap the rider or a loose item.
        private bool AnyInside()
        {
            if (rider != null && Contains(rider.transform.position)) return true;
            // The player can exist without a RiderMotor component in a malformed scene. Walls must stay off rather
            // than close on a player that this component cannot relocate.
            if (rider == null && session != null && session.Player != null && Contains(session.Player.position)) return true;
            var dropped = phone != null ? phone.DroppedPhone : null;
            if (dropped != null && Contains(dropped.position)) return true;
            var food = session != null ? session.DroppedFood : null;
            return food != null && Contains(food.position);
        }

        public bool Contains(Vector3 world)
        {
            if (blocked.Length < 3) return false;
            var point = new Vector2(world.x, world.z);
            bool inside = false;
            for (int i = 0, j = blocked.Length - 1; i < blocked.Length; j = i++)
            {
                var a = blocked[j];
                var b = blocked[i];
                if ((a.y > point.y) != (b.y > point.y)
                    && point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        // A relocation must not put the rider or a loose item behind a closed-zone wall.
        private bool OpenGround(Vector3 world)
        {
            if (session?.ZoneMap == null) return true;
            string zone = session.ZoneMap.ZoneAt(world);
            return zone == null || session.IsZoneOpen(zone);
        }

        // The clearance is measured from the closest edge or corner along that feature's outward normal.
        private bool TryFindOutside(Vector3 from, out Vector3 target)
        {
            target = from;
            if (blocked.Length < 3) return false;
            var flat = new Vector2(from.x, from.z);
            var closest = ClosestFeature(flat, blocked, out int edge, out float t);
            var normal = OutwardNormalAt(edge, t);
            var basePoint = closest + normal * settings.RelocateClearance;
            // Search a small ring around the nearest safe spot instead of four fixed points. Keep both the candidate
            // and the actual stand point within the documented clearance; an obstacle may cost a farther search, but
            // it must not push the rider or a loose item farther out than the document allows.
            // The tiny tolerance only absorbs float error from the normal/ground calculation; the target is still
            // the documented 1.5 m, not a farther search.
            float limit = settings.RelocateClearance + 0.001f;
            for (int ring = 0; ring <= 2; ring++)
            {
                float radius = ring * SearchStep;
                int count = ring == 0 ? 1 : ring * 8;
                for (int i = 0; i < count; i++)
                {
                    var direction = ring == 0 ? Vector2.zero
                        : new Vector2(Mathf.Cos(i * Mathf.PI * 2f / count), Mathf.Sin(i * Mathf.PI * 2f / count));
                    var point = basePoint + direction * radius;
                    if (TryOutsidePoint(from, point, limit, out var stand))
                    {
                        target = stand;
                        return true;
                    }
                }
            }
            // A wider fence can meet a building along the closest edge. Try the other edges too, keeping the same
            // maximum clearance from the polygon, rather than leaving every wall disabled around a trapped item.
            bool found = false;
            float best = float.PositiveInfinity;
            for (int edgeIndex = 0; edgeIndex < blocked.Length; edgeIndex++)
            {
                var a = blocked[edgeIndex];
                var b = blocked[(edgeIndex + 1) % blocked.Length];
                var delta = b - a;
                int steps = Mathf.Max(1, Mathf.CeilToInt(delta.magnitude / SearchStep));
                float closestT = Mathf.Clamp01(Vector2.Dot(flat - a, delta) / Mathf.Max(0.0001f, delta.sqrMagnitude));
                for (int i = 0; i <= steps + 1; i++)
                {
                    float along = i == 0 ? closestT : (i - 1f) / steps;
                    var point = Vector2.Lerp(a, b, along) + OutwardNormalAt(edgeIndex, along) * settings.RelocateClearance;
                    float distance = (point - flat).sqrMagnitude;
                    if (distance >= best || !TryOutsidePoint(from, point, limit, out var stand)) continue;
                    best = distance;
                    target = stand;
                    found = true;
                }
            }
            return found;
        }

        private bool TryOutsidePoint(Vector3 from, Vector2 point, float limit, out Vector3 stand)
        {
            stand = from;
            if (DistanceToPolygon(point, blocked) > limit) return false;
            var world = new Vector3(point.x, from.y, point.y);
            if (Contains(world) || !OpenGround(world) || !TryStand(world, out stand)) return false;
            return DistanceToPolygon(new Vector2(stand.x, stand.z), blocked) <= limit;
        }

        private Vector2 OutwardNormalAt(int edge, float t)
        {
            var a = blocked[edge];
            var b = blocked[(edge + 1) % blocked.Length];
            var direction = (b - a).normalized;
            var edgeNormal = new Vector2(direction.y, -direction.x) * outwardSign;
            if (t > CornerEpsilon && t < 1f - CornerEpsilon) return edgeNormal;

            int vertex = t <= CornerEpsilon ? edge : (edge + 1) % blocked.Length;
            var previous = blocked[vertex] - blocked[(vertex - 1 + blocked.Length) % blocked.Length];
            var next = blocked[(vertex + 1) % blocked.Length] - blocked[vertex];
            var previousNormal = new Vector2(previous.y, -previous.x).normalized * outwardSign;
            var nextNormal = new Vector2(next.y, -next.x).normalized * outwardSign;
            var cornerNormal = previousNormal + nextNormal;
            return cornerNormal.sqrMagnitude > 1e-6f ? cornerNormal.normalized : edgeNormal;
        }

        private bool TryStand(Vector3 point, out Vector3 stand)
        {
            stand = point;
            // The expanded fence can overlap a frontage. Sample the ground below roofs/cars, then let the capsule
            // clearance check reject the building, instead of relocating the rider onto its roof.
            int hits = Physics.RaycastNonAlloc(point + Vector3.up * 4f, Vector3.down, groundHits, 8f, settings.GroundMask, QueryTriggerInteraction.Ignore);
            if (hits == groundHits.Length) return false;
            int ground = -1;
            float farthest = -1f;
            for (int i = 0; i < hits; i++)
            {
                var hit = groundHits[i];
                if (hit.rigidbody != null || hit.normal.y < 0.82f || hit.distance <= farthest) continue;
                farthest = hit.distance;
                ground = i;
            }
            if (ground < 0) return false;
            var floor = groundHits[ground].point;
            stand = floor;
            if (Contains(stand) || !OpenGround(stand)) return false;
            if (riderCapsule == null)
            {
                stand.y += 0.04f;
                return true;
            }

            float half = riderCapsule.height * Mathf.Abs(riderCapsule.transform.lossyScale.y) * 0.5f;
            stand.y = floor.y + half - riderCapsule.center.y + 0.04f;
            float radius = riderCapsule.radius * Mathf.Max(Mathf.Abs(riderCapsule.transform.lossyScale.x), Mathf.Abs(riderCapsule.transform.lossyScale.z)) * 0.95f;
            var capsuleCentre = stand + riderCapsule.transform.TransformVector(riderCapsule.center);
            float length = Mathf.Max(0f, half - radius);
            int count = Physics.OverlapCapsuleNonAlloc(capsuleCentre - Vector3.up * length, capsuleCentre + Vector3.up * length, radius, overlaps, settings.GroundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var collider = overlaps[i];
                if (collider == riderCapsule || collider.transform.IsChildOf(riderCapsule.transform)) continue;
                return false;
            }
            return count < overlaps.Length;
        }

        private void BuildMaterials()
        {
            var baseMaterial = settings.SiteMaterial;
            postMaterial = MakeMaterial(new Color(1f, 0.72f, 0.08f), baseMaterial);
            tapeMaterial = MakeMaterial(new Color(0.95f, 0.55f, 0.05f), baseMaterial);
        }

        // The settings material is a real asset, so its shader and variants are included in builds. The shader
        // lookup is only a fallback for a settings asset that has no material assigned yet.
        private static Material MakeMaterial(Color color, Material baseMaterial)
        {
            Material material;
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

        private void BuildBarricade()
        {
            var posts = new List<Vector2>();
            for (int i = 0; i < blocked.Length; i++)
            {
                var a = blocked[i];
                var b = blocked[(i + 1) % blocked.Length];
                int count = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / PostSpacing));
                for (int p = 0; p < count; p++) AddUnique(posts, Vector2.Lerp(a, b, p / (float)count));
                AddUnique(posts, b);
                BuildTape(a, b);
            }
            foreach (var post in posts) BuildPost(post);
        }

        private void BuildPost(Vector2 point)
        {
            var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            post.name = "BarricadePost";
            post.transform.SetParent(transform, false);
            float ground = GroundY(point) - centre.y;
            post.transform.localPosition = new Vector3(point.x - centre.x, ground + 0.45f, point.y - centre.z);
            post.transform.localScale = new Vector3(0.09f, 0.45f, 0.09f);
            StripCollider(post);
            Paint(post, postMaterial);
        }

        private void BuildTape(Vector2 a, Vector2 b)
        {
            float length = Vector2.Distance(a, b);
            if (length < 0.2f) return;
            var tape = GameObject.CreatePrimitive(PrimitiveType.Cube);
            tape.name = "BarricadeTape";
            tape.transform.SetParent(transform, false);
            float ground = (GroundY(a) + GroundY(b)) * 0.5f - centre.y;
            var middle = (a + b) * 0.5f;
            tape.transform.localPosition = new Vector3(middle.x - centre.x, ground + 0.72f, middle.y - centre.z);
            tape.transform.localRotation = Quaternion.LookRotation(new Vector3(b.x - a.x, 0f, b.y - a.y), Vector3.up);
            tape.transform.localScale = new Vector3(0.06f, 0.12f, length);
            StripCollider(tape);
            Paint(tape, tapeMaterial);
        }

        private void BuildWalls()
        {
            for (int i = 0; i < blocked.Length; i++)
            {
                var a = blocked[i];
                var b = blocked[(i + 1) % blocked.Length];
                float length = Vector2.Distance(a, b);
                if (length < 0.2f) continue;
                var go = new GameObject("MeteorWall");
                go.layer = RiderOnlyLayer;
                go.transform.SetParent(transform, false);
                float ground = (GroundY(a) + GroundY(b)) * 0.5f - centre.y;
                var middle = (a + b) * 0.5f;
                go.transform.localPosition = new Vector3(middle.x - centre.x, ground + settings.WallHeight * 0.5f, middle.y - centre.z);
                go.transform.localRotation = Quaternion.LookRotation(new Vector3(b.x - a.x, 0f, b.y - a.y), Vector3.up);
                var box = go.AddComponent<BoxCollider>();
                box.size = new Vector3(settings.WallThickness, settings.WallHeight, length);
                walls.Add(box);
            }
        }

        private void SetWalls(bool on)
        {
            foreach (var wall in walls) if (wall != null) wall.enabled = on;
            // The dirt cap becomes solid on the same schedule; other agents ignore layer 8.
            if (crater != null) crater.SetSolid(on);
        }

        private float GroundY(Vector2 point)
        {
            var origin = new Vector3(point.x, centre.y + 4f, point.y);
            // Building roofs also have normal.y ~ 1, so pick the deepest horizontal hit (the ground).
            float best = float.NegativeInfinity;
            float y = centre.y;
            foreach (var hit in Physics.RaycastAll(origin, Vector3.down, 8f, settings.GroundMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.normal.y < 0.7f || hit.distance <= best) continue;
                best = hit.distance;
                y = hit.point.y;
            }
            return y;
        }

        private static void AddUnique(List<Vector2> points, Vector2 point)
        {
            foreach (var other in points) if ((other - point).sqrMagnitude < 0.09f) return;
            points.Add(point);
        }

        private static Vector2[] Offset(Vector2[] polygon, float margin, float sign)
        {
            if (polygon == null || polygon.Length < 3 || margin <= 0f) return polygon != null ? (Vector2[])polygon.Clone() : Array.Empty<Vector2>();
            var result = new Vector2[polygon.Length];
            for (int i = 0; i < polygon.Length; i++)
            {
                var previous = polygon[(i - 1 + polygon.Length) % polygon.Length];
                var current = polygon[i];
                var next = polygon[(i + 1) % polygon.Length];
                var first = (current - previous).normalized;
                var second = (next - current).normalized;
                var normalFirst = new Vector2(first.y, -first.x) * sign;
                var normalSecond = new Vector2(second.y, -second.x) * sign;
                var p1 = current + normalFirst * margin;
                var p2 = current + normalSecond * margin;
                float denominator = first.x * second.y - first.y * second.x;
                if (Mathf.Abs(denominator) < 1e-4f)
                {
                    result[i] = current + (normalFirst + normalSecond).normalized * margin;
                    continue;
                }
                float t = ((p2.x - p1.x) * second.y - (p2.y - p1.y) * second.x) / denominator;
                result[i] = p1 + first * t;
            }
            return result;
        }

        private static float SignedArea(Vector2[] polygon)
        {
            float sum = 0f;
            for (int i = 0; i < polygon.Length; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % polygon.Length];
                sum += a.x * b.y - b.x * a.y;
            }
            return sum * 0.5f;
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

        private static Vector2 ClosestFeature(Vector2 point, Vector2[] polygon, out int edge, out float t)
        {
            var best = polygon[0];
            edge = 0;
            t = 0f;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < polygon.Length; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % polygon.Length];
                var delta = b - a;
                float candidateT = Mathf.Clamp01(Vector2.Dot(point - a, delta) / Mathf.Max(1e-5f, delta.sqrMagnitude));
                var candidate = a + delta * candidateT;
                float distance = (candidate - point).sqrMagnitude;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                best = candidate;
                edge = i;
                t = candidateT;
            }
            return best;
        }

        private static void StripCollider(GameObject go)
        {
            var collider = go.GetComponent<Collider>();
            if (collider == null) return;
            collider.enabled = false;
            UnityEngine.Object.Destroy(collider);
        }

        private static void Paint(GameObject go, Material material)
        {
            if (material == null) return;
            var renderer = go.GetComponent<Renderer>();
            if (renderer != null) renderer.sharedMaterial = material;
        }

        // Inactive preparation objects also need explicit cleanup when a warning is cancelled.
        public void Release()
        {
            gameObject.SetActive(false);
            if (crater != null) crater.Release();
            if (postMaterial != null) Destroy(postMaterial);
            if (tapeMaterial != null) Destroy(tapeMaterial);
            postMaterial = tapeMaterial = null;
        }

        private void OnDestroy() => Release();
    }
}
