using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The very first scene of a new game (user-approved HTML 「오프닝」, Tools/IncidentViewer/intro.html): a grandfather
    // storms about the debt, the last coin is not enough, so the rider shoulders the delivery bag and runs out of the
    // door, where OpeningCinematic takes over. Presentation only, at the rider's real house in the town, which stands
    // still meanwhile: the house itself jumps with the shouts, and the room stands in its place, behind its front door. Every picture is worked out from the time alone, with the preview's numbers. OpeningCinematic makes
    // it, steps it after the sky and the game camera, and removes it.
    public sealed partial class DebtPrologue : MonoBehaviour
    {
        // From the middle of the house: the room's own middle, and how far out the preview's street scene has its z = 0.
        private static readonly Vector3 RoomPlace = new Vector3(-1.76f, .14f, 2.02f);
        private const float StreetLine = 8.08f;
        // The window the shouting comes from, upstairs right, as the street scene counts.
        private const float LoudX = 2.75f, LoudY = 4.7f, LoudZ = -2.3f;
        private const string TallNeighbour = "C_Expanded_003";
        // Where the scenes change, in seconds.
        private const float Rage = 2.7f, Bill = 5.5f, Alarm = 8.5f, Savings = 11f, Bag = 14.1f, Wear = 16.1f, End = 20.6f;
        private const float SkipFadeSeconds = .18f;
        private static readonly float[] Yells = { .45f, 1.15f, 1.85f }, Stomps = { 3.15f, 3.6f, 4.05f, 4.95f };
        private static readonly float[] FirstStomps = { 3.15f, 3.6f, 4.05f }, Slam = { 4.95f }, Shoves = { 8.95f, 10.2f }, Outburst = { 13.45f }, Loaded = { Wear + 1.5f };
        private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle"), RunState = Animator.StringToHash("Base Layer.Run"), FlyState = Animator.StringToHash("Base Layer.Move");
        private static readonly Color Dust = new Color32(236, 228, 210, 255);

        // A comic sound: when, its picture, its place on screen (centre 0, edges 1), size and tilt.
        private struct Word { public float start, x, y, size, tilt; public string picture; public RawImage view; }
        private readonly Word[] words =
        {
            new Word { start = 4.95f, picture = "Boom", x = -.1f, y = .38f, size = 1.35f, tilt = -7f },
            new Word { start = 9.6f, picture = "Ring", x = .34f, y = .5f, size = .95f, tilt = -6f },
            new Word { start = 12.55f, picture = "Coin", x = .3f, y = .3f, size = .85f, tilt = -6f },
        };

        private Camera lens;
        private Light sun;
        private CurvedWorld bend;
        private IncidentFx fx;
        private Transform home;
        private Vector3 middle;
        private MeshRenderer house;
        private Material[] houseSkins;
        private Renderer neighbour;
        private readonly List<Renderer> movedAside = new List<Renderer>();
        private bool asideDone;
        private Performer elder, hero;
        private readonly Transform[] birds = new Transform[3];
        private Transform deliveryBag;
        private RectTransform screen;
        private PrologueIris iris;
        private Image cover;
        private long debt;
        private Vector3 lensPosition, bagSize;
        private Quaternion lensRotation;
        private float lensFov, lensNear;
        private float time, lean, skipTime = -1f;
        private bool ready;

        // Behind the loading cover. The rider's model is copied from one whose scripts are already gone. Null when
        // something it shows is missing; the day then opens as usual.
        public static DebtPrologue Create(Transform owner, Camera lens, GameObject riderModel, Transform home, long debt)
        {
            var sky = FindFirstObjectByType<DaySky>();
            var shader = Shader.Find("DeliveryRider/Curved Lit");
            var elderModel = FindElder();
            if (sky == null || sky.Sun == null || shader == null || elderModel == null || riderModel == null || home == null) return null;
            var openHouse = home.Find(OpeningCinematic.OpenHouseName);
            if (openHouse == null || !openHouse.TryGetComponent<MeshRenderer>(out var house)) return null;
            var prologue = new GameObject("Debt prologue").AddComponent<DebtPrologue>();
            prologue.transform.SetParent(owner, false);
            prologue.transform.SetPositionAndRotation(home.position + RoomPlace, Quaternion.identity);
            prologue.home = home;
            prologue.middle = home.position;
            prologue.house = house;
            prologue.houseSkins = house.sharedMaterials;
            prologue.lens = lens;
            prologue.sun = sky.Sun;
            prologue.lit = shader;
            prologue.debt = debt;
            prologue.lensPosition = lens.transform.position;
            prologue.lensRotation = lens.transform.rotation;
            prologue.lensFov = lens.fieldOfView;
            prologue.lensNear = lens.nearClipPlane;
            try
            {
                prologue.Build(elderModel, riderModel);
                // Flat meanwhile: the world's bend would move the shapes but not the flat pictures and letters on them.
                prologue.bend = lens.GetComponent<CurvedWorld>();
                if (prologue.bend != null) prologue.bend.enabled = false;
                prologue.ready = true;
                return prologue;
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
                Destroy(prologue.gameObject);
                return null;
            }
        }

        // The old man of the streets (Npc3). The town's people are loaded with the scene, so no link of its own is needed.
        private static GameObject FindElder()
        {
            GameObject found = null;
            foreach (var model in Resources.FindObjectsOfTypeAll<CharacterRagdoll>())
            {
                if (!HasController(model, "Npc3")) continue;
                found = model.gameObject;
                // The untouched prefab rather than someone already walking about.
                if (!found.scene.IsValid()) break;
            }
            return found;
        }

        private static GameObject FindPigeon()
        {
            GameObject found = null;
            foreach (var model in Resources.FindObjectsOfTypeAll<AnimalModelVisual>())
            {
                if (!HasController(model, "Pigeon")) continue;
                found = model.gameObject;
                if (!found.scene.IsValid()) break;
            }
            return found;
        }

        private static bool HasController(Component model, string name)
        {
            var animator = model.GetComponentInChildren<Animator>(true);
            return animator != null && animator.runtimeAnimatorController != null && animator.runtimeAnimatorController.name == name;
        }

        private void Build(GameObject elderModel, GameObject riderModel)
        {
            fx = IncidentFx.For(this);
            BuildStreet();
            BuildRoom();
            BuildProps();
            elder = Cast("Grandfather", elderModel);
            hero = Cast("Rider", riderModel, true);
            var pigeon = FindPigeon();
            for (int i = 0; pigeon != null && i < birds.Length; i++)
            {
                birds[i] = Group(street, "Pigeon", 0f, 0f, 0f);
                birds[i].gameObject.SetActive(false);
                var copy = Copy(pigeon, birds[i]);
                Performer.Strip(copy);
                copy.SetActive(true);
                copy.GetComponentInChildren<Animator>(true).speed = 0f;
                birds[i].gameObject.SetActive(true);
            }
            BuildScreen();
        }

        private static GameObject Copy(GameObject model, Transform parent)
        {
            var copy = Instantiate(model, parent, false);
            copy.transform.localPosition = Vector3.zero;
            return copy;
        }

        private Performer Cast(string label, GameObject model, bool withBag = false)
        {
            var root = Group(transform, label, 0f, 0f, 0f);
            root.gameObject.SetActive(false); // The copy's scripts are removed before any of them can start.
            var body = Group(root, "Body", 0f, 0f, 0f);
            var copy = Copy(model, body);
            if (withBag)
            {
                // The very bag the rider carries in the game, with its colours and stripe.
                foreach (var part in copy.GetComponentsInChildren<Transform>(true)) if (part.name == "FoodBag") { deliveryBag = part; break; }
                if (deliveryBag == null) throw new System.InvalidOperationException("The rider model has no FoodBag.");
                deliveryBag.SetParent(room, true);
                deliveryBag.gameObject.SetActive(true);
                bagSize = deliveryBag.localScale;
                Performer.Strip(deliveryBag.gameObject);
                foreach (var view in deliveryBag.GetComponentsInChildren<Renderer>(true)) { view.enabled = true; view.forceRenderingOff = false; }
            }
            else copy.transform.localScale = Vector3.one;
            return new Performer(root, body, copy);
        }

        // Steps and shows one frame, after the sky and the game camera have set theirs. False once it is over.
        public bool Step()
        {
            if (!ready) return false;
            if (!SceneController.IsLoading)
            {
                // The town waits. A long first frame must not jump ahead.
                Time.timeScale = 0f;
                float step = Mathf.Min(Time.unscaledDeltaTime, .05f);
                time += step;
                if (skipTime < 0f && time > .3f && SkipPressed()) skipTime = 0f;
                else if (skipTime >= 0f) skipTime += step;
                if (time >= End || skipTime >= SkipFadeSeconds) return false;
            }
            bool outside = time < Rage;
            if (!asideDone && !SceneController.IsLoading) { asideDone = true; ClearStreet(); }
            home.gameObject.SetActive(outside); // Inside, the room stands in its place.
            if (neighbour != null) neighbour.forceRenderingOff = !outside;
            street.gameObject.SetActive(outside);
            room.gameObject.SetActive(!outside);
            elder.Show(!outside);
            hero.Show(!outside);
            PoseCamera(); // Before the marks that face it.
            SetLight(outside);
            if (outside) PoseStreet(); else PoseRoom();
            ShowScreen();
            return true;
        }

        // Cars and people who happen to stand before the street camera are not shown. Nothing moves meanwhile.
        private void ClearStreet()
        {
            foreach (var car in FindObjectsByType<TrafficCar>(FindObjectsSortMode.None)) MoveAside(car);
            foreach (var person in FindObjectsByType<TrafficPedestrian>(FindObjectsSortMode.None)) MoveAside(person);
        }

        private void MoveAside(Component item)
        {
            const float clear = 8f;
            Vector3 from = Street(8f, 0f, 8f), along = Street(1f, 0f, -1.5f) - from, to = item.transform.position - from;
            along.y = to.y = 0f;
            float k = Mathf.Clamp01(Vector3.Dot(to, along) / along.sqrMagnitude);
            if ((to - along * k).sqrMagnitude > clear * clear) return;
            foreach (var part in item.GetComponentsInChildren<Renderer>())
            {
                if (part.forceRenderingOff) continue;
                part.forceRenderingOff = true;
                movedAside.Add(part);
            }
        }

        private static bool SkipPressed() => Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame
            || Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

        private void OnDestroy()
        {
            foreach (var part in movedAside) if (part != null) part.forceRenderingOff = false;
            if (neighbour != null) neighbour.forceRenderingOff = false;
            if (house != null) house.sharedMaterials = houseSkins;
            if (home != null)
            {
                home.localScale = Vector3.one;
                home.gameObject.SetActive(true);
            }
            foreach (var item in made) if (item != null) Destroy(item);
            if (lens == null) return;
            if (bend != null) bend.enabled = true;
            lens.transform.SetPositionAndRotation(lensPosition, lensRotation);
            lens.fieldOfView = lensFov;
            lens.nearClipPlane = lensNear;
            if (!SceneController.IsLoading) Time.timeScale = 1f;
        }

        // DaySky writes the same values every frame, so the town has its own light back once this stops. The street keeps
        // the day's own light; it only comes from where it falls on the front of the house.
        private void SetLight(bool outside)
        {
            sun.transform.rotation = Quaternion.LookRotation(-(outside ? StreetWay(12f, 20f, 24f) : Along(5f, 9f, 7f)));
            sun.cookie = null; // No cloud shadows.
            if (outside) return;
            sun.color = Hex(0xffdcb4);
            sun.intensity = .7f;
            RenderSettings.ambientLight = new Color(.74f, .72f, .7f);
        }

        // ---- Timing
        private static float Smooth(float from, float to, float value) => IncidentFx.Smooth(from, to, value);
        // Up between the first two times, down again between the last two.
        private static float Window(float a, float b, float c, float d, float value) => Smooth(a, b, value) * (1f - Smooth(c, d, value));
        private static float Pulse(float[] beats, float at, float fade)
        {
            float sum = 0f;
            foreach (float beat in beats) if (at >= beat) sum += Mathf.Exp(-(at - beat) * fade);
            return sum;
        }
        private static float Wobble(float[] beats, float at, float speed, float fade)
        {
            float sum = 0f;
            foreach (float beat in beats) if (at >= beat) sum += Mathf.Exp(-(at - beat) * fade) * Mathf.Cos((at - beat) * speed);
            return sum;
        }
        private static float Overshoot(float k) => k <= 0f ? 0f : k >= 1f ? 1f : 1f + 2.7f * Mathf.Pow(k - 1f, 3f) + 1.7f * (k - 1f) * (k - 1f);
        private static float Mix(float a, float b, float k) => Mathf.LerpUnclamped(a, b, k);

        // ---- Marks and dust, drawn by the event effects for this frame only
        private void Mark(IncidentFx.Look look, Vector3 position, float size, float turn = 0f, float alpha = 1f)
        {
            if (fx == null || size < .001f || alpha < .01f) return;
            fx.Emit(look, new IncidentFx.Particle
            {
                position = position, size = Vector3.one * size, color = new Color(1f, 1f, 1f, alpha), angle = turn,
                life = IncidentFx.Life.Once, facing = IncidentFx.Facing.Camera, ignoreDistanceCulling = true
            });
        }

        private void Puff(Vector3 position, float size, float age, Color color, Quaternion turn)
        {
            if (fx == null) return;
            fx.Emit(IncidentFx.Look.Puff, new IncidentFx.Particle
            {
                position = position, size = Vector3.one * (size * IncidentFx.Size(IncidentFx.Life.Puff, age)), color = color.linear, rotation = turn,
                life = IncidentFx.Life.Once, facing = IncidentFx.Facing.Fixed, ignoreDistanceCulling = true
            });
        }

        // Dust that rose at start; every piece keeps its own path.
        private void Smoke(float start, Vector3 centre, int count, float spread, float size, float life = .8f, Vector3 drift = default)
        {
            float k = (time - start) / life;
            if (k < 0f || k >= 1f) return;
            for (int i = 0; i < count; i++)
            {
                float R(int salt) => Mathf.Repeat(Mathf.Sin(start * 977f + i * 12.9898f + salt * 78.233f) * 43758.5453f, 1f);
                float angle = i / (float)count * 2f * Mathf.PI + R(0), far = spread * (.5f + R(1) * .6f) * (1f - Mathf.Pow(1f - k, 3f));
                var place = centre + new Vector3(Mathf.Cos(angle) * far, .06f + R(2) * .25f * spread * k, Mathf.Sin(angle) * far) + drift * k;
                Puff(place, size * (.6f + R(3) * .6f), k, Dust, Quaternion.Euler(R(4) * 360f, R(5) * 360f, 0f));
            }
        }

        // ---- 1: shouting heard from the street
        private void PoseStreet()
        {
            float w = Wobble(Yells, time, 26f, 5.5f);
            home.localScale = new Vector3(1f + .055f * w, 1f - .085f * w, 1f + .055f * w);
            if (windowLight != null) windowLight.SetColor(EmissionId, WindowGlow.linear * (.55f + .9f * Mathf.Clamp01(Pulse(Yells, time, 5f))));
            int shown = 0;
            foreach (float yell in Yells)
            {
                float k = (time - yell) / .5f;
                if (k <= 0f || k >= 1f) continue;
                float far = 1f + 1.5f * (1f - (1f - k) * (1f - k));
                for (; shown < strokes.Length; shown++)
                {
                    float angle = shown / 12f * 2f * Mathf.PI + .2f;
                    var stroke = strokes[shown];
                    stroke.transform.SetPositionAndRotation(Street(LoudX + Mathf.Cos(angle) * far * 1.45f, LoudY + Mathf.Sin(angle) * far, LoudZ + .4f),
                        lens.transform.rotation * Spin(angle - Mathf.PI / 2f, Vector3.forward));
                    stroke.transform.localScale = Vector3.one * (.75f * (1f - k * .6f));
                    stroke.color = new Color(1f, 1f, 1f, 1f - k * k * k);
                }
            }
            for (int i = 0; i < strokes.Length; i++) strokes[i].enabled = i < shown;
            for (int i = 0; i < birds.Length && birds[i] != null; i++)
            {
                float s = time - Yells[0] - .04f * i;
                bool flying = s > 0f;
                var place = Street(-1.6f + i * .8f, 6.88f, -2.6f);
                if (flying) place += StreetWay(s * (i - 2.6f) * 1.8f, s * 4.6f - s * s * .4f, s * 2.2f);
                birds[i].SetPositionAndRotation(place, Quaternion.LookRotation(StreetWay(flying ? i - 2.6f : .3f, 0f, 1f)));
                var animator = birds[i].GetComponentInChildren<Animator>();
                animator.Play(flying ? FlyState : IdleState, 0, flying ? Mathf.Repeat(s * 3f, 1f) : i * .3f);
                animator.Update(0f);
            }
            foreach (float yell in Yells) Smoke(yell, Street(0f, .1f, -1.2f), 12, 4.6f, .7f, .9f);
        }

        // ---- 2 to 7: inside
        // How high a stomp throws the things in the room.
        private float Bounce(float late)
        {
            float y = time > Alarm && time < Savings ? Mathf.Abs(Mathf.Sin(time * 30f)) * .02f : 0f;
            for (int i = 0; i < Stomps.Length; i++)
            {
                float k = (time - Stomps[i] - late) / (i == 3 ? .5f : .3f);
                if (k > 0f && k < 1f) y += 4f * k * (1f - k) * (i == 3 ? .34f : .12f);
            }
            return y;
        }

        private void PoseRoom()
        {
            for (int i = 0; i < hoppers.Count; i++)
            {
                var item = hoppers[i];
                float jump = Bounce(item.late) * item.reach;
                item.part.localPosition = item.place + Vector3.up * jump;
                item.part.localRotation = item.turn * Spin(jump * Mathf.Sin(i * 9f) * .9f, Vector3.forward);
            }
            float swing = .3f * Wobble(Stomps, time, 9f, 1.3f) + .1f * Mathf.Sin(time * 5f) * Window(8.5f, 8.8f, 10.8f, 11.6f, time);
            bulb.localRotation = Turn(0f, 0f, swing);
            lamp.transform.localPosition = Along(Mathf.Sin(swing) * .8f, 2.05f, .1f);
            foreach (float beat in Stomps)
            {
                bool slam = beat > 4.5f;
                Smoke(beat, Place(-.95f, 0f, .1f), slam ? 18 : 8, slam ? 1.7f : .7f, slam ? .42f : .26f, .7f);
            }
            door.localRotation = Turn(0f, -1.75f * Smooth(19.2f, 19.6f, time), 0f);
            lean = Window(8.7f, 9.1f, 10.7f, 10.95f, time);
            PoseElder();
            PosePaper();
            if (time < Wear) PoseHero(); else PoseWear();
            PoseSavings();
            PoseBag();
            if (time < 13.4f)
                for (int i = 0; i < 3; i++)
                {
                    float k = Mathf.Repeat(time * 1.5f + i / 3f, 1f);
                    Mark(IncidentFx.Look.EmoteDrop, hero.OnHead((i - 1) * .24f, .42f - k * .36f, .2f - Mathf.Abs(i - 1) * .1f), .12f * Smooth(0f, .2f, k), -.1f, 1f - Smooth(.75f, 1f, k));
                }
        }

        // Stomps, holds out the receipt, shoves the alarm clock, stares at the coin and points at the bag.
        private void PoseElder()
        {
            float shout = Mathf.Sin(time * 47f), beat = Pulse(Stomps, time, 5.5f);
            float x = -.95f, z = 0f, yaw = Mathf.PI / 2f, lift = 0f, pitch = 0f, tall = 1f, swell = .15f, red = .7f;
            if (time < Bill)
            {
                float k = Mathf.Clamp01((time - 4.4f) / .55f);
                lift = 1.7f * k * (1f - k);
                tall = 1f - .13f * Wobble(Stomps, time, 26f, 7f);
                red = .25f + .4f * beat;
                swell = .16f * beat;
            }
            else if (time < Alarm) { red = .45f; swell = .05f; }
            else if (time < Savings)
            {
                x += .42f * lean;
                pitch = .1f * lean;
                swell = lean * (.16f + .1f * Mathf.Sin(time * 13f)) + .2f * Smooth(10f, 10.6f, time);
                red = .35f + .6f * lean;
            }
            else if (time < Bag)
            {
                float calm = Smooth(12.5f, 12.9f, time) * (1f - Smooth(13.35f, 13.5f, time)), again = Smooth(13.4f, 13.6f, time);
                red = again > 0f ? .9f : Mix(.7f, 0f, calm);
                swell = .3f * again + .05f * (1f - calm);
            }
            else if (time >= Wear)
            {
                x = -1.5f;
                z = -.75f;
                yaw += -.2f - 2.1f * Smooth(19.15f, 19.5f, time);
                red = .55f;
                swell = .08f;
                lift = Mathf.Abs(Mathf.Sin(time * 8.5f)) * .09f * (1f - Smooth(18.9f, 19.2f, time));
            }
            elder.Begin(IdleState, time * 1.3f, Place(x, 0f, z), yaw, lift, pitch, 0f, 1f / Mathf.Sqrt(tall), tall);
            elder.head.localScale = Vector3.one * (1f + swell);
            elder.Redden(red);
            if (time < Bill)
            {
                float over = Window(4.35f, 4.6f, 4.88f, 4.96f, time), jab = .5f + .5f * Mathf.Sin(time * 19f);
                elder.Bow(.14f - .22f * over);
                elder.Nod(-.08f + .22f * beat, 0f, shout * .03f);
                foreach (float stomp in FirstStomps)
                {
                    // The foot nearer the camera.
                    float up = Window(stomp - .33f, stomp - .12f, stomp - .07f, stomp, time);
                    if (up > 0f) elder.Foot(1, elder.legs[1].end.position + Along(.2f * up, .42f * up, 0f));
                }
                elder.Arm(1, Mix(.2f, .35f, over), Mix(.05f + .3f * jab, 1.1f, over), Mix(.85f, .1f, over));
                elder.Arm(0, .45f, Mix(.1f - .25f * jab, 1.1f, over), Mix(.5f, .1f, over));
                foreach (var leg in elder.legs) elder.Reach(leg, leg.upper.position + Along(-.05f, -elder.hip * .62f, 0f), Vector3.right, over);
            }
            else if (time < Alarm)
            {
                float u = Smooth(5.5f, 5.8f, time), jab = Mathf.Max(0f, Mathf.Sin(time * 15f)), nod = Mathf.Sin(time * 11f);
                elder.Bow(-.05f);
                elder.Nod(.12f * nod * nod, 0f, shout * .025f);
                elder.Arm(0, .62f, Mix(.1f, .5f, u), .62f);
                elder.Arm(1, .42f - .12f * jab, .12f, .68f + .16f * jab, u);
            }
            else if (time < Savings)
            {
                float pull = Smooth(8.55f, 8.95f, time);
                elder.Bow(.16f * lean);
                elder.Nod(-.05f, 0f, shout * .05f);
                elder.Arm(1, Mix(.35f, .5f, pull), Mix(-.7f, -.12f, pull) + Mathf.Sin(time * 22f) * .05f, Mix(-.5f, .82f, pull));
                elder.Arm(0, .25f, .05f + .25f * Mathf.Max(0f, Mathf.Sin(time * 17f)), .45f, pull);
            }
            else if (time < Bag)
            {
                float again = Smooth(13.4f, 13.6f, time), down = .42f * Smooth(12.55f, 12.85f, time) * (1f - again);
                elder.Nod(down - .05f * again, 0f, shout * .045f * again);
                elder.Arm(0, .3f, -.4f + 1.1f * again, .4f);
                elder.Arm(1, .3f - .2f * again, Mix(-.75f, .25f, again), Mix(.15f, .95f, again));
            }
            else if (time >= Wear)
            {
                elder.Nod(.05f, 0f, shout * .03f);
                elder.Arm(1, .6f, .2f + .15f * Mathf.Sin(time * 20f), .65f);
                elder.Arm(0, .3f, -.1f, .35f);
            }
            if (red > .3f) Mark(IncidentFx.Look.EmoteVein, elder.OnHead(.17f, .42f, .22f), .25f + .07f * Mathf.Exp(-Mathf.Repeat(time, .4f) * 12f), .1f);
            if (red > .55f)
                // Steam from both ears.
                for (int i = 0; i < 8; i++)
                {
                    float k = Mathf.Repeat(time * 2.6f + i / 8f, 1f);
                    int side = i % 2 * 2 - 1;
                    Puff(elder.OnHead(side * .3f, .18f, 0f) + elder.HeadWay(side * k * .5f, 0f, 0f) + Vector3.up * (k * .28f), .22f * (.5f + k), k, Color.white, Quaternion.Euler(i * 50f, i * 80f, 0f));
                }
            bool ringing = time > 8.65f && time < Savings, held = ringing || time >= Wear;
            clock.gameObject.SetActive(held);
            if (!held) return;
            float size = ringing ? Overshoot((time - 8.65f) / .35f) * (1f + .2f * Smooth(9.4f, 10.5f, time)) : .75f;
            clock.position = elder.arms[1].end.position + elder.forward * .16f + Vector3.up * .08f;
            clock.localRotation = Turn(Mathf.Sin(time * 60f) * .12f, yaw - Mathf.PI / 2f, Mathf.Sin(time * 53f) * .05f);
            clock.localScale = Vector3.one * Mathf.Max(.01f, size);
            longHand.localRotation = Turn(-time * 14f, 0f, 0f);
            shortHand.localRotation = Turn(-time * 1.6f, 0f, 0f);
            hammer.localPosition = Along(0f, .36f, Mathf.Sin(time * 90f) * .06f);
            for (int i = 0; i < bells.Length; i++)
                bells[i].localPosition = Along(0f, .28f + Mathf.Abs(Mathf.Sin(time * 60f + i)) * .02f, (i * 2 - 1) * .17f);
        }

        // The receipt unrolls while its amount runs up to the whole debt.
        private void PosePaper()
        {
            bool shown = time >= Bill && time < Alarm;
            paperView.enabled = shown;
            paperRoll.gameObject.SetActive(shown);
            paperTitle.gameObject.SetActive(shown);
            paperAmount.gameObject.SetActive(shown);
            paperUnit.gameObject.SetActive(shown);
            if (!shown) return;
            float length = PaperLength * (.08f + .92f * Smooth(5.8f, 6.7f, time)), left = 1f - Mathf.Clamp01((time - 5.95f) / 1.15f);
            // In rounded steps on the way, exact at the end.
            long amount = left <= 0f ? debt : (long)(debt * (1.0 - left * left) / 1000.0) * 1000;
            ShowPaper(room.InverseTransformPoint(elder.arms[0].end.position) + Along(.24f, .02f, .3f), length, amount);
        }

        private void PoseHero()
        {
            float shiver = Mathf.Sin(time * 70f) * .008f, sit = .2f - hero.hip;
            if (time >= Bag)
            {
                hero.Begin(IdleState, time, Place(1.38f, 0f, .05f), -Mathf.PI / 2f, sit);
                hero.Kneel();
                hero.Nod(0f, -1.2f);
                for (int i = 0; i < 2; i++) hero.Arm(i, 0f, -.7f, .5f);
                return;
            }
            // The shove of the receipt's end against the knees, then the alarm clock bending the rider back.
            float bump = time > 7.1f ? Mathf.Exp(-(time - 7.1f) * 6f) * Mathf.Sin((time - 7.1f) * 24f) : 0f, beat = Pulse(Stomps, time, 5.5f);
            hero.Begin(IdleState, time * .5f, Place(1.38f + lean * .22f + bump * .05f + shiver, 0f, .05f), -Mathf.PI / 2f,
                sit + (time < Bill ? Bounce(.03f) * .9f : 0f), -.2f * lean - .07f * bump);
            hero.Kneel();
            if (time < Savings)
            {
                hero.Bow(.2f - .25f * lean + .12f * beat);
                hero.Nod(.22f - .35f * lean - .28f * Window(5.6f, 6f, 8.3f, 8.5f, time) + .2f * beat, 0f, shiver * 3f);
                for (int i = 0; i < 2; i++) hero.Arm(i, Mix(.02f, .15f, lean), Mix(-.72f, .25f, lean), Mix(.5f, .72f, lean));
                return;
            }
            float look = Smooth(12.6f, 12.85f, time), turn = Smooth(13.55f, 13.85f, time);
            hero.Bow(.06f);
            hero.Nod(-.05f + .3f * look * (1f - turn), -1.15f * turn);
            float rattle = .12f * Mathf.Sin(time * 34f) * Window(11.15f, 11.4f, 12.45f, 12.6f, time);
            for (int i = 0; i < 2; i++) hero.Arm(i, -.2f, .28f + rattle - .5f * look, .72f);
        }

        // Heaves the bag overhead and onto the back, staggers, pulls the straps, raises a fist and runs out of the door.
        private void PoseWear()
        {
            const float grab = .45f, high = 1.05f, on = 1.5f, go = 3.15f;
            float a = time - Wear;
            float squat = Window(.05f, .35f, .55f, .95f, a), heavy = a > on ? Mathf.Exp(-(a - on) * 4.5f) * Mathf.Cos((a - on) * 13f) : 0f;
            float dip = Mathf.Max(0f, heavy), run = Mathf.Clamp01(a - go), turn = Smooth(go - .2f, go + .12f, a), proud = Window(2.35f, 2.6f, 2.95f, 3.1f, a);
            bool running = a > go;
            var start = Place(.75f, 0f, .35f);
            var stand = start + Along(-run * run * 4.4f, 0f, -Smooth(0f, .7f, run));
            float yaw = Mix(.28f, -Mathf.PI / 2f - .1f, turn);
            hero.Begin(running ? RunState : IdleState, running ? (a - go) * 1.25f : a, stand, yaw, running ? 0f : -.3f * squat - .1f * dip, .1f * dip + .12f * turn, .07f * heavy);
            if (!running)
            {
                for (int i = 0; i < 2; i++)
                    hero.Foot(i, stand + hero.left * (hero.legs[i].side * Mix(.12f, .24f, proud)) + hero.forward * (hero.legs[i].side * .03f) + Vector3.up * .1f);
                hero.Bow(.21f * squat - .1f * proud + .16f * dip);
            }
            // The bag's way: the floor in front, over the head, down behind, onto the back.
            float u = Smooth(grab, high, a), v = Smooth(high, on, a), rear = Smooth(0f, .5f, v), down = Mathf.Pow(Smooth(.3f, 1f, v), 1.4f);
            var worn = hero.spine.position - hero.forward * .35f - Vector3.up * .03f;
            var held = Vector3.Lerp(stand + hero.forward * .52f + Vector3.up * (bagSize.y / 2f), stand + hero.forward * .04f + Vector3.up * 2.13f, u)
                + hero.forward * (.4f * Mathf.Sin(u * Mathf.PI));
            held = new Vector3(Mathf.Lerp(held.x, worn.x, rear), Mathf.Lerp(held.y, worn.y, down), Mathf.Lerp(held.z, worn.z, rear)) - hero.forward * (.3f * Mathf.Sin(v * Mathf.PI));
            deliveryBag.SetPositionAndRotation(held, Turn(0f, yaw, 0f) * Turn(-.5f * Mathf.Sin(v * Mathf.PI) + .1f * heavy * v, 0f, 0f));
            if (running)
                for (int i = 0; i < 2; i++) hero.Arm(i, 0f, -.02f, .42f, .9f);
            else
            {
                hero.Nod(.25f * squat - .22f * u * (1f - v) - .12f * proud);
                float hold = Smooth(.05f, .3f, a) * (1f - Smooth(high + .22f, on, a)), strap = Smooth(on - .1f, on + .15f, a), tug = Window(1.6f, 1.8f, 2.15f, 2.35f, a);
                for (int i = 0; i < 2; i++)
                {
                    hero.Hand(i, held - Vector3.up * (.3f * u) + hero.left * (hero.arms[i].side * (bagSize.x / 2f + .02f)) + hero.forward * (.1f * v), hold);
                    hero.Arm(i, -.02f, -.02f + .1f * Mathf.Sin(a * 26f) * tug, .42f, strap * (i == 1 ? 1f - proud : 1f));
                }
                hero.Arm(1, .35f, .95f, .25f, proud);
            }
            Smoke(Wear + on, start, 10, .8f, .26f, .6f);
            for (int i = 0; i < 5; i++)
            {
                float q = i * .13f + .1f;
                Smoke(Wear + go + q, start + Along(-q * q * 4.4f, 0f, -.12f * i), 4, .3f, .3f, .55f, Along(.5f, .1f, 0f));
            }
        }

        // The piggy bank shaken upside down gives a single coin.
        private void PoseSavings()
        {
            bool shaken = time >= Savings && time < Bag;
            pig.gameObject.SetActive(time < Bag);
            if (shaken)
            {
                pig.position = (hero.arms[0].end.position + hero.arms[1].end.position) * .5f + hero.forward * .1f + Vector3.up * .05f;
                pig.localRotation = Turn(0f, 0f, Window(11.1f, 11.3f, 12.6f, 12.9f, time) * Mathf.PI);
            }
            else
            {
                pig.localPosition = Along(1.75f, .21f, -.75f);
                pig.localRotation = Turn(0f, .9f, 0f);
            }
            float s = time - 12.3f;
            bool fallen = shaken && s > 0f;
            coin.gameObject.SetActive(fallen);
            if (!fallen) return;
            // Falls, rolls, then spins down flat.
            float k = Mathf.Clamp01(s / .25f), r = Mathf.Clamp01((s - .25f) / .6f), spin = Mathf.Max(0f, s - .85f), flat = Mathf.Clamp01(spin / .55f);
            float height = k < 1f ? Mix(.75f, .085f, k * k) : Mix(.085f, .014f, flat) + Mathf.Abs(Mathf.Sin(r * 9f)) * .07f * (1f - r);
            coin.localPosition = Along(Mix(.88f, .12f, 1f - (1f - r) * (1f - r)), height, .12f);
            coin.localRotation = Turn(Mathf.PI / 2f * flat + Mathf.Sin(spin * 50f) * .25f * (1f - flat), spin > 0f ? spin * 18f : s * 6f, 0f);
        }

        // The bag waits in the corner, then shines like the answer to everything.
        private void PoseBag()
        {
            bool glowing = time >= Bag;
            if (time < Wear)
            {
                deliveryBag.localPosition = Along(2.35f, bagSize.y / 2f + .01f + (glowing ? .3f * Smooth(14.3f, 15.1f, time) + Mathf.Sin(time * 3f) * .02f : 0f), -1.4f);
                deliveryBag.localRotation = Turn(0f, -.35f + (glowing ? Mathf.Sin(time * 1.4f) * .25f : 0f), 0f);
            }
            float k = Window(14.15f, 14.6f, 16.1f, 16.6f, time);
            rays.enabled = k > .01f;
            if (!rays.enabled) return;
            var at = deliveryBag.localPosition;
            rays.transform.localPosition = new Vector3(at.x, at.y, time < Wear ? 1.72f : at.z + .5f);
            rays.transform.localRotation = Turn(0f, 0f, time * .5f);
            rays.transform.localScale = Vector3.one * (4.4f * (.7f + .3f * k));
            rays.color = new Color(1f, 1f, 1f, k);
            if (fx != null && time < Wear)
                fx.Emit(IncidentFx.Look.Beam, new IncidentFx.Particle
                {
                    position = room.TransformPoint(new Vector3(at.x, 0f, at.z)), size = new Vector3(.6f, .6f, .6f), rotation = Quaternion.identity,
                    color = new Color(1f, .86f, .43f, .22f * k), life = IncidentFx.Life.Once, facing = IncidentFx.Facing.Fixed
                });
            for (int i = 0; i < 7; i++)
            {
                float q = Mathf.Repeat(time * .9f + i / 7f, 1f), angle = i * 2.4f;
                Mark(IncidentFx.Look.Sparkle, deliveryBag.position + Along(Mathf.Cos(angle) * .62f, Mathf.Sin(angle * 1.7f) * .5f + .1f, .3f), .28f * Mathf.Sin(q * Mathf.PI) * k, q);
            }
        }

        // ---- The camera
        private void PoseCamera()
        {
            Vector3 from, to, sideways = Vector3.right;
            float fov = 42f, shake = 0f, t = time;
            if (t < Rage)
            {
                float k = Mathf.Pow(Smooth(1.5f, 2.7f, t), 1.5f);
                from = Vector3.Lerp(Vector3.Lerp(Street(8f, 1.9f, 8f), Street(7.2f, 2.2f, 7.1f), Smooth(0f, 1.6f, t)), Street(3.9f, 4.7f, 2.2f), k) - transform.position;
                to = Vector3.Lerp(Street(.7f, 3.9f, -3.2f), Street(LoudX, LoudY, LoudZ), k) - transform.position;
                fov = Mix(54f, 42f, k);
                sideways = Vector3.back; // Along the house front.
                shake = .12f * Pulse(Yells, t, 7f);
            }
            else if (t < Bill)
            {
                float k = Smooth(Rage, 4.3f, t), j = Smooth(4.35f, 4.6f, t);
                from = Vector3.Lerp(Along(.5f, 1.35f, 5.1f), Along(.35f, 1.2f, 4.3f), k) + Vector3.up * (.12f * j);
                to = Vector3.Lerp(Along(.2f, .95f, 0f), Along(.12f, .95f + .14f * j, 0f), k);
                fov = 40f;
                shake = .07f * Pulse(FirstStomps, t, 8f) + .2f * Pulse(Slam, t, 6f);
            }
            else if (t < Alarm)
            {
                float k = Smooth(5.5f, 6.4f, t);
                from = Vector3.Lerp(Vector3.Lerp(Along(1.35f, 1.12f, .62f), Along(1.2f, 1.12f, .42f), k), Along(.95f, 1.12f, .36f), Smooth(7f, 8.4f, t));
                to = Vector3.Lerp(Along(-.9f, 1.3f, -.12f), Along(-.75f, 1.14f, -.05f), k);
                fov = 52f;
            }
            else if (t < Savings)
            {
                float k = Smooth(8.5f, 10.9f, t);
                from = Vector3.Lerp(Along(2.6f, 1f, .95f), Along(2.35f, .78f, .8f), k);
                to = Vector3.Lerp(Along(-.4f, 1.08f, .05f), Along(-.2f, 1.12f, .08f), k);
                fov = Mix(46f, 52f, k);
                shake = .022f + .05f * Pulse(Shoves, t, 6f);
            }
            else if (t < Bag)
            {
                float k = Smooth(12.25f, 12.75f, t), b = Smooth(13.3f, 13.5f, t);
                from = Vector3.Lerp(Vector3.Lerp(Along(.75f, 1f, 2.75f), Along(.2f, .34f, 1.75f), k), Along(.25f, 1.05f, 3.5f), b);
                to = Vector3.Lerp(Vector3.Lerp(Along(1.05f, .86f, 0f), Along(.32f, .2f, 0f), k), Along(.2f, .95f, 0f), b);
                shake = .05f * Pulse(Outburst, t, 5f);
            }
            else if (t < Wear)
            {
                float k = Smooth(14.1f, 15.9f, t);
                from = Vector3.Lerp(Along(2.05f, 1f, 1.75f), Along(2.2f, .74f, .55f), k);
                to = Vector3.Lerp(Along(1.95f, .75f, -.9f), Along(2.34f, .66f, -1.4f), k);
                fov = Mix(48f, 42f, k);
            }
            else
            {
                float a = t - Wear, k = Smooth(0f, 1.4f, a), g = Smooth(3.1f, 3.9f, a);
                from = Vector3.Lerp(Vector3.Lerp(Along(1.15f, 1.05f, 3.75f), Along(1.25f, .95f, 3.35f), k), Along(.1f, 1.2f, 3.9f), g);
                to = Vector3.Lerp(Vector3.Lerp(Along(.6f, .8f, .2f), Along(.62f, 1.06f, .2f), k) + Vector3.up * (.24f * Window(.5f, .95f, 1.25f, 1.7f, a)), Along(-1f, .95f, -.2f), g);
                fov = 43f;
                shake = .06f * Pulse(Loaded, t, 7f);
            }
            shake *= GameSettings.ShakeScale;
            from += (sideways * Mathf.Sin(t * 113f) + Vector3.up * Mathf.Sin(t * 157f + 1f)) * shake;
            lens.transform.SetPositionAndRotation(transform.position + from, Quaternion.LookRotation(to - from));
            lens.nearClipPlane = .05f;
            // A narrow window still shows both sides of each picture.
            lens.fieldOfView = lens.aspect < 1.5f ? 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(fov * .5f * Mathf.Deg2Rad) * 1.5f / lens.aspect) : fov;
        }

        // ---- On the screen: comic sounds, the circle that opens and closes, and the black a skip passes through
        private void BuildScreen()
        {
            var root = new GameObject("Prologue screen", typeof(RectTransform), typeof(Canvas));
            root.transform.SetParent(transform, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 95;
            screen = (RectTransform)root.transform;
            for (int i = 0; i < words.Length; i++)
            {
                var picture = Resources.Load<Texture2D>("Prologue/" + words[i].picture);
                if (picture == null) { Debug.LogWarning("Prologue word picture is missing: " + words[i].picture, this); continue; }
                words[i].view = Layer<RawImage>("Word");
                words[i].view.texture = picture;
                words[i].view.enabled = false;
            }
            iris = Layer<PrologueIris>("Iris");
            iris.color = Color.black;
            Fill(iris.rectTransform);
            cover = Layer<Image>("Cover");
            cover.color = Color.clear;
            Fill(cover.rectTransform);
        }

        private T Layer<T>(string label) where T : MaskableGraphic
        {
            var graphic = new GameObject(label, typeof(RectTransform)).AddComponent<T>();
            graphic.transform.SetParent(screen, false);
            graphic.raycastTarget = false;
            return graphic;
        }

        private static void Fill(RectTransform area)
        {
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = area.offsetMax = Vector2.zero;
        }

        private void ShowScreen()
        {
            var area = screen.rect;
            foreach (var word in words)
            {
                if (word.view == null) continue;
                float k = (time - word.start) / .95f;
                // Pops like the game's comic words, and never outlives its scene.
                word.view.enabled = k >= 0f && k < 1f && !(word.start < Bill && time >= Bill);
                if (!word.view.enabled) continue;
                float pop = k < .12f ? Mix(.35f, 1.16f, k / .12f) : k < .25f ? Mix(1.16f, .96f, (k - .12f) / .13f) : k < .4f ? Mix(.96f, 1f, (k - .25f) / .15f) : Mix(1f, 1.06f, (k - .4f) / .6f);
                var rect = word.view.rectTransform;
                // Drawn for a 1080 high screen; every picture was made 292 high.
                float height = 292f * word.size * 1.15f * area.height / 1080f;
                rect.sizeDelta = new Vector2(height * WordAspect(word.picture), height);
                rect.anchoredPosition = new Vector2(word.x * area.width, word.y * area.height) * .5f;
                rect.localRotation = Quaternion.Euler(0f, 0f, -word.tilt);
                rect.localScale = Vector3.one * pop;
                word.view.color = new Color(1f, 1f, 1f, Mathf.Min(Mathf.Clamp01(k / .04f), Mathf.Clamp01((1f - k) / .25f)));
            }
            float open = Smooth(0f, .35f, time) * (1f - Smooth(End - .75f, End - .05f, time));
            var middle = time < Rage ? new Vector3(.5f, .5f) : lens.WorldToViewportPoint(hero.spine.position);
            iris.Set(new Vector2(middle.x - .5f, middle.y - .5f) * area.size, open * area.size.magnitude, area.size.magnitude * 2f);
            iris.enabled = open < .995f;
            cover.color = new Color(0f, 0f, 0f, Mathf.Clamp01(skipTime / SkipFadeSeconds));
        }

        // The import may round a picture's size to powers of two, so its drawn shape is kept here.
        private static float WordAspect(string picture) => (picture == "Boom" ? 230f : picture == "Ring" ? 602f : 466f) / 292f;
    }
}
