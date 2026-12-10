using System.Collections;
using UnityEngine;

namespace DeliveryRider
{
    // Shared pieces of the smaller events: peel, flyers, sky dancer, flocks, car hits and punches.
    // Numbers follow Tools/IncidentViewer (events-low-street.js, events-low-sky.js), where the look was approved.
    public sealed partial class IncidentFx
    {
        internal static readonly Color[] DuckDown = { Tone(255, 255, 252), Tone(246, 240, 222), Tone(255, 226, 150) };
        internal static readonly Color[] ChickenDown = { Tone(255, 255, 255), Tone(250, 236, 214), Tone(226, 120, 70) };
        private static readonly Color PeelYellow = Tone(255, 226, 92), PunchGold = Tone(255, 220, 126);
        private static readonly Color ScrapCream = Tone(250, 246, 236), ScrapOrange = Tone(240, 128, 60);
        private static readonly Color[] LampColors = { Tone(236, 240, 244), Tone(255, 190, 90), Tone(200, 72, 60) };
        private static readonly RaycastHit[] floorHits = new RaycastHit[16];

        /* ---- building blocks ---- */

        // Cosmetic dice, so the gameplay random numbers stay untouched.
        internal bool Chance(float share) => R() < share;
        internal int Pick(int count) => random.Next(count);

        internal void LooseFeathers(Vector3 position, int count, float speed, Color[] colours)
        {
            for (int i = 0; i < count; i++)
                Emit(Look.Feather, new Particle
                {
                    position = position, velocity = new Vector3(R() - .5f, R() * .75f, R() - .5f).normalized * (speed * R(.6f, 1.4f)), seconds = R(.9f, 1.7f),
                    size = Vector3.one * R(.12f, .2f), color = colours[i % colours.Length], gravity = .16f, drag = 1.9f, spin = R(3f, 7f),
                    rotation = RandomTurn(), life = Life.Rubble
                });
        }

        // The ground below a point, looking past people and cars.
        private static bool TryFloor(Vector3 from, out Vector3 floor)
        {
            int count = Physics.RaycastNonAlloc(from + Vector3.up * .3f, Vector3.down, floorHits, 8f, ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            floor = from;
            for (int i = 0; i < count; i++)
            {
                var hit = floorHits[i];
                if (hit.rigidbody != null || hit.normal.y < .6f || hit.distance >= nearest) continue;
                nearest = hit.distance;
                floor = hit.point;
            }
            return nearest < float.PositiveInfinity;
        }

        /* ---- banana peel ---- */

        internal void PeelGlint(Vector3 peel)
            => Twinkle(peel + new Vector3((R() - .5f) * .5f, .3f, (R() - .5f) * .4f), Vector3.up * .2f, .5f, .42f, Tone(255, 250, 200));

        // The hazard is used up; a copy of its look squirts out from under the foot, lands behind and vanishes.
        internal void SlipPeel(Transform peel, Vector3 forward)
        {
            forward = Vector3.ProjectOnPlane(forward, Vector3.up);
            if (forward.sqrMagnitude < .01f) forward = Vector3.ProjectOnPlane(peel.forward, Vector3.up);
            forward.Normalize();
            var side = Vector3.Cross(Vector3.up, forward);
            var at = peel.position;
            Ring(at, 1.7f, .3f);
            Footstep(at, 1.1f, 6);
            for (int i = 0; i < 9; i++)
                Line(at + side * ((R() - .5f) * .7f) + Vector3.up * (.06f + R() * .25f),
                    side * ((R() - .5f) * 2f) + Vector3.up * (.5f + R()) + forward * R(5f, 9f), .3f, .07f, PeelYellow);
            StartCoroutine(PeelFlight(CopyLook(peel), side * 1.6f + Vector3.up * 6.4f - forward * 4.2f));
        }

        // Only the drawn parts: no colliders and no scripts.
        private Transform CopyLook(Transform source)
        {
            var copy = new GameObject(source.name + " look").transform;
            copy.SetParent(transform, false);
            copy.SetPositionAndRotation(source.position, source.rotation);
            var whole = source.lossyScale;
            copy.localScale = whole;
            foreach (var part in source.GetComponentsInChildren<MeshRenderer>())
            {
                if (!part.enabled || !part.TryGetComponent<MeshFilter>(out var shape)) continue;
                var piece = new GameObject(part.name) { layer = part.gameObject.layer }.transform;
                piece.SetParent(copy, false);
                piece.SetPositionAndRotation(part.transform.position, part.transform.rotation);
                var size = part.transform.lossyScale;
                piece.localScale = new Vector3(size.x / whole.x, size.y / whole.y, size.z / whole.z);
                piece.gameObject.AddComponent<MeshFilter>().sharedMesh = shape.sharedMesh;
                var picture = piece.gameObject.AddComponent<MeshRenderer>();
                picture.sharedMaterials = part.sharedMaterials;
                picture.shadowCastingMode = part.shadowCastingMode;
            }
            return copy;
        }

        private IEnumerator PeelFlight(Transform peel, Vector3 velocity)
        {
            const float squashed = .08f, shrinkFrom = 1.05f, seconds = 1.2f;
            var size = peel.localScale;
            var turn = peel.rotation;
            float floor = peel.position.y, pitch = 0f, yaw = 0f;
            bool landed = false;
            for (float age = 0f; age < seconds && peel != null; age += Time.deltaTime)
            {
                float dt = Time.deltaTime;
                velocity += Vector3.down * (22f * dt);
                var at = peel.position + velocity * dt;
                yaw += 860f * dt;
                if (!landed) pitch -= 630f * dt;
                if (at.y < floor)
                {
                    at.y = floor;
                    if (!landed)
                    {
                        landed = true;
                        pitch = 0f;
                        Footstep(at, .8f, 4);
                    }
                    velocity = new Vector3(velocity.x * .5f, velocity.y * -.3f, velocity.z * .5f);
                }
                float flat = age < squashed ? .35f : 1f, wide = 1f + (1f - flat) * .5f;
                peel.SetPositionAndRotation(at, turn * Quaternion.Euler(pitch, yaw, 0f));
                peel.localScale = Vector3.Scale(size, new Vector3(wide, flat, wide)) * Mathf.Clamp(1f - (age - shrinkFrom) / (seconds - shrinkFrom), .001f, 1f);
                yield return null;
            }
            if (peel == null) yield break;
            DustBurst(peel.position, 6, .6f);
            Destroy(peel.gameObject);
        }

        /* ---- flyers ---- */

        internal void FlyerWind(Vector3 stand, Vector3 wind, Vector3 along)
            => Line(stand - wind * .9f + along * ((R() - .5f) * 2.6f) + Vector3.up * R(.15f, 2.1f),
                wind * R(8f, 12f) + along * ((R() - .5f) * 1.4f) + Vector3.up * ((R() - .4f) * .9f), .34f, .05f, new Color(1f, 1f, 1f, .75f));

        internal void FlyerScrap(Vector3 stand, Vector3 wind, Vector3 along)
        {
            float size = R(.09f, .15f);
            Emit(Look.Paper, new Particle
            {
                position = stand + along * ((R() - .5f) * .5f) + Vector3.up * R(.8f, 1.5f),
                velocity = wind * R(3f, 6f) + along * ((R() - .5f) * 3f) + Vector3.up * R(.8f, 2.6f),
                seconds = R(.9f, 1.5f), size = new Vector3(size, size * 1.25f, .006f), color = R() < .67f ? ScrapCream : ScrapOrange, gravity = .12f,
                drag = .7f, spin = R(5f, 11f), rotation = RandomTurn(), floor = stand.y + .03f, bounces = true, life = Life.Rubble
            });
        }

        internal void FlyerSlap(Vector3 face, Vector3 wind)
        {
            Star(face, 1.7f);
            var along = Vector3.Cross(Vector3.up, wind);
            for (int i = 0; i < 8; i++)
                Line(face, wind * (2f + (R() - .5f) * 5f) + along * ((R() - .5f) * 4f) + Vector3.up * ((R() - .3f) * 5f), .22f, .06f, Tone(255, 238, 190));
        }

        /* ---- sky dancer ---- */

        internal void BlowerAir(Vector3 blower)
        {
            var outward = Around(R());
            Line(blower + outward * .42f + Vector3.up * .5f, outward * .5f + Vector3.up * R(3.5f, 6f), .26f, .045f, new Color(1f, 1f, 1f, .67f));
        }

        /* ---- flocks ---- */

        internal void PigeonRush(Vector3 centre, Vector3 feet)
        {
            Feathers(centre + Vector3.up * .3f, 26, 3.4f);
            Ring(feet, 2.4f, .35f);
            for (int i = 0; i < 14; i++)
                Line(centre + Vector3.up * .2f, new Vector3(R() - .5f, R() - .3f, R() - .5f).normalized * R(5f, 8f), .28f, .06f, new Color(1f, 1f, 1f, .9f));
        }

        // A chicken leaves the rider's head.
        internal void ChickenGone(Vector3 position)
        {
            LooseFeathers(position, 12, 3f, ChickenDown);
            for (int i = 0; i < 5; i++) Puff(position, AnyWay() * 2f, R(.3f, .55f), R(.35f, .6f), Cloud, 4f);
        }

        // One feather for the screen overlay. The caller owns and destroys the sprite and its texture.
        internal static Sprite CreateFeatherSprite()
        {
            var picture = Draw(128, FeatherPixel);
            var sprite = Sprite.Create(picture, new Rect(0f, 0f, picture.width, picture.height), Vector2.one * .5f, 100f, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        private static Color FeatherPixel(Vector2 p)
        {
            Color rim = new Color32(93, 102, 117, 255), fill = new Color32(236, 239, 244, 255), shaft = new Color32(140, 149, 165, 255);
            float blade = Mathf.Clamp01((p.y + .7f) / 1.66f);
            float edge = .36f * Mathf.Sqrt(Mathf.Max(0f, Mathf.Sin(Mathf.Pow(blade, .85f) * Mathf.PI))) - Mathf.Abs(p.x);
            bool quill = Mathf.Abs(p.x) < .026f && p.y > -.96f && p.y < .74f;
            if (edge <= 0f)
            {
                rim.a = quill ? 1f : 0f;
                return rim;
            }
            var color = quill ? shaft : Color.Lerp(rim, fill, Smooth(.035f, .065f, edge));
            color.a = quill ? 1f : Smooth(0f, .02f, edge);
            return color;
        }

        /* ---- car against rider ---- */

        internal void PlayCarHit(Vector3 contact, Vector3 direction)
        {
            TryFloor(contact, out var ground);
            Impact(contact, 3.3f, ground, 2.8f);
            var side = Vector3.Cross(Vector3.up, direction);
            for (int i = 0; i < 10; i++)
                Chunk(Look.Cube, contact, side * ((R() - .5f) * 7f) + Vector3.up * R(2f, 5f) + direction * R(1f, 6f), 1.1f,
                    new Vector3(.2f, .03f, .13f) * R(.5f, 1.1f), LampColors[i % LampColors.Length], 1.3f, ground.y + .03f);
        }

        /* ---- the rider's secondary accident contact ---- */

        internal void PlayRiderSurfaceImpact(Vector3 point, Vector3 normal, Vector3 incoming, bool floor, bool heavy, float size)
        {
            // Stay just outside the contact plane; no world-to-screen or camera shake.
            Vector3 origin = point + normal * .065f;
            Vector3 tangent = Vector3.ProjectOnPlane(incoming, normal).normalized;
            Vector3 axis = Vector3.Cross(normal, Vector3.up);
            if (axis.sqrMagnitude < .01f) axis = Vector3.Cross(normal, Vector3.forward);
            axis.Normalize();
            Vector3 secondAxis = Vector3.Cross(normal, axis);
            if (floor)
            {
                // The same Puff and dust palette as DustBurst, kept low and
                // biased along the slide rather than erupting vertically.
                int count = heavy ? Mathf.RoundToInt(Mathf.Lerp(7f, 12f, size)) : 4;
                for (int i = 0; i < count; i++)
                {
                    float angle = i * (2f * Mathf.PI / count);
                    Vector3 away = axis * Mathf.Cos(angle) + secondAxis * Mathf.Sin(angle);
                    var velocity = away * R(.9f, 2.4f) + tangent * (heavy ? 1.15f : .6f)
                        + normal * R(.15f, .45f);
                    Puff(origin + away * .11f, velocity, R(.34f, .53f),
                        R(.22f, .4f) * (heavy ? Mathf.Lerp(.9f, 1.45f, size) : .68f), Dust, 3.6f);
                }
                if (heavy && size >= .72f) Shock(point, normal, .69f, .31f, RingCream);
                return;
            }

            if (heavy)
            {
                int lines = size >= .45f ? 4 : 3;
                for (int i = 0; i < lines; i++)
                {
                    float angle = (i + .35f) * (2f * Mathf.PI / lines) + R(-.16f, .16f);
                    var away = axis * Mathf.Cos(angle) + secondAxis * Mathf.Sin(angle);
                    Line(origin + away * .12f, away * Mathf.Lerp(2.8f, 4.5f, size) + normal * .35f,
                        .16f + .05f * size, .07f + .035f * size, FlashCream);
                }
            }
            int puffs = heavy ? 5 : 3;
            for (int i = 0; i < puffs; i++)
                Puff(origin, normal * R(.42f, 1.2f) + axis * R(-.9f, .9f) + secondAxis * R(-.35f, .35f),
                    R(.32f, .45f), R(.18f, .31f) * (heavy ? 1f : .66f), Dust, 3.6f);
        }

        /* ---- the rider's punch ---- */

        internal void PlayPunch(Vector3 contact, Vector3 direction, Component target)
        {
            var side = Vector3.Cross(Vector3.up, direction).normalized;
            Star(contact, 2.5f);
            if (TryFloor(contact, out var ground))
            {
                Ring(ground, 1.9f, .3f);
                DustBurst(ground, 8, .8f);
            }
            for (int i = 0; i < 5; i++)
                Line(contact - direction * R(.2f, .9f) + side * ((R() - .5f) * .3f) + Vector3.up * ((R() - .5f) * .3f), direction * 7f, .14f, .06f, Tone(255, 240, 205, .9f));
            for (int i = 0; i < 12; i++)
            {
                float angle = i / 12f * 2f * Mathf.PI;
                Line(contact, side * (Mathf.Cos(angle) * 4f) + Vector3.up * (Mathf.Sin(angle) * 4f) + direction * R(5f, 9f), .24f, .075f, PunchGold);
            }
            if (target is RagdollBody limb) target = limb.Owner;
            var model = target != null ? target.GetComponentInChildren<CharacterModelVisual>() : null;
            if (model != null && model.IsRagdollActive) StartCoroutine(Tumble(model));
        }

        // Follows someone who was punched off their feet: air behind them, dust where they land, then stars. Reads only.
        private IEnumerator Tumble(CharacterModelVisual person)
        {
            const float longest = 8f;
            var animator = person.GetComponentInChildren<Animator>(true);
            if (animator == null || !animator.isHuman) yield break;
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips), head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (hips == null || head == null) yield break;
            float started = Time.time, landedAt = -1f, next = 0f;
            yield return null;
            while (Time.time - started < longest && person != null && person.IsRagdollActive && hips != null && head != null)
            {
                float now = Time.time;
                var speed = person.RagdollVelocity;
                if (landedAt < 0f)
                {
                    for (int i = Due(ref next, now, .02f); i > 0 && speed.sqrMagnitude > 4f; i--)
                        Line(hips.position + new Vector3((R() - .5f) * .7f, (R() - .4f) * 1.1f, (R() - .5f) * .7f), speed.normalized * -5f, .24f, .05f, new Color(1f, 1f, 1f, .78f));
                    if (now - started > .2f && TryFloor(hips.position, out var floor) && hips.position.y - floor.y < .5f)
                    {
                        landedAt = now;
                        DustBurst(floor, 14, 1.2f);
                        Ring(floor, 2f, .32f);
                    }
                }
                else
                {
                    if (speed.sqrMagnitude > .36f && Due(ref next, now, .04f) > 0) Footstep(hips.position + Vector3.down * .2f, .9f, 2, -speed.normalized);
                    float shown = now - landedAt - .25f;
                    if (shown > 0f) ShowDizzy(head.position + Vector3.up * .4f, Pop(shown / .25f), .42f, .3f);
                }
                yield return null;
            }
        }
    }
}
