using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // events-trial pack Ground: builds its prefabs and returns their pool entries. Owned by one agent.
    // List 3~10 (pads: thrown or lifted), 74~82 (slips, stuck feet, carried) and 97~99 (pickups). Models are primitive
    // shapes (MonkeyInstaller style) plus the team's Gas.fbx for the gas cans. No colliders: the runtime scripts test the
    // rider's capsule themselves. Every gameplay number lives on the component as a test value.
    public static class EventPackGround
    {
        private const string GasModelPath = "Assets/_Game/Art/Modeling/Objects/Gas.fbx";
        private const float GasHeight = 0.9f;
        private static GameObject gasModel;
        private static float gasScale = 1f;
        private static Vector3 gasOffset;

        private static readonly (string type, string label, string archetype, string candidate, bool beneficial, Action<GameObject, EventPackContext> build)[] Types =
        {
            ("swallowhole",   "빨려드는 맨홀",       "pad",    "manhole", true,  SwallowHole),
            ("mattress",      "트램펄린 매트리스",   "pad",    "melon",   true,  Mattress),
            ("floorfan",      "환풍기",              "pad",    "theft",   true,  FloorFan),
            ("gasbundle",     "가스통 묶음",         "pad",    "hydrant", true,  GasBundleProp),
            ("steamvent",     "하수구 증기",         "pad",    "manhole", true,  Steam),
            ("balloonarch",   "개업 풍선 아치",      "pad",    "chicken", true,  Arch),
            ("acwind",        "실외기 열풍",         "pad",    "melon",   false, AcUnit),
            ("seesaw",        "공사장 시소 판자",    "pad",    "tire",    true,  Seesaw),
            ("banana",        "바나나 껍질",         "slip",   "duck",    false, Banana),
            ("oilslick",      "기름 유출",           "slip",   "tire",    false, Oil),
            ("carwashfoam",   "세차장 거품",         "slip",   "duck",    false, Foam),
            ("marbles",       "구슬 쏟아짐",         "slip",   "chicken", false, Marbles),
            ("gum",           "바닥 껌",             "slip",   "duck",    false, Gum),
            ("wetcement",     "젖은 시멘트",         "slip",   "tire",    false, Cement),
            ("dogleash",      "강아지 산책줄",       "slip",   "duck",    false, Leash),
            ("balloonvendor", "풍선 다발 상인",      "slip",   "melon",   true,  BalloonSeller),
            ("conveyor",      "택배 컨베이어",       "slip",   "tire",    true,  Conveyor),
            ("skateboard",    "떨어진 스케이트보드", "pickup", "chicken", true,  Skateboard),
            ("vendingcans",   "고장 난 음료 자판기", "pickup", "hydrant", true,  Vending),
            ("icecreamcart",  "아이스크림 노점",     "pickup", "hydrant", true,  IceCream),
        };

        public static IEnumerable<VarietyEventPool.Entry> Build(EventPackContext ctx)
        {
            LoadGas(ctx);
            var made = new List<VarietyEventPool.Entry>();
            foreach (var t in Types)
            {
                var root = EventArt.Root(t.type);
                GameObject prefab;
                try { t.build(root, ctx); }
                catch (Exception e)
                {
                    UnityEngine.Object.DestroyImmediate(root);
                    ctx.Report.AppendLine($"Ground {t.type}: FAILED {e.GetType().Name}: {e.Message}");
                    Debug.LogException(e);
                    continue;
                }
                prefab = EventArt.Save(root, t.type);
                made.Add(EventArt.Entry(t.type, t.label, t.archetype, prefab, t.candidate, beneficial: t.beneficial));
            }
            return made;
        }

        // ---- shared shapes -------------------------------------------------------------------------------------

        private static Material M(string name, Color color) => EventArt.Mat("Ground_" + name, color);
        private static Material Black => M("Black", new Color(0.05f, 0.05f, 0.06f));
        private static Material Gray => M("Gray", new Color(0.58f, 0.58f, 0.6f));
        private static Material DarkGray => M("DarkGray", new Color(0.26f, 0.26f, 0.29f));
        private static Material White => M("White", new Color(0.95f, 0.95f, 0.95f));
        private static Material Blue => M("Blue", new Color(0.2f, 0.45f, 0.92f));
        private static Material LightBlue => M("LightBlue", new Color(0.62f, 0.82f, 1f));
        private static Material Yellow => M("Yellow", new Color(1f, 0.84f, 0.12f));
        private static Material Orange => M("Orange", new Color(1f, 0.48f, 0.08f));
        private static Material Red => M("Red", new Color(0.9f, 0.14f, 0.14f));
        private static Material Pink => M("Pink", new Color(1f, 0.45f, 0.7f));
        private static Material Purple => M("Purple", new Color(0.56f, 0.2f, 0.86f));
        private static Material Green => M("Green", new Color(0.24f, 0.74f, 0.3f));
        private static Material Teal => M("Teal", new Color(0.2f, 0.76f, 0.76f));
        private static Material Wood => M("Wood", new Color(0.72f, 0.5f, 0.27f));
        private static Material Brown => M("Brown", new Color(0.42f, 0.25f, 0.11f));
        private static Material Skin => M("Skin", new Color(0.96f, 0.76f, 0.6f));
        private static Material Cardboard => M("Cardboard", new Color(0.78f, 0.58f, 0.32f));

        private static GameObject Part(Transform parent, string name, Vector3 position, Vector3 scale, Material material,
            PrimitiveType shape = PrimitiveType.Cube, Vector3? euler = null)
            => EventArt.Part(parent, name, position, scale, material, shape, euler);

        private static Transform Child(Transform parent, string name, Vector3 position = default, Vector3? euler = null)
            => EventArt.Child(parent, name, position, euler);

        // Cylinder primitives are 2 m tall at scale 1: this takes the real height.
        private static GameObject Disc(Transform parent, string name, Vector3 position, float diameterX, float height, float diameterZ, Material material, Vector3? euler = null)
            => Part(parent, name, position, new Vector3(diameterX, height * 0.5f, diameterZ), material, PrimitiveType.Cylinder, euler);

        private static GameObject Ball(Transform parent, string name, Vector3 position, float size, Material material)
            => Part(parent, name, position, Vector3.one * size, material, PrimitiveType.Sphere);

        private static void Person(Transform parent, Material shirt, Material trousers)
        {
            Disc(parent, "Legs", new Vector3(0f, 0.42f, 0f), 0.34f, 0.84f, 0.26f, trousers);
            Part(parent, "Body", new Vector3(0f, 1.12f, 0f), new Vector3(0.46f, 0.36f, 0.32f), shirt, PrimitiveType.Capsule);
            Ball(parent, "Head", new Vector3(0f, 1.62f, 0f), 0.32f, Skin);
            Ball(parent, "Hair", new Vector3(0f, 1.7f, -0.04f), 0.3f, Brown);
        }

        private static readonly Color[] Bright =
        {
            new Color(0.9f, 0.14f, 0.14f), new Color(0.2f, 0.45f, 0.92f), new Color(0.24f, 0.74f, 0.3f),
            new Color(1f, 0.84f, 0.12f), new Color(0.56f, 0.2f, 0.86f), new Color(1f, 0.48f, 0.08f), new Color(1f, 0.45f, 0.7f),
        };
        private static readonly string[] BrightNames = { "Red", "Blue", "Green", "Yellow", "Purple", "Orange", "Pink" };
        private static Material BrightMat(int i) => M(BrightNames[i % Bright.Length], Bright[i % Bright.Length]);

        // ---- team gas can model ---------------------------------------------------------------------------------

        private static void LoadGas(EventPackContext ctx)
        {
            gasModel = AssetDatabase.LoadAssetAtPath<GameObject>(GasModelPath);
            if (gasModel == null) { ctx.Report.AppendLine("Ground: Gas.fbx missing, gas cans use plain cylinders"); return; }
            var probe = UnityEngine.Object.Instantiate(gasModel);
            try
            {
                probe.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                probe.transform.localScale = Vector3.one;
                var renderers = probe.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0) { gasModel = null; return; }
                var bounds = renderers[0].bounds;
                foreach (var r in renderers.Skip(1)) bounds.Encapsulate(r.bounds);
                gasScale = bounds.size.y > 0.01f ? GasHeight / bounds.size.y : 1f;
                gasOffset = new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z) * gasScale;
                ctx.Report.AppendLine($"Ground: Gas.fbx size {bounds.size.x:0.##}x{bounds.size.y:0.##}x{bounds.size.z:0.##} m, scaled x{gasScale:0.##} to {GasHeight} m tall");
            }
            finally { UnityEngine.Object.DestroyImmediate(probe); }
        }

        private static void GasCan(Transform parent, string name, Vector3 at, float yaw)
        {
            var holder = Child(parent, name, at, new Vector3(0f, yaw, 0f));
            if (gasModel == null)
            {
                Disc(holder, "Can", new Vector3(0f, GasHeight * 0.5f, 0f), 0.4f, GasHeight, 0.4f, Red);
                return;
            }
            var model = (GameObject)PrefabUtility.InstantiatePrefab(gasModel, holder);
            model.name = "Model";
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one * gasScale;
            model.transform.localPosition = gasOffset;
        }

        // Cans in a ring plus a blast ball per can (hidden until it goes off).
        private static GasBundle GasGroup(GameObject host, Vector3[] spots)
        {
            var cans = Child(host.transform, "Cans");
            var blasts = Child(host.transform, "Blasts");
            for (int i = 0; i < spots.Length; i++)
            {
                GasCan(cans, $"Can_{i}", spots[i], i * 67f);
                var ball = Child(blasts, $"Blast_{i}", spots[i] + Vector3.up * 0.5f);
                Ball(ball, "Fire", Vector3.zero, 1f, Orange);
                Ball(ball, "Core", Vector3.zero, 0.62f, Yellow);
                ball.gameObject.SetActive(false);
            }
            var bundle = host.AddComponent<GasBundle>();
            EventArt.Set(bundle, ("cans", cans), ("blasts", blasts));
            return bundle;
        }

        // ---- 1. pads (list 3~10) ---------------------------------------------------------------------------------

        private static void SwallowHole(GameObject root, EventPackContext ctx)
        {
            var t = root.transform;
            Disc(t, "Rim", new Vector3(0f, 0.015f, 0f), 1.9f, 0.03f, 1.9f, Purple);
            Disc(t, "Hole", new Vector3(0f, 0.032f, 0f), 1.5f, 0.01f, 1.5f, Black);
            var swirl = Child(t, "Swirl", new Vector3(0f, 0.04f, 0f));
            for (int i = 0; i < 3; i++)
            {
                var arm = Child(swirl, $"Arm_{i}", Vector3.zero, new Vector3(0f, i * 120f, 0f));
                Part(arm, "Stroke", new Vector3(0.3f, 0f, 0.05f), new Vector3(0.5f, 0.012f, 0.08f), Purple, PrimitiveType.Cube, new Vector3(0f, -25f, 0f));
                Part(arm, "Curl", new Vector3(0.58f, 0f, 0.2f), new Vector3(0.24f, 0.012f, 0.07f), Purple, PrimitiveType.Cube, new Vector3(0f, -70f, 0f));
            }
            // The paired lid: moved onto another manhole spot when the day starts.
            var exit = Child(t, "ExitLid");
            Disc(exit, "Rim", new Vector3(0f, 0.015f, 0f), 1.9f, 0.03f, 1.9f, Purple);
            Disc(exit, "Lid", new Vector3(0f, 0.035f, 0f), 1.5f, 0.03f, 1.5f, Gray);
            Part(exit, "Mark", new Vector3(0f, 0.055f, 0f), new Vector3(0.9f, 0.01f, 0.12f), Purple);
            var geyser = Child(t, "Geyser");
            Disc(geyser, "Column", new Vector3(0f, 2f, 0f), 0.9f, 4f, 0.9f, LightBlue);
            Ball(geyser, "Spray", new Vector3(0f, 4.1f, 0f), 1.5f, White);
            geyser.gameObject.SetActive(false);
            var c = root.AddComponent<SwallowManhole>();
            EventArt.Set(c, ("candidates", ctx.Candidates), ("swirl", swirl), ("exitLid", exit), ("geyser", geyser));
        }

        private static void Mattress(GameObject root, EventPackContext ctx)
        {
            var mattress = Child(root.transform, "Mattress");
            Part(mattress, "Pad", new Vector3(0f, 0.15f, 0f), new Vector3(1.4f, 0.3f, 2.0f), White);
            for (int i = -1; i <= 1; i++) Part(mattress, $"Stripe_{i + 1}", new Vector3(0f, 0.305f, i * 0.6f), new Vector3(1.38f, 0.012f, 0.12f), Blue);
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2) Ball(mattress, "Button", new Vector3(x * 0.35f, 0.3f, z * 0.3f), 0.06f, Blue);
            Part(mattress, "Pillow", new Vector3(0f, 0.37f, 0.72f), new Vector3(1.0f, 0.14f, 0.36f), LightBlue);
            var c = root.AddComponent<BounceMattress>();
            EventArt.Set(c, ("mattress", mattress));
        }

        private static void FloorFan(GameObject root, EventPackContext ctx)
        {
            var t = root.transform;
            Part(t, "Grate", new Vector3(0f, 0.08f, 0f), new Vector3(1.6f, 0.16f, 1.6f), DarkGray);
            Disc(t, "Ring", new Vector3(0f, 0.165f, 0f), 1.4f, 0.01f, 1.4f, Gray);
            for (int i = 0; i < 4; i++)
                Part(t, $"Hazard_{i}", Quaternion.Euler(0f, i * 90f, 0f) * new Vector3(0f, 0.165f, 0.76f), new Vector3(1.5f, 0.012f, 0.08f), Yellow, PrimitiveType.Cube, new Vector3(0f, i * 90f, 0f));
            var blades = Child(t, "Blades", new Vector3(0f, 0.19f, 0f));
            Disc(blades, "Hub", Vector3.zero, 0.24f, 0.05f, 0.24f, Yellow);
            for (int i = 0; i < 4; i++)
            {
                var blade = Child(blades, $"Blade_{i}", Vector3.zero, new Vector3(0f, i * 90f, 0f));
                Part(blade, "Vane", new Vector3(0.34f, 0f, 0f), new Vector3(0.56f, 0.025f, 0.2f), Gray, PrimitiveType.Cube, new Vector3(18f, 0f, 0f));
            }
            var streamers = Child(t, "Streamers", new Vector3(0f, 0.18f, 0f));
            for (int i = 0; i < 4; i++)
            {
                var s = Child(streamers, $"Streamer_{i}", Quaternion.Euler(0f, 45f + i * 90f, 0f) * new Vector3(0f, 0f, 0.62f));
                Part(s, "Ribbon", new Vector3(0f, 0.6f, 0f), new Vector3(0.06f, 1.2f, 0.02f), BrightMat(i));
            }
            var c = root.AddComponent<VentFan>();
            EventArt.Set(c, ("blades", blades), ("streamers", streamers));
        }

        private static void GasBundleProp(GameObject root, EventPackContext ctx)
        {
            Part(root.transform, "Pallet", new Vector3(0f, 0.05f, 0f), new Vector3(1.4f, 0.1f, 1.15f), Wood);
            Part(root.transform, "Sign", new Vector3(0f, 1.25f, -0.55f), new Vector3(0.5f, 0.32f, 0.03f), Yellow);
            Part(root.transform, "SignMark", new Vector3(0f, 1.25f, -0.53f), new Vector3(0.12f, 0.2f, 0.02f), Red);
            Disc(root.transform, "SignPole", new Vector3(0f, 0.55f, -0.58f), 0.05f, 1.1f, 0.05f, Gray);
            GasGroup(root, new[]
            {
                new Vector3(0f, 0.1f, 0.05f), new Vector3(0.45f, 0.1f, 0.15f), new Vector3(-0.45f, 0.1f, 0.15f),
                new Vector3(0.24f, 0.1f, -0.33f), new Vector3(-0.24f, 0.1f, -0.33f),
            });
        }

        private static void Steam(GameObject root, EventPackContext ctx)
        {
            var t = root.transform;
            Part(t, "Grate", new Vector3(0f, 0.025f, 0f), new Vector3(1.2f, 0.04f, 0.8f), DarkGray);
            for (int i = 0; i < 4; i++) Part(t, $"Slot_{i}", new Vector3(0f, 0.047f, -0.27f + i * 0.18f), new Vector3(1.0f, 0.01f, 0.07f), Black);
            var puffs = Child(t, "Puffs");
            var steam = M("Steam", new Color(0.92f, 0.94f, 0.97f));
            for (int i = 0; i < 5; i++)
            {
                var puff = Ball(puffs, $"Puff_{i}", new Vector3(0f, 0.4f + i * 0.4f, 0f), 0.5f, steam);
                puff.SetActive(false);
            }
            var c = root.AddComponent<SteamVent>();
            EventArt.Set(c, ("puffs", puffs));
        }

        private static void Arch(GameObject root, EventPackContext ctx)
        {
            var t = root.transform;
            const float half = 1.5f;
            int n = 0;
            for (int side = -1; side <= 1; side += 2)
            {
                Disc(t, side < 0 ? "LeftWeight" : "RightWeight", new Vector3(side * half, 0.08f, 0f), 0.5f, 0.16f, 0.5f, DarkGray);
                for (int i = 0; i < 5; i++) Ball(t, $"Pillar_{n}", new Vector3(side * half, 0.36f + i * 0.4f, 0f), 0.46f, BrightMat(n++));
            }
            for (int i = 1; i < 8; i++)
            {
                float a = Mathf.PI * i / 8f;
                Ball(t, $"Top_{i}", new Vector3(-Mathf.Cos(a) * half, 2.05f + Mathf.Sin(a) * 0.65f, 0f), 0.46f, BrightMat(n++));
            }
            var left = Child(t, "LeftAnchor", new Vector3(-half + 0.2f, 1.1f, 0f));
            var right = Child(t, "RightAnchor", new Vector3(half - 0.2f, 1.1f, 0f));
            var bandLeft = Part(t, "BandLeft", new Vector3(-half * 0.5f, 1.1f, 0f), new Vector3(0.16f, 0.16f, half), Pink, PrimitiveType.Cube, new Vector3(0f, 90f, 0f));
            var bandRight = Part(t, "BandRight", new Vector3(half * 0.5f, 1.1f, 0f), new Vector3(0.16f, 0.16f, half), Pink, PrimitiveType.Cube, new Vector3(0f, 90f, 0f));
            var c = root.AddComponent<BalloonArch>();
            EventArt.Set(c, ("leftAnchor", left), ("rightAnchor", right), ("bandLeft", bandLeft.transform), ("bandRight", bandRight.transform));
        }

        private static void AcUnit(GameObject root, EventPackContext ctx)
        {
            // The unit sits a little back from its spot (toward the buildings) and blows across the spot into the road.
            var t = Child(root.transform, "Unit", new Vector3(0f, 0f, -0.7f));
            Part(t, "Case", new Vector3(0f, 0.5f, 0f), new Vector3(0.95f, 0.72f, 0.45f), M("Ivory", new Color(0.9f, 0.9f, 0.84f)));
            Disc(t, "Grille", new Vector3(0f, 0.5f, 0.23f), 0.58f, 0.02f, 0.58f, DarkGray, new Vector3(90f, 0f, 0f));
            for (int side = -1; side <= 1; side += 2) Part(t, "Foot", new Vector3(side * 0.35f, 0.07f, 0f), new Vector3(0.1f, 0.14f, 0.4f), DarkGray);
            Disc(t, "Pipe", new Vector3(0.55f, 0.6f, -0.1f), 0.07f, 0.8f, 0.07f, White, new Vector3(0f, 0f, 30f));
            var fan = Child(t, "Fan", new Vector3(0f, 0.5f, 0.25f));
            Disc(fan, "Hub", Vector3.zero, 0.1f, 0.03f, 0.1f, Black, new Vector3(90f, 0f, 0f));
            for (int i = 0; i < 3; i++)
            {
                var blade = Child(fan, $"Blade_{i}", Vector3.zero, new Vector3(0f, 0f, i * 120f));
                Part(blade, "Vane", new Vector3(0f, 0.13f, 0f), new Vector3(0.09f, 0.24f, 0.02f), Black, PrimitiveType.Cube, new Vector3(0f, 25f, 0f));
            }
            var gusts = Child(root.transform, "Gusts");
            for (int i = 0; i < 6; i++)
            {
                var streak = Part(gusts, $"Heat_{i}", new Vector3(0f, 0.5f, i * 0.5f), new Vector3(0.05f, 0.05f, 0.7f), i % 2 == 0 ? Orange : Red);
                streak.SetActive(false);
            }
            var c = root.AddComponent<HotWindUnit>();
            EventArt.Set(c, ("fan", fan), ("gusts", gusts));
        }

        private static void Seesaw(GameObject root, EventPackContext ctx)
        {
            // The block stands 1 m along from the spot, so the spot itself is on one end of the plank.
            var t = Child(root.transform, "Seesaw", new Vector3(0f, 0f, 1f));
            Part(t, "Block", new Vector3(0f, 0.2f, 0f), new Vector3(0.6f, 0.4f, 0.5f), Yellow);
            Part(t, "BlockStripe", new Vector3(0f, 0.2f, 0f), new Vector3(0.62f, 0.1f, 0.52f), Black);
            var plank = Child(t, "Plank", new Vector3(0f, 0.43f, 0f));
            Part(plank, "Board", Vector3.zero, new Vector3(0.55f, 0.08f, 4.2f), Wood);
            for (int end = -1; end <= 1; end += 2) Part(plank, "EndMark", new Vector3(0f, 0.045f, end * 1.9f), new Vector3(0.56f, 0.012f, 0.3f), Orange);
            for (int end = -1; end <= 1; end += 2)
            {
                Disc(t, "ConeBase", new Vector3(0.75f, 0.02f, end * 2.4f), 0.34f, 0.04f, 0.34f, Orange);
                Disc(t, "Cone", new Vector3(0.75f, 0.25f, end * 2.4f), 0.16f, 0.46f, 0.16f, Orange);
                Disc(t, "ConeBand", new Vector3(0.75f, 0.3f, end * 2.4f), 0.17f, 0.08f, 0.17f, White);
            }
            var c = root.AddComponent<SeesawPlank>();
            EventArt.Set(c, ("plank", plank), ("plankCenter", new Vector3(0f, 0.45f, 1f)));
        }

        // ---- 2. slips, stuck feet, carried (list 74~82) -------------------------------------------------------------

        private static void Banana(GameObject root, EventPackContext ctx)
        {
            var t = root.transform;
            var banana = M("Banana", new Color(1f, 0.88f, 0.28f));
            Part(t, "Crate", new Vector3(0.95f, 0.2f, -0.85f), new Vector3(0.6f, 0.4f, 0.4f), Wood, PrimitiveType.Cube, new Vector3(0f, 20f, 75f));
            var peels = Child(t, "Peels");
            var spots = new[] { new Vector3(-0.6f, 0f, 0.3f), new Vector3(0.2f, 0f, -0.5f), new Vector3(0.55f, 0f, 0.6f), new Vector3(-0.3f, 0f, -0.75f), new Vector3(0.05f, 0f, 0.1f) };
            for (int i = 0; i < spots.Length; i++)
            {
                var peel = Child(peels, $"Peel_{i}", spots[i], new Vector3(0f, i * 73f, 0f));
                Ball(peel, "Middle", new Vector3(0f, 0.05f, 0f), 0.13f, banana);
                for (int k = 0; k < 3; k++)
                {
                    var petal = Child(peel, $"Petal_{k}", Vector3.zero, new Vector3(0f, k * 120f, 0f));
                    Part(petal, "Skin", new Vector3(0.15f, 0.03f, 0f), new Vector3(0.3f, 0.05f, 0.12f), banana, PrimitiveType.Sphere);
                }
                Ball(peel, "Tip", new Vector3(0f, 0.11f, 0f), 0.05f, Brown);
            }
            var c = root.AddComponent<BananaPeels>();
            EventArt.Set(c, ("peels", peels));
        }

        private static void Oil(GameObject root, EventPackContext ctx)
        {
            var t = root.transform;
            var oil = M("Oil", new Color(0.03f, 0.03f, 0.045f));
            Disc(t, "Slick", new Vector3(0f, 0.012f, 0f), 2.4f, 0.012f, 3.2f, oil);
            Disc(t, "BlobA", new Vector3(0.75f, 0.014f, 1.0f), 1.2f, 0.012f, 1.4f, oil);
            Disc(t, "BlobB", new Vector3(-0.7f, 0.014f, -1.1f), 1.0f, 0.012f, 1.2f, oil);
            var sheen = Child(t, "Sheen", new Vector3(0f, 0.022f, 0f));
            Disc(sheen, "SheenA", new Vector3(0.3f, 0f, 0.4f), 0.7f, 0.004f, 0.45f, Purple);
            Disc(sheen, "SheenB", new Vector3(-0.4f, 0f, -0.3f), 0.55f, 0.004f, 0.4f, Teal);
            Disc(sheen, "SheenC", new Vector3(0.1f, 0f, -0.9f), 0.45f, 0.004f, 0.3f, Blue);
            Disc(t, "Drum", new Vector3(1.35f, 0.3f, -1.6f), 0.6f, 0.9f, 0.6f, DarkGray, new Vector3(90f, 35f, 0f));
            for (int g = 0; g < 2; g++)
            {
                // Placed near opposite road edges past each end by OilSlick.Place.
                var group = new GameObject(g == 0 ? "GasA" : "GasB");
                group.transform.SetParent(t, false);
                group.transform.localPosition = new Vector3(g == 0 ? 2f : -2f, 0f, g == 0 ? 6f : -6f);
                GasGroup(group, new[] { new Vector3(-0.25f, 0f, 0f), new Vector3(0.25f, 0f, 0.1f) });
            }
            var c = root.AddComponent<OilSlick>();
            EventArt.Set(c, ("sheen", sheen));
        }

        private static void Foam(GameObject root, EventPackContext ctx)
        {
            var t = root.transform;
            var random = new System.Random(76);
            var bubbles = Child(t, "Bubbles");
            var foam = new[] { White, LightBlue, M("FoamPink", new Color(1f, 0.82f, 0.92f)) };
            for (int i = 0; i < 16; i++)
            {
                float a = (float)random.NextDouble() * Mathf.PI * 2f, r = Mathf.Sqrt((float)random.NextDouble()) * 1.25f;
                float size = 0.4f + (float)random.NextDouble() * 0.55f;
                Part(bubbles, $"Bubble_{i}", new Vector3(Mathf.Cos(a) * r, size * 0.3f, Mathf.Sin(a) * r), new Vector3(size, size * 0.75f, size), foam[i % foam.Length], PrimitiveType.Sphere);
            }
            Disc(t, "Bucket", new Vector3(1.45f, 0.2f, 1.2f), 0.36f, 0.4f, 0.36f, Blue);
            Part(t, "Sponge", new Vector3(1.45f, 0.44f, 1.2f), new Vector3(0.22f, 0.1f, 0.14f), Yellow);
            var c = root.AddComponent<FoamPatch>();
            EventArt.Set(c, ("bubbles", bubbles));
        }

        private static void Marbles(GameObject root, EventPackContext ctx)
        {
            var t = root.transform;
            var random = new System.Random(77);
            Disc(t, "Jar", new Vector3(1.15f, 0.18f, 0.9f), 0.36f, 0.5f, 0.36f, LightBlue, new Vector3(90f, 30f, 0f));
            Disc(t, "Lid", new Vector3(1.0f, 0.18f, 0.65f), 0.38f, 0.06f, 0.38f, Red, new Vector3(90f, 30f, 0f));
            var marbles = Child(t, "Marbles");
            for (int i = 0; i < 28; i++)
            {
                float a = (float)random.NextDouble() * Mathf.PI * 2f, r = Mathf.Sqrt((float)random.NextDouble());
                float size = 0.12f + (float)random.NextDouble() * 0.05f;
                Ball(marbles, $"Marble_{i}", new Vector3(Mathf.Cos(a) * r * 1.15f, size * 0.5f, Mathf.Sin(a) * r * 1.0f), size, BrightMat(i));
            }
            var c = root.AddComponent<MarbleSpill>();
            EventArt.Set(c, ("marbles", marbles));
        }

        private static void Gum(GameObject root, EventPackContext ctx)
        {
            var t = root.transform;
            var gum = M("Gum", new Color(1f, 0.5f, 0.75f));
            var random = new System.Random(78);
            for (int i = 0; i < 7; i++)
            {
                float x = ((float)random.NextDouble() - 0.5f) * 1.7f, z = ((float)random.NextDouble() - 0.5f) * 1.5f;
                float size = 0.18f + (float)random.NextDouble() * 0.14f;
                Part(t, $"Blob_{i}", new Vector3(x, 0.015f, z), new Vector3(size, 0.03f, size * 0.85f), gum, PrimitiveType.Sphere);
            }
            var strand = Part(t, "Strand", new Vector3(0f, 0.3f, 0f), new Vector3(0.07f, 0.07f, 0.5f), gum);
            strand.SetActive(false);
            var c = root.AddComponent<GumPatch>();
            EventArt.Set(c, ("strand", strand.transform));
        }

        private static void Cement(GameObject root, EventPackContext ctx)
        {
            var t = root.transform;
            Part(t, "Slab", new Vector3(0f, 0.02f, 0f), new Vector3(3.0f, 0.04f, 2.6f), M("WetCement", new Color(0.44f, 0.44f, 0.46f)));
            for (int side = -1; side <= 1; side += 2)
            {
                Part(t, "BoardX", new Vector3(side * 1.55f, 0.06f, 0f), new Vector3(0.1f, 0.12f, 2.7f), Wood);
                Part(t, "BoardZ", new Vector3(0f, 0.06f, side * 1.35f), new Vector3(3.2f, 0.12f, 0.1f), Wood);
                Disc(t, "ConeBase", new Vector3(side * 1.8f, 0.02f, side * 1.5f), 0.34f, 0.04f, 0.34f, Orange);
                Disc(t, "Cone", new Vector3(side * 1.8f, 0.25f, side * 1.5f), 0.16f, 0.46f, 0.16f, Orange);
                Disc(t, "ConeBand", new Vector3(side * 1.8f, 0.3f, side * 1.5f), 0.17f, 0.08f, 0.17f, White);
            }
            Part(t, "Trowel", new Vector3(0.9f, 0.06f, 0.7f), new Vector3(0.12f, 0.02f, 0.28f), Gray, PrimitiveType.Cube, new Vector3(0f, 40f, 0f));
            var prints = Child(t, "Footprints");
            for (int i = 0; i < 12; i++)
            {
                var print = Part(prints, $"Print_{i}", Vector3.zero, new Vector3(0.14f, 0.012f, 0.26f), DarkGray);
                print.SetActive(false);
            }
            var c = root.AddComponent<WetCement>();
            EventArt.Set(c, ("footprints", prints));
        }

        private static void Leash(GameObject root, EventPackContext ctx)
        {
            var t = root.transform;
            var owner = Child(t, "Owner", new Vector3(2.4f, 0f, 0f));
            Person(owner, Green, Blue);
            Part(owner, "Arm", new Vector3(0f, 1.0f, 0.22f), new Vector3(0.1f, 0.1f, 0.4f), Green);
            var dog = Child(t, "Dog");
            var fur = M("DogFur", new Color(0.78f, 0.55f, 0.3f));
            Part(dog, "Body", new Vector3(0f, 0.3f, 0f), new Vector3(0.28f, 0.25f, 0.55f), fur);
            Ball(dog, "Head", new Vector3(0f, 0.45f, 0.32f), 0.25f, fur);
            Ball(dog, "Nose", new Vector3(0f, 0.43f, 0.45f), 0.07f, Black);
            for (int side = -1; side <= 1; side += 2)
            {
                Part(dog, "Ear", new Vector3(side * 0.1f, 0.55f, 0.3f), new Vector3(0.07f, 0.14f, 0.05f), Brown);
                Part(dog, "FrontLeg", new Vector3(side * 0.09f, 0.1f, 0.18f), new Vector3(0.07f, 0.2f, 0.07f), Brown);
                Part(dog, "BackLeg", new Vector3(side * 0.09f, 0.1f, -0.18f), new Vector3(0.07f, 0.2f, 0.07f), Brown);
            }
            Part(dog, "Tail", new Vector3(0f, 0.45f, -0.32f), new Vector3(0.05f, 0.05f, 0.22f), fur, PrimitiveType.Cube, new Vector3(-40f, 0f, 0f));
            Part(dog, "Collar", new Vector3(0f, 0.38f, 0.22f), new Vector3(0.24f, 0.06f, 0.06f), Red);
            var leash = Part(t, "Leash", new Vector3(1.2f, 0.65f, 0f), new Vector3(0.03f, 0.03f, 2.4f), Red);
            var c = root.AddComponent<DogLeash>();
            EventArt.Set(c, ("owner", owner), ("dog", dog), ("leash", leash.transform));
        }

        private static void BalloonSeller(GameObject root, EventPackContext ctx)
        {
            var t = root.transform;
            var seller = Child(t, "Seller");
            Person(seller, Orange, DarkGray);
            Disc(seller, "Hat", new Vector3(0f, 1.82f, 0f), 0.36f, 0.12f, 0.36f, Red);
            Part(seller, "Arm", new Vector3(0.28f, 1.25f, 0f), new Vector3(0.1f, 0.42f, 0.1f), Orange, PrimitiveType.Cube, new Vector3(0f, 0f, -20f));
            var bunch = Child(t, "Bunch", new Vector3(0.38f, 1.45f, 0f));
            var stringMat = M("String", new Color(0.92f, 0.92f, 0.92f));
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 2f / 8f;
                var top = new Vector3(Mathf.Cos(a) * 0.38f, 1.0f + (i % 3) * 0.22f, Mathf.Sin(a) * 0.38f);
                var balloon = Child(bunch, $"Balloon_{i}");
                Part(balloon, "Ball", top, new Vector3(0.42f, 0.52f, 0.42f), BrightMat(i), PrimitiveType.Sphere);
                Part(balloon, "String", top * 0.5f, new Vector3(0.015f, 0.015f, top.magnitude), stringMat, PrimitiveType.Cube,
                    Quaternion.LookRotation(top.normalized, Vector3.right).eulerAngles);
            }
            var c = root.AddComponent<BalloonVendor>();
            EventArt.Set(c, ("bunch", bunch));
        }

        private static void Conveyor(GameObject root, EventPackContext ctx)
        {
            var t = root.transform;
            Part(t, "Frame", new Vector3(0f, 0.12f, 0f), new Vector3(1.5f, 0.24f, 5.2f), DarkGray);
            for (int side = -1; side <= 1; side += 2) Part(t, "Rail", new Vector3(side * 0.72f, 0.3f, 0f), new Vector3(0.08f, 0.12f, 5.2f), Yellow);
            Part(t, "Belt", new Vector3(0f, 0.245f, 0f), new Vector3(1.3f, 0.012f, 5.0f), Black);
            var movers = Child(t, "Movers", new Vector3(0f, 0.255f, 0f));
            for (int i = 0; i < 12; i++) Part(movers, $"Slat_{i}", new Vector3(0f, 0f, -2.5f + i * 0.42f), new Vector3(1.25f, 0.012f, 0.07f), Gray);
            for (int i = 0; i < 3; i++)
            {
                var parcel = Child(movers, $"Parcel_{i}", new Vector3((i - 1) * 0.25f, 0f, -2f + i * 1.7f), new Vector3(0f, i * 17f, 0f));
                Part(parcel, "Box", new Vector3(0f, 0.16f, 0f), new Vector3(0.42f, 0.32f, 0.4f), Cardboard);
                Part(parcel, "Tape", new Vector3(0f, 0.325f, 0f), new Vector3(0.1f, 0.01f, 0.41f), Wood);
            }
            // A green lamp marks the end the belt runs toward.
            Disc(t, "LampPole", new Vector3(0.9f, 0.6f, 2.55f), 0.06f, 1.2f, 0.06f, Gray);
            Ball(t, "Lamp", new Vector3(0.9f, 1.25f, 2.55f), 0.2f, Green);
            Part(t, "Arrow", new Vector3(0.9f, 1.0f, 2.35f), new Vector3(0.06f, 0.06f, 0.35f), Green);
            var c = root.AddComponent<ParcelConveyor>();
            EventArt.Set(c, ("movers", movers));
        }

        // ---- 3. pickups (list 97~99) ----------------------------------------------------------------------------

        private static void Skateboard(GameObject root, EventPackContext ctx)
        {
            var board = Child(root.transform, "Board", Vector3.zero, new Vector3(0f, 30f, 0f));
            Part(board, "Deck", new Vector3(0f, 0.1f, 0f), new Vector3(0.24f, 0.03f, 0.82f), Red);
            Part(board, "Stripe", new Vector3(0f, 0.117f, 0f), new Vector3(0.08f, 0.005f, 0.7f), Yellow);
            for (int end = -1; end <= 1; end += 2)
            {
                Part(board, "Truck", new Vector3(0f, 0.07f, end * 0.28f), new Vector3(0.2f, 0.03f, 0.05f), Gray);
                for (int side = -1; side <= 1; side += 2)
                    Disc(board, "Wheel", new Vector3(side * 0.1f, 0.04f, end * 0.28f), 0.07f, 0.05f, 0.07f, White, new Vector3(0f, 0f, 90f));
            }
            var c = root.AddComponent<SkateboardPickup>();
            EventArt.Set(c, ("board", board));
        }

        private static void Vending(GameObject root, EventPackContext ctx)
        {
            var t = root.transform;
            var machine = Child(t, "Machine");
            Part(machine, "Body", new Vector3(0f, 0.95f, 0f), new Vector3(0.9f, 1.9f, 0.75f), Red);
            Part(machine, "Glass", new Vector3(0f, 1.2f, 0.38f), new Vector3(0.62f, 0.85f, 0.02f), LightBlue);
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 3; col++)
                    Disc(machine, "Drink", new Vector3(-0.18f + col * 0.18f, 0.92f + row * 0.27f, 0.33f), 0.1f, 0.18f, 0.1f, BrightMat(row * 3 + col));
            Part(machine, "Slot", new Vector3(0f, 0.45f, 0.38f), new Vector3(0.5f, 0.15f, 0.03f), Black);
            Part(machine, "Sign", new Vector3(0f, 1.76f, 0.38f), new Vector3(0.78f, 0.18f, 0.02f), White);
            Part(machine, "Buttons", new Vector3(0.36f, 1.2f, 0.385f), new Vector3(0.08f, 0.5f, 0.02f), Yellow);
            var cans = Child(t, "Cans");
            for (int i = 0; i < 6; i++)
            {
                var can = Disc(cans, $"Can_{i}", new Vector3(0f, 0.45f, 0.45f), 0.11f, 0.18f, 0.11f, BrightMat(i));
                can.SetActive(false);
            }
            var c = root.AddComponent<VendingCans>();
            EventArt.Set(c, ("machine", machine), ("cans", cans));
        }

        private static void IceCream(GameObject root, EventPackContext ctx)
        {
            var t = root.transform;
            var mint = M("Mint", new Color(0.6f, 1f, 0.8f));
            var waffle = M("Waffle", new Color(0.86f, 0.62f, 0.32f));
            Part(t, "Cart", new Vector3(0f, 0.6f, 0f), new Vector3(1.4f, 0.75f, 0.7f), White);
            Part(t, "CartStripe", new Vector3(0f, 0.75f, 0.355f), new Vector3(1.38f, 0.14f, 0.01f), Pink);
            for (int side = -1; side <= 1; side += 2)
                Disc(t, "Wheel", new Vector3(side * 0.5f, 0.18f, 0.32f), 0.36f, 0.06f, 0.36f, DarkGray, new Vector3(90f, 0f, 0f));
            Disc(t, "Pole", new Vector3(0f, 1.4f, -0.15f), 0.05f, 1.6f, 0.05f, White);
            Disc(t, "Canopy", new Vector3(0f, 2.2f, -0.15f), 1.8f, 0.08f, 1.8f, Pink);
            Disc(t, "CanopyTop", new Vector3(0f, 2.26f, -0.15f), 1.1f, 0.06f, 1.1f, White);
            for (int i = 0; i < 3; i++)
            {
                Disc(t, "Tub", new Vector3(-0.4f + i * 0.4f, 1.0f, 0f), 0.28f, 0.06f, 0.28f, i == 1 ? Pink : mint);
            }
            var cone = Child(t, "Cone", new Vector3(0.5f, 1.15f, 0.15f));
            Disc(cone, "Waffle", Vector3.zero, 0.14f, 0.26f, 0.14f, waffle);
            Ball(cone, "Scoop", new Vector3(0f, 0.18f, 0f), 0.2f, mint);
            Ball(cone, "Scoop2", new Vector3(0f, 0.33f, 0f), 0.18f, Pink);
            var sprinkles = Child(t, "Sprinkles");
            for (int i = 0; i < 8; i++) Part(sprinkles, $"Sprinkle_{i}", Vector3.zero, new Vector3(0.05f, 0.05f, 0.14f), BrightMat(i));
            sprinkles.gameObject.SetActive(false);
            var c = root.AddComponent<IceCreamStall>();
            EventArt.Set(c, ("cone", cone), ("sprinkles", sprinkles));
        }
    }
}
