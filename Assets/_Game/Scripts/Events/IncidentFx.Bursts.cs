using System.Collections;
using UnityEngine;

namespace DeliveryRider
{
    // What each event looks like. Numbers follow Tools/IncidentViewer/events-after.js, where the look was approved.
    public sealed partial class IncidentFx
    {
        private static readonly Color Steam = Tone(250, 252, 255), SteamEnd = Tone(214, 224, 232);
        private static readonly Color Dust = Tone(214, 200, 174);
        private static readonly Color Foam = Tone(250, 252, 255), FoamEnd = Tone(196, 231, 247);
        private static readonly Color WaterBlue = Tone(142, 214, 244), WaterWhite = Tone(240, 250, 255);
        private static readonly Color RingCream = Tone(255, 244, 220, .85f), RingWater = Tone(232, 248, 255, .8f);
        private static readonly Color FlashCream = Tone(255, 239, 195), SparkAmber = Tone(255, 206, 104);
        private static readonly Color[] CreeperGreens = { Tone(74, 150, 62), Tone(104, 188, 84), Tone(40, 84, 38), Tone(150, 214, 128) };
        private static readonly Color[] ConfettiColors =
            { Tone(255, 210, 60), Tone(255, 120, 160), Tone(110, 225, 180), Tone(120, 180, 255), Tone(255, 255, 255) };

        // Ground marks are drawn this many metres nearer to the camera than they are, so the coarse road cannot cut them.
        private const float GroundBias = .14f, GroundLift = .035f;
        // Most emission steps caught up after one slow frame.
        private const int MaximumCatchUp = 6;

        /* ---- building blocks ---- */

        private void Puff(Vector3 position, Vector3 velocity, float seconds, float size, Color color,
            float drag = 0f, float gravity = 0f, float ownLight = 0f, Color? end = null, float endAt = .6f)
            => Emit(Look.Puff, new Particle
            {
                position = position, velocity = velocity, seconds = seconds, size = Vector3.one * size, color = color,
                drag = drag, gravity = gravity, extra = ownLight, endColor = end ?? color, endColorAt = end.HasValue ? endAt : 0f,
                rotation = RandomTurn(), spin = (R() - .5f) * 1.6f, life = Life.Puff
            });

        private Quaternion RandomTurn() => Quaternion.Euler(R(0f, 360f), R(0f, 360f), R(0f, 360f));

        private void Bang(Vector3 position, float size, float seconds, Color color)
            => Emit(Look.Burst, new Particle
            {
                position = position, size = Vector3.one * size, seconds = seconds, color = color, angle = R(0f, 3f),
                life = Life.Flash, facing = Facing.Camera
            });

        private void Shock(Vector3 ground, Vector3 up, float radius, float seconds, Color color)
            => Emit(Look.Ring, new Particle
            {
                position = ground + up * .05f, rotation = Flat(up), size = Vector3.one * (radius * 2f), seconds = seconds,
                color = color, extra = GroundBias, life = Life.Shock
            });

        private void Ripple(Vector3 ground)
            => Emit(Look.Ring, new Particle
            {
                position = ground + Vector3.up * R(0f, .01f), rotation = Flat(Vector3.up), size = Vector3.one * R(.35f, .95f),
                seconds = .42f, color = Tone(226, 246, 255, .84f), extra = GroundBias, life = Life.Ripple
            });

        // A ground mark for this frame only.
        internal void Mark(Look look, Vector3 ground, Vector3 up, float diameter, Color color)
            => Emit(look, new Particle
            {
                position = ground + up * GroundLift, rotation = Flat(up), size = Vector3.one * diameter, color = color,
                extra = GroundBias, life = Life.Once
            });

        private void Spark(Vector3 position, Vector3 velocity, float seconds, float size)
            => Emit(Look.Spark, new Particle
            {
                position = position, velocity = velocity, seconds = seconds, size = Vector3.one * size, color = SparkAmber,
                gravity = .9f, life = Life.Spark, facing = Facing.Stretch
            });

        private static Quaternion Flat(Vector3 up) => Quaternion.FromToRotation(Vector3.forward, up);

        // Static ground under a point, for marks and bounces on slopes.
        private static Vector3 Ground(Vector3 point, out Vector3 up)
        {
            up = Vector3.up;
            if (!Physics.Raycast(point + Vector3.up * .5f, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore)
                || hit.rigidbody != null || hit.normal.y < .6f) return point;
            up = hit.normal;
            return hit.point;
        }

        // How many emission steps are due. Time lost to a long hitch is skipped, not made up.
        internal static int Due(ref float next, float now, float every)
        {
            if (now < next) return 0;
            int count = Mathf.Min(MaximumCatchUp, 1 + Mathf.FloorToInt((now - next) / every));
            next = Mathf.Max(next + count * every, now);
            return count;
        }

        /* ---- manhole ---- */

        internal void PlayManhole(Vector3 ground, Vector3 up, RiderMotor rider)
        {
            Shock(ground, up, 3.6f, .38f, RingCream);
            Bang(ground + up * .7f, 3f, .16f, FlashCream);
            for (int i = 0; i < 16; i++)
            {
                var outward = Around((i + R(0f, .5f)) / 16f);
                Puff(ground + outward * .9f + up * .2f, outward * R(4.5f, 7f) + up * .7f, R(.55f, .95f), R(.6f, 1.05f), Dust, 4.5f);
            }
            for (int i = 0; i < 12; i++)
            {
                var outward = Around((i + R()) / 12f);
                Emit(Look.Rubble, new Particle
                {
                    position = ground + outward * .7f + up * .2f, velocity = outward * R(1.5f, 4.5f) + up * R(6f, 11f), seconds = R(1f, 1.5f),
                    size = Vector3.one * R(.1f, .24f), color = Tone(92, 92, 98), gravity = 1.5f, spin = 9f, rotation = Quaternion.identity,
                    floor = ground.y + .07f, bounces = true, life = Life.Rubble
                });
            }
            StartCoroutine(ManholeSteam(ground, up, rider));
        }

        private IEnumerator ManholeSteam(Vector3 ground, Vector3 up, RiderMotor rider)
        {
            const float burst = .55f, seep = 1.35f, trail = .95f;
            float started = Time.time, next = started, nextTrail = started;
            while (Time.time - started < seep)
            {
                float now = Time.time, age = now - started;
                // A narrow foot that mushrooms as it climbs, then a thin leftover wisp until the lid lands.
                if (age < burst)
                    for (int i = Due(ref next, now, .016f) * 2; i > 0; i--)
                    {
                        float k = age / burst;
                        var outward = Around(R());
                        Puff(ground + outward * R(0f, .25f) + up * .2f, outward * R(.3f, 1.5f) + up * (Mathf.Lerp(17f, 7f, k) * R(.7f, 1f)),
                            R(.7f, 1.35f), R(.75f, 1.5f), Steam, 2.5f, 0f, .12f, SteamEnd);
                    }
                else
                    for (int i = Due(ref next, now, .07f); i > 0; i--)
                    {
                        var outward = Around(R());
                        Puff(ground + outward * R(0f, .4f) + up * .1f, outward * .3f + up * 1.7f, .8f, R(.35f, .6f), Steam, .8f, 0f, .12f);
                    }
                // The camera leaves with the rider, so some of the steam goes along.
                if (age < trail && rider != null && rider.IsAccidentAirborne)
                    for (int i = Due(ref nextTrail, now, .022f); i > 0; i--)
                        Puff(rider.transform.position + new Vector3(R(-.25f, .25f), R(0f, .5f), R(-.25f, .25f)), rider.Velocity * .22f, R(.4f, .75f),
                            R(.35f, .95f) * Mathf.Lerp(1f, .35f, age / trail), Steam, 3f, 0f, .12f, SteamEnd);
                yield return null;
            }
        }

        internal void PlayLidLanding(Vector3 ground, Vector3 up)
        {
            Shock(ground, up, 1.9f, .25f, RingCream);
            for (int i = 0; i < 10; i++)
            {
                var outward = Around(i / 10f);
                Puff(ground + outward * .85f + up * .1f, outward * 2.6f + up * .4f, .5f, .42f, Dust, 4f);
            }
        }

        // Warning before the burst: wisps squeezing out around the rim.
        internal void PlayManholeSeep(Vector3 ground, Vector3 up)
        {
            var outward = Around(R());
            Puff(ground + outward * .8f + up * .06f, outward * .5f + up * .9f, .7f, R(.2f, .36f), Steam, 0f, 0f, .12f);
        }

        /* ---- hydrant ---- */

        private const float WaterHold = 1.5f, WaterEnd = 2.15f, WaterHeight = 7.2f, PuddleEnd = 4.2f;

        // model is the hydrant's look only (no collider); it shudders and is put back as it was.
        internal Coroutine PlayHydrant(Transform hydrant, Transform model, float top, RiderMotor rider)
            => StartCoroutine(HydrantWater(hydrant, model, top, rider));

        private IEnumerator HydrantWater(Transform hydrant, Transform model, float top, RiderMotor rider)
        {
            Vector3 ground = hydrant.position, up = hydrant.up, mouth = ground + up * top;
            var puddleGround = Ground(ground + hydrant.right * .01f, out var puddleUp);
            var restRotation = model != null ? model.localRotation : Quaternion.identity;
            var restScale = model != null ? model.localScale : Vector3.one;
            Bang(mouth + up * .2f, 2.6f, .16f, FlashCream);
            Shock(ground, up, 2.6f, .35f, RingWater);
            Emit(Look.Disc, new Particle
            {
                position = mouth, velocity = hydrant.right * 2.6f + up * 13f - hydrant.forward * 1.5f, seconds = 1.6f, size = new Vector3(.34f, .06f, .34f),
                color = new Color(.82f, .16f, .13f), gravity = 2.24f, spin = 14f, rotation = Quaternion.identity, floor = ground.y + .1f,
                bounces = true, life = Life.Rubble
            });
            float started = Time.time, nextDrop = started, nextFoam = started, nextTrail = started;
            var water = new MaterialPropertyBlock();
            while (Time.time - started < PuddleEnd)
            {
                float now = Time.time, age = now - started;
                float flow = 1f - Smooth(WaterHold, WaterEnd, age);
                if (model != null)
                {
                    float shake = age < WaterEnd ? Mathf.Exp(-age * 1.2f) : 0f;
                    float squash = age < .3f ? 1f - .22f * Mathf.Sin(age / .3f * Mathf.PI) * (1f - age / .3f) : 1f;
                    float wide = 1f / Mathf.Sqrt(squash);
                    model.localRotation = Quaternion.Euler(Mathf.Sin(age * 47f) * 2f * shake, 0f, Mathf.Sin(age * 53f) * 2.6f * shake) * restRotation;
                    // The imported model may be turned on its side, so find which of its own axes points up.
                    model.localScale = Vector3.Scale(restScale, UpAxisScale(restRotation, squash, wide));
                }

                if (age < WaterEnd)
                {
                    float tall = WaterHeight * (1f - Mathf.Exp(-age * 11f)) * (.25f + .75f * flow) + .18f * Mathf.Sin(age * 19f) * flow;
                    tall = Mathf.Max(.01f, tall);
                    water.SetFloat("_Clock", now % 1000f);
                    water.SetFloat("_Flow", flow);
                    var settings = new RenderParams(waterMaterial)
                    {
                        matProps = water, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false,
                        worldBounds = new Bounds(ground, Vector3.one * 60f)
                    };
                    Graphics.RenderMesh(settings, waterMesh, 0,
                        Matrix4x4.TRS(mouth - up * .06f, Quaternion.FromToRotation(Vector3.up, up), new Vector3(1f, tall, 1f)));
                    EmitSpray(mouth, mouth + up * (tall * .86f), up, ground.y, flow, age, now, ref nextDrop, ref nextFoam);
                }
                if (age < 1.2f && rider != null && rider.IsAccidentAirborne) EmitWetRider(rider, ground.y, age, now, ref nextTrail);
                if (age > .2f)
                {
                    float strength = .78f * Smooth(.2f, .6f, age) * (1f - Smooth(3.2f, PuddleEnd, age));
                    Mark(Look.Puddle, puddleGround, puddleUp, 2f * 2.6f / PuddleFill * Smooth(.1f, 1.9f, age), new Color(1f, 1f, 1f, strength));
                }
                yield return null;
            }
            if (model == null) yield break;
            model.localRotation = restRotation;
            model.localScale = restScale;
        }

        internal static Vector3 UpAxisScale(Quaternion rotation, float along, float across)
        {
            var up = Quaternion.Inverse(rotation) * Vector3.up;
            return new Vector3(Mathf.Lerp(across, along, up.x * up.x), Mathf.Lerp(across, along, up.y * up.y), Mathf.Lerp(across, along, up.z * up.z));
        }

        private void EmitSpray(Vector3 mouth, Vector3 peak, Vector3 up, float floor, float flow, float age, float now, ref float nextDrop, ref float nextFoam)
        {
            if (age < WaterEnd - .12f)
                for (int i = Due(ref nextDrop, now, .007f); i > 0; i--)
                {
                    var outward = Around(R());
                    float size = R() < .25f ? R(.13f, .2f) : R(.05f, .11f);
                    Droplet(peak + outward * .35f, outward * R(.8f, 3.6f) + up * (R(1f, 4.6f) * flow), 3f, new Vector3(size, size, size * 1.5f), floor);
                }
            if (age >= WaterEnd - .1f) return;
            for (int i = Due(ref nextFoam, now, .016f); i > 0; i--)
            {
                var outward = Around(R());
                Puff(peak + outward * .25f, outward * R(.5f, 2.6f) + up * (R(.4f, 3.2f) * flow), R(.4f, .75f), R(.55f, 1.15f), Foam, 0f, 1.1f, .16f, FoamEnd);
                if (R() < .35f) Puff(mouth + outward * .3f, outward * 1.5f + up * 1.4f, .32f, R(.16f, .3f), Foam, 0f, .5f, .16f);
            }
        }

        private void EmitWetRider(RiderMotor rider, float floor, float age, float now, ref float next)
        {
            float left = 1f - age / 1.2f;
            Vector3 centre = rider.transform.position, velocity = rider.Velocity;
            for (int i = Due(ref next, now, .012f); i > 0; i--)
            {
                var away = new Vector3(R(-.5f, .5f), R(-.5f, .5f), R(-.5f, .5f));
                float size = R(.08f, .2f) * (.5f + .5f * left);
                Droplet(centre + away * .9f, velocity * .45f + away * 4f, R(.6f, 1f), new Vector3(size, size, size * 2f), floor);
                if (age < .55f && R() < .4f) Puff(centre - Vector3.up * .5f, velocity * .5f, .4f, R(.4f, .9f) * left, Foam, 0f, 1f, .16f, FoamEnd);
            }
        }

        private void Droplet(Vector3 position, Vector3 velocity, float seconds, Vector3 size, float floor)
            => Emit(Look.Drop, new Particle
            {
                position = position, velocity = velocity, seconds = seconds, size = size, color = R() < .35f ? WaterWhite : WaterBlue, gravity = 1.5f,
                floor = floor + .05f, splashes = true, extra = .12f, life = Life.Drop, facing = Facing.Velocity
            });

        /* ---- sliding shells ---- */

        internal void PlayShellSpawn(Vector3 ground)
        {
            DustBurst(ground, 18, 1.5f);
            Shock(ground, Vector3.up, 3f, .35f, RingCream);
            Bang(ground + Vector3.up * .9f, 3.2f, .18f, FlashCream);
        }

        internal void DustBurst(Vector3 ground, int count, float scale, Color? colour = null)
        {
            for (int i = 0; i < count; i++)
            {
                var outward = Around((i + R(0f, .6f)) / count);
                Puff(ground + outward * .3f + Vector3.up * .35f, outward * (R(2f, 4.2f) * scale) + Vector3.up * R(.5f, 2f), R(.45f, .8f), R(.5f, .95f) * scale, colour ?? Dust, 4f);
            }
        }

        // Skid lines for this frame plus the dust kicked up behind a shell.
        internal void ShowShellSlide(Vector3 ground, Vector3 direction, float lineLength, ref float nextDust)
        {
            var side = Vector3.Cross(Vector3.up, direction);
            for (int edge = -1; edge <= 1; edge += 2)
                Emit(Look.Streak, new Particle
                {
                    position = ground + side * (.42f * edge) - direction * (lineLength * .5f) + Vector3.up * .05f,
                    rotation = Quaternion.LookRotation(Vector3.up, -direction), size = new Vector3(.13f, lineLength, 1f),
                    color = Tone(234, 255, 240, .55f), extra = GroundBias, life = Life.Once
                });
            for (int i = Due(ref nextDust, Time.time, .075f); i > 0; i--)
            {
                Puff(ground - direction * .55f + side * R(-.4f, .4f) + Vector3.up * .16f, direction * 2f + side * R(-1f, 1f) + Vector3.up * .6f,
                    R(.4f, .62f), R(.28f, .5f), Dust, 2f);
                if (R() < .5f) Spark(ground + side * (R() < .5f ? -.5f : .5f) + Vector3.up * .12f, direction * -3f + side * R(-2f, 2f) + Vector3.up * R(1.5f, 2.5f), .28f, .05f);
            }
        }

        // The shell's hit is over and it is hidden; a copy of its look bounces off and vanishes.
        internal void PlayShellHit(Transform model, Vector3 ground, Vector3 contact, Vector3 direction)
        {
            Bang(contact, 2.5f, .2f, FlashCream);
            Shock(ground, Vector3.up, 2.2f, .3f, RingCream);
            DustBurst(ground, 9, 1f);
            if (model == null) return;
            var copy = Instantiate(model.gameObject, model.position, model.rotation);
            copy.transform.localScale = model.lossyScale;
            copy.transform.SetParent(transform, true);
            StartCoroutine(Ricochet(copy.transform, direction * -5f + Vector3.Cross(Vector3.up, direction) * 2.5f + Vector3.up * 9f));
        }

        private IEnumerator Ricochet(Transform shell, Vector3 velocity)
        {
            const float seconds = .8f;
            var size = shell.localScale;
            for (float age = 0f; age < seconds && shell != null; age += Time.deltaTime)
            {
                velocity += Vector3.down * (24f * Time.deltaTime);
                shell.position += velocity * Time.deltaTime;
                shell.Rotate(new Vector3(630f, 915f, 0f) * Time.deltaTime, Space.Self);
                shell.localScale = size * Mathf.Clamp01((seconds - age) / .2f);
                yield return null;
            }
            if (shell == null) yield break;
            DustBurst(shell.position, 5, .6f);
            Destroy(shell.gameObject);
        }

        /* ---- creeper ---- */

        // Called every frame of the fuse. pulse is how white the creeper is right now, progress how far the fuse has burned.
        internal void ShowCreeperFuse(Vector3 feet, float height, float radius, float progress, float pulse, ref float nextSpark)
        {
            var ground = Ground(feet, out var up);
            Mark(Look.Ring, ground, up, radius * 2f * (.86f + .14f * progress), Tone(255, 90, 54, .7f * (.25f + .55f * pulse)));
            for (int i = Due(ref nextSpark, Time.time, .05f); i > 0; i--)
                Spark(feet + Vector3.up * height, new Vector3(R(-1.5f, 1.5f), R(2f, 4f), R(-1.5f, 1.5f)), .35f, .06f);
        }

        internal void PlayCreeperBlast(Vector3 feet, float radius)
        {
            var at = Ground(feet, out var up);
            float scale = radius / 4.5f;
            Bang(at + Vector3.up * 1.2f, 8f * scale, .16f, Tone(255, 252, 236));
            Bang(at + Vector3.up * 1.2f, 5f * scale, .24f, Tone(255, 214, 120));
            Shock(at, up, radius, .4f, Tone(255, 241, 201, .95f));
            for (int i = 0; i < 26; i++)
            {
                var outward = Outward(.75f);
                Puff(at + Vector3.up * .9f + outward * .4f, outward * (R(5f, 12f) * scale), R(.3f, .55f), R(1f, 2f) * scale, Tone(255, 244, 190), 6f, 0f, 1f, Tone(255, 112, 30), .5f);
            }
            for (int i = 0; i < 22; i++)
            {
                var outward = Outward(.8f);
                Puff(at + Vector3.up + outward * .6f, outward * (R(4f, 8.5f) * scale), R(1f, 1.7f), R(1.2f, 2.3f) * scale, Tone(190, 180, 168), 4f, -.06f, 0f, Tone(108, 106, 108));
            }
            for (int i = 0; i < 22; i++)
            {
                var outward = Around((i + R(0f, .5f)) / 22f);
                Puff(at + outward * .8f + up * .3f, outward * (R(9f, 13f) * scale) + up * .5f, R(.6f, 1f), R(.8f, 1.4f) * scale, Dust, 3.6f);
            }
            for (int i = 0; i < 34; i++)
                Emit(Look.Cube, new Particle
                {
                    position = at + Vector3.up * R(.5f, 1.5f), velocity = Around(R()) * R(2f, 7.5f) + Vector3.up * R(5f, 12f), seconds = R(1.3f, 2.2f),
                    size = Vector3.one * R(.12f, .3f), color = CreeperGreens[i % CreeperGreens.Length], gravity = 1.6f, spin = 8f,
                    rotation = Quaternion.identity, floor = at.y + .1f, bounces = true, life = Life.Rubble
                });
            for (int i = 0; i < 30; i++) Spark(at + Vector3.up, Outward(.8f) * R(8f, 15f), R(.3f, .6f), .08f);
            StartCoroutine(CreeperAftermath(at, up, scale));
        }

        // Flash of light, the mushroom's stem and a scorch mark that slowly fades.
        private IEnumerator CreeperAftermath(Vector3 at, Vector3 up, float scale)
        {
            const float lit = .35f, stem = .75f, scorched = 3.4f;
            float started = Time.time, next = started;
            flashLight.transform.position = at + Vector3.up * 1.6f;
            while (Time.time - started < scorched)
            {
                float now = Time.time, age = now - started;
                flashLight.enabled = age < lit;
                flashLight.intensity = 50f * Mathf.Max(0f, 1f - age / lit);
                if (age < stem)
                    for (int i = Due(ref next, now, .035f); i > 0; i--)
                    {
                        var outward = Around(R());
                        Puff(at + outward * R(0f, .35f) + Vector3.up * (.6f + age * 2f), outward * R(.2f, .9f) + Vector3.up * Mathf.Lerp(6f, 3.5f, age / stem),
                            R(1f, 1.6f), R(.9f, 1.6f) * scale, Tone(206, 184, 158), 1.3f, 0f, 0f, Tone(116, 114, 118));
                    }
                Mark(Look.Soft, at, up, 6.5f * scale, Tone(21, 18, 15, .8f * (1f - Smooth(2.2f, scorched, age))));
                yield return null;
            }
            flashLight.enabled = false;
        }

        /* ---- celebrity crowd ---- */

        internal void ShowGlowStick(Vector3 centre, Vector3 along)
        {
            var glow = Tone(70, 255, 150, .35f);
            Emit(Look.Glow, new Particle { position = centre + along * .1f, size = Vector3.one * .85f, color = glow, life = Life.Once, facing = Facing.Camera });
        }

        internal void ShowSpotlight(Vector3 feet)
        {
            float breathe = Mathf.Sin(Time.time * 4f);
            Mark(Look.Glow, feet, Vector3.up, 4.4f + breathe * .2f, Tone(255, 223, 138, .8f));
            Mark(Look.Ring, feet, Vector3.up, 2.6f + breathe * .08f, Tone(255, 226, 138, .9f));
            Emit(Look.Beam, new Particle { position = feet + Vector3.up * .02f, rotation = Quaternion.identity, size = Vector3.one, color = Tone(255, 217, 120, .13f), life = Life.Once });
        }

        internal void Glitter(Vector3 feet)
            => Emit(Look.Sparkle, new Particle
            {
                position = feet + Around(R()) * R(.5f, 1f) + Vector3.up * R(.4f, 2.2f), velocity = Vector3.up * .4f, seconds = .55f,
                size = Vector3.one * R(.28f, .6f), color = Tone(255, 232, 140), life = Life.Twinkle, facing = Facing.Camera
            });

        internal void Heart(Vector3 feet)
            => Emit(Look.Heart, new Particle
            {
                position = feet + new Vector3(R(-.2f, .2f), 2.1f, R(-.2f, .2f)), velocity = new Vector3(R(-.25f, .25f), 1.1f, 0f), seconds = 1.3f,
                size = Vector3.one * R(.22f, .4f), color = R() < .5f ? Tone(255, 105, 140) : Tone(255, 150, 175), life = Life.Heart, facing = Facing.Camera
            });

        internal void CameraFlash(Vector3 position)
            => Emit(Look.Sparkle, new Particle
            { position = position, seconds = .16f, size = Vector3.one * 1.5f, color = Color.white, life = Life.Twinkle, facing = Facing.Camera });

        internal void StepDust(Vector3 feet)
            => Puff(feet + Vector3.up * .1f, new Vector3(R(-.3f, .3f), .5f, R(-.3f, .3f)), .42f, .3f, Dust);

        internal void Confetti(Vector3 feet)
        {
            for (int i = 0; i < 90; i++)
            {
                var outward = Around(R());
                float size = R(.1f, .18f);
                Emit(Look.Paper, new Particle
                {
                    position = feet + outward * .4f + Vector3.up * 1.6f, velocity = outward * R(.5f, 3.4f) + Vector3.up * R(4f, 7.5f), seconds = R(2.2f, 3.4f),
                    size = new Vector3(size, size * .08f, size * .6f), color = ConfettiColors[i % ConfettiColors.Length], gravity = .28f, drag = 1.5f,
                    spin = R(4f, 10f), rotation = RandomTurn(), floor = feet.y + .05f, bounces = true, extra = .15f, life = Life.Rubble
                });
            }
        }
    }
}
