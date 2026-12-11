using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The day's opening (user-approved HTML 「문 앞 정면에서」): the rider walks out of the house door while the camera
    // turns once around them and settles into the game camera. Presentation only. The real rider already stands at the
    // end of the walk, hidden, with the input off and the day held back
    // (DeliverySession.IsOpening: no clock or events); a copy of the rider's model does the walking. Everything made here is
    // removed at the end, and the house is shown as it was. Any key or a click skips it; a hit on the rider ends it.
    // Scenes without this house (or with another start point) simply start as before.
    [DefaultExecutionOrder(5)] // Right after ThirdPersonCamera, whose view it replaces until the hand-over.
    public sealed class OpeningCinematic : MonoBehaviour
    {
        public const string OpenHouseName = "Open house";
        internal const string HouseName = "C_Expanded_039";
        private const string OpenHouseMesh = "StartHomeOpenDoor";
        // Metres from the scene's start point; x grows out of the door toward the road (world -x), z along the road.
        private static readonly Vector3 Origin = new Vector3(-72.41f, 0f, -107f);
        private static readonly Vector2 HouseMiddle = new Vector2(-2.4f, -8.5f);
        // The ground under the middle of the rider's house.
        internal static Vector3 HouseGround => World(HouseMiddle.x, 0f, HouseMiddle.y);
        private const float FloorHeight = .14f, DoorX = 2.41f, HingeZ = -6.73f, DoorWidth = 1.8f, DoorOpenDegrees = 88f;
        private static readonly Vector2[] Walk =
        {
            new Vector2(.7f, -5.83f), new Vector2(2.1f, -5.83f), new Vector2(3.7f, -5.8f), new Vector2(5.2f, -5.3f),
            new Vector2(6.15f, -4.1f), new Vector2(6.6f, -2.6f), new Vector2(6.85f, -.8f)
        };
        private const float WalkStart = 1f, WalkSpeed = 1.75f, WalkRamp = .45f, WalkClipSpeed = 1.4f;
        // Time, direction from the rider to the camera (90: in front of the door), pitch, distance, focus height above
        // the feet, field of view. The last key is the game camera behind the rider.
        private static readonly float[][] Orbit =
        {
            new[] { 0f, 70f, 5f, 5.7f, 1.2f, 40f }, new[] { 2.2f, 78f, 3f, 3.3f, 1.22f, 42f },
            new[] { 3.35f, 28f, 6f, 2.8f, 1.3f, 46f }, new[] { 4.3f, -52f, 9f, 2.45f, 1.42f, 50f },
            new[] { 5.1f, -130f, 12f, 2.4f, 1.55f, 54f }, new[] { 6.5f, -180f, 26f, 7f, 2.04f, 58f }
        };
        private const float SettleFrom = 5.6f, BarsOutFrom = 6f, BarsOutTo = 6.7f, BarHeight = .11f;
        private const float SkipFadeSeconds = .18f, MaximumPush = .7f;
        private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle"), WalkState = Animator.StringToHash("Base Layer.Walk");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), EmissionId = Shader.PropertyToID("_EmissionColor");

        private DeliverySession session;
        private RiderMotor rider;
        private Camera lens;
        private MeshRenderer house;
        private Mesh openHouse;
        private Vector3 startPoint;
        private Animator riderAnimator, walker;
        private Transform actor, head, home, leaf;
        private readonly List<Renderer> hiddenRenderers = new List<Renderer>();
        private readonly List<Canvas> hiddenCanvases = new List<Canvas>();
        private readonly List<Material> materials = new List<Material>();
        private Vector3[] path;
        private float[] pathLength;
        private float[][] slopes;
        private RectTransform topBar, bottomBar;
        private Image cover;
        private float time, skipTime = -1f;
        private bool walking, finished, fromBlack, newGame;
        private DebtPrologue prologue;
        // The steps are where the walking model's feet come down.
        private readonly CinematicSounds sounds = new CinematicSounds(
            (0f, "day_birds"), (.45f, "day_door_open"),
            (1.48f, "step_floor"), (1.9f, "step_floor"), (2.3f, "step_floor"), (2.72f, "step_floor"), (3.1f, "day_door_close"),
            (3.14f, "step_street_1"), (3.56f, "step_street_2"), (3.96f, "step_street_1"), (4.38f, "step_street_2"),
            (4.78f, "step_street_1"), (5.2f, "step_street_2"), (5.62f, "step_street_1"), (6.04f, "step_street_2"), (6.44f, "step_street_1"));

        private float Length => pathLength[pathLength.Length - 1];
        private float WalkSeconds => Length / WalkSpeed + WalkRamp;
        private float EndTime => WalkStart + WalkSeconds + .3f;

        // Behind the loading cover, before traffic and people are placed: the rider's start point moves from behind the
        // house to the sidewalk in front of it. Returns null when this scene has no opening.
        public static OpeningCinematic Prepare(DeliverySession session)
        {
            // The editor's automatic checks (they play on their own save file) measure the rider from the first second.
            if (RunProgress.SaveFileName != "save.json") return null;
            if (session == null || session.Player == null || !session.Player.TryGetComponent<RiderMotor>(out var rider)) return null;
            if (Vector3.ProjectOnPlane(session.Player.position - Origin, Vector3.up).sqrMagnitude > 1f) return null;
            var found = GameObject.Find(HouseName);
            var mesh = Resources.Load<Mesh>(OpenHouseMesh);
            if (found == null || mesh == null || Camera.main == null || !found.TryGetComponent<MeshRenderer>(out var house)) return null;
            var opening = new GameObject("Opening cinematic").AddComponent<OpeningCinematic>();
            opening.session = session;
            opening.rider = rider;
            opening.house = house;
            opening.openHouse = mesh;
            opening.lens = Camera.main;
            opening.BuildPath();
            opening.slopes = Slopes(Orbit);
            rider.SetInputBlocked(true);
            rider.SetVehicleOn(false);
            opening.startPoint = opening.path[opening.path.Length - 1] + Vector3.up * session.Player.position.y;
            session.BeginOpening(opening.startPoint, Quaternion.identity);
            return opening;
        }

        // Once the scene's own objects have started: the open house, the walking copy and the first frame's view. A new
        // game's first start plays the debt prologue before it.
        public void Raise(bool firstStart)
        {
            newGame = firstStart;
            try
            {
                BuildWalker();
                BuildHouse();
                BuildBars();
                if (firstStart) prologue = DebtPrologue.Create(transform, lens, walker.gameObject, home, session.Progress.Debt);
            }
            catch (Exception exception) { Debug.LogException(exception, this); Finish(); }
        }

        private void LateUpdate()
        {
            if (finished) { FadeBack(); return; }
            if (walker == null || cover == null) return;
            // The day's music starts with the first picture, the prologue's if there is one, and plays on into the game.
            if (time == 0f && !SceneController.IsLoading) AudioManager.Instance?.PlayBGM("BGM_Ingame");
            if (prologue != null)
            {
                HideHud();
                SetBars(0f);
                if (prologue.Step()) return;
                // The prologue ends in black; the walk fades in from there.
                prologue.gameObject.SetActive(false);
                Destroy(prologue.gameObject);
                prologue = null;
                fromBlack = true;
                cover.color = Color.black;
                return;
            }
            if (!SceneController.IsLoading)
            {
                // A long first frame must not jump ahead in the walk.
                time += Mathf.Min(Time.deltaTime, .05f);
                if (fromBlack && skipTime < 0f) cover.color = new Color(0f, 0f, 0f, 1f - Smooth(0f, .4f, time));
                if (Interrupted() || time >= EndTime) { Finish(); return; }
                if (skipTime < 0f && time > .3f && SkipPressed()) skipTime = 0f;
                if (skipTime >= 0f)
                {
                    skipTime += Time.unscaledDeltaTime;
                    cover.color = new Color(0f, 0f, 0f, Mathf.Clamp01(skipTime / SkipFadeSeconds));
                    if (skipTime >= SkipFadeSeconds) { sounds.Skip(); Finish(); return; }
                }
                else sounds.Play(time);
            }
            HideHud();
            PoseWalker();
            leaf.localRotation = Quaternion.Euler(0f, -DoorOpenDegrees * Smooth(.45f, 1.35f, time) * (1f - Smooth(3.1f, 4.2f, time)), 0f);
            PoseCamera();
            SetBars(1f - Smooth(BarsOutFrom, BarsOutTo, time));
        }

        private bool Interrupted() => session == null || rider == null || session.IsSettled || rider.IsCarried
            || rider.ReactionState != RiderReactionState.Normal
            || Vector3.ProjectOnPlane(rider.transform.position - startPoint, Vector3.up).sqrMagnitude > MaximumPush * MaximumPush;

        private static bool SkipPressed() => Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame
            || Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

        private void Finish()
        {
            if (finished) return;
            finished = true;
            foreach (var part in hiddenRenderers) if (part != null) part.forceRenderingOff = false;
            foreach (var canvas in hiddenCanvases) if (canvas != null) canvas.enabled = true;
            hiddenRenderers.Clear();
            hiddenCanvases.Clear();
            for (int i = transform.childCount - 1; i >= 0; i--)
                if (cover == null || transform.GetChild(i) != cover.transform.parent) Destroy(transform.GetChild(i).gameObject);
            SetBars(0f);
            if (session != null) session.EndOpening();
            if (rider == null) return;
            rider.SetInputBlocked(false);
            // Getting on today's vehicle looks and sounds like pressing E.
            if (!rider.TryToggleVehicle()) rider.SetVehicleOn(true);
        }

        private void FadeBack()
        {
            float alpha = cover != null ? Mathf.MoveTowards(cover.color.a, 0f, Time.unscaledDeltaTime / .25f) : 0f;
            if (alpha <= 0f)
            {
                if (session != null && session.Progress?.IsEndless == true)
                    session.TryShowEndlessGuide();
                else if (session != null && session.Progress?.Day == 1
                    && session.gameObject.scene.path == DestinationGuide.ExpandedScenePath)
                    session.StartCoroutine(FirstRunGuide.AfterPaper(session, newGame));
                Destroy(gameObject);
                return;
            }
            cover.color = new Color(0f, 0f, 0f, alpha);
        }

        private void OnDestroy() { foreach (var material in materials) if (material != null) Destroy(material); }

        // HUD canvases can be made late, so this looks again every frame of the few seconds it runs.
        private void HideHud()
        {
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!canvas.enabled || !canvas.isRootCanvas || canvas.renderMode == RenderMode.WorldSpace
                    || canvas.gameObject.scene != gameObject.scene || canvas.transform.IsChildOf(transform)) continue;
                canvas.enabled = false;
                if (!hiddenCanvases.Contains(canvas)) hiddenCanvases.Add(canvas);
            }
        }

        // ---- The walk
        private static Vector3 World(float x, float y, float z) => new Vector3(Origin.x - x, Origin.y + y, Origin.z + z);

        private void BuildPath()
        {
            const int steps = 24;
            int count = Walk.Length;
            path = new Vector3[(count - 1) * steps + 1];
            pathLength = new float[path.Length];
            for (int i = 0; i < count - 1; i++)
            {
                // Centripetal Catmull-Rom, its ends continued in a straight line.
                Vector2 b = Walk[i], c = Walk[i + 1];
                Vector2 a = i > 0 ? Walk[i - 1] : 2f * b - c, d = i < count - 2 ? Walk[i + 2] : 2f * c - b;
                float ab = Mathf.Sqrt((b - a).magnitude), bc = Mathf.Sqrt((c - b).magnitude), cd = Mathf.Sqrt((d - c).magnitude);
                Vector2 leave = ((b - a) / ab - (c - a) / (ab + bc) + (c - b) / bc) * bc;
                Vector2 arrive = ((c - b) / bc - (d - b) / (bc + cd) + (d - c) / cd) * bc;
                for (int s = 0; s <= steps; s++)
                {
                    var point = Hermite(b, c, leave, arrive, s / (float)steps);
                    path[i * steps + s] = World(point.x, 0f, point.y);
                }
            }
            for (int i = 1; i < path.Length; i++) pathLength[i] = pathLength[i - 1] + Vector3.Distance(path[i - 1], path[i]);
        }

        private static Vector2 Hermite(Vector2 a, Vector2 b, Vector2 leave, Vector2 arrive, float u)
        {
            float u2 = u * u, u3 = u2 * u;
            return (2f * u3 - 3f * u2 + 1f) * a + (u3 - 2f * u2 + u) * leave + (3f * u2 - 2f * u3) * b + (u3 - u2) * arrive;
        }

        private Vector3 PointAt(float distance)
        {
            int i = 1;
            while (i < path.Length - 1 && pathLength[i] < distance) i++;
            return Vector3.Lerp(path[i - 1], path[i], Mathf.InverseLerp(pathLength[i - 1], pathLength[i], distance));
        }

        // Metres walked: an even pace that starts and stops softly.
        private float Walked(float at)
        {
            float t = Mathf.Clamp(at - WalkStart, 0f, WalkSeconds), left = WalkSeconds - t;
            if (t < WalkRamp) return WalkSpeed * t * t / (2f * WalkRamp);
            if (left < WalkRamp) return Length - WalkSpeed * left * left / (2f * WalkRamp);
            return WalkSpeed * (t - WalkRamp * .5f);
        }

        private void PoseWalker()
        {
            float distance = Walked(time), speed = (Walked(time + .01f) - Walked(time - .01f)) / .02f;
            var point = PointAt(distance);
            var along = PointAt(Mathf.Min(Length, distance + .06f)) - PointAt(Mathf.Max(0f, distance - .06f));
            float heading = Mathf.LerpAngle(Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg, 0f, Smooth(.9f, 1f, distance / Length));
            float step = FloorHeight * (1f - Smooth(3f, 3.35f, Origin.x - point.x));
            actor.SetPositionAndRotation(point + Vector3.up * (startPoint.y + step), Quaternion.Euler(0f, heading, 0f));
            bool walk = speed > .25f;
            if (walk != walking)
            {
                walking = walk;
                // The last idle picks up where the hidden rider's is, so changing back to that model does not show.
                var idle = riderAnimator != null ? riderAnimator.GetCurrentAnimatorStateInfo(0) : default;
                float phase = !walk && idle.fullPathHash == IdleState ? Mathf.Repeat(idle.normalizedTime, 1f) * idle.length : 0f;
                walker.speed = 1f;
                walker.CrossFadeInFixedTime(walk ? WalkState : IdleState, .25f, 0, phase);
            }
            walker.speed = walk ? Mathf.Max(.5f, speed / WalkClipSpeed) : 1f;
            // A glance toward the way they are about to turn. The animation rewrites the head every frame.
            if (head != null && Time.deltaTime > 0f)
                head.Rotate(Vector3.up, .5f * Mathf.Rad2Deg * Smooth(2.1f, 2.9f, time) * (1f - Smooth(3.4f, 4.3f, time)), Space.World);
        }

        private void BuildWalker()
        {
            var model = rider.GetComponentInChildren<RiderModelVisual>();
            riderAnimator = model.GetComponent<Animator>();
            actor = new GameObject("Walking rider").transform;
            actor.SetParent(transform, false);
            actor.gameObject.SetActive(false); // The copy's scripts are removed before any of them can start.
            var copy = Instantiate(model.gameObject, actor, false);
            var scripts = copy.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = scripts.Length - 1; i >= 0; i--) if (scripts[i] != null) DestroyImmediate(scripts[i]);
            foreach (var shape in copy.GetComponentsInChildren<Collider>(true)) DestroyImmediate(shape);
            DistanceAnimation.RestoreCopiedVisuals(copy);
            copy.transform.localPosition = rider.transform.InverseTransformPoint(model.transform.position);
            copy.transform.localRotation = Quaternion.Inverse(rider.transform.rotation) * model.transform.rotation;
            copy.transform.localScale = model.transform.lossyScale;
            walker = copy.GetComponent<Animator>();
            walker.applyRootMotion = false;
            walker.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            walker.updateMode = AnimatorUpdateMode.Normal;
            actor.gameObject.SetActive(true);
            walker.Play(IdleState, 0, 0f);
            head = walker.isHuman ? walker.GetBoneTransform(HumanBodyBones.Head) : null;
            foreach (var part in rider.GetComponentsInChildren<Renderer>(true)) Hide(part);
        }

        private void Hide(Renderer part)
        {
            if (part.forceRenderingOff) return;
            part.forceRenderingOff = true;
            hiddenRenderers.Add(part);
        }

        // ---- The camera
        private void PoseCamera()
        {
            int i = 0;
            while (i < Orbit.Length - 2 && time > Orbit[i + 1][0]) i++;
            float Value(int column)
            {
                float span = Orbit[i + 1][0] - Orbit[i][0], u = Mathf.Clamp01((time - Orbit[i][0]) / span), u2 = u * u, u3 = u2 * u;
                return (2f * u3 - 3f * u2 + 1f) * Orbit[i][column] + (u3 - 2f * u2 + u) * span * slopes[i][column]
                    + (3f * u2 - 2f * u3) * Orbit[i + 1][column] + (u3 - u2) * span * slopes[i + 1][column];
            }
            var view = lens.transform;
            // 180 faces the way the camera looks from in front of the rider's final heading (world +z).
            var rotation = Quaternion.Euler(Value(2), 180f - Value(1), 0f);
            var focus = actor.position + Vector3.up * (Value(4) - startPoint.y);
            var position = focus + rotation * Vector3.back * Value(3);
            // Settle into exactly what the game camera shows this frame, so the hand-over has no jump.
            float settle = Smooth(SettleFrom, EndTime - .1f, time);
            view.SetPositionAndRotation(Vector3.Lerp(position, view.position, settle), Quaternion.Slerp(rotation, view.rotation, settle));
            lens.fieldOfView = Mathf.Lerp(Value(5), lens.fieldOfView, settle);
        }

        // Monotone cubic: no corners at the keys and no overshoot between them.
        private static float[][] Slopes(float[][] keys)
        {
            var result = new float[keys.Length][];
            for (int i = 0; i < keys.Length; i++)
            {
                result[i] = new float[keys[i].Length];
                if (i == 0 || i == keys.Length - 1) continue;
                float before = keys[i][0] - keys[i - 1][0], after = keys[i + 1][0] - keys[i][0];
                for (int c = 1; c < keys[i].Length; c++)
                {
                    float a = (keys[i][c] - keys[i - 1][c]) / before, b = (keys[i + 1][c] - keys[i][c]) / after;
                    result[i][c] = a * b <= 0f ? 0f : 3f * (before + after) / ((2f * after + before) / a + (after + 2f * before) / b);
                }
            }
            return result;
        }

        // ---- The house: shown through a copy of its mesh without the door, with a door that opens and an entrance hall
        private void BuildHouse()
        {
            // Everything of the house hangs on one point in its middle, on the ground: the prologue makes it jump from there.
            home = new GameObject("Home").transform;
            home.SetParent(transform, false);
            home.position = HouseGround;
            var open = new GameObject(OpenHouseName);
            open.layer = house.gameObject.layer;
            open.transform.SetParent(home, false);
            open.transform.SetPositionAndRotation(house.transform.position, house.transform.rotation);
            open.transform.localScale = house.transform.lossyScale;
            open.AddComponent<MeshFilter>().sharedMesh = openHouse;
            var skins = house.sharedMaterials;
            var shown = open.AddComponent<MeshRenderer>();
            shown.sharedMaterials = skins;
            shown.renderingLayerMask = house.renderingLayerMask;
            Hide(house);

            var hall = new GameObject("Entrance hall").transform;
            hall.SetParent(home, false);
            hall.position = Vector3.zero;
            const float left = -6.93f, right = -4.73f, back = -1f, front = 2.32f, ceiling = 2.5f;
            var wall = Paint(new Color32(230, 207, 166, 255), .28f);
            Box(hall, new Vector3(back, .04f, left), new Vector3(front, FloorHeight, right), Paint(new Color32(168, 120, 72, 255), .22f));
            Box(hall, new Vector3(back, ceiling, left), new Vector3(front, 2.56f, right), Paint(new Color32(240, 226, 196, 255), .4f));
            Box(hall, new Vector3(back, FloorHeight, left - .05f), new Vector3(front, ceiling, left), wall);
            Box(hall, new Vector3(back, FloorHeight, right), new Vector3(front, ceiling, right + .05f), wall);
            Box(hall, new Vector3(2.28f, 2.2f, left), new Vector3(2.36f, 2.56f, right), wall);
            Box(hall, new Vector3(back - .05f, FloorHeight, left), new Vector3(back, ceiling, right), Paint(new Color32(217, 189, 146, 255), .25f));
            // A shoe cabinet, a picture and a rug.
            Box(hall, new Vector3(-.7f, FloorHeight, left), new Vector3(.5f, .95f, left + .28f), Paint(new Color32(141, 106, 70, 255), .15f));
            Box(hall, new Vector3(-.5f, 1.35f, left), new Vector3(.2f, 1.85f, left + .03f), Paint(new Color32(111, 163, 160, 255), .25f));
            Box(hall, new Vector3(.4f, FloorHeight, -6.45f), new Vector3(1.7f, .155f, -5.2f), Paint(new Color32(95, 143, 134, 255), .2f));
            var lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.transform.SetParent(hall, false);
            lamp.transform.position = World(.7f, 2.2f, -5.83f);
            lamp.type = LightType.Point;
            lamp.color = new Color32(255, 208, 138, 255);
            lamp.range = 5f;
            lamp.intensity = 2f;

            leaf = new GameObject("Door").transform;
            leaf.SetParent(home, false);
            // The house's own glass (slot 1) and handle (slot 2) materials.
            var glass = skins.Length > 1 && skins[1] != null ? skins[1] : wall;
            var metal = skins.Length > 2 && skins[2] != null ? skins[2] : wall;
            Vector3 Closed(float x, float y, float z) => new Vector3(DoorX + x, y, HingeZ + z);
            leaf.position = World(DoorX, 0f, HingeZ);
            Box(leaf, Closed(-.045f, .15f, .005f), Closed(.045f, 2.235f, DoorWidth - .005f), glass);
            Box(leaf, Closed(.24f, .98f, 1.44f), Closed(.3f, 1.4f, 1.53f), metal);
            Box(leaf, Closed(.04f, 1.02f, 1.45f), Closed(.26f, 1.07f, 1.52f), metal);
            Box(leaf, Closed(.04f, 1.32f, 1.45f), Closed(.26f, 1.37f, 1.52f), metal);
        }

        private Material Paint(Color color, float glow)
        {
            // The rider's plain curved-world material, as the phone in the rider's hand uses (RiderPhone.Hands).
            var body = rider.transform.Find("VisualRoot");
            var basis = body != null && body.TryGetComponent<Renderer>(out var skin) && skin.sharedMaterial != null
                ? skin.sharedMaterial : house.sharedMaterials[0];
            var material = new Material(basis) { name = "Entrance hall" };
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", null);
            material.SetColor(BaseColorId, color);
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            material.SetColor(EmissionId, color.linear * glow);
            materials.Add(material);
            return material;
        }

        private static void Box(Transform parent, Vector3 from, Vector3 to, Material material)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyImmediate(box.GetComponent<Collider>()); // Only to be seen.
            var middle = (from + to) * .5f;
            box.transform.position = World(middle.x, middle.y, middle.z);
            box.transform.localScale = to - from;
            box.transform.SetParent(parent, true);
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        // ---- The film bars, and the black a skip passes through
        private void BuildBars()
        {
            var root = new GameObject("Opening bars", typeof(RectTransform), typeof(Canvas));
            root.transform.SetParent(transform, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 90;
            topBar = Panel(root.transform, "Top").rectTransform;
            bottomBar = Panel(root.transform, "Bottom").rectTransform;
            cover = Panel(root.transform, "Cover");
            cover.color = Color.clear;
            SetBars(1f);
        }

        private static Image Panel(Transform parent, string name)
        {
            var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = Color.black;
            image.raycastTarget = false;
            var area = image.rectTransform;
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = area.offsetMax = Vector2.zero;
            return image;
        }

        private void SetBars(float shown)
        {
            if (topBar == null || bottomBar == null) return;
            topBar.anchorMin = new Vector2(0f, 1f - BarHeight * shown);
            bottomBar.anchorMax = new Vector2(1f, BarHeight * shown);
        }

        private static float Smooth(float from, float to, float value) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));
    }
}
