using System.Collections;
using UnityEngine;

namespace DeliveryRider
{
    // The UFO's tractor beam and the meteor. Numbers follow Tools/IncidentViewer/events-low-sky.js.
    public sealed partial class IncidentFx
    {
        private static readonly Color Mint = Tone(150, 255, 214), MintDust = Tone(198, 240, 224);
        private static readonly Color Stone = Tone(141, 136, 128), Scorched = Tone(92, 78, 70);

        private void Mote(Vector3 position, Vector3 velocity, float seconds, float size, Color color, float drag = 0f)
            => Emit(Look.Glow, new Particle
            {
                position = position, velocity = velocity, seconds = seconds, size = Vector3.one * size, color = color, drag = drag,
                life = Life.Heart, facing = Facing.Camera
            });

        /* ---- UFO ---- */

        // Glowing rings climbing the beam, drawn for this frame. climb is 0..1 and repeats.
        internal void ShowTractorRings(Vector3 floor, float height, float radius, float climb, float alpha)
        {
            const int count = 7;
            for (int i = 0; i < count; i++)
            {
                float q = Mathf.Repeat(climb + i / (float)count, 1f);
                Emit(Look.Halo, new Particle
                {
                    position = floor + Vector3.up * (.06f + q * Mathf.Max(0f, height - .6f)), rotation = Flat(Vector3.up),
                    size = Vector3.one * (radius * 2.04f * Mathf.Lerp(1f, .35f, q)),
                    color = Tone(141, 255, 217, alpha * Smooth(0f, .08f, q) * (1f - Smooth(.8f, 1f, q))), life = Life.Once
                });
            }
        }

        internal void TractorMote(Vector3 floor, float radius, float pull)
        {
            var outward = Around(R()) * (radius * .95f * Mathf.Sqrt(R()));
            Mote(floor + outward + Vector3.up * (.1f + R() * .5f), outward * -.18f + Vector3.up * (R(2.5f, 8f) * Mathf.Lerp(.6f, 1.25f, pull)),
                R(.7f, 1.3f), R(.12f, .34f), Mint);
        }

        internal void TractorDust(Vector3 floor, float radius, float pull)
        {
            var outward = Around(R());
            Puff(floor + outward * (radius * .95f) + Vector3.up * .1f,
                new Vector3(-outward.z, 0f, outward.x) * 2.4f - outward * .8f + Vector3.up * Mathf.Lerp(.5f, 1.8f, pull),
                R(.6f, 1f), R(.24f, .42f), Dust, .8f, 0f, 0f, MintDust);
            if (pull <= .25f) return;
            Emit(Look.Rubble, new Particle
            {
                position = floor + Around(R()) * (radius * R()) + Vector3.up * .08f, velocity = new Vector3((R() - .5f) * .6f, R(.8f, 2f), (R() - .5f) * .6f),
                seconds = R(1f, 1.7f), size = Vector3.one * R(.07f, .17f), color = Pebble, gravity = -.35f, spin = R(2f, 6f), rotation = RandomTurn(),
                life = Life.Rubble
            });
        }

        internal void TractorArrive(Vector3 floor)
        {
            Ring(floor, 3.4f, .5f);
            DustBurst(floor, 14, 1.2f);
        }

        internal void TractorCapture(Vector3 captive, Vector3 floor)
        {
            Bang(captive, 2.6f, .22f, Tone(190, 255, 232));
            Ring(floor, 3.2f, .4f);
            DustBurst(floor, 12, 1.1f);
        }

        internal void TractorRelease(Vector3 captive, Vector3 ship)
        {
            for (int i = 0; i < 16; i++) Mote(captive, AnyWay() * 5f, .6f, .45f, Mint, 2f);
            for (int i = 0; i < 12; i++)
                Line(ship + new Vector3((R() - .5f) * 5f, -1f, (R() - .5f) * 5f), Vector3.down * R(8f, 14f), .5f, .12f, Tone(214, 255, 240));
        }

        internal void UfoTrail(Vector3 ship) => Mote(ship, Vector3.down * 3f, .5f, 1.6f, Mint);

        internal void UfoVanish(Vector3 ship) => Twinkle(ship, Vector3.zero, .55f, 9f, Tone(240, 255, 250));

        /* ---- meteor ---- */

        // The growing shadow and, at the very end, the heat on the road. Both shares are 0..1.
        internal void ShowMeteorShade(Vector3 ground, float share, float heat, float scale)
        {
            Mark(Look.Soft, ground, Vector3.up, Mathf.Lerp(7f, 19f, share) * scale, Tone(26, 18, 16, .62f * share));
            if (heat > 0f)
                Mark(Look.Glow, ground, Vector3.up, Mathf.Lerp(6f, 24f, heat) * scale, Tone(255, 106, 30, heat * (.55f + .3f * Mathf.Sin(Time.time * 22f))));
        }

        internal void ShowPebble(Vector3 position, float angle, float size)
            => Emit(Look.Rubble, new Particle
            {
                position = position, rotation = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, SpinAxis), size = Vector3.one * size, color = Stone,
                life = Life.Once
            });

        // Added to the meteor's own flash, shockwave, debris and smoke.
        internal void PlayMeteorImpact(Vector3 ground, float scale, MeteorGround surface)
        {
            if (!Sees(ground)) return;
            Shock(ground, Vector3.up, 14f * scale, .5f, RingCream);
            for (int i = 0; i < 60; i++)
            {
                var outward = Around((i + R()) / 60f);
                Emit(Look.Spark, new Particle
                {
                    position = ground + outward * ((5f + R() * 3f) * scale) + Vector3.up * (.4f + R() * 3f), velocity = outward * R(16f, 26f), seconds = .55f,
                    size = Vector3.one * .16f, color = Tone(255, 226, 178), drag = 1.5f, life = Life.Wind, facing = Facing.Stretch
                });
            }
            StartCoroutine(MeteorAfterblow(ground, scale, surface));
        }

        private IEnumerator MeteorAfterblow(Vector3 ground, float scale, MeteorGround surface)
        {
            const int stones = 20;
            const float fall = .75f, weight = 1.6f, glowing = 6f;
            var spots = new Vector3[stones];
            var lands = new float[stones];
            var sizes = new float[stones];
            var steps = new int[stones];
            for (int i = 0; i < stones; i++)
            {
                var spot = ground + Around(R()) * (R(8f, 17f) * scale);
                spot.y = surface.Height(new Vector2(spot.x, spot.z), ground.y);
                spots[i] = spot;
                lands[i] = R(.9f, 2.6f);
                sizes[i] = R(.14f, .42f);
            }
            var player = session != null ? session.Player : null;
            float started = Time.time, nextEmber = 0f;
            float reach = player != null ? Vector3.ProjectOnPlane(player.position - ground, Vector3.up).magnitude : float.PositiveInfinity;
            // The blast needs longer to reach a rider further away and dies out down the street.
            float windAt = reach < 55f ? Mathf.Max(.28f, reach / 60f) : float.PositiveInfinity;
            while (Time.time - started < glowing)
            {
                float age = Time.time - started;
                if (age > windAt)
                {
                    windAt = float.PositiveInfinity;
                    if (player != null) BlastWind(player.position + Vector3.down, ground);
                }
                for (int i = 0; i < stones; i++)
                {
                    if (steps[i] == 0 && age > lands[i] - fall)
                    {
                        steps[i] = 1;
                        var outward = Vector3.ProjectOnPlane(spots[i] - ground, Vector3.up).normalized * 3f;
                        // Starts as high as it must to come down on its spot after the fall.
                        Chunk(Look.Rubble, spots[i] - outward * fall + Vector3.up * (7f + .5f * 9.81f * weight * fall * fall), outward + Vector3.down * (7f / fall),
                            fall + .9f, Vector3.one * sizes[i], Scorched, weight, spots[i].y + sizes[i] * .4f);
                    }
                    else if (steps[i] == 1 && age > lands[i])
                    {
                        steps[i] = 2;
                        DustBurst(spots[i], 5, .5f + sizes[i]);
                    }
                }
                for (int i = Due(ref nextEmber, Time.time, Mathf.Lerp(.02f, .12f, age / glowing)); i > 0; i--)
                    Mote(ground + Around(R()) * (9f * scale * Mathf.Sqrt(R())) + Vector3.up * (.3f + R()), new Vector3((R() - .5f) * 1.2f, R(1.4f, 4f), (R() - .5f) * 1.2f),
                        R(1.2f, 2.4f), R(.12f, .3f), R() < .5f ? Tone(255, 170, 70) : Tone(255, 110, 40), .25f);
                yield return null;
            }
        }

        // Dust and air racing past the rider, away from the crater.
        private void BlastWind(Vector3 feet, Vector3 crater)
        {
            var away = Vector3.ProjectOnPlane(feet - crater, Vector3.up);
            away = away.sqrMagnitude > .01f ? away.normalized : Vector3.forward;
            var side = Vector3.Cross(Vector3.up, away);
            for (int i = 0; i < 26; i++)
                Puff(feet - away * (2.4f + R() * 2f) + side * ((R() - .5f) * 8f) + Vector3.up * (.2f + R() * .5f), away * R(7f, 12f) + Vector3.up * R(.4f, 1.6f),
                    R(.6f, 1.1f), R(.5f, 1.05f), Dust, 1.8f);
            for (int i = 0; i < 16; i++)
                Line(feet - away * 4.5f + side * ((R() < .5f ? -1f : 1f) * R(1f, 4.5f)) + Vector3.up * (.2f + R() * 1.6f), away * R(9f, 13f), .42f, .05f,
                    Tone(255, 246, 226, .59f));
        }
    }
}
