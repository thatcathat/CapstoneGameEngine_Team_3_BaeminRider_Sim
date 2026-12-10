using UnityEngine;
using Emote = DeliveryRider.IncidentFx.Emote;

namespace DeliveryRider
{
    // Shows what an NPC feels (Tools/IncidentViewer/emotes.html). Presentation only: it reads the owner's anger and
    // knock-down state and never changes movement, timing or Unity's gameplay random numbers. Crying, anger and
    // sweating are played by the body, with tears, steam and sweat; the other moods are comic marks over the head.
    // Runs after the animation, the crowd's cheering arms and the ragdoll's get-up blend, before IncidentFx draws.
    [DefaultExecutionOrder(600)]
    [DisallowMultipleComponent]
    internal sealed class NpcEmotion : MonoBehaviour
    {
        private struct Arm { public Transform upper, fore, hand; public float side; }

        private const float BodySeconds = 4f, MarkSeconds = 3.2f, EverydaySeconds = 2.8f, StartleSeconds = 1f;
        private const float MarkHeight = .56f, DizzyHeight = .42f, VisibleDistance = 40f, SteamDistance = 20f;
        private static readonly System.Random dice = new System.Random();
        // Angle around the head (0 = forehead), delay and starting height of each bead of sweat.
        private static readonly Vector3[] Beads = { new Vector3(.6f, .1f, .36f), new Vector3(-.75f, 1f, .34f), new Vector3(2.6f, .6f, .33f) };
        private const float BeadSeconds = 1.9f;

        private readonly Transform[] bones = new Transform[6];
        private readonly Quaternion[] rest = new Quaternion[6];
        private readonly Arm[] arms = new Arm[2];
        private readonly int[] beadsDropped = new int[Beads.Length];
        private CharacterModelVisual model;
        private NpcAnger anger;
        private DeliverySession session;
        private TrafficPedestrian walker;
        private GameObject heldPhone;
        private bool phoneThisFrame;
        private static GameObject phoneModel;
        private static bool phoneModelSearched;
        private IncidentFx fx;
        private Transform root, head, spine;
        private bool posed, hurt, hurtByVehicle, crowd, flicked;
        private Emote mood, afterwards;
        private float startedAt, life, hurtAt, dizzy, nextDropAt, tearSide = 1f;

        internal bool IsBusy => hurt || mood != Emote.None;

        internal static NpcEmotion Attach(Component owner, CharacterModelVisual model, NpcAnger anger, DeliverySession session)
        {
            if (!owner.TryGetComponent<NpcEmotion>(out var emotion)) emotion = owner.gameObject.AddComponent<NpcEmotion>();
            emotion.anger = anger;
            emotion.walker = owner as TrafficPedestrian;
            emotion.session = session;
            emotion.fx = IncidentFx.For(owner);
            emotion.SetModel(model);
            return emotion;
        }

        internal void SetModel(CharacterModelVisual value)
        {
            Clear();
            model = value;
            root = head = spine = null;
            if (model == null) return;
            root = model.Root.transform;
            head = model.Bone(HumanBodyBones.Head);
            spine = model.Bone(HumanBodyBones.Chest);
            if (spine == null) spine = model.Bone(HumanBodyBones.Spine);
            arms[0] = new Arm
            {
                side = 1f, upper = model.Bone(HumanBodyBones.RightUpperArm), fore = model.Bone(HumanBodyBones.RightLowerArm),
                hand = model.Bone(HumanBodyBones.RightHand)
            };
            arms[1] = new Arm
            {
                side = -1f, upper = model.Bone(HumanBodyBones.LeftUpperArm), fore = model.Bone(HumanBodyBones.LeftLowerArm),
                hand = model.Bone(HumanBodyBones.LeftHand)
            };
            bones[0] = head; bones[1] = spine;
            bones[2] = arms[0].upper; bones[3] = arms[0].fore; bones[4] = arms[1].upper; bones[5] = arms[1].fore;
        }

        /* ---- what happened ---- */

        // Punched, run into or hit by a car. Stars circle while the NPC lies down; the feeling follows once it stands.
        internal void Hurt(bool byVehicle, bool crowdMember)
        {
            Clear();
            hurt = true;
            hurtByVehicle = byVehicle;
            crowd = crowdMember;
            hurtAt = Time.time;
        }

        internal void ShowEverydayMood()
        {
            float pick = R();
            Begin(pick < .3f ? Emote.Hum : pick < .52f ? Emote.Joy : pick < .68f ? Emote.Question : pick < .84f ? Emote.Love : Emote.Sleepy, EverydaySeconds);
        }

        internal void ShowVisitArrival()
        {
            if (!IsBusy && (anger == null || !anger.IsAngry)) Begin(Emote.Joy, 1.4f);
        }

        // Saw somebody being knocked down.
        internal void Startle()
        {
            if (hurt || mood == Emote.Angry || mood == Emote.Cry || mood == Emote.Surprise || afterwards != Emote.None) return;
            float pick = R();
            Begin(Emote.Surprise, StartleSeconds, Mathf.Lerp(.12f, .45f, R()));
            if (mood == Emote.Surprise) afterwards = pick < .4f ? Emote.Fear : pick < .7f ? Emote.Question : Emote.Sweat;
        }

        internal void Clear()
        {
            mood = afterwards = Emote.None;
            hurt = false;
            dizzy = 0f;
        }

        private void Begin(Emote next, float seconds, float delay = 0f)
        {
            Clear();
            if (fx == null || head == null || fx.DistanceTo(head.position) > VisibleDistance) return;
            mood = next;
            life = seconds;
            startedAt = Time.time + delay;
            nextDropAt = 0f;
            flicked = false;
            for (int i = 0; i < beadsDropped.Length; i++) beadsDropped[i] = -1;
        }

        private static float SecondsOf(Emote emote) => emote == Emote.Cry || emote == Emote.Sweat ? BodySeconds : MarkSeconds;

        private Emote PickReaction()
        {
            // The crowd keeps its own dancing and cheering arms, so it only grumbles.
            if (crowd) return Emote.Grumble;
            float pick = R();
            if (hurtByVehicle) return pick < .6f ? Emote.Cry : Emote.Sweat;
            return pick < .4f ? Emote.Cry : pick < .7f ? Emote.Sweat : Emote.Grumble;
        }

        private void OnDisable() { Restore(); Clear(); if (heldPhone != null) heldPhone.SetActive(false); }

        // The animator does not write while it is culled, so the added pose is always taken off again first.
        private void Update() => Restore();

        private void Restore()
        {
            if (!posed) return;
            posed = false;
            if (model == null || model.IsRagdollActive) return;
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null) bones[i].localRotation = rest[i];
        }

        private void LateUpdate()
        {
            phoneThisFrame = false;
            DrawCurrentFeeling();
            if (heldPhone != null && heldPhone.activeSelf != phoneThisFrame) heldPhone.SetActive(phoneThisFrame);
        }

        private void DrawCurrentFeeling()
        {
            if (!hurt && mood == Emote.None && walker == null && (anger == null || !anger.IsAngry)) return;
            if (model == null || head == null || fx == null) return;
            if (session != null && session.IsSettled) { Clear(); return; }
            bool down = model.IsRagdollActive || model.IsReacting;
            bool angry = anger != null && anger.IsAngry && !down;
            if (down && mood != Emote.None) { bool pending = hurt; Clear(); hurt = pending; }
            if (hurt)
            {
                float since = Time.time - hurtAt;
                if (down)
                {
                    bool settled = since > .5f && (!model.IsRagdollActive || model.RagdollVelocity.sqrMagnitude < 4f);
                    dizzy = Mathf.MoveTowards(dizzy, settled ? 1f : 0f, Time.deltaTime * 4f);
                    if (dizzy > 0f && fx.DistanceTo(head.position) < VisibleDistance)
                        fx.ShowDizzy(head.position + Vector3.up * DizzyHeight, IncidentFx.Pop(dizzy), .42f, .3f);
                    return;
                }
                // The owner reports the fall a frame later.
                if (since < .3f) return;
                var reaction = PickReaction();
                if (angry) Clear();
                else Begin(reaction, SecondsOf(reaction));
            }
            if (angry && (mood != Emote.Angry || !float.IsPositiveInfinity(life))) Begin(Emote.Angry, float.PositiveInfinity);
            else if (!angry && mood == Emote.Angry && float.IsPositiveInfinity(life)) life = Time.time - startedAt + .4f;
            float age = Time.time - startedAt;
            if (mood != Emote.None && age >= life)
            {
                var next = afterwards;
                Clear();
                if (next != Emote.None) Begin(next, SecondsOf(next));
                return;
            }
            if (!down && !angry && (mood == Emote.None || mood == Emote.Hum || mood == Emote.Love || mood == Emote.Sleepy)
                && walker != null && walker.TryGetEverydayExpression(out var mark, out bool phone, out float stopAge, out float stopLife))
            {
                if (fx.DistanceTo(head.position) <= VisibleDistance)
                {
                    fx.ShowEmote(mark, head.position + Vector3.up * MarkHeight, stopAge, stopLife);
                    if (phone) PosePhoneCheck(stopAge, stopLife);
                }
                return;
            }
            if (mood == Emote.None) return;

            if (age < 0f) return;
            if (fx.DistanceTo(head.position) > VisibleDistance) return;
            if (mood != Emote.Cry && mood != Emote.Angry && mood != Emote.Sweat)
            {
                fx.ShowEmote(mood, head.position + Vector3.up * MarkHeight, age, life);
                return;
            }

            float share = Smooth(0f, mood == Emote.Cry ? .55f : .3f, age) * (float.IsPositiveInfinity(life) ? 1f : 1f - Smooth(life - .4f, life, age));
            if (share <= 0f) return;
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null) rest[i] = bones[i].localRotation;
            posed = true;
            switch (mood)
            {
                case Emote.Cry: PoseCry(share, age); ShowCry(share, age); break;
                case Emote.Angry: PoseAngry(share, age); ShowAngry(share, age); break;
                case Emote.Sweat: PoseSweat(share, age); ShowSweat(share, age); break;
            }
        }

        /* ---- crying: the head sinks, the shoulders shake, both hands rub the eyes and tears burst out to the sides ---- */

        private static float Sob(float age) { float wave = Mathf.Max(0f, Mathf.Sin(age * 7.5f)); return wave * wave; }

        private void PoseCry(float share, float age)
        {
            float sob = Sob(age), lift = Smooth(.35f, .85f, age) * share;
            Tilt(spine, root.right, share * (.2f - .07f * sob));
            Tilt(head, root.right, share * (.12f - .16f * sob));
            Tilt(head, root.forward, share * Mathf.Sin(age * 2.3f) * .07f);
            foreach (var arm in arms)
                Reach(arm, OnHead(arm.side * (.135f + .018f * Mathf.Sin(age * 15f)), .1f + .016f * Mathf.Cos(age * 15f), .3f),
                    root.right * (arm.side * .8f) - Vector3.up + root.forward * .15f, lift);
        }

        private void ShowCry(float share, float age)
        {
            float sob = Sob(age);
            if (age < .35f || share < .6f || Time.time < nextDropAt) return;
            nextDropAt = Time.time + Mathf.Lerp(.13f, .045f, sob);
            tearSide = -tearSide;
            var outward = Vector3.ProjectOnPlane(head.right * tearSide, Vector3.up).normalized;
            var ahead = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            fx.FlingDrop(OnHead(tearSide * .17f, .16f, .18f), outward * R(.7f, 1.25f) + ahead * .25f + Vector3.up * (R(1.2f, 2f) * (.65f + .45f * sob)),
                R(.1f, .145f), root.position.y);
        }

        /* ---- anger: head down and trembling, steam out of the ears, a vein at the temple. NpcAnger keeps the colour and fists ---- */

        private static float Vent(float age)
        {
            if (age < .45f) return 0f;
            float k = Mathf.Repeat(age - .45f, .95f);
            return Smooth(0f, .08f, k) * (1f - Smooth(.3f, .5f, k));
        }

        private void PoseAngry(float share, float age)
        {
            float shake = Mathf.Sin(Time.time * 62f) * .022f * share, vent = Vent(age);
            Tilt(spine, root.right, share * (.1f - .06f * vent));
            Tilt(head, root.right, share * (.12f - .18f * vent));
            Tilt(head, root.forward, shake * 1.6f);
        }

        private void ShowAngry(float share, float age)
        {
            fx.ShowVein(OnHead(.19f, .37f, .17f), Smooth(.2f, .55f, age) * share, age);
            if (Time.time < nextDropAt || fx.DistanceTo(head.position) > SteamDistance) return;
            if (Vent(age) > .3f)
            {
                nextDropAt = Time.time + .03f;
                for (int side = -1; side <= 1; side += 2)
                    fx.Fume(OnHead(side * .29f, .16f, -.01f), head.right * (side * R(2.2f, 3.4f)) + new Vector3(R(-.15f, .15f), R(.5f, 1f), R(-.15f, .15f)), true);
            }
            else if (age > .25f)
            {
                nextDropAt = Time.time + .16f;
                fx.Fume(OnHead(R(-.125f, .125f), .5f, R(-.1f, .1f)), new Vector3(R(-.1f, .1f), .7f, 0f), false);
            }
        }

        /* ---- flustered: glancing about, a few beads of sweat run down, one arm wipes the forehead ---- */

        private static float Wipe(float age) => Smooth(1.15f, 1.45f, age) * (1f - Smooth(2.05f, 2.3f, age));

        private void PoseSweat(float share, float age)
        {
            float wipe = Wipe(age), across = Mathf.Clamp01((age - 1.4f) / .65f);
            float glance = Mathf.Sin(age * 5.2f) * (.3f + .7f * Mathf.Abs(Mathf.Sin(age * 2.6f))) * (1f - wipe);
            Tilt(spine, root.right, share * -.1f);
            Tilt(head, Vector3.up, share * glance * .5f);
            Tilt(head, root.right, share * (.1f - .12f * wipe));
            foreach (var arm in arms)
            {
                if (arm.upper == null) continue;
                if (arm.side > 0f)
                    Reach(arm, OnHead(Mathf.Lerp(-.16f, .2f, across), .33f, .31f), root.right + Vector3.up * .15f + root.forward * .5f, wipe * share);
                else
                    Reach(arm, arm.upper.position - root.right * .14f + root.forward * .3f + Vector3.up * (-.2f + .02f * Mathf.Sin(Time.time * 22f)),
                        -root.right - Vector3.up * .7f, share * .85f);
            }
        }

        private void ShowSweat(float share, float age)
        {
            for (int i = 0; i < Beads.Length; i++)
            {
                float own = age - Beads[i].y;
                if (own < 0f) continue;
                int turn = Mathf.FloorToInt(own / BeadSeconds);
                float k = own / BeadSeconds - turn, size = (i % 2 == 0 ? .12f : .095f) * Smooth(0f, .28f, k);
                // Swells, hesitates, then runs down to the jaw and drips off.
                float slide = k < .34f ? 0f : Mathf.Pow((k - .34f) / .66f, 1.7f);
                if (k > .96f)
                {
                    if (beadsDropped[i] == turn) continue;
                    beadsDropped[i] = turn;
                    fx.FlingDrop(OnSkin(Beads[i].x, -.1f), Vector3.down * .2f, size * .95f, root.position.y);
                }
                else fx.ShowBead(OnSkin(Beads[i].x + Mathf.Sin(slide * 5f + i) * .05f, Mathf.Lerp(Beads[i].z, -.1f, slide)), size * (1f + slide * .12f), share);
            }
            if (flicked || age < 2.02f) return;
            flicked = true;
            for (int i = 0; i < 2; i++)
                fx.FlingDrop(OnHead(.26f, .32f, .22f), root.right * R(.9f, 2.2f) + root.forward * R(0f, .6f) + Vector3.up * R(.6f, 1.9f), R(.07f, .12f), root.position.y);
        }

        private void PosePhoneCheck(float age, float duration)
        {
            float share = Smooth(0f, .3f, age) * (1f - Smooth(duration - .30f, duration, age));
            if (share <= 0f) return;
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null) rest[i] = bones[i].localRotation;
            posed = true;
            Tilt(head, root.right, .38f * share);
            Tilt(spine, root.right, .08f * share);
            foreach (var arm in arms)
            {
                if (arm.upper == null) continue;
                var target = arm.upper.position + root.forward * .28f - Vector3.up * .18f - root.right * (arm.side * .13f);
                if (arm.side < 0f) target += Vector3.up * Mathf.Sin(age * 12f) * .018f;
                Reach(arm, target, root.right * arm.side - Vector3.up, share);
            }
            if (share > 0.4f && arms[0].hand != null) ShowPhoneInHand(arms[0].hand);
        }

        private void ShowPhoneInHand(Transform hand)
        {
            if (!phoneModelSearched)
            {
                phoneModelSearched = true;
                phoneModel = Resources.Load<GameObject>("NpcHandPhone");
            }
            if (phoneModel == null) return;
            if (heldPhone == null)
            {
                // Copy of the dropped-phone art only. No collision, pickup or world gameplay.
                heldPhone = Instantiate(phoneModel, transform);
                heldPhone.name = "EverydayPhone";
                heldPhone.transform.localScale = Vector3.one * 0.56f;
                foreach (var mesh in heldPhone.GetComponentsInChildren<MeshRenderer>())
                    mesh.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var grip = hand.position + root.forward * 0.045f + Vector3.up * 0.05f;
            var towardEyes = (head.position - grip).normalized;
            if (towardEyes.sqrMagnitude < 0.01f) towardEyes = -root.forward;
            heldPhone.transform.SetPositionAndRotation(grip, Quaternion.LookRotation(-towardEyes, root.up));
            phoneThisFrame = true;
        }

        /* ---- head and bones. The head bones of all NPC models look along +Z with +Y up, so one set of metres fits them ---- */

        private Vector3 OnHead(float x, float y, float z) => head.position + head.rotation * new Vector3(x, y, z);

        private Vector3 OnSkin(float turn, float y)
        {
            float level = (y - .17f) / .34f, ring = Mathf.Sqrt(Mathf.Max(.02f, 1f - level * level));
            return OnHead((.255f * ring + .035f) * Mathf.Sin(turn), y, (.235f * ring + .035f) * Mathf.Cos(turn));
        }

        private static void Tilt(Transform bone, Vector3 axis, float radians)
        {
            if (bone != null) bone.rotation = Quaternion.AngleAxis(radians * Mathf.Rad2Deg, axis) * bone.rotation;
        }

        // Two-bone reach; pole is the way the elbow points.
        private static void Reach(in Arm arm, Vector3 target, Vector3 pole, float share)
        {
            if (arm.upper == null || arm.fore == null || arm.hand == null || share <= 0f) return;
            var shoulder = arm.upper.position;
            float upper = Vector3.Distance(shoulder, arm.fore.position), fore = Vector3.Distance(arm.fore.position, arm.hand.position);
            if (upper < .01f || fore < .01f) return;
            var toward = target - shoulder;
            float length = Mathf.Clamp(toward.magnitude, Mathf.Abs(upper - fore) + .02f, (upper + fore) * .98f);
            toward.Normalize();
            float along = (upper * upper - fore * fore + length * length) / (2f * length);
            var elbow = shoulder + toward * along
                + Vector3.ProjectOnPlane(pole, toward).normalized * Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
            Aim(arm.upper, arm.fore, elbow - shoulder, share);
            Aim(arm.fore, arm.hand, shoulder + toward * length - arm.fore.position, share);
        }

        private static void Aim(Transform bone, Transform child, Vector3 direction, float share)
            => bone.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(child.position - bone.position, direction), share) * bone.rotation;

        private static float Smooth(float from, float to, float value) => IncidentFx.Smooth(from, to, value);
        private static float R() => (float)dice.NextDouble();
        private static float R(float min, float max) => Mathf.Lerp(min, max, R());
    }
}
