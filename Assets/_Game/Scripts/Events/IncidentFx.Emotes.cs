using UnityEngine;

namespace DeliveryRider
{
    // NPC moods approved in Tools/IncidentViewer/emotes.html: comic marks over the head, and the tears, sweat and
    // steam NpcEmotion lets out of the head.
    public sealed partial class IncidentFx
    {
        internal enum Emote { None, Hum, Joy, Love, Question, Sleepy, Surprise, Fear, Grumble, Angry, Cry, Sweat }

        private static readonly Color BreathEnd = Tone(236, 238, 242);

        private void AddEmotes(Mesh quad, Shader spriteShader)
        {
            void Add(Look look, string picture, int capacity)
            {
                var texture = Resources.Load<Texture2D>("Emotes/" + picture);
                if (texture == null)
                {
                    Debug.LogWarning("NPC emote picture is missing: " + picture, this);
                    texture = Draw(4, _ => Color.clear);
                }
                AddSprite(look, quad, spriteShader, texture, capacity, false, 0f);
            }
            Add(Look.EmoteQuestion, "Question", 16);
            Add(Look.EmoteNote, "Note", 16);
            Add(Look.EmoteNotes, "Notes", 16);
            Add(Look.EmoteHeart, "Heart", 24);
            Add(Look.EmoteSpark, "Spark", 24);
            Add(Look.EmoteZed, "Zed", 24);
            Add(Look.EmoteMess, "Mess", 16);
            Add(Look.EmoteGloom, "Gloom", 16);
            Add(Look.EmoteDrop, "Drop", 320);
            Add(Look.EmoteVein, "Vein", 64);
        }

        internal float DistanceTo(Vector3 position) => Vector3.Distance(eye, position);

        // Small things on a face are drawn larger from afar, so they still read from the game camera.
        private float FarScale(Vector3 position) => Mathf.Clamp(DistanceTo(position) / 4.5f, 1f, 2.2f);

        private static float Loop(float t, float length) => Mathf.Repeat(t, length) / length;
        private static float Beat(float t, float length, float sharpness) => Mathf.Exp(-Loop(t, length) * sharpness);

        // A piece that rises and fades once per cycle; later pieces start a share of a cycle behind.
        private static float Drift(float t, float length, float behind, out float alpha)
        {
            float own = t - length * behind, k = Loop(own, length);
            alpha = own < 0f ? 0f : Smooth(0f, .12f, k) * (1f - Smooth(.7f, 1f, k));
            return k;
        }

        // A comic mark drawn for this frame: pops up, plays and slips away. Nothing is drawn outside its life.
        internal void ShowEmote(Emote emote, Vector3 head, float age, float life)
        {
            if (age < 0f || age >= life) return;
            float share = Pop(age / .16f) * Mathf.Clamp01((life - age) / .12f);
            float scale = Mathf.Clamp(DistanceTo(head) / 9f, 1f, 1.55f);
            var right = gaze * Vector3.right;
            var up = gaze * Vector3.up;
            void Piece(Look look, float x, float y, float size, float turn = 0f, float alpha = 1f)
            {
                if (alpha < .02f) return;
                Emit(look, new Particle
                {
                    position = head + right * (x * share * scale) + up * ((y * share + .32f) * scale), size = Vector3.one * (size * share * scale),
                    color = new Color(1f, 1f, 1f, alpha), angle = turn, life = Life.Once, facing = Facing.Camera
                });
            }
            switch (emote)
            {
                case Emote.Surprise:
                    Piece(Look.Alarm, 0f, .12f, .95f, Mathf.Sin(age * 34f) * .13f * Mathf.Clamp01(1f - age / .5f));
                    break;
                case Emote.Question:
                    Piece(Look.EmoteQuestion, 0f, .1f + Mathf.Abs(Mathf.Sin(age * 4f)) * .05f, .82f, Mathf.Sin(age * 3.4f) * .22f);
                    break;
                case Emote.Hum:
                    for (int i = 0; i < 2; i++)
                    {
                        float k = Drift(age, 1.5f, i * .5f, out float alpha);
                        Piece(i == 0 ? Look.EmoteNote : Look.EmoteNotes, (i == 0 ? -.3f : .3f) + Mathf.Sin(k * 7f + i) * .12f, -.15f + k * .75f, .6f,
                            Mathf.Sin(k * 9f) * .28f, alpha);
                    }
                    break;
                case Emote.Love:
                    Piece(Look.EmoteHeart, 0f, .05f, .68f + Beat(age, .7f, 6f) * .16f);
                    for (int i = 0; i < 2; i++)
                    {
                        float side = i == 0 ? -1f : 1f, k = Drift(age, 1.3f, i * .5f, out float alpha);
                        Piece(Look.EmoteHeart, side * .5f + Mathf.Sin(k * 6f) * .06f, .05f + k * .55f, .26f, -side * .3f, alpha);
                    }
                    break;
                case Emote.Joy:
                    for (int i = 0; i < 3; i++)
                    {
                        float k = Loop(age + i * .33f, 1f), size = i == 0 ? .56f : i == 1 ? .36f : .42f;
                        Piece(Look.EmoteSpark, i == 0 ? 0f : i == 1 ? -.46f : .46f, i == 0 ? .18f : i == 1 ? -.06f : .02f,
                            size * (.55f + .45f * Mathf.Pow(Mathf.Sin(k * Mathf.PI), .6f)), Mathf.Sin(k * 6f) * .12f);
                    }
                    break;
                case Emote.Sleepy:
                    for (int i = 0; i < 3; i++)
                    {
                        float k = Drift(age, 2.1f, i / 3f, out float alpha);
                        Piece(Look.EmoteZed, -.2f + k * .62f + Mathf.Sin(k * 8f) * .05f, -.2f + k * .82f, .24f + k * .34f, -.15f + Mathf.Sin(k * 5f) * .15f, alpha);
                    }
                    break;
                case Emote.Grumble:
                    Piece(Look.EmoteMess, 0f, .1f, .82f + Mathf.Sin(age * 9f) * .04f, Mathf.Floor(age * 8f) * 1.9f);
                    break;
                case Emote.Fear:
                    float slip = Loop(age, .9f);
                    Piece(Look.EmoteGloom, Mathf.Sin(age * 46f) * .025f, .02f, .86f);
                    Piece(Look.EmoteDrop, .56f, .04f - slip * .2f, .28f, -.2f, 1f - Smooth(.7f, 1f, slip));
                    break;
            }
        }

        /* ---- on the head ---- */

        // A tear or a drop of sweat that flies off and ends on the floor.
        internal void FlingDrop(Vector3 position, Vector3 velocity, float size, float floor)
            => Emit(Look.EmoteDrop, new Particle
            {
                position = position, velocity = velocity, seconds = 1.2f, size = Vector3.one * (size * FarScale(position)), color = Color.white,
                gravity = .76f, floor = floor + .03f, splashes = true, extra = .03f, life = Life.Drop, facing = Facing.Trailing
            });

        // Where such a drop lands.
        private void Splash(Vector3 ground, float size)
            => Emit(Look.Ring, new Particle
            {
                position = ground, rotation = Flat(Vector3.up), size = Vector3.one * (size * 2f), seconds = .3f, color = Tone(170, 220, 250, .8f),
                extra = GroundBias, life = Life.Ripple
            });

        // A bead of sweat on the skin for this frame.
        internal void ShowBead(Vector3 position, float size, float alpha)
        {
            if (size < .004f || alpha < .02f) return;
            Emit(Look.EmoteDrop, new Particle
            {
                position = position, size = Vector3.one * (size * FarScale(position)), color = new Color(1f, 1f, 1f, alpha), extra = .05f,
                life = Life.Once, facing = Facing.Camera
            });
        }

        // The bulging vein of the angry ones, pulsing at the temple.
        internal void ShowVein(Vector3 position, float share, float age)
        {
            if (share < .02f) return;
            Emit(Look.EmoteVein, new Particle
            {
                position = position, size = Vector3.one * ((.25f + .07f * Beat(age, .42f, 5f)) * share * FarScale(position)), color = Color.white,
                angle = .12f, extra = .16f, life = Life.Once, facing = Facing.Camera
            });
        }

        // Steam shooting out of an ear, or curling off the crown.
        internal void Fume(Vector3 position, Vector3 velocity, bool jet)
        {
            float scale = Mathf.Pow(FarScale(position), .7f);
            if (jet) Puff(position, velocity, R(.34f, .52f), R(.2f, .32f) * scale, Color.white, 4f, end: BreathEnd);
            else Puff(position, velocity, .5f, .14f * scale, Color.white, 1f, end: BreathEnd);
        }
    }
}
