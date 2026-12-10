using System.Collections;
using UnityEngine;

namespace DeliveryRider
{
    // Shared pieces of the animal, crowd and vehicle events: warning marks, footfalls, wind, clouds and knocks.
    // Numbers follow Tools/IncidentViewer (fx-medium.js, events-medium-*.js), where the look was approved.
    public sealed partial class IncidentFx
    {
        internal static readonly Color Cloud = Tone(250, 248, 240);
        private static readonly Color Pebble = Tone(112, 110, 112), Cardboard = Tone(196, 152, 98), Drool = Tone(214, 240, 250, .9f);
        private static readonly Color KnockYellow = Tone(255, 224, 130), BarkCream = Tone(255, 246, 214), Sweat = Tone(150, 214, 250, .9f);
        private static readonly Color Flame = Tone(255, 240, 180), FlameEnd = Tone(255, 106, 30);
        private static readonly Color Exhaust = Tone(132, 130, 134), ExhaustEnd = Tone(196, 194, 194);
        private static readonly Color[] FeatherColors = { Tone(238, 240, 245), Tone(168, 176, 190), Tone(120, 128, 146) };
        private static readonly Color[] CrumbColors = { Tone(246, 196, 84), Tone(236, 150, 60), Tone(140, 196, 92) };
        private const float FarAway = 90f;

        // Vehicles drive and crash all over the map; nobody sees the dust of the far ones.
        internal bool Sees(Vector3 position) => (position - eye).sqrMagnitude < FarAway * FarAway;

        // 0..1 that shoots a little past the end and settles.
        internal static float Pop(float t)
        {
            if (t <= 0f) return .001f;
            if (t >= 1f) return 1f;
            t -= 1f;
            return Mathf.Max(.001f, 1f + 2.7f * t * t * t + 1.7f * t * t);
        }

        /* ---- marks over a head, drawn for this frame ---- */

        // "!" that pops up, trembles and slips away. Nothing is drawn outside its life.
        internal void ShowAlarm(Vector3 position, float age, float life, float size)
        {
            if (age < 0f || age >= life) return;
            float share = Pop(age / .16f) * Mathf.Clamp01((life - age) / .1f);
            Emit(Look.Alarm, new Particle
            {
                position = position, size = Vector3.one * (size * share), color = Color.white, life = Life.Once, facing = Facing.Camera,
                angle = Mathf.Sin(age * 34f) * .13f * Mathf.Clamp01(1f - age / .5f)
            });
        }

        internal void ShowDizzy(Vector3 position, float share, float radius, float size)
        {
            if (share <= .01f) return;
            float now = Time.time;
            for (int i = 0; i < 4; i++)
            {
                float angle = now * 5f + i * Mathf.PI * .5f;
                Emit(Look.Star, new Particle
                {
                    position = position + new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle * 2f) * .06f, Mathf.Sin(angle) * radius),
                    size = Vector3.one * (size * share), color = Color.white, life = Life.Once, facing = Facing.Camera, angle = Mathf.Sin(now * 3f + i) * .4f
                });
            }
        }

        /* ---- building blocks ---- */

        internal void Ring(Vector3 ground, float radius, float seconds)
        {
            var at = Ground(ground, out var up);
            Shock(at, up, radius, seconds, RingCream);
        }

        internal void Star(Vector3 position, float size) => Bang(position, size, .2f, FlashCream);

        private void Line(Vector3 position, Vector3 velocity, float seconds, float size, Color color, float gravity = 0f)
            => Emit(Look.Spark, new Particle
            {
                position = position, velocity = velocity, seconds = seconds, size = Vector3.one * size, color = color, gravity = gravity,
                life = Life.Wind, facing = Facing.Stretch
            });

        // Covers the moment something appears or is gone.
        internal void Poof(Vector3 feet, float height, float scale)
        {
            for (int i = 0; i < 16; i++)
            {
                var away = AnyWay();
                Puff(feet + new Vector3(away.x * .35f * scale, height * (.5f + away.y * .5f), away.z * .35f * scale), away * (R(1.4f, 3.4f) * scale),
                    R(.4f, .8f), R(.7f, 1.25f) * scale, Cloud, 4.5f);
            }
            Bang(feet + Vector3.up * (height * .5f), 2.1f * scale, .16f, FlashCream);
        }

        internal void SmallPoof(Vector3 feet)
        {
            for (int i = 0; i < 6; i++)
            {
                var away = AnyWay();
                Puff(feet + new Vector3(away.x * .3f, .85f + away.y * .7f, away.z * .3f), away * 2f, R(.4f, .75f), R(.7f, 1.05f), Cloud, 4f);
            }
        }

        private Vector3 AnyWay() => new Vector3(R() - .5f, R() - .5f, R() - .5f).normalized;

        internal void Footstep(Vector3 ground, float scale, int count, Vector3 drift = default)
        {
            for (int i = 0; i < count; i++)
                Puff(ground + new Vector3((R() - .5f) * .3f, .08f, (R() - .5f) * .3f) * scale,
                    drift + new Vector3((R() - .5f) * 2.2f, R(.5f, 1.3f), (R() - .5f) * 2.2f) * scale, R(.35f, .6f), R(.35f, .65f) * scale, Dust, 3f);
        }

        // Streaks of air around a fast body.
        internal void Gust(Vector3 feet, Vector3 direction, float height, float width, float speed, float alpha)
        {
            var side = Vector3.Cross(Vector3.up, direction) * ((R() < .5f ? -1f : 1f) * R(.6f, 1f) * width);
            Line(feet + side + direction * ((R() - .3f) * width) + Vector3.up * (R(.2f, 1f) * height), direction * -speed, .24f, .045f, new Color(1f, 1f, 1f, alpha));
        }

        internal void Impact(Vector3 position, float size, Vector3 ground, float radius = 2.2f)
        {
            Star(position, size);
            Ring(ground, radius, .3f);
            for (int i = 0; i < 8; i++)
                Line(position, new Vector3(R() - .5f, R() * .7f - .1f, R() - .5f).normalized * R(5f, 9f), .24f, .07f, KnockYellow);
            DustBurst(position, 8, .9f);
        }

        internal void Feathers(Vector3 position, int count, float speed = 2.4f)
        {
            for (int i = 0; i < count; i++)
                Emit(Look.Feather, new Particle
                {
                    position = position, velocity = new Vector3(R() - .5f, R() * .6f, R() - .5f).normalized * (speed * R(.6f, 1.4f)), seconds = R(1.1f, 2f),
                    size = Vector3.one * R(.16f, .26f), color = FeatherColors[i % FeatherColors.Length], gravity = .16f, drag = 1.9f, spin = R(3f, 7f),
                    rotation = RandomTurn(), life = Life.Rubble
                });
        }

        private void Chunk(Look look, Vector3 position, Vector3 velocity, float seconds, Vector3 size, Color color, float gravity, float floor)
            => Emit(look, new Particle
            {
                position = position, velocity = velocity, seconds = seconds, size = size, color = color, gravity = gravity, spin = 9f,
                rotation = RandomTurn(), floor = floor, bounces = true, life = Life.Rubble
            });

        /* ---- animals ---- */

        // Short lines fanning out of a barking muzzle.
        internal void Bark(Vector3 muzzle, Vector3 forward, Vector3 feet)
        {
            var side = Vector3.Cross(Vector3.up, forward);
            for (int i = -2; i <= 2; i++)
                for (int row = 0; row < 2; row++)
                    Line(muzzle, forward * 5.5f + side * (i * 1.7f) + Vector3.up * (.6f + (2 - Mathf.Abs(i)) * .8f - row * 1.8f), .2f, .075f, BarkCream);
            Footstep(feet, .7f, 3);
        }

        // Power drawn in while the cat spins up.
        internal void Gather(Vector3 feet)
        {
            var outward = Around(R());
            Line(feet + outward * 1.3f + Vector3.up * R(.3f, 1.3f), outward * -4.5f, .24f, .035f, Tone(255, 238, 170));
        }

        internal void Twinkles(Vector3 feet)
        {
            for (int i = 0; i < 9; i++)
            {
                var outward = Around(i / 9f);
                Twinkle(feet + outward * .5f + Vector3.up * .7f, outward * 2.6f + Vector3.up * R(.4f, 2.4f), .6f, R(.3f, .5f), Tone(255, 232, 130));
            }
        }

        internal void Glint(Vector3 position) => Twinkle(position, Vector3.zero, .26f, 1.1f, Color.white);

        private void Twinkle(Vector3 position, Vector3 velocity, float seconds, float size, Color color)
            => Emit(Look.Sparkle, new Particle
            {
                position = position, velocity = velocity, seconds = seconds, size = Vector3.one * size, color = color, drag = 2f,
                life = Life.Twinkle, facing = Facing.Camera
            });

        // The air a fast fist leaves behind.
        internal void Swipe(Vector3 from, Vector3 to)
        {
            for (int i = 0; i < 4; i++)
                Emit(Look.Glow, new Particle
                {
                    position = Vector3.Lerp(from, to, i / 4f), seconds = .17f, size = Vector3.one * .36f, color = Tone(255, 236, 190, .5f),
                    life = Life.Spark, facing = Facing.Camera
                });
        }

        internal void SwoopAir(Vector3 position, Vector3 direction)
            => Line(position + new Vector3((R() - .5f) * .7f, (R() - .3f) * .5f, (R() - .5f) * .7f), direction * -6f, .26f, .05f, new Color(1f, 1f, 1f, .75f));

        internal void Crumb(Vector3 bag, Vector3 forward, float floor)
        {
            Chunk(Look.Cube, bag, forward * R(5f, 7f) + new Vector3((R() - .5f) * 1.4f, .6f, (R() - .5f) * 1.4f), 1.1f, Vector3.one * R(.05f, .085f),
                CrumbColors[random.Next(CrumbColors.Length)], 1f, floor);
            if (R() < .35f) Feathers(bag, 1, 1f);
        }

        /* ---- runners and the dinosaur ---- */

        internal void Stomp(Vector3 ground, Vector3 forward)
        {
            Footstep(ground, 1.35f, 4, forward * -1.5f);
            Ring(ground, 1.5f, .28f);
            for (int i = 0; i < 4; i++)
                Chunk(Look.Rubble, ground + Vector3.up * .1f, new Vector3((R() - .5f) * 5f, R(2.5f, 5f), (R() - .5f) * 5f), .6f,
                    Vector3.one * R(.07f, .15f), Pebble, 1.5f, ground.y + .04f);
        }

        internal void CrewStep(Vector3 ground, Vector3 forward)
        {
            if (R() < .6f) Footstep(ground, .62f, 1, forward * -1.2f);
        }

        internal void SweatDrop(Vector3 feet, Vector3 forward)
            => Line(feet + Vector3.up * 1.85f, forward * -1.5f + new Vector3((R() - .5f) * 2f, R(1.4f, 2.4f), (R() - .5f) * 2f), .42f, .06f, Sweat, 1f);

        internal void GiantStep(Vector3 ground, float scale)
        {
            Ring(ground, 4.2f * scale, .45f);
            for (int i = 0; i < 14; i++)
            {
                var outward = Around((i + R(0f, .6f)) / 14f);
                Puff(ground + outward * (.8f * scale) + Vector3.up * .3f, outward * (R(4f, 7.5f) * scale) + Vector3.up * R(.6f, 2f), R(.6f, 1.05f), R(.9f, 1.6f) * scale, Dust, 3.6f);
            }
            for (int i = 0; i < 7; i++)
                Chunk(Look.Rubble, ground + Vector3.up * .2f, Around(R()) * R(2f, 5f) + Vector3.up * R(4f, 8f), 1f, Vector3.one * (R(.12f, .28f) * scale), Pebble, 1.5f, ground.y + .08f);
        }

        internal void GiantTrail(Vector3 feet, Vector3 forward, float scale)
        {
            var side = Vector3.Cross(Vector3.up, forward);
            Puff(feet + side * (R(-2f, 2f) * scale) - forward * (R(3f, 6f) * scale) + Vector3.up * .4f, forward * 4f + side * R(-1f, 1f) + Vector3.up * 1.2f,
                R(.7f, 1.2f), R(.9f, 1.6f) * scale, Dust, 1.5f);
        }

        internal void ShowGiantShade(Vector3 ground, Vector3 forward, float scale)
            => Emit(Look.Soft, new Particle
            {
                position = ground + Vector3.up * GroundLift, rotation = Quaternion.LookRotation(Vector3.up, forward), size = new Vector3(8f, 12f, 1f) * scale,
                color = Tone(27, 26, 24, .34f), extra = GroundBias, life = Life.Once
            });

        internal void Roar(Vector3 mouth, Vector3 forward)
        {
            var side = Vector3.Cross(Vector3.up, forward);
            for (int i = 0; i < 5; i++)
            {
                float angle = R() * 2f * Mathf.PI, across = Mathf.Cos(angle), above = Mathf.Sin(angle);
                Line(mouth + side * (across * .9f) + Vector3.up * (above * .7f), side * (across * 8f) + Vector3.up * (above * 6f) + forward * 15f, .32f, .11f, Tone(255, 250, 232, .82f));
            }
        }

        // swing is -1 or 1: the side the captive is being shaken to.
        internal void ShakeCaptive(Vector3 captive, Vector3 side, float swing)
        {
            Line(captive + side * (swing * .5f) + Vector3.up * .1f, side * (swing * R(2f, 5f)) + new Vector3(R(-1f, 1f), R(.5f, 3f), R(-1f, 1f)), .7f, R(.07f, .13f), Drool, 1.4f);
            Line(captive - side * (swing * .9f) + Vector3.up * R(-.4f, .4f), side * (swing * 7f), .16f, .07f, new Color(1f, 1f, 1f, .78f));
        }

        internal void SpitOut(Vector3 captive, Vector3 forward)
        {
            Star(captive, 3.4f);
            var side = Vector3.Cross(Vector3.up, forward);
            for (int i = 0; i < 22; i++)
                Line(captive, side * R(-4f, 4f) + Vector3.up * R(0f, 6f) + forward * R(4f, 11f), .8f, R(.08f, .15f), Drool, 1.4f);
        }

        /* ---- tyre ---- */

        internal void Tread(Vector3 ground, Vector3 direction, float length)
        {
            var at = Ground(ground, out var up);
            Emit(Look.Tread, new Particle
            {
                position = at + up * (GroundLift + .02f), rotation = Quaternion.LookRotation(up, Vector3.ProjectOnPlane(direction, up)), size = new Vector3(.42f, length, 1f),
                color = Tone(22, 20, 20, .9f), extra = GroundBias, seconds = 1.2f, life = Life.Fade
            });
        }

        // The hazard's own wheel has done its job; a copy of its look jumps off the rider and vanishes.
        internal void BounceTire(Transform model, Vector3 centre, Vector3 direction, float floor)
        {
            var pivot = new GameObject("Bouncing tire").transform;
            pivot.SetParent(transform, false);
            pivot.position = centre;
            var copy = Instantiate(model.gameObject, model.position, model.rotation);
            copy.transform.localScale = model.lossyScale;
            copy.transform.SetParent(pivot, true);
            StartCoroutine(TireFlight(pivot, direction * -3.2f + Vector3.Cross(Vector3.up, direction) * 1.8f + Vector3.up * 9f, floor));
        }

        private IEnumerator TireFlight(Transform tire, Vector3 velocity, float floor)
        {
            const float seconds = 1.25f, reach = .4f;
            var across = Vector3.Cross(Vector3.up, velocity).normalized;
            for (float age = 0f; age < seconds && tire != null; age += Time.deltaTime)
            {
                velocity += Vector3.down * (22f * Time.deltaTime);
                var at = tire.position + velocity * Time.deltaTime;
                tire.Rotate(across, 745f * Time.deltaTime, Space.World);
                tire.Rotate(Vector3.forward, 400f * Time.deltaTime, Space.Self);
                if (at.y < floor + reach && velocity.y < 0f)
                {
                    at.y = floor + reach;
                    velocity = new Vector3(velocity.x * .6f, velocity.y * -.42f, velocity.z * .6f);
                    Footstep(at + Vector3.down * reach, 1f, 4);
                }
                tire.position = at;
                yield return null;
            }
            if (tire == null) yield break;
            Poof(tire.position + Vector3.down * .5f, .8f, .8f);
            Destroy(tire.gameObject);
        }

        /* ---- moving truck ---- */

        internal void ExhaustPuff(Vector3 pipe, Vector3 drift)
            => Puff(pipe, drift, .7f, R(.4f, .65f), Exhaust, 1.6f, 0f, 0f, ExhaustEnd);

        internal void WheelDust(Vector3 ground, Vector3 drift) => Puff(ground, drift, .5f, R(.4f, .65f), Dust, 2f);

        internal void CargoLanding(Vector3 ground, float scale, bool first)
        {
            DustBurst(ground, first ? 9 : 5, scale * .85f);
            if (!first) return;
            for (int i = 0; i < 5; i++)
                Chunk(Look.Cube, ground + Vector3.up * .3f, new Vector3((R() - .5f) * 5f, R(2f, 4.5f), (R() - .5f) * 5f), .9f,
                    new Vector3(.16f, .02f, .12f) * R(.7f, 1.3f), Cardboard, 1.2f, ground.y + .03f);
        }

        // Trembles, swells and is sucked in. Returns false once a cloud should cover it and it can be hidden.
        internal static bool ShrinkAway(Transform item, Vector3 rest, Vector3 scale, float age)
        {
            float t = age / .4f;
            if (t >= 1f) return false;
            float share = t <= 0f ? 1f : t < .6f ? 1f + .16f * t / .6f : Mathf.Lerp(1.16f, .05f, (t - .6f) / .4f);
            item.position = rest + (t > 0f ? Vector3.right * (Mathf.Sin(Time.time * 70f) * .03f) : Vector3.zero);
            item.localScale = scale * share;
            return true;
        }

        // A cosmetic wait, so a pile of things does not go all at once.
        internal float Wait(float most) => R() * most;

        /* ---- head-on crash ---- */

        internal void PlayCarCrash(Vector3 centre, Color first, Color second)
        {
            if (!Sees(centre)) return;
            var ground = Ground(centre + Vector3.down, out var up);
            var middle = ground + up * .8f;
            Bang(ground + up * 1.2f, 7f, .16f, Tone(255, 252, 236));
            Bang(ground + up * 1.2f, 4.6f, .26f, FlashCream);
            Shock(ground, up, 5.5f, .42f, RingCream);
            DustBurst(ground, 18, 1.9f);
            for (int i = 0; i < 18; i++)
            {
                var outward = Outward(.7f);
                Puff(middle + outward * .4f, outward * R(4f, 9f), R(.3f, .5f), R(.8f, 1.6f), Flame, 6f, 0f, 1f, FlameEnd, .5f);
            }
            for (int i = 0; i < 18; i++)
            {
                var outward = Outward(.8f);
                Puff(middle + outward * .6f, outward * R(3f, 6.5f), R(1f, 1.8f), R(1.1f, 2f), Tone(120, 116, 116), 3.6f, -.08f, 0f, Tone(176, 174, 176));
            }
            for (int i = 0; i < 30; i++)
            {
                var color = (i % 4) switch { 0 => first.linear, 1 => second.linear, 2 => Tone(56, 56, 61), _ => Tone(190, 192, 198) };
                Chunk(Look.Cube, middle, Outward(.9f) * R(5f, 11f), R(1.6f, 3f), new Vector3(R(.12f, .4f), R(.05f, .14f), R(.12f, .34f)), color, 1.3f, ground.y + .06f);
            }
            for (int i = 0; i < 44; i++) Scatter(ground + up * 1.1f, .8f, 6f, 13f, R(.35f, .75f), i % 2 == 0 ? Tone(206, 236, 250, .92f) : SparkAmber);
            StartCoroutine(CrashMark(ground, up));
        }

        private void Scatter(Vector3 from, float rise, float slow, float fast, float seconds, Color color)
            => Emit(Look.Spark, new Particle
            {
                position = from, velocity = Outward(rise) * R(slow, fast), seconds = seconds, size = Vector3.one * .07f, color = color, gravity = 1.1f,
                life = Life.Spark, facing = Facing.Stretch
            });

        // Flash of light and a scorched patch that stays about as long as the wrecks.
        private IEnumerator CrashMark(Vector3 ground, Vector3 up)
        {
            const float lit = .35f, fadeFrom = 5f, fadeTo = 6f;
            float started = Time.time;
            bool flashing = true;
            flashLight.transform.position = ground + up * 1.6f;
            while (Time.time - started < fadeTo)
            {
                float age = Time.time - started;
                if (flashing)
                {
                    flashing = age < lit;
                    flashLight.enabled = flashing;
                    flashLight.intensity = 50f * Mathf.Max(0f, 1f - age / lit);
                }
                Mark(Look.Soft, ground, up, 5f, Tone(23, 19, 15, .75f * (1f - Smooth(fadeFrom, fadeTo, age))));
                yield return null;
            }
        }

        // strength is 0..1, from a nudge to a fall out of the sky.
        internal void WreckLanding(Vector3 ground, float strength)
        {
            if (!Sees(ground)) return;
            Ring(ground, 4f * strength, .4f);
            DustBurst(ground, Mathf.RoundToInt(16f * strength), 1.7f * strength);
            for (int i = 0; i < 16f * strength; i++) Scatter(ground + Vector3.up * .2f, .6f, 4f, 8f, .4f, SparkAmber);
        }

        internal void Smoulder(Vector3 nose, bool early)
        {
            if (!Sees(nose) || !early && R() > .4f) return;
            Puff(nose + new Vector3(R(-.45f, .45f), 0f, R(-.45f, .45f)), new Vector3(R(-.35f, .35f), R(1.3f, 2.4f), R(-.35f, .35f)),
                R(1f, 1.7f), R(.6f, 1.15f), Tone(74, 72, 76), .7f, 0f, 0f, Tone(168, 166, 170));
            if (R() < (early ? .8f : .35f))
                Puff(nose + new Vector3(R(-.3f, .3f), -.1f, R(-.3f, .3f)), Vector3.up * 1.6f, .35f, R(.3f, .6f), Tone(255, 226, 130), 0f, 0f, 1f, Tone(255, 96, 26));
        }

        internal void WreckCloud(Vector3 centre, Vector3 forward)
        {
            if (!Sees(centre)) return;
            var side = Vector3.Cross(Vector3.up, forward);
            for (int i = 0; i < 22; i++)
            {
                var away = Outward(.8f);
                Puff(centre + side * (away.x * 1.2f) + Vector3.up * (away.y - .2f) + forward * (away.z * 1.8f), away * R(1f, 3f), R(.9f, 1.6f), R(1.5f, 2.5f), Tone(222, 220, 220), 3f);
            }
        }
    }

    // Notices when a foot of an animated model reaches the bottom of its swing. Reads bones only.
    internal sealed class Footfalls
    {
        // Still feet jitter by less than Stir from frame to frame.
        private const float Gap = .12f, Stir = .001f;
        private readonly Transform[] feet = new Transform[2];
        private readonly float[] height = { 9f, 9f }, last = { -1f, -1f };
        private readonly bool[] falling = new bool[2];

        internal Footfalls(Transform model, string left, string right)
        {
            feet[0] = FindBone(model, left);
            feet[1] = FindBone(model, right);
        }

        // Importers differ in prefixes and dots ("mixamorig:LeftFoot", "Leg.L.Foot"), so only letters and digits at the end count.
        internal static Transform FindBone(Transform model, string name)
        {
            foreach (var bone in model.GetComponentsInChildren<Transform>(true))
            {
                int i = bone.name.Length - 1, k = name.Length - 1;
                for (; i >= 0 && k >= 0; i--)
                {
                    if (!char.IsLetterOrDigit(bone.name[i])) continue;
                    if (bone.name[i] != name[k]) break;
                    k--;
                }
                if (k < 0) return bone;
            }
            return null;
        }

        // Call once per frame for foot 0 and 1. floor is the ground height; a foot above high does not count.
        internal bool Landed(int foot, float floor, float high, out Vector3 ground)
        {
            ground = default;
            var bone = feet[foot];
            if (bone == null || Time.deltaTime <= 0f) return false;
            ground = bone.position;
            float y = ground.y - floor, now = Time.time;
            bool landed = falling[foot] && y > height[foot] + Stir && y < high && now - last[foot] > Gap;
            falling[foot] = y < height[foot] - Stir;
            height[foot] = y;
            ground.y = floor;
            if (landed) last[foot] = now;
            return landed;
        }
    }
}
