using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // Ground dust uses walking-dust meshes; the flight trail uses rounded smoke meshes with the same Cloud shader.
    // Positions stay in raw world space. Cloud.shader bends each whole heap exactly once; never add a follower here.
    [DefaultExecutionOrder(1200)]
    public sealed class MeteorCloudPuffs : MonoBehaviour
    {
        private enum Kind { Free, Trail, Cover, Rising, Smoke }

        private sealed class Puff
        {
            public Transform transform;
            public MeshFilter filter;
            public Mesh groundShape, trailShape;
            public MeshRenderer renderer;
            public Kind kind;
            public Vector3 origin, velocity, spread, stretch, angularVelocity;
            public Quaternion rotation;
            public double born;
            public float lifetime, width, seed, gravity;
        }

        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int TintId = Shader.PropertyToID("_Tint");
        private static readonly int ShadeId = Shader.PropertyToID("_DayCloudShade");
        private static readonly int LitId = Shader.PropertyToID("_DayCloudLit");
        private static readonly int SwellId = Shader.PropertyToID("_NearCloudSwell");
        private static readonly int LookId = Shader.PropertyToID("_NearCloudLook");
        private static readonly int CurveId = Shader.PropertyToID("_NearCloudCurve");
        private static readonly int FadeStartId = Shader.PropertyToID("_FadeStart");
        private static readonly int FadeEndId = Shader.PropertyToID("_FadeEnd");
        private static readonly int BaseLockId = Shader.PropertyToID("_BaseLock");

        private MeteorStrikeSettings settings;
        private MeteorGround ground;
        private MeteorWarningVisual warning;
        private MeteorSite site;
        private Puff[] puffs;
        private Vector3[] coverPoints;
        private MaterialPropertyBlock block;
        private System.Random random;
        private Vector3 centre, previousTrail;
        private Vector2 minimum, maximum;
        private float coverWidth, trailDistance;
        private double impactAt, coverAt, previousTrailAt, clearCoverAt = double.PositiveInfinity;
        private int prepared, smokeAttempted;
        private bool impacted, coverStarted, risingStarted, ready;

        // MaterialPropertyBlock creates a native Unity object; construction/field initialization cannot do that.
        private void Awake() => block = new MaterialPropertyBlock();

        internal void Initialize(MeteorStrikeSettings strikeSettings, MeteorGround siteGround, Vector3 siteCentre, Vector2[] footprint)
        {
            settings = strikeSettings;
            ground = siteGround;
            centre = siteCentre;
            // Cosmetic randomness must never consume the event's candidate/schedule RNG or Unity's gameplay RNG.
            random = new System.Random(Mathf.RoundToInt(centre.x * 100f) ^ (Mathf.RoundToInt(centre.z * 100f) * 397));
            puffs = new Puff[settings.CloudPuffCapacity];
            coverPoints = new Vector3[settings.ImpactCoverPuffs];
            minimum = maximum = new Vector2(centre.x, centre.z);
            if (footprint == null) return;
            foreach (var point in footprint)
            {
                minimum = Vector2.Min(minimum, point);
                maximum = Vector2.Max(maximum, point);
            }
        }

        // Runs before terrain preparation under the SAME frame budget. Nothing is instantiated at impact or emission.
        internal IEnumerator Prepare(Vector2[] footprint, MeteorPreparationBudget budget)
        {
            var shapes = settings.CloudPuffShapes;
            if (settings.CloudMaterial == null || shapes == null || shapes.Count == 0)
                throw new InvalidOperationException("Meteor clouds need the Cloud material and dust meshes (Update Meteor Visibility Assets).");
            for (int i = 0; i < shapes.Count; i++)
                if (shapes[i] == null) throw new InvalidOperationException("A meteor cloud mesh reference is missing.");
            var trailShapes = settings.WarningSmokeShapes;
            if (trailShapes == null || trailShapes.Count == 0)
                throw new InvalidOperationException("Meteor trail needs rounded smoke meshes (Update Meteor Visibility Assets).");
            for (int i = 0; i < trailShapes.Count; i++)
                if (trailShapes[i] == null) throw new InvalidOperationException("A meteor trail mesh reference is missing.");

            PrepareCoverPoints(footprint);
            int skyLayer = LayerMask.NameToLayer(MeteorWarningVisual.SkyLayerName);
            for (int i = 0; i < puffs.Length; i++)
            {
                if (budget.Exhausted) yield return null;
                var go = new GameObject("MeteorCloudPuff");
                go.transform.SetParent(transform, false);
                // During warning these puffs share the meteor's extended camera distance. Ground effects return to
                // the normal world layer at impact, when MeteorWarningVisual restores the camera's original range.
                if (skyLayer >= 0 && !impacted) go.layer = skyLayer;
                var filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = shapes[i % shapes.Count];
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.enabled = false;
                renderer.sharedMaterial = settings.CloudMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.allowOcclusionWhenDynamic = false;
                puffs[i] = new Puff
                {
                    transform = go.transform, filter = filter, groundShape = shapes[i % shapes.Count],
                    trailShape = trailShapes[i % trailShapes.Count], renderer = renderer, seed = Range(0f, 100f),
                };
                prepared++;
            }
            ready = true;
        }

        internal void SetWarning(MeteorWarningVisual source)
        {
            warning = source;
            previousTrail = source.SmokeOrigin;
            previousTrailAt = Time.timeAsDouble;
            trailDistance = 0f;
        }

        internal void BeginImpact(MeteorSite impactSite)
        {
            warning = null;
            site = impactSite;
            impacted = true;
            impactAt = Time.timeAsDouble;
            // Reuse the entire pool for impact. Flight puffs have the same lifetime as the old warning-owned wake.
            for (int i = 0; i < prepared; i++)
            {
                Release(puffs[i]);
                puffs[i].transform.gameObject.layer = gameObject.layer;
            }
        }

        private void Update()
        {
            if (settings == null || Time.deltaTime <= 0f) return;
            double now = Time.timeAsDouble;
            // Release expired slots before emitting. A full pool drops a puff instead of queuing a later burst.
            for (int i = 0; i < prepared; i++)
            {
                var puff = puffs[i];
                if (puff.kind != Kind.Free && puff.kind != Kind.Cover && now - puff.born >= puff.lifetime) Release(puff);
            }
            if (!impacted) { EmitTrail(now); return; }

            float elapsed = (float)(now - impactAt);
            float delay = settings.ImpactDustStartSeconds;
            // A zero/very short warning may finish before the pool is ready. The hit is never delayed; only these
            // cosmetic bursts wait. The site cannot reveal ahead of this pool because preparation is sequential.
            if (ready && !risingStarted && elapsed >= delay * 0.5f)
            {
                EmitRising(now);
                risingStarted = true;
            }
            if (ready && !coverStarted && elapsed >= delay)
            {
                EmitCover(now);
                coverStarted = true;
            }
            if (coverStarted && double.IsPositiveInfinity(clearCoverAt)
                && (site == null || (site.IsRevealed && now >= site.RevealedAt + settings.RevealSeconds)))
                clearCoverAt = now;
            if (coverStarted && now >= clearCoverAt + settings.ImpactDustClearSeconds)
                for (int i = 0; i < coverPoints.Length; i++) Release(puffs[i]);

            if (ready) EmitSmoke(now, elapsed);
            if (elapsed < settings.ImpactSmokeSeconds || !coverStarted || double.IsPositiveInfinity(clearCoverAt)) return;
            for (int i = 0; i < prepared; i++) if (puffs[i].kind != Kind.Free) return;
            Destroy(gameObject);
        }

        private void EmitTrail(double now)
        {
            if (warning == null) return;
            var current = warning.SmokeOrigin;
            var delta = current - previousTrail;
            float distance = delta.magnitude;
            float density = settings.WarningSmokePerMetre;
            if (density > 0f && distance > 0.0001f)
            {
                float spacing = 1f / density;
                trailDistance %= spacing;
                float first = spacing - trailDistance;
                var axis = warning.TrailDirection;
                var side = Vector3.Cross(axis, Vector3.up);
                side = side.sqrMagnitude > 0.001f ? side.normalized : Vector3.right;
                var across = Vector3.Cross(side, axis).normalized;
                double frameSeconds = Math.Max(0d, now - previousTrailAt);
                // Sample along the travelled segment, including the fast final dive. Bound work even after a hitch.
                int count = Mathf.Min(puffs.Length, Mathf.Max(0, Mathf.FloorToInt((distance - first) / spacing) + 1));
                for (int i = 0; i < count; i++)
                {
                    float along = Mathf.Clamp01((first + i * spacing) / distance);
                    double born = now - frameSeconds * (1f - along);
                    float life = settings.WarningSmokeTrailSeconds * Range(0.85f, 1.15f);
                    if (now - born >= life) continue;
                    var puff = Rent(0);
                    if (puff == null) break;
                    var jitter = (side * Range(-1f, 1f) + across * Range(-1f, 1f)) * (settings.WarningSmokeWidth * 0.1f);
                    var position = previousTrail + delta * along + jitter;
                    var velocity = settings.WarningSmokeWind + axis * 0.2f
                        + side * Range(-0.15f, 0.15f) + across * Range(-0.15f, 0.15f);
                    Activate(puff, Kind.Trail, position, velocity, born, life, settings.WarningSmokeWidth * Range(0.8f, 1.2f));
                    puff.spread = (side * Range(-1f, 1f) + across * Range(-1f, 1f)) * settings.WarningSmokeSpread;
                }
                trailDistance = (trailDistance + distance) % spacing;
            }
            previousTrail = current;
            previousTrailAt = now;
        }

        private void EmitCover(double now)
        {
            coverAt = now;
            // These slots are reserved until cover ends, so lingering smoke never punches holes in the footprint.
            for (int i = 0; i < coverPoints.Length; i++)
                Activate(puffs[i], Kind.Cover, coverPoints[i], Vector3.zero, now, 1f, coverWidth);
        }

        private void EmitRising(double now)
        {
            for (int i = 0; i < settings.ImpactRisingPuffs; i++)
            {
                var puff = Rent(coverPoints.Length);
                if (puff == null) break;
                var direction = Radial();
                var position = centre + direction * Range(0f, settings.CraterRadius * 0.3f);
                position.y = ground.Height(new Vector2(position.x, position.z), centre.y) + 0.25f;
                Activate(puff, Kind.Rising, position, direction * Range(1.5f, 3.5f) + Vector3.up * (settings.ImpactEjectaLift * Range(0.7f, 1f)),
                    now, Range(0.8f, 1.2f), Range(2f, 3.3f));
                puff.gravity = 4f;
            }
        }

        private void EmitSmoke(double now, float elapsed)
        {
            int total = settings.ImpactSmokeParticles;
            float seconds = settings.ImpactSmokeSeconds;
            float first = Mathf.Min(0.35f, seconds * 0.1f);
            float duration = Mathf.Max(0.01f, seconds * 0.55f - first);
            int due = elapsed < first ? 0 : Mathf.Min(total, 1 + Mathf.FloorToInt((elapsed - first) / duration * total));
            int live = 0;
            for (int i = 0; i < prepared; i++) if (puffs[i].kind == Kind.Smoke) live++;
            // Skip missed emission times after a long hitch; never do unbounded catch-up work.
            int attempts = Mathf.Min(puffs.Length, Mathf.Max(0, due - smokeAttempted));
            smokeAttempted = due;
            for (int i = 0; i < attempts && live < settings.AftermathLivePuffs && elapsed < seconds - 0.1f; i++)
            {
                var puff = Rent(coverPoints.Length);
                if (puff == null) break;
                var position = centre + Radial() * Range(0f, settings.CraterRadius * 0.7f);
                // Sample at birth, after any terrain deformation, rather than floating at the old road height.
                position.y = ground.Height(new Vector2(position.x, position.z), centre.y) + 0.2f;
                float life = Mathf.Min(seconds - elapsed, seconds * Range(0.3f, 0.45f));
                Activate(puff, Kind.Smoke, position, new Vector3(Range(-0.2f, 0.2f), Range(0.35f, 0.7f), Range(-0.2f, 0.2f)),
                    now, life, Range(2.8f, 4.5f));
                live++;
            }
        }

        private void LateUpdate()
        {
            if (settings == null) return;
            double now = Time.timeAsDouble;
            float curve = !impacted && warning != null ? warning.SkyCurveShare : 1f;
            var ambient = RenderSettings.ambientLight.linear;
            var sun = RenderSettings.sun;
            var direct = sun != null && sun.enabled ? sun.color.linear * sun.intensity : Color.black;
            block.SetVector(ShadeId, ambient);
            block.SetVector(LitId, ambient + direct);
            block.SetVector(SwellId, new Vector4(settings.CloudBillow, (float)(now % 10000d) * 0.3f, 4f, 0f));
            block.SetVector(LookId, new Vector4(0.06f, 1f, 0f, 0f));
            block.SetFloat(CurveId, curve);
            // Normal sky clouds blend away at 140-240m. This event's trail must remain visible across the map.
            block.SetFloat(FadeStartId, settings.WarningViewDistance + 100f);
            block.SetFloat(FadeEndId, settings.WarningViewDistance + 200f);
            for (int i = 0; i < prepared; i++)
            {
                var puff = puffs[i];
                if (puff.kind == Kind.Free) continue;
                float age = Mathf.Max(0f, (float)(now - puff.born));
                float t = Mathf.Clamp01(age / puff.lifetime);
                bool cover = puff.kind == Kind.Cover;
                bool trail = puff.kind == Kind.Trail;
                float coverFade = double.IsPositiveInfinity(clearCoverAt) ? 1f
                    : 1f - Mathf.Clamp01((float)(now - clearCoverAt) / settings.ImpactDustClearSeconds);
                float fade = cover
                    ? Mathf.Min(Mathf.Clamp01((float)(now - coverAt) / 0.12f), coverFade)
                    : Mathf.Min(Mathf.Clamp01(t / 0.18f), Mathf.Clamp01((1f - t) / 0.45f));
                var position = puff.origin + puff.velocity * age
                    + (puff.spread - Vector3.up * puff.gravity) * (0.5f * age * age);
                puff.transform.position = position;
                if (trail) puff.transform.rotation = Quaternion.Euler(puff.angularVelocity * age) * puff.rotation;
                float scale = cover ? 1f : Mathf.Lerp(0.75f, 1.5f, t);
                if (trail)
                {
                    // Modest swelling followed by shrinking breaks up the old end of the wake instead of filling it.
                    scale = Mathf.Lerp(0.75f, 1.15f, t)
                        * (1f - Mathf.SmoothStep(0f, 0.55f, Mathf.InverseLerp(0.4f, 1f, t)));
                }
                float width = puff.width * scale;
                puff.transform.localScale = Vector3.Scale(new Vector3(width, width * (cover ? 0.5f : 1f), width), puff.stretch);
                block.SetFloat(FadeId, fade);
                block.SetFloat(SeedId, puff.seed);
                block.SetFloat(BaseLockId, trail ? 0f : 1f);
                block.SetColor(TintId, puff.kind == Kind.Trail ? settings.CloudTrailTint : puff.kind == Kind.Smoke ? settings.CloudSmokeTint : settings.CloudDustTint);
                puff.renderer.SetPropertyBlock(block);
                // Shader growth stays inside the mesh; noise and whole-cloud curvature may extend past its bounds.
                puff.renderer.ResetBounds();
                var bounds = puff.renderer.bounds;
                bounds.Expand(Mathf.Abs(puff.transform.localScale.x) * settings.CloudBillow * 3f);
                var bent = bounds;
                bent.center += (CurvedWorld.Bend(position) - position) * curve;
                bounds.Encapsulate(bent);
                puff.renderer.bounds = bounds;
            }
        }

        private void PrepareCoverPoints(Vector2[] footprint)
        {
            int count = coverPoints.Length;
            var size = Vector2.Max(maximum - minimum, Vector2.one * 4f);
            // Split complete rows rather than leaving an incomplete last row uncovered, including odd counts.
            int rows = Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(count * size.y / size.x)), 1, count);
            float cellZ = size.y / rows;
            float widest = 0f;
            for (int row = 0, index = 0; row < rows; row++)
            {
                int columns = count / rows + (row < count % rows ? 1 : 0);
                float cellX = size.x / columns;
                widest = Mathf.Max(widest, Mathf.Max(cellX, cellZ));
                for (int column = 0; column < columns; column++, index++)
                {
                    var point = minimum + new Vector2((column + 0.5f) * cellX, (row + 0.5f) * cellZ);
                    if (!MeteorFootprint.Contains(point, footprint)) point = ClosestInside(point, footprint);
                    coverPoints[index] = new Vector3(point.x, ground.Height(point, centre.y) + 0.1f, point.y);
                }
            }
            // Dust meshes are roughly 1m wide but only .65m deep. Overlap the heaps in BOTH directions.
            coverWidth = widest * 2.1f;
        }

        private Vector2 ClosestInside(Vector2 point, Vector2[] footprint)
        {
            if (footprint == null || footprint.Length < 3) return new Vector2(centre.x, centre.z);
            float best = float.PositiveInfinity;
            var nearest = point;
            for (int i = 0; i < footprint.Length; i++)
            {
                var a = footprint[i];
                var edge = footprint[(i + 1) % footprint.Length] - a;
                var candidate = a + edge * Mathf.Clamp01(Vector2.Dot(point - a, edge) / Mathf.Max(0.0001f, edge.sqrMagnitude));
                float distance = (point - candidate).sqrMagnitude;
                if (distance < best) { best = distance; nearest = candidate; }
            }
            return Vector2.Lerp(nearest, new Vector2(centre.x, centre.z), 0.02f);
        }

        private Puff Rent(int first)
        {
            for (int i = first; i < prepared; i++) if (puffs[i].kind == Kind.Free) return puffs[i];
            return null;
        }

        private void Activate(Puff puff, Kind kind, Vector3 position, Vector3 velocity, double now, float life, float width)
        {
            puff.kind = kind;
            puff.origin = position;
            puff.velocity = velocity;
            puff.born = now;
            puff.lifetime = Mathf.Max(0.01f, life);
            puff.width = width;
            puff.gravity = 0f;
            puff.spread = Vector3.zero;
            puff.angularVelocity = Vector3.zero;
            puff.stretch = Vector3.one;
            puff.filter.sharedMesh = kind == Kind.Trail ? puff.trailShape : puff.groundShape;
            // Keep the cover's wide/deep axes aligned to its grid; other puffs can tumble around the vertical axis.
            float yaw = kind == Kind.Cover ? (random.Next(2) == 0 ? 0f : 180f) : Range(0f, 360f);
            puff.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (kind == Kind.Trail)
            {
                puff.rotation = Quaternion.Euler(Range(-180f, 180f), yaw, Range(-180f, 180f));
                puff.stretch = new Vector3(Range(0.85f, 1.15f), Range(0.85f, 1.15f), Range(0.85f, 1.15f));
                puff.angularVelocity = new Vector3(Range(-18f, 18f), Range(-22f, 22f), Range(-18f, 18f));
            }
            puff.transform.SetPositionAndRotation(position, puff.rotation);
            puff.renderer.enabled = true;
        }

        private static void Release(Puff puff)
        {
            puff.kind = Kind.Free;
            puff.renderer.enabled = false;
        }

        private Vector3 Radial()
        {
            float angle = Range(0f, Mathf.PI * 2f);
            return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        }

        private float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
    }
}
