using UnityEngine;

namespace DeliveryRider
{
    [DisallowMultipleComponent]
    public sealed partial class FlyerHazard : MonoBehaviour, IPlacedHazard
    {
        private SimulationUpdateGate simulation;
        public const string Type = "flyer";
        [SerializeField] private DeliverySession session;
        [SerializeField] private SpriteRenderer sheet;
        [SerializeField] private Transform stand;
        private HazardSlot slot;
        [SerializeField, Min(1f)] private float halfWidth = 2.5f;
        [SerializeField, Min(1f)] private float triggerHalfLength = 5.5f;
        [SerializeField, Min(.1f)] private float warningSeconds = .6f;
        [SerializeField, Min(.1f)] private float travelSeconds = .9f;
        [SerializeField, Min(.1f)] private float coverSeconds = 1.2f;
        [SerializeField, Min(0f)] private float retriggerSeconds = 7f;
        private const int SheetCount = 3;
        private const float GlideStart = .66f;
        // The gust starts this long before the rider reaches the stand, so the sheets cross at any riding speed.
        private const float LeadSeconds = 1.15f;
        private const float MaximumAim = 4f;
        private static readonly float[] WindSpeeds = { 3.9f, 3.6f, 3.3f };
        private static readonly float[] ReleaseOffsets = { 0f, .09f, .17f };
        private static readonly float[] TravelScales = { .60f, .80f, 1f };
        private static readonly float[] CrossingOffsets = { -1.85f, -.45f, 1.10f };
        private static readonly float[] CrossingHeights = { 1.03f, 1.14f, 1.27f };
        private readonly RaycastHit[] casts = new RaycastHit[24];
        private readonly Collider[] overlaps = new Collider[24];
        private readonly Paper[] papers = new Paper[SheetCount];

        private enum Phase { Warning, Flying, Falling, Done }
        private struct Paper
        {
            public SpriteRenderer Renderer;
            public Phase Phase;
            public Vector3 Previous, DropOrigin, GlideOrigin, GlideVelocity;
            public Vector3 GroundPosition, GroundNormal;
            public Quaternion DropRotation;
            public float DropStartedAt, Aim;
            public bool Crumpled;
        }

        private Rigidbody riderBody;
        private Color sheetTint;
        private bool active, wasInLane, gustHit;
        private float elapsed, canTriggerAt, approachSide;
        private Vector3 StandTop => new Vector3(-halfWidth + .38f, 1.48f, -.85f);

        public void Place(DeliverySession owner, RoadNetwork ground, HazardCandidate spot)
        {
            session = owner;
            halfWidth = spot.halfWidth;
            if (stand != null)
            {
                var basePoint = transform.TransformPoint(new Vector3(-halfWidth + .22f, 0f, -.85f));
                stand.position = ground != null ? ground.OnGround(basePoint, .075f) : basePoint;
            }
        }

        private void Awake()
        {
            if (session == null || session.Player == null || sheet == null || sheet.sprite == null)
            { enabled = false; return; }

            slot = GetComponent<HazardSlot>();
            riderBody = session.Player.GetComponent<Rigidbody>();
            sheetTint = sheet.color;
            sheet.enabled = false;
            for (int i = 0; i < papers.Length; i++)
            {
                var renderer = i == 0 ? sheet : Instantiate(sheet, transform);
                papers[i] = new Paper { Renderer = renderer, Phase = Phase.Done };
            }
            fx = IncidentFx.For(this);
        }

        private void OnDisable()
        {
            wasInLane = false;
            ResetGust();
        }

        private void FixedUpdate()
        {
            if (session.IsSettled || SceneController.IsLoading)
            {
                ResetGust();
                return;
            }
            if (session.IsPaused || !session.HasDayStarted) return;
            if (!active && !simulation.IsNear(session, transform.position)) return;

            var local = transform.InverseTransformPoint(session.Player.position);
            float speed = RiderVelocity().z;
            // Only a rider coming closer meets the longer reach.
            float reach = local.z * speed < 0f ? Mathf.Max(triggerHalfLength, Mathf.Abs(speed) * LeadSeconds) : triggerHalfLength;
            bool inLane = Mathf.Abs(local.x) < halfWidth && Mathf.Abs(local.z) < reach && local.y > -.6f && local.y < 3f;
            bool entered = inLane && !wasInLane;
            wasInLane = inLane;
            if (!active)
            {
                if (!entered || Time.time < canTriggerAt || !session.CanMove || (slot != null && !slot.StrikeAllowed)) return;
                BeginGust(local.z < 0f ? -1f : 1f);
                return;
            }

            elapsed += Time.fixedDeltaTime;
            bool anyVisible = false;
            for (int i = 0; i < papers.Length; i++)
            {
                UpdatePaper(ref papers[i], i);
                anyVisible |= papers[i].Phase != Phase.Done;
            }
            if (!anyVisible) ResetGust();
        }

        private void BeginGust(float side)
        {
            active = true;
            gustHit = false;
            elapsed = 0f;
            // Mirror the fan once for the entrance. Each sheet is aimed once as it leaves the stand; none follows the rider.
            approachSide = side;
            for (int i = 0; i < papers.Length; i++)
            {
                ref var paper = ref papers[i];
                paper.Phase = Phase.Warning;
                paper.Aim = 0f;
                AnimateWarning(paper.Renderer, i, 0f);
                paper.Renderer.enabled = true;
            }
            AudioManager.Instance?.PlaySFX3D("flyer_rustle", transform.TransformPoint(StandTop));
        }

        private void UpdatePaper(ref Paper paper, int index)
        {
            if (paper.Phase == Phase.Done) return;
            if (paper.Phase == Phase.Falling)
            {
                AnimateFall(ref paper, index);
                return;
            }

            float release = warningSeconds + ReleaseOffsets[index];
            if (paper.Phase == Phase.Warning)
            {
                if (elapsed < release)
                {
                    AnimateWarning(paper.Renderer, index, elapsed / release);
                    return;
                }
                paper.Phase = Phase.Flying;
                paper.Aim = AimAhead(index);
                CacheGlide(ref paper, index);
                paper.Previous = FlightPosition(index, 0f);
            }

            float crossingSeconds = travelSeconds * TravelScales[index];
            float age = elapsed - release;
            float glideAge = age - crossingSeconds * GlideStart;
            float glide = 1f - Mathf.Exp(-Mathf.Max(0f, glideAge) / .64f);
            float progress = age / crossingSeconds;
            Vector3 next = glideAge <= 0f
                ? FlightPosition(index, progress)
                : GlidePosition(paper.GlideOrigin, paper.GlideVelocity, index, glideAge);
            Quaternion rotation = Face(index, progress, glide);
            Vector2 size = paper.Renderer.sprite.bounds.size;
            float scale = PaperScale(index);
            var extent = new Vector3(size.x * scale * .5f, size.y * scale * .5f, .022f);
            if (FindContact(paper.Previous, next, rotation, extent, out bool riderHit, out Vector3 stop, out RaycastHit surface))
            {
                if (riderHit)
                {
                    var motion = next - paper.Previous;
                    var direction = motion.sqrMagnitude > .000001f ? motion : transform.right;
                    if (!gustHit && session.TryObscureWithFlyer(coverSeconds, direction))
                    {
                        gustHit = true;
                        AudioManager.Instance?.PlaySFX("flyer_slap");
                    }
                    HidePaper(ref paper);
                }
                else
                    BeginFall(ref paper, stop, rotation, surface);
                return;
            }

            MovePaper(paper.Renderer, next, rotation, scale);
            paper.Previous = next;
        }

        private Vector3 PaperStart(int index) => StandTop + new Vector3(.035f * index, -.045f * index, .13f * (index - 1));

        private Vector3 RiderVelocity() => riderBody != null ? transform.InverseTransformDirection(riderBody.linearVelocity) : Vector3.zero;

        // How far along the road this sheet's path must move to meet a rider who keeps the present line and speed. The
        // middle sheet meets the rider, the others keep their places in the fan around it. Swerving away still works.
        private float AimAhead(int index)
        {
            var rider = transform.InverseTransformPoint(session.Player.position);
            float crossing = .2f;
            while (crossing < GlideStart && transform.InverseTransformPoint(FlightPosition(index, crossing)).x < rider.x) crossing += .02f;
            crossing = Mathf.Min(crossing, GlideStart);
            float meet = rider.z + RiderVelocity().z * crossing * travelSeconds * TravelScales[index];
            if (index != 1) meet += approachSide * CrossingOffsets[index];
            float planned = transform.InverseTransformPoint(FlightPosition(index, crossing)).z;
            return Mathf.Clamp((meet - planned) / AimShare(index, crossing), -MaximumAim, MaximumAim);
        }

        // The part of the aim already reached at this point of the flight: nothing at the stand, all of it on the centre line.
        private float AimShare(int index, float t)
        {
            float u = FlightShare(t), start = PaperStart(index).x;
            float centerU = -start / (FarEdgeLimit(index) - start);
            return u + (1f - centerU) * u * (1f - u) / (centerU * (1f - centerU));
        }

        // The gust lifts and accelerates the sheets before they slow, spread and descend.
        private static float FlightShare(float t) => t + .13f * Mathf.Sin(t * Mathf.PI) - .075f * Mathf.Sin(t * 2f * Mathf.PI);

        private Vector3 FlightPosition(int index, float t)
        {
            float u = FlightShare(t);
            Vector3 start = PaperStart(index);
            float endX = FarEdgeLimit(index);
            float centerU = -start.x / (endX - start.x);
            float drift = u * (1f - u) / (centerU * (1f - centerU));
            float endZ = approachSide * CrossingOffsets[index] * 1.25f;
            float crossZ = approachSide * CrossingOffsets[index];
            float z = Mathf.LerpUnclamped(start.z, endZ, u)
                + (crossZ - Mathf.LerpUnclamped(start.z, endZ, centerU)) * drift
                + papers[index].Aim * AimShare(index, t);
            float y = Mathf.LerpUnclamped(start.y, .43f, u)
                + (CrossingHeights[index] - Mathf.LerpUnclamped(start.y, .43f, centerU)) * drift
                + .16f * Mathf.Sin(Mathf.PI * u) * (centerU - u);
            return transform.TransformPoint(new Vector3(Mathf.LerpUnclamped(start.x, endX, u), y, z));
        }

        private float FarEdgeLimit(int index) => halfWidth * (.31f - .055f * index);

        private void CacheGlide(ref Paper paper, int index)
        {
            const float sample = .001f;
            paper.GlideOrigin = transform.InverseTransformPoint(FlightPosition(index, GlideStart));
            var tangent = FlightPosition(index, GlideStart + sample) - FlightPosition(index, GlideStart - sample);
            paper.GlideVelocity = transform.InverseTransformVector(tangent) / (2f * sample * travelSeconds * TravelScales[index]);
        }

        private Vector3 GlidePosition(Vector3 origin, Vector3 velocity, int index, float seconds)
        {
            float room = Mathf.Max(.01f, Mathf.Min(FarEdgeLimit(index), halfWidth * .15f) - origin.x);
            float x = origin.x + room * (1f - Mathf.Exp(-velocity.x * seconds / room));
            // Approach wind speed without a planned end point. The sheet only stops on contact.
            const float windResponse = .42f;
            float windSpeed = Mathf.Sign(velocity.z) * WindSpeeds[index];
            float z = origin.z + windSpeed * seconds
                + (velocity.z - windSpeed) * windResponse * (1f - Mathf.Exp(-seconds / windResponse));

            float catchAir = 1f - Mathf.Exp(-seconds / .32f);
            catchAir *= catchAir;
            float lift = catchAir * Mathf.Exp(-seconds * .28f);
            float settling = seconds - 1.35f * (1f - Mathf.Exp(-seconds / 1.35f));
            float y = origin.y + velocity.y * .085f * (1f - Mathf.Exp(-seconds / .085f))
                + lift * (.39f + .13f * Mathf.Sin(seconds * 6f + index * 1.7f)) - .27f * settling;
            x -= .12f * lift * (.5f + .5f * Mathf.Sin(seconds * 6f + index));
            return transform.TransformPoint(new Vector3(x, y, z));
        }

        private void AnimateWarning(SpriteRenderer paper, int index, float t)
        {
            float sway = Mathf.Sin(t * Mathf.PI);
            Vector3 lift = new Vector3(0f, -.13f * (1f - t) + .22f * sway,
                .07f * sway * Mathf.Sin(t * 12f + index));
            var flutter = Quaternion.Euler(19f * sway * Mathf.Sin(t * 14f + index), -35f * (1f - t), 12f * sway);
            MovePaper(paper, transform.TransformPoint(PaperStart(index) + lift), Face(index, 0f) * flutter, PaperScale(index));
        }

        private Quaternion Face(int index, float t, float glide = 0f)
        {
            float beat = t * (12f + index) + index * 1.6f;
            beat += .47f * Mathf.Sin(beat * .57f);
            float flatten = Mathf.SmoothStep(0f, 1f, glide);
            float pitch = 25f * Mathf.Sin(beat) + 8f * Mathf.Sin(beat * 1.43f + index);
            float yaw = 34f + 29f * Mathf.Sin(beat * .63f + .25f * Mathf.Sin(beat));
            float roll = 16f * Mathf.Sin(beat * .89f + .43f) + (index - 1) * 11f;
            // The sheet periodically presents a flat face to the breeze, then settles.
            return transform.rotation * Quaternion.Euler(Mathf.Lerp(pitch, 73f + pitch * .32f, flatten), yaw, roll);
        }

        private void BeginFall(ref Paper paper, Vector3 point, Quaternion rotation, RaycastHit surface)
        {
            paper.Phase = Phase.Falling;
            paper.DropStartedAt = elapsed;
            paper.DropOrigin = point;
            paper.DropRotation = rotation;
            paper.Crumpled = Vector3.Dot(surface.normal, Vector3.up) < .6f;
            paper.GroundNormal = surface.normal;
            // Move the centre to the contact plane without pulling it sideways to the cast hit point.
            paper.GroundPosition = point - surface.normal * (Vector3.Dot(point - surface.point, surface.normal) - .018f);
            MovePaper(paper.Renderer, point, rotation, paper.Renderer.transform.localScale.x);
        }

        private void AnimateFall(ref Paper paper, int index)
        {
            float t = Mathf.Clamp01((elapsed - paper.DropStartedAt) / (paper.Crumpled ? .38f : .48f));
            var renderer = paper.Renderer;
            float scale = PaperScale(index);
            if (paper.Crumpled)
            {
                var point = paper.DropOrigin - transform.up * (.50f * t * t);
                var rotation = paper.DropRotation * Quaternion.Euler(72f * t, 30f * t, 48f * t);
                MovePaper(renderer, point, rotation, scale);
                renderer.transform.localScale = new Vector3(scale * (1f - .64f * t), scale * (1f - .74f * t), 1f);
            }
            else
            {
                float settle = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 2f));
                var facing = paper.DropRotation * Vector3.forward;
                var normal = Vector3.Dot(facing, paper.GroundNormal) >= 0f ? paper.GroundNormal : -paper.GroundNormal;
                var flat = Quaternion.FromToRotation(facing, normal) * paper.DropRotation;
                MovePaper(renderer, Vector3.Lerp(paper.DropOrigin, paper.GroundPosition, settle),
                    Quaternion.Slerp(paper.DropRotation, flat, settle), scale);
            }
            var tint = sheetTint;
            tint.a *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.55f, 1f, t));
            renderer.color = tint;
            if (t >= 1f) HidePaper(ref paper);
        }

        private static float PaperScale(int index) => 1f - .06f * index;

        private static void MovePaper(SpriteRenderer paper, Vector3 point, Quaternion orientation, float scale)
        {
            paper.transform.SetPositionAndRotation(point, orientation);
            paper.transform.localScale = new Vector3(scale, scale, 1f);
        }

        private void HidePaper(ref Paper paper)
        {
            paper.Phase = Phase.Done;
            if (paper.Renderer == null) return;
            paper.Renderer.enabled = false;
            paper.Renderer.color = sheetTint;
        }

        private void ResetGust()
        {
            if (active) canTriggerAt = Time.time + retriggerSeconds;
            active = false;
            for (int i = 0; i < papers.Length; i++) HidePaper(ref papers[i]);
        }

        private bool FindContact(Vector3 from, Vector3 to, Quaternion rotation, Vector3 extent,
            out bool riderHit, out Vector3 stop, out RaycastHit surface)
        {
            riderHit = false;
            stop = from;
            surface = default;
            int count = Physics.OverlapBoxNonAlloc(from, extent, overlaps, rotation, ~0, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                var collider = overlaps[i];
                if (IsRider(collider)) riderHit = true;
                else if (IsObstacle(collider))
                {
                    riderHit = false;
                    // A rotating edge can overlap the ground at the start of a step.
                    // Check that same collider for an upward-facing surface immediately below the sheet.
                    if (collider.Raycast(new Ray(from + Vector3.up * .06f, Vector3.down), out var ground,
                            extent.magnitude + .08f) && Vector3.Dot(ground.normal, Vector3.up) >= .6f)
                        surface = ground;
                    return true;
                }
            }
            if (riderHit) return true;
            var motion = to - from;
            float length = motion.magnitude;
            if (length <= .0001f) return false;
            var direction = motion / length;
            count = Physics.BoxCastNonAlloc(from, extent, direction, casts, rotation, length, ~0, QueryTriggerInteraction.Ignore);

            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = casts[i];
                bool isRider = IsRider(hit.collider);
                if (!isRider && !IsObstacle(hit.collider)) continue;
                if (hit.distance > nearest || hit.distance == nearest && isRider) continue;
                nearest = hit.distance;
                riderHit = isRider;
                surface = hit;
            }
            if (float.IsPositiveInfinity(nearest)) return false;
            stop = from + direction * Mathf.Max(0f, nearest - .018f);
            return true;
        }

        private bool IsRider(Collider other) => other != null && other.attachedRigidbody != null
            && other.attachedRigidbody.transform == session.Player;

        private bool IsObstacle(Collider other) => other != null && other.attachedRigidbody == null
            && !other.transform.IsChildOf(transform);
    }
}
