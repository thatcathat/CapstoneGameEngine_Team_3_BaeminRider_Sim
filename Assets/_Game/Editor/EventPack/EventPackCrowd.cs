using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // events-trial pack Crowd: blocking crowds (41-48), public bikes (85), food snatchers (64, 66-69) and street duels
    // (71-73). Builds every prefab from primitives (MonkeyInstaller style) plus the team truck model, and returns their
    // pool entries. A type that fails to build is reported and skipped; the rest still install.
    public static class EventPackCrowd
    {
        private const string TruckModelPath = "Assets/_Game/Art/Modeling/Objects/Car_Truck.fbx";

        public static IEnumerable<VarietyEventPool.Entry> Build(EventPackContext ctx)
        {
            var builders = new (string type, Func<VarietyEventPool.Entry> build)[]
            {
                ("kindergarten", Kindergarten), ("sheep_flock", Sheep), ("food_queue", FoodQueue), ("busking", Busking),
                ("road_barrier", Barrier), ("parade", Parade), ("bus_rush", BusRush), ("selfie", Selfie), ("bike_line", Bikes),
                ("dog_thief", DogThief), ("gull_thief", GullThief), ("raccoon_thief", RaccoonThief), ("pickpocket", Pickpocket),
                ("drone_thief", DroneThief), ("taekwondo", Taekwondo), ("umbrella_granny", UmbrellaGranny), ("arm_wrestle", ArmWrestle),
            };
            var made = new List<VarietyEventPool.Entry>();
            foreach (var (type, build) in builders)
            {
                try { made.Add(build()); }
                catch (Exception e) { ctx.Report.AppendLine($"Crowd {type}: FAILED {e.GetType().Name}: {e.Message}"); Debug.LogException(e); }
            }
            return made;
        }

        // ---------- 41-48 blocking crowds ----------

        private static VarietyEventPool.Entry Kindergarten()
        {
            const string type = "kindergarten";
            var root = EventArt.Root(type);
            var walkers = new List<CrowdFigure>();
            var teacher = Person(root.transform, "Teacher", Vector3.zero, 0f, 1.7f, Coat(2), Pants(1));
            Flag(teacher, Mat("FlagRed", new Color(0.9f, 0.2f, 0.2f)));
            walkers.Add(teacher);
            var hat = Mat("KinderHat", new Color(1f, 0.85f, 0.1f));
            for (int i = 0; i < 8; i++)
            {
                // Lower than the rider's jump (about 0.92 m with the scene's jump speed), so the line can be hopped.
                var kid = Person(root.transform, "Kid_" + i, Vector3.zero, 0f, 0.85f, Pastel(i), Pants(0), hat);
                EventArt.Set(kid, ("punchReach", PunchReach(kid, new Vector3(0.5f, 1.8f, 0.5f))));
                walkers.Add(kid);
            }
            var hazard = root.AddComponent<CrowdCrossingLine>();
            SetArray(hazard, "walkers", walkers.ToArray());
            return EventArt.Entry(type, "유치원 소풍 행렬", "crowd", EventArt.Save(root, type), "duck");
        }

        private static VarietyEventPool.Entry Sheep()
        {
            const string type = "sheep_flock";
            var root = EventArt.Root(type);
            var truck = TruckModel(root.transform, out var length);
            var exit = EventArt.Child(truck, "Exit", new Vector3(0f, 0f, -length * 0.5f - 0.4f));
            var wool = Mat("Wool", new Color(0.96f, 0.95f, 0.9f));
            var black = Mat("SheepFace", new Color(0.12f, 0.11f, 0.12f));
            var sheep = new List<CrowdFigure>();
            for (int i = 0; i < 14; i++)
            {
                var figure = FigureRoot(root.transform, "Sheep_" + i, Vector3.zero, 0f, out var model);
                EventArt.Part(model, "Body", new Vector3(0f, 0.7f, 0f), new Vector3(0.8f, 0.6f, 1.05f), wool);
                EventArt.Part(model, "Fluff", new Vector3(0f, 0.98f, -0.1f), new Vector3(0.7f, 0.35f, 0.8f), wool, PrimitiveType.Sphere);
                EventArt.Part(model, "Head", new Vector3(0f, 0.88f, 0.62f), new Vector3(0.3f, 0.34f, 0.38f), black);
                EventArt.Part(model, "EarL", new Vector3(-0.2f, 0.98f, 0.58f), new Vector3(0.18f, 0.06f, 0.1f), black);
                EventArt.Part(model, "EarR", new Vector3(0.2f, 0.98f, 0.58f), new Vector3(0.18f, 0.06f, 0.1f), black);
                for (int leg = 0; leg < 4; leg++)
                    EventArt.Part(model, "Leg", new Vector3(leg % 2 == 0 ? -0.24f : 0.24f, 0.22f, leg < 2 ? 0.32f : -0.32f), new Vector3(0.12f, 0.45f, 0.12f), black);
                Box(figure, new Vector3(0f, 0.65f, 0.1f), new Vector3(0.8f, 0.9f, 1.3f));
                EventArt.Set(figure, ("model", model), ("centerHeight", 0.7f), ("contactRadius", 0.55f), ("punchSpeed", 12f), ("punchLift", 7f),
                    ("downSeconds", 0.9f), ("spin", 12f), ("punchReach", PunchReach(figure, new Vector3(0.8f, 1.8f, 1.2f))));
                sheep.Add(figure);
            }
            var hazard = root.AddComponent<CrowdSpill>();
            SetEnum(hazard, "mode", (int)CrowdSpill.Mode.Mill);
            EventArt.Set(hazard, ("vehicle", truck), ("exit", exit), ("vehicleInset", 1.45f), ("triggerReach", 20f), ("moveSpeed", 1.3f),
                ("exitLift", 1.1f), ("activeSeconds", 14f), ("tellSound", "truck_warning"));
            SetArray(hazard, "figures", sheep.ToArray());
            return EventArt.Entry(type, "탈출한 양떼", "crowd", EventArt.Save(root, type), "tire");
        }

        private static VarietyEventPool.Entry FoodQueue()
        {
            const string type = "food_queue";
            var root = EventArt.Root(type);
            var shop = EventArt.Child(root.transform, "Shop");
            var awningRed = Mat("AwningRed", new Color(0.85f, 0.18f, 0.18f));
            var awningWhite = Mat("AwningWhite", new Color(0.97f, 0.95f, 0.9f));
            for (int i = 0; i < 6; i++)
                EventArt.Part(shop, "Awning", new Vector3(-1.25f + i * 0.5f, 2.5f, 0.45f), new Vector3(0.5f, 0.08f, 1f), i % 2 == 0 ? awningRed : awningWhite, PrimitiveType.Cube, new Vector3(-15f, 0f, 0f));
            EventArt.Part(shop, "Sign", new Vector3(0f, 2.95f, 0.05f), new Vector3(2f, 0.5f, 0.1f), Mat("SignYellow", new Color(1f, 0.8f, 0.15f)));
            var people = new List<CrowdFigure>();
            var marks = new List<GameObject>();
            var angry = Mat("Angry", new Color(0.95f, 0.1f, 0.05f));
            for (int i = 0; i < 12; i++)
            {
                var person = Person(root.transform, "Queue_" + i, Vector3.zero, 0f, 1.6f + (i % 3) * 0.08f, Coat(i * 3 + 1), Pants(i));
                var mark = EventArt.Part(person.transform.Find("Model"), "Angry", new Vector3(0f, 2.05f, 0f), new Vector3(0.45f, 0.12f, 0.45f), angry, PrimitiveType.Sphere);
                mark.SetActive(false);
                EventArt.Set(person, ("punchSpeed", 10f), ("punchLift", 6f));
                people.Add(person);
                marks.Add(mark);
            }
            var hazard = root.AddComponent<CrowdQueue>();
            SetArray(hazard, "people", people.ToArray());
            SetArray(hazard, "angryMarks", marks.ToArray());
            EventArt.Set(hazard, ("shop", shop));
            return EventArt.Entry(type, "맛집 줄", "crowd", EventArt.Save(root, type), "duck");
        }

        private static VarietyEventPool.Entry Busking()
        {
            const string type = "busking";
            var root = EventArt.Root(type);
            var busker = Person(root.transform, "Busker", Vector3.zero, 0f, 1.75f, Coat(9), Pants(1), Mat("Beanie", new Color(0.2f, 0.2f, 0.25f)));
            var model = busker.transform.Find("Model");
            var wood = Mat("Guitar", new Color(0.62f, 0.36f, 0.16f));
            EventArt.Part(model, "GuitarBody", new Vector3(0.05f, 0.95f, 0.22f), new Vector3(0.45f, 0.5f, 0.12f), wood, PrimitiveType.Sphere);
            EventArt.Part(model, "GuitarNeck", new Vector3(-0.3f, 1.2f, 0.22f), new Vector3(0.07f, 0.65f, 0.05f), wood, PrimitiveType.Cube, new Vector3(0f, 0f, 55f));
            EventArt.Part(model, "Case", new Vector3(0.1f, 0.06f, 0.8f), new Vector3(0.9f, 0.12f, 0.35f), Mat("GuitarCase", new Color(0.1f, 0.1f, 0.1f)));
            var audience = new List<CrowdFigure>();
            for (int i = 0; i < 10; i++) audience.Add(Person(root.transform, "Listener_" + i, Vector3.zero, 0f, 1.55f + (i % 4) * 0.07f, Coat(i * 2), Pants(i + 1)));
            var hazard = root.AddComponent<CrowdCircle>();
            EventArt.Set(hazard, ("busker", busker));
            SetArray(hazard, "audience", audience.ToArray());
            return EventArt.Entry(type, "버스킹 관중", "crowd", EventArt.Save(root, type), "celebrity", 1, 0.8f);
        }

        private static VarietyEventPool.Entry Barrier()
        {
            const string type = "road_barrier";
            var root = EventArt.Root(type);
            var orange = Mat("BarrierOrange", new Color(1f, 0.45f, 0.05f));
            var white = Mat("BarrierWhite", new Color(0.97f, 0.97f, 0.97f));
            var sections = new List<CrowdFigure>();
            for (int s = 0; s < 3; s++)
            {
                var section = FigureRoot(root.transform, "Section_" + s, Vector3.zero, 0f, out var model);
                // 0.75 m: low enough to hop at the top of a jump (about 0.92 m with the scene's jump speed).
                EventArt.Part(model, "PostL", new Vector3(-1.35f, 0.375f, 0f), new Vector3(0.16f, 0.75f, 0.16f), orange);
                EventArt.Part(model, "PostR", new Vector3(1.35f, 0.375f, 0f), new Vector3(0.16f, 0.75f, 0.16f), orange);
                EventArt.Part(model, "FootL", new Vector3(-1.35f, 0.05f, 0f), new Vector3(0.5f, 0.1f, 0.5f), orange);
                EventArt.Part(model, "FootR", new Vector3(1.35f, 0.05f, 0f), new Vector3(0.5f, 0.1f, 0.5f), orange);
                for (int i = 0; i < 6; i++)
                {
                    EventArt.Part(model, "BarTop", new Vector3(-1.25f + i * 0.5f, 0.63f, 0f), new Vector3(0.5f, 0.2f, 0.1f), i % 2 == 0 ? orange : white);
                    EventArt.Part(model, "BarLow", new Vector3(-1.25f + i * 0.5f, 0.33f, 0f), new Vector3(0.5f, 0.14f, 0.1f), i % 2 == 0 ? white : orange);
                }
                EventArt.Part(model, "Lamp", new Vector3(0f, 0.8f, 0f), new Vector3(0.16f, 0.16f, 0.16f), Mat("BarrierLamp", new Color(1f, 0.85f, 0.2f)), PrimitiveType.Sphere);
                Box(section, new Vector3(0f, 0.375f, 0f), new Vector3(3f, 0.75f, 0.35f));
                EventArt.Set(section, ("model", model), ("centerHeight", 0.4f), ("contactRadius", 0.8f), ("punchSpeed", 11f), ("punchLift", 6f),
                    ("vanishAfterKnock", true), ("downSeconds", 1.5f), ("spin", 7f), ("punchReach", PunchReach(section, new Vector3(3f, 1.8f, 0.45f))));
                sections.Add(section);
            }
            var worker = Person(root.transform, "Worker", Vector3.zero, 0f, 1.75f, orange, Pants(1), Mat("HardHat", new Color(1f, 0.88f, 0.1f)));
            Flag(worker, Mat("FlagRed", new Color(0.9f, 0.2f, 0.2f)));
            var hazard = root.AddComponent<CrowdBarrier>();
            SetArray(hazard, "sections", sections.ToArray());
            EventArt.Set(hazard, ("worker", worker), ("builtWidth", 3f));
            return EventArt.Entry(type, "공사 차단봉", "crowd", EventArt.Save(root, type), "tire");
        }

        private static VarietyEventPool.Entry Parade()
        {
            const string type = "parade";
            var root = EventArt.Root(type);
            var lead = FigureRoot(root.transform, "Float", Vector3.zero, 0f, out var model);
            var pink = Mat("FloatPink", new Color(0.98f, 0.45f, 0.7f));
            var gold = Mat("FloatGold", new Color(1f, 0.78f, 0.2f));
            EventArt.Part(model, "Deck", new Vector3(0f, 0.55f, 0f), new Vector3(4f, 1.1f, 3.6f), pink);
            EventArt.Part(model, "Skirt", new Vector3(0f, 0.15f, 0f), new Vector3(4.1f, 0.3f, 3.7f), gold);
            EventArt.Part(model, "ArchL", new Vector3(-1.7f, 2.1f, -1.2f), new Vector3(0.25f, 2f, 0.25f), gold);
            EventArt.Part(model, "ArchR", new Vector3(1.7f, 2.1f, -1.2f), new Vector3(0.25f, 2f, 0.25f), gold);
            EventArt.Part(model, "ArchTop", new Vector3(0f, 3.1f, -1.2f), new Vector3(3.7f, 0.3f, 0.3f), gold);
            EventArt.Part(model, "Star", new Vector3(0f, 1.8f, 0.5f), new Vector3(1.2f, 1.2f, 0.3f), gold, PrimitiveType.Sphere);
            for (int i = 0; i < 7; i++)
                EventArt.Part(model, "Balloon", new Vector3(-1.5f + i * 0.5f, 3.5f + (i % 2) * 0.3f, -1.2f), Vector3.one * 0.45f, Coat(i), PrimitiveType.Sphere);
            Box(lead, new Vector3(0f, 0.55f, 0f), new Vector3(4f, 1.1f, 3.6f));
            EventArt.Set(lead, ("model", model), ("centerHeight", 0.55f), ("contactRadius", 1f), ("knockOnPunch", false));
            var dancers = new List<CrowdFigure>();
            var slots = new List<Vector2>();
            var pompom = Mat("Pompom", new Color(1f, 0.95f, 0.3f));
            for (int i = 0; i < 6; i++)
            {
                var dancer = Person(root.transform, "Dancer_" + i, Vector3.zero, 0f, 1.65f, Coat(i + 5), Mat("Tights", new Color(0.95f, 0.95f, 0.95f)));
                var dancerModel = dancer.transform.Find("Model");
                EventArt.Part(dancerModel, "PomL", new Vector3(-0.32f, 0.72f, 0.05f), Vector3.one * 0.25f, pompom, PrimitiveType.Sphere);
                EventArt.Part(dancerModel, "PomR", new Vector3(0.32f, 0.72f, 0.05f), Vector3.one * 0.25f, pompom, PrimitiveType.Sphere);
                EventArt.Set(dancer, ("punchSpeed", 10f), ("punchLift", 6f));
                dancers.Add(dancer);
                slots.Add(new Vector2(i % 2 == 0 ? -0.9f : 0.9f, 0.5f + (i / 2) * 2f));
            }
            var hazard = root.AddComponent<CrowdMarch>();
            EventArt.Set(hazard, ("lead", lead), ("leadBuiltWidth", 4f), ("speed", 3f), ("startAhead", 20f), ("minimumStartAhead", 10f),
                ("leadWidthShare", 0.75f), ("hitSpeed", 8f), ("hitLift", 5f), ("startSound", "crowd_cheer"));
            SetArray(hazard, "members", dancers.ToArray());
            SetVectors(hazard, "slots", slots.ToArray());
            return EventArt.Entry(type, "축제 퍼레이드", "crowd", EventArt.Save(root, type), "theft", 2, 0.6f);
        }

        private static VarietyEventPool.Entry BusRush()
        {
            const string type = "bus_rush";
            var root = EventArt.Root(type);
            var bus = EventArt.Child(root.transform, "Bus");
            var teal = Mat("BusTeal", new Color(0.1f, 0.62f, 0.55f));
            var glass = Mat("BusGlass", new Color(0.18f, 0.24f, 0.3f));
            var tyre = Mat("Tyre", new Color(0.08f, 0.08f, 0.08f));
            EventArt.Part(bus, "Body", new Vector3(0f, 1.6f, 0f), new Vector3(2.5f, 2.7f, 9f), teal);
            EventArt.Part(bus, "Windows", new Vector3(0f, 2.2f, 0.3f), new Vector3(2.54f, 0.85f, 7.6f), glass);
            EventArt.Part(bus, "Windscreen", new Vector3(0f, 2f, 4.48f), new Vector3(2.2f, 1.3f, 0.08f), glass);
            EventArt.Part(bus, "Roof", new Vector3(0f, 3f, 0f), new Vector3(2.3f, 0.12f, 8.6f), Mat("BusRoof", new Color(0.92f, 0.92f, 0.9f)));
            for (int i = 0; i < 4; i++)
                EventArt.Part(bus, "Wheel", new Vector3(i % 2 == 0 ? -1.2f : 1.2f, 0.45f, i < 2 ? 3f : -3f), new Vector3(0.9f, 0.15f, 0.9f), tyre, PrimitiveType.Cylinder, new Vector3(0f, 0f, 90f));
            var door = EventArt.Part(bus, "Door", new Vector3(-1.28f, 1.25f, 2.6f), new Vector3(0.06f, 2f, 1.1f), Mat("BusDoor", new Color(0.95f, 0.75f, 0.2f))).transform;
            var exit = EventArt.Child(bus, "Exit", new Vector3(-1.7f, 0f, 2.6f));
            Box(bus, new Vector3(0f, 1.6f, 0f), new Vector3(2.5f, 3f, 9f));
            var passengers = new List<CrowdFigure>();
            for (int i = 0; i < 10; i++)
            {
                var person = Person(root.transform, "Passenger_" + i, Vector3.zero, 0f, 1.6f + (i % 3) * 0.08f, Coat(i * 5 + 2), Pants(i));
                if (i % 3 == 0) EventArt.Part(person.transform.Find("Model"), "Bag", new Vector3(0f, 1.1f, -0.25f), new Vector3(0.35f, 0.45f, 0.2f), Coat(i + 7));
                EventArt.Set(person, ("punchSpeed", 10f), ("punchLift", 6f));
                passengers.Add(person);
            }
            var hazard = root.AddComponent<CrowdSpill>();
            SetEnum(hazard, "mode", (int)CrowdSpill.Mode.Rush);
            EventArt.Set(hazard, ("vehicle", bus), ("exit", exit), ("door", door), ("vehicleInset", 1.35f), ("triggerReach", 16f),
                ("moveSpeed", 3.4f), ("releaseInterval", 0.15f), ("hopSeconds", 0.3f), ("hopHeight", 0.3f), ("exitLift", 0.3f),
                ("activeSeconds", 10f), ("tellSeconds", 0.7f), ("tellSound", "truck_warning"));
            SetArray(hazard, "figures", passengers.ToArray());
            return EventArt.Entry(type, "버스 하차 인파", "crowd", EventArt.Save(root, type), "tire");
        }

        private static VarietyEventPool.Entry Selfie()
        {
            const string type = "selfie";
            var root = EventArt.Root(type);
            // Built facing the kerb (+X); the flash fires back over them toward the middle of the road (-X).
            var first = Person(root.transform, "Tourist_0", new Vector3(0f, 0f, -0.35f), 90f, 1.7f, Coat(4), Pants(2), Mat("SunHat", new Color(0.95f, 0.88f, 0.6f)));
            var second = Person(root.transform, "Tourist_1", new Vector3(0f, 0f, 0.35f), 90f, 1.6f, Coat(6), Pants(0));
            EventArt.Part(second.transform.Find("Model"), "Backpack", new Vector3(0f, 1.1f, -0.25f), new Vector3(0.4f, 0.5f, 0.22f), Coat(10));
            var hand = first.transform.Find("Model");
            var stick = new GameObject("SelfieStick");
            stick.transform.SetParent(hand, false);
            stick.transform.localPosition = new Vector3(0.3f, 1.1f, 0.1f);
            stick.transform.localEulerAngles = new Vector3(-50f, -20f, 0f);
            EventArt.Part(stick.transform, "Pole", new Vector3(0f, 0f, 0.55f), new Vector3(0.04f, 0.55f, 0.04f), Mat("StickGray", new Color(0.3f, 0.3f, 0.33f)), PrimitiveType.Cylinder, new Vector3(90f, 0f, 0f));
            var phone = EventArt.Part(stick.transform, "Phone", new Vector3(0f, 0f, 1.12f), new Vector3(0.09f, 0.16f, 0.025f), Mat("PhoneBlack", new Color(0.05f, 0.05f, 0.06f)));
            var flashPoint = EventArt.Child(root.transform, "FlashPoint", new Vector3(1.1f, 1.6f, 0f), new Vector3(0f, -90f, 0f));
            var bulb = EventArt.Part(phone.transform, "FlashBulb", Vector3.zero, new Vector3(3f, 2f, 3f), Mat("FlashWhite", new Color(1f, 1f, 1f)), PrimitiveType.Sphere);
            bulb.SetActive(false);
            var hazard = root.AddComponent<CrowdSelfie>();
            SetArray(hazard, "tourists", new[] { first, second });
            EventArt.Set(hazard, ("stick", stick), ("flashPoint", flashPoint), ("flashBulb", bulb));
            return EventArt.Entry(type, "셀카 관광객", "crowd", EventArt.Save(root, type), "chicken");
        }

        // ---------- 85 public bikes ----------

        private static VarietyEventPool.Entry Bikes()
        {
            const string type = "bike_line";
            var root = EventArt.Root(type);
            var frame = Mat("BikeGreen", new Color(0.2f, 0.7f, 0.3f));
            var tyre = Mat("Tyre", new Color(0.08f, 0.08f, 0.08f));
            var cyclists = new List<CrowdFigure>();
            var slots = new List<Vector2>();
            for (int i = 0; i < 6; i++)
            {
                var bike = FigureRoot(root.transform, "Bike_" + i, Vector3.zero, 0f, out var model);
                EventArt.Part(model, "WheelF", new Vector3(0f, 0.33f, 0.55f), new Vector3(0.66f, 0.04f, 0.66f), tyre, PrimitiveType.Cylinder, new Vector3(0f, 0f, 90f));
                EventArt.Part(model, "WheelB", new Vector3(0f, 0.33f, -0.55f), new Vector3(0.66f, 0.04f, 0.66f), tyre, PrimitiveType.Cylinder, new Vector3(0f, 0f, 90f));
                EventArt.Part(model, "Frame", new Vector3(0f, 0.55f, 0f), new Vector3(0.08f, 0.08f, 1.1f), frame);
                EventArt.Part(model, "Basket", new Vector3(0f, 0.85f, 0.72f), new Vector3(0.38f, 0.22f, 0.28f), frame);
                EventArt.Part(model, "Bars", new Vector3(0f, 1.05f, 0.5f), new Vector3(0.55f, 0.05f, 0.05f), tyre);
                var coat = Coat(i * 3 + 2);
                EventArt.Part(model, "Torso", new Vector3(0f, 1.25f, 0.05f), new Vector3(0.44f, 0.6f, 0.28f), coat, PrimitiveType.Cube, new Vector3(20f, 0f, 0f));
                EventArt.Part(model, "Head", new Vector3(0f, 1.72f, 0.2f), Vector3.one * 0.32f, Skin, PrimitiveType.Sphere);
                EventArt.Part(model, "Helmet", new Vector3(0f, 1.82f, 0.18f), new Vector3(0.36f, 0.18f, 0.4f), Coat(i + 1), PrimitiveType.Sphere);
                EventArt.Part(model, "ArmL", new Vector3(-0.25f, 1.2f, 0.32f), new Vector3(0.11f, 0.5f, 0.11f), coat, PrimitiveType.Cube, new Vector3(55f, 0f, 0f));
                EventArt.Part(model, "ArmR", new Vector3(0.25f, 1.2f, 0.32f), new Vector3(0.11f, 0.5f, 0.11f), coat, PrimitiveType.Cube, new Vector3(55f, 0f, 0f));
                EventArt.Part(model, "LegL", new Vector3(-0.13f, 0.7f, 0.05f), new Vector3(0.14f, 0.7f, 0.14f), Pants(i), PrimitiveType.Cube, new Vector3(-15f, 0f, 0f));
                EventArt.Part(model, "LegR", new Vector3(0.13f, 0.7f, 0.05f), new Vector3(0.14f, 0.7f, 0.14f), Pants(i), PrimitiveType.Cube, new Vector3(15f, 0f, 0f));
                Box(bike, new Vector3(0f, 0.95f, 0f), new Vector3(0.6f, 1.9f, 1.6f));
                EventArt.Set(bike, ("model", model), ("centerHeight", 0.85f), ("contactRadius", 0.6f), ("punchSpeed", 9f), ("punchLift", 6f),
                    ("vanishAfterKnock", true), ("downSeconds", 1.2f));
                cyclists.Add(bike);
                slots.Add(new Vector2(0f, i * 2.6f));
            }
            var hazard = root.AddComponent<CrowdMarch>();
            EventArt.Set(hazard, ("speed", 7.5f), ("startAhead", 32f), ("minimumStartAhead", 14f), ("aimAtRiderLane", true), ("domino", true),
                ("hitSpeed", 9f), ("hitLift", 5f), ("catchUpSpeed", 2f), ("startSound", "chicken_bounce"), ("hitSound", "tire_hit"));
            SetArray(hazard, "members", cyclists.ToArray());
            SetVectors(hazard, "slots", slots.ToArray());
            return EventArt.Entry(type, "따릉이 무리", "cross", EventArt.Save(root, type), "theft");
        }

        // ---------- 64, 66-69 food snatchers (low weight, only while carrying food) ----------

        private static VarietyEventPool.Entry DogThief()
        {
            const string type = "dog_thief";
            var root = EventArt.Root(type);
            var post = Mat("PolePaint", new Color(0.3f, 0.3f, 0.32f));
            EventArt.Part(root.transform, "Post", new Vector3(0f, 0.5f, 0f), new Vector3(0.12f, 0.5f, 0.12f), post, PrimitiveType.Cylinder);
            var rest = new Vector3(0.6f, 0f, 0.3f);
            var thief = ThiefRoot(root.transform, "Dog", rest, out var model);
            var fur = Mat("DogFur", new Color(0.72f, 0.45f, 0.2f));
            var dark = Mat("DogDark", new Color(0.25f, 0.15f, 0.08f));
            EventArt.Part(model, "Body", new Vector3(0f, 0.45f, 0f), new Vector3(0.36f, 0.34f, 0.8f), fur);
            EventArt.Part(model, "Head", new Vector3(0f, 0.72f, 0.48f), new Vector3(0.32f, 0.3f, 0.34f), fur);
            EventArt.Part(model, "Snout", new Vector3(0f, 0.66f, 0.7f), new Vector3(0.18f, 0.14f, 0.18f), dark);
            EventArt.Part(model, "EarL", new Vector3(-0.15f, 0.88f, 0.44f), new Vector3(0.08f, 0.16f, 0.1f), dark);
            EventArt.Part(model, "EarR", new Vector3(0.15f, 0.88f, 0.44f), new Vector3(0.08f, 0.16f, 0.1f), dark);
            EventArt.Part(model, "Tail", new Vector3(0f, 0.68f, -0.45f), new Vector3(0.07f, 0.32f, 0.07f), fur, PrimitiveType.Cube, new Vector3(-35f, 0f, 0f));
            for (int leg = 0; leg < 4; leg++)
                EventArt.Part(model, "Leg", new Vector3(leg % 2 == 0 ? -0.13f : 0.13f, 0.15f, leg < 2 ? 0.28f : -0.28f), new Vector3(0.1f, 0.32f, 0.1f), fur);
            var food = StolenFood(model, new Vector3(0f, 0.6f, 0.86f));
            Box(thief, new Vector3(0f, 0.45f, 0.1f), new Vector3(0.5f, 0.9f, 1.1f));
            EventArt.Set(thief, ("punchReach", PunchReach(thief, new Vector3(0.7f, 1.8f, 1.1f))));
            EventArt.Set(thief, ("model", model), ("stolenFood", food), ("runSpeed", 7f), ("zigzag", 1f), ("zigzagRate", 1.6f),
                ("bobHeight", 0.12f), ("bobRate", 14f));
            var hazard = SnatchHazard(root, thief, CrowdSnatch.Approach.Dash, CrowdSnatch.Getaway.Road, rest, false);
            EventArt.Set(hazard, ("triggerRadius", 6.5f), ("tellSeconds", 0.45f), ("lungeSeconds", 0.5f), ("lungeArc", 0.15f));
            return EventArt.Entry(type, "개가 물고 튐", "snatch", EventArt.Save(root, type), "theft", 1, 0.35f, needsFood: true);
        }

        private static VarietyEventPool.Entry GullThief()
        {
            const string type = "gull_thief";
            var root = EventArt.Root(type);
            var rest = new Vector3(0f, 5.5f, 0f);
            var thief = ThiefRoot(root.transform, "Gull", rest, out var model);
            var white = Mat("GullWhite", new Color(0.97f, 0.97f, 0.97f));
            var gray = Mat("GullGray", new Color(0.62f, 0.66f, 0.72f));
            var beak = Mat("GullBeak", new Color(1f, 0.75f, 0.1f));
            EventArt.Part(model, "Body", Vector3.zero, new Vector3(0.32f, 0.3f, 0.65f), white, PrimitiveType.Sphere);
            EventArt.Part(model, "Head", new Vector3(0f, 0.12f, 0.33f), Vector3.one * 0.22f, white, PrimitiveType.Sphere);
            EventArt.Part(model, "Beak", new Vector3(0f, 0.1f, 0.5f), new Vector3(0.06f, 0.06f, 0.18f), beak);
            EventArt.Part(model, "Tail", new Vector3(0f, 0.02f, -0.38f), new Vector3(0.2f, 0.04f, 0.2f), gray);
            var flappers = new List<Transform>();
            for (int side = -1; side <= 1; side += 2)
            {
                var wing = EventArt.Child(model, side < 0 ? "WingL" : "WingR", new Vector3(side * 0.14f, 0.06f, 0f));
                EventArt.Part(wing, "Wing", new Vector3(side * 0.45f, 0f, 0f), new Vector3(0.85f, 0.04f, 0.32f), gray);
                flappers.Add(wing);
            }
            var food = StolenFood(model, new Vector3(0f, -0.15f, 0.45f));
            var sphere = thief.gameObject.AddComponent<SphereCollider>();
            sphere.radius = 0.45f;
            EventArt.Set(thief, ("model", model), ("stolenFood", food), ("runSpeed", 6f), ("runHeight", 3.6f), ("bobHeight", 0.2f), ("bobRate", 3f));
            var hazard = SnatchHazard(root, thief, CrowdSnatch.Approach.Dive, CrowdSnatch.Getaway.Road, rest, false);
            EventArt.Set(hazard, ("triggerRadius", 7f), ("tellSeconds", 0.5f), ("lungeSeconds", 0.6f), ("lungeArc", 0f), ("circleRadius", 2.5f),
                ("tellSound", "pigeon_swoop"));
            SetArray(hazard, "flappers", flappers.ToArray());
            return EventArt.Entry(type, "갈매기", "snatch", EventArt.Save(root, type), "theft", 2, 0.25f, needsFood: true);
        }

        private static VarietyEventPool.Entry RaccoonThief()
        {
            const string type = "raccoon_thief";
            var root = EventArt.Root(type);
            var can = Mat("TrashCan", new Color(0.2f, 0.45f, 0.3f));
            var canObject = EventArt.Part(root.transform, "Can", new Vector3(0f, 0.5f, 0f), new Vector3(0.75f, 0.5f, 0.75f), can, PrimitiveType.Cylinder);
            var canShape = canObject.AddComponent<CapsuleCollider>();
            canShape.radius = 0.5f;
            canShape.height = 2f;
            var lid = EventArt.Child(root.transform, "Lid", new Vector3(0f, 1.02f, 0f));
            EventArt.Part(lid, "LidTop", Vector3.zero, new Vector3(0.82f, 0.04f, 0.82f), Mat("TrashLid", new Color(0.15f, 0.35f, 0.22f)), PrimitiveType.Cylinder);
            EventArt.Part(lid, "Handle", new Vector3(0f, 0.07f, 0f), new Vector3(0.25f, 0.05f, 0.06f), Mat("TrashLid", new Color(0.15f, 0.35f, 0.22f)));
            var rest = new Vector3(0f, 0.7f, 0f);
            var thief = ThiefRoot(root.transform, "Raccoon", rest, out var model);
            var gray = Mat("RaccoonGray", new Color(0.5f, 0.5f, 0.52f));
            var dark = Mat("RaccoonMask", new Color(0.12f, 0.12f, 0.13f));
            var light = Mat("RaccoonLight", new Color(0.88f, 0.88f, 0.86f));
            EventArt.Part(model, "Body", new Vector3(0f, 0.3f, 0f), new Vector3(0.42f, 0.36f, 0.6f), gray, PrimitiveType.Sphere);
            EventArt.Part(model, "Head", new Vector3(0f, 0.5f, 0.35f), new Vector3(0.34f, 0.28f, 0.3f), gray, PrimitiveType.Sphere);
            EventArt.Part(model, "Mask", new Vector3(0f, 0.53f, 0.47f), new Vector3(0.3f, 0.09f, 0.08f), dark);
            EventArt.Part(model, "Muzzle", new Vector3(0f, 0.45f, 0.5f), new Vector3(0.14f, 0.1f, 0.12f), light);
            EventArt.Part(model, "EarL", new Vector3(-0.12f, 0.66f, 0.33f), new Vector3(0.08f, 0.1f, 0.05f), dark);
            EventArt.Part(model, "EarR", new Vector3(0.12f, 0.66f, 0.33f), new Vector3(0.08f, 0.1f, 0.05f), dark);
            for (int i = 0; i < 4; i++)
                EventArt.Part(model, "Tail", new Vector3(0f, 0.3f + i * 0.04f, -0.38f - i * 0.12f), new Vector3(0.16f, 0.16f, 0.12f), i % 2 == 0 ? dark : gray, PrimitiveType.Sphere);
            var food = StolenFood(model, new Vector3(0f, 0.4f, 0.62f));
            Box(thief, new Vector3(0f, 0.3f, 0.05f), new Vector3(0.5f, 0.6f, 0.9f));
            EventArt.Set(thief, ("punchReach", PunchReach(thief, new Vector3(0.6f, 1.8f, 0.9f))));
            EventArt.Set(thief, ("model", model), ("stolenFood", food), ("runSpeed", 5.5f), ("bobHeight", 0.08f), ("bobRate", 16f), ("lifetime", 15f));
            var hazard = SnatchHazard(root, thief, CrowdSnatch.Approach.Leap, CrowdSnatch.Getaway.Loop, rest, true);
            EventArt.Set(hazard, ("lid", lid), ("triggerRadius", 4f), ("tellSeconds", 0.55f), ("lungeSeconds", 0.4f), ("lungeArc", 0.9f),
                ("loopAlong", 3.2f), ("loopAcross", 1.4f), ("loopLaps", 2));
            return EventArt.Entry(type, "너구리", "snatch", EventArt.Save(root, type), "hydrant", 1, 0.25f, needsFood: true);
        }

        private static VarietyEventPool.Entry Pickpocket()
        {
            const string type = "pickpocket";
            var root = EventArt.Root(type);
            var rest = new Vector3(0.45f, 0f, 0.3f);
            var thief = ThiefRoot(root.transform, "Pickpocket", rest, out var model);
            var hoodie = Mat("Hoodie", new Color(0.14f, 0.14f, 0.17f));
            PersonModel(model, 1.7f, hoodie, Pants(1), Skin, Mat("CapBlack", new Color(0.05f, 0.05f, 0.06f)));
            EventArt.Part(model, "Hood", new Vector3(0f, 1.45f, -0.12f), new Vector3(0.38f, 0.3f, 0.2f), hoodie, PrimitiveType.Sphere);
            var food = StolenFood(model, new Vector3(0.32f, 0.7f, 0.15f));
            var capsule = thief.gameObject.AddComponent<CapsuleCollider>();
            capsule.height = 1.7f;
            capsule.radius = 0.3f;
            capsule.center = Vector3.up * 0.85f;
            EventArt.Set(thief, ("model", model), ("stolenFood", food), ("runSpeed", 9f), ("tireAfter", 2.2f), ("tiredSpeed", 4.2f),
                ("zigzag", 0.35f), ("zigzagRate", 2f), ("bobHeight", 0.06f), ("bobRate", 16f));
            var bystanders = new[]
            {
                Person(root.transform, "Bystander_0", new Vector3(-0.5f, 0f, 0.2f), 100f, 1.65f, Coat(3), Pants(0)),
                Person(root.transform, "Bystander_1", new Vector3(0f, 0f, -0.55f), 10f, 1.75f, Coat(8), Pants(2)),
                Person(root.transform, "Bystander_2", new Vector3(0.65f, 0f, -0.4f), -60f, 1.6f, Coat(11), Pants(1)),
            };
            var hazard = SnatchHazard(root, thief, CrowdSnatch.Approach.Sneak, CrowdSnatch.Getaway.Road, rest, false);
            EventArt.Set(hazard, ("triggerRadius", 3.2f), ("tellSeconds", 0.25f), ("lungeSeconds", 0.18f), ("lungeArc", 0f), ("grabReach", 1.6f),
                ("tellSound", ""), ("grabSound", "food_drop"));
            SetArray(hazard, "bystanders", bystanders);
            return EventArt.Entry(type, "소매치기", "snatch", EventArt.Save(root, type), "theft", 2, 0.25f, needsFood: true);
        }

        private static VarietyEventPool.Entry DroneThief()
        {
            const string type = "drone_thief";
            var root = EventArt.Root(type);
            var rest = new Vector3(0f, 4.2f, 0f);
            var thief = ThiefRoot(root.transform, "Drone", rest, out var model);
            var shell = Mat("DroneShell", new Color(0.25f, 0.27f, 0.3f));
            var accent = Mat("DroneAccent", new Color(0.95f, 0.35f, 0.1f));
            EventArt.Part(model, "Body", Vector3.zero, new Vector3(0.55f, 0.18f, 0.55f), shell);
            EventArt.Part(model, "Stripe", new Vector3(0f, 0.1f, 0f), new Vector3(0.4f, 0.04f, 0.4f), accent);
            EventArt.Part(model, "Light", new Vector3(0f, 0f, 0.3f), Vector3.one * 0.1f, Mat("DroneRed", new Color(1f, 0.1f, 0.1f)), PrimitiveType.Sphere);
            var rotor = EventArt.Child(model, "Rotors", new Vector3(0f, 0.14f, 0f));
            for (int i = 0; i < 4; i++)
            {
                float a = 45f + i * 90f;
                var dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                EventArt.Part(model, "Arm", dir * 0.35f, new Vector3(0.06f, 0.05f, 0.4f), shell, PrimitiveType.Cube, new Vector3(0f, a, 0f));
                EventArt.Part(rotor, "Blade", dir * 0.5f, new Vector3(0.38f, 0.01f, 0.38f), Mat("DroneBlade", new Color(0.8f, 0.85f, 0.9f)), PrimitiveType.Cylinder);
            }
            EventArt.Part(model, "ClawL", new Vector3(-0.1f, -0.25f, 0f), new Vector3(0.04f, 0.3f, 0.04f), shell, PrimitiveType.Cube, new Vector3(0f, 0f, -15f));
            EventArt.Part(model, "ClawR", new Vector3(0.1f, -0.25f, 0f), new Vector3(0.04f, 0.3f, 0.04f), shell, PrimitiveType.Cube, new Vector3(0f, 0f, 15f));
            var food = StolenFood(model, new Vector3(0f, -0.45f, 0f));
            Box(thief, Vector3.zero, new Vector3(1f, 0.45f, 1f));
            EventArt.Set(thief, ("model", model), ("stolenFood", food), ("runSpeed", 6.5f), ("runHeight", 2.3f), ("climbRate", 0.4f),
                ("bobHeight", 0.1f), ("bobRate", 4f));
            var hazard = SnatchHazard(root, thief, CrowdSnatch.Approach.Track, CrowdSnatch.Getaway.Road, rest, false);
            EventArt.Set(hazard, ("rotor", rotor), ("triggerRadius", 9f), ("tellSeconds", 1.3f), ("lungeSeconds", 0.45f), ("lungeArc", 0f),
                ("trackHeight", 3.2f), ("tellSound", "cat_warning"));
            return EventArt.Entry(type, "경쟁 배달 드론", "snatch", EventArt.Save(root, type), "theft", 3, 0.25f, needsFood: true);
        }

        // ---------- 71-73 street duels ----------

        private static VarietyEventPool.Entry Taekwondo()
        {
            const string type = "taekwondo";
            var root = EventArt.Root(type);
            var uniform = Mat("Dobok", new Color(0.97f, 0.97f, 0.97f));
            var belt = Mat("BlackBelt", new Color(0.08f, 0.08f, 0.08f));
            var kids = new List<CrowdFigure>();
            var legs = new List<Transform>();
            for (int i = 0; i < 5; i++)
            {
                var kid = Person(root.transform, "Kid_" + i, Vector3.zero, 0f, 1.15f, uniform, uniform);
                var model = kid.transform.Find("Model");
                float s = 1.15f / 1.7f;
                EventArt.Part(model, "Belt", new Vector3(0f, 0.8f * s, 0f), new Vector3(0.5f, 0.07f, 0.32f) * s, belt);
                // Swap the right leg for a pivot at the hip that kicks out sideways.
                var oldLeg = model.Find("LegR");
                if (oldLeg != null) UnityEngine.Object.DestroyImmediate(oldLeg.gameObject);
                var pivot = EventArt.Child(model, "KickLeg", new Vector3(0.1f, 0.8f, 0f) * s);
                EventArt.Part(pivot, "Leg", new Vector3(0f, -0.4f, 0f) * s, new Vector3(0.16f, 0.8f, 0.18f) * s, uniform);
                EventArt.Part(pivot, "Foot", new Vector3(0f, -0.8f, 0.05f) * s, new Vector3(0.15f, 0.08f, 0.24f) * s, Skin);
                EventArt.Set(kid, ("punchReach", PunchReach(kid, new Vector3(0.6f, 1.8f, 0.6f))));
                kids.Add(kid);
                legs.Add(pivot);
            }
            var hazard = root.AddComponent<CrowdKickLine>();
            SetArray(hazard, "kids", kids.ToArray());
            SetArray(hazard, "legs", legs.ToArray());
            return EventArt.Entry(type, "태권도장 아이들", "duel", EventArt.Save(root, type), "theft", 1, 0.8f);
        }

        private static VarietyEventPool.Entry UmbrellaGranny()
        {
            const string type = "umbrella_granny";
            var root = EventArt.Root(type);
            var granny = Person(root.transform, "Granny", Vector3.zero, 0f, 1.5f, Mat("GrannyPurple", new Color(0.55f, 0.32f, 0.62f)), Pants(2));
            var model = granny.transform.Find("Model");
            float s = 1.5f / 1.7f;
            EventArt.Part(model, "Bun", new Vector3(0f, 1.72f, -0.08f) * s, Vector3.one * 0.2f * s, Mat("GrayHair", new Color(0.82f, 0.82f, 0.84f)), PrimitiveType.Sphere);
            var umbrella = EventArt.Child(model, "Umbrella", new Vector3(0.31f, 0.75f, 0.1f) * s);
            var shaft = Mat("UmbrellaShaft", new Color(0.1f, 0.1f, 0.12f));
            var cloth = Mat("UmbrellaCloth", new Color(0.75f, 0.12f, 0.2f));
            EventArt.Part(umbrella, "Shaft", new Vector3(0f, -0.1f, 0.45f), new Vector3(0.05f, 0.5f, 0.05f), shaft, PrimitiveType.Cylinder, new Vector3(90f, 0f, 0f));
            EventArt.Part(umbrella, "Folded", new Vector3(0f, -0.1f, 0.65f), new Vector3(0.14f, 0.32f, 0.14f), cloth, PrimitiveType.Capsule, new Vector3(90f, 0f, 0f));
            var canopy = EventArt.Part(model, "Canopy", new Vector3(0f, 1f, 0.55f), new Vector3(1.3f, 1.3f, 0.35f), cloth, PrimitiveType.Sphere);
            canopy.SetActive(false);
            var hazard = root.AddComponent<CrowdUmbrella>();
            EventArt.Set(hazard, ("granny", granny), ("umbrella", umbrella), ("canopy", canopy));
            return EventArt.Entry(type, "우산 할머니", "duel", EventArt.Save(root, type), "monkey", 1, 0.8f);
        }

        private static VarietyEventPool.Entry ArmWrestle()
        {
            const string type = "arm_wrestle";
            var root = EventArt.Root(type);
            var table = EventArt.Part(root.transform, "Table", new Vector3(0f, 0.38f, 0f), new Vector3(1f, 0.76f, 0.7f), Mat("TableWood", new Color(0.55f, 0.38f, 0.22f)));
            var tableShape = table.AddComponent<BoxCollider>();
            tableShape.size = Vector3.one;
            var champion = Person(root.transform, "Champion", new Vector3(0f, 0f, -0.8f), 0f, 1.95f, Mat("TankRed", new Color(0.85f, 0.15f, 0.15f)), Pants(1), null, 1.45f);
            var model = champion.transform.Find("Model");
            EventArt.Part(model, "Headband", new Vector3(0f, 1.82f, 0f), new Vector3(0.4f, 0.06f, 0.4f), Mat("Headband", new Color(1f, 1f, 1f)), PrimitiveType.Cylinder);
            EventArt.Set(champion, ("punchSpeed", 8f), ("punchLift", 8f), ("downSeconds", 1.5f));
            var arms = EventArt.Child(root.transform, "Arms", new Vector3(0f, 0.8f, 0f));
            EventArt.Part(arms, "ChampionArm", new Vector3(0f, 0.22f, -0.04f), new Vector3(0.15f, 0.45f, 0.15f), Skin);
            EventArt.Part(arms, "RiderArm", new Vector3(0f, 0.22f, 0.06f), new Vector3(0.12f, 0.45f, 0.12f), Mat("RiderSleeve", new Color(0.2f, 0.45f, 0.85f)));
            EventArt.Part(arms, "Grip", new Vector3(0f, 0.46f, 0f), Vector3.one * 0.17f, Skin, PrimitiveType.Sphere);
            var seat = EventArt.Child(root.transform, "Seat", new Vector3(0f, 0f, 1f));
            var hazard = root.AddComponent<CrowdArmWrestle>();
            EventArt.Set(hazard, ("champion", champion), ("seat", seat), ("arms", arms), ("rearmDistance", 30f), ("rearmSeconds", 20f));
            return EventArt.Entry(type, "팔씨름 챔피언", "duel", EventArt.Save(root, type), "hydrant", 1, 0.6f, beneficial: true);
        }

        // ---------- shared builders ----------

        private static Material Mat(string name, Color color) => EventArt.Mat("Crowd" + name, color);
        private static Material Skin => Mat("Skin", new Color(0.96f, 0.78f, 0.62f));

        private static readonly (string name, Color color)[] Coats =
        {
            ("Red", new Color(0.85f, 0.25f, 0.22f)), ("Blue", new Color(0.22f, 0.42f, 0.85f)), ("Green", new Color(0.25f, 0.65f, 0.35f)),
            ("Yellow", new Color(0.98f, 0.82f, 0.2f)), ("Purple", new Color(0.55f, 0.3f, 0.7f)), ("Orange", new Color(0.98f, 0.55f, 0.15f)),
            ("Pink", new Color(0.95f, 0.5f, 0.7f)), ("Teal", new Color(0.15f, 0.65f, 0.65f)), ("Gray", new Color(0.55f, 0.55f, 0.58f)),
            ("Brown", new Color(0.5f, 0.33f, 0.2f)), ("Navy", new Color(0.15f, 0.2f, 0.4f)), ("White", new Color(0.95f, 0.95f, 0.95f)),
        };

        private static Material Coat(int i)
        {
            var (name, color) = Coats[((i % Coats.Length) + Coats.Length) % Coats.Length];
            return Mat("Coat" + name, color);
        }

        private static Material Pastel(int i)
        {
            var colors = new[] { new Color(0.6f, 0.85f, 1f), new Color(1f, 0.7f, 0.8f), new Color(0.7f, 0.95f, 0.7f), new Color(1f, 0.85f, 0.6f) };
            return Mat("Pastel" + (i % colors.Length), colors[i % colors.Length]);
        }

        private static Material Pants(int i)
        {
            var colors = new[] { new Color(0.25f, 0.3f, 0.45f), new Color(0.18f, 0.18f, 0.2f), new Color(0.6f, 0.52f, 0.38f) };
            return Mat("Pants" + (i % colors.Length), colors[((i % colors.Length) + colors.Length) % colors.Length]);
        }

        // A person of primitives under `model`, feet at the origin, facing +Z.
        private static void PersonModel(Transform model, float height, Material coat, Material legs, Material skin, Material hat = null, float width = 1f)
        {
            float s = height / 1.7f;
            var eye = Mat("Eye", new Color(0.08f, 0.08f, 0.1f));
            for (int side = -1; side <= 1; side += 2)
            {
                EventArt.Part(model, side < 0 ? "LegL" : "LegR", new Vector3(side * 0.1f, 0.4f, 0f) * s, new Vector3(0.16f, 0.8f, 0.18f) * s, legs);
                EventArt.Part(model, side < 0 ? "ArmL" : "ArmR", new Vector3(side * 0.31f * width, 1.05f, 0f) * s, new Vector3(0.13f * width, 0.58f, 0.14f) * s, coat);
                EventArt.Part(model, "Hand", new Vector3(side * 0.31f * width, 0.72f, 0f) * s, Vector3.one * 0.12f * s, skin, PrimitiveType.Sphere);
                EventArt.Part(model, "Eye", new Vector3(side * 0.07f, 1.55f, 0.15f) * s, Vector3.one * 0.05f * s, eye, PrimitiveType.Sphere);
            }
            EventArt.Part(model, "Body", new Vector3(0f, 1.05f, 0f) * s, new Vector3(0.48f * width, 0.62f, 0.3f) * s, coat);
            EventArt.Part(model, "Head", new Vector3(0f, 1.52f, 0f) * s, Vector3.one * 0.34f * s, skin, PrimitiveType.Sphere);
            if (hat != null) EventArt.Part(model, "Hat", new Vector3(0f, 1.68f, 0f) * s, new Vector3(0.38f, 0.05f, 0.38f) * s, hat, PrimitiveType.Cylinder);
        }

        private static CrowdFigure FigureRoot(Transform parent, string name, Vector3 localPosition, float yaw, out Transform model)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;
            root.transform.localEulerAngles = new Vector3(0f, yaw, 0f);
            model = EventArt.Child(root.transform, "Model");
            Kinematic(root, 50f);
            return root.AddComponent<CrowdFigure>();
        }

        private static CrowdFigure Person(Transform parent, string name, Vector3 localPosition, float yaw, float height, Material coat, Material legs,
            Material hat = null, float width = 1f)
        {
            var figure = FigureRoot(parent, name, localPosition, yaw, out var model);
            PersonModel(model, height, coat, legs, Skin, hat, width);
            float radius = Mathf.Max(0.22f, 0.28f * height / 1.7f) * Mathf.Max(1f, width * 0.8f);
            var capsule = figure.gameObject.AddComponent<CapsuleCollider>();
            capsule.radius = radius;
            capsule.height = Mathf.Max(height, radius * 2f);
            capsule.center = Vector3.up * height * 0.5f;
            EventArt.Set(figure, ("model", model), ("centerHeight", height * 0.5f), ("contactRadius", radius + 0.15f));
            return figure;
        }

        private static CrowdThief ThiefRoot(Transform parent, string name, Vector3 localPosition, out Transform model)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;
            model = EventArt.Child(root.transform, "Model");
            Kinematic(root, 10f);
            return root.AddComponent<CrowdThief>();
        }

        private static CrowdSnatch SnatchHazard(GameObject root, CrowdThief thief, CrowdSnatch.Approach approach, CrowdSnatch.Getaway getaway,
            Vector3 rest, bool hiddenAtRest)
        {
            var hazard = root.AddComponent<CrowdSnatch>();
            EventArt.Set(hazard, ("thief", thief), ("restOffset", rest), ("hiddenAtRest", hiddenAtRest));
            SetEnum(hazard, "approach", (int)approach);
            SetEnum(hazard, "getaway", (int)getaway);
            return hazard;
        }

        private static GameObject StolenFood(Transform model, Vector3 position)
        {
            var food = EventArt.Part(model, "StolenFood", position, new Vector3(0.3f, 0.22f, 0.3f), Mat("StolenFood", new Color(0.95f, 0.6f, 0.2f)));
            food.SetActive(false);
            return food;
        }

        // A tall punch box for a low figure or runner: the rider's punch only reaches 1-2.8 m above the ground.
        // The runtime makes the rider's body pass through it.
        private static Collider PunchReach(Component owner, Vector3 size)
        {
            var reach = new GameObject("PunchReach");
            reach.transform.SetParent(owner.transform, false);
            var box = reach.AddComponent<BoxCollider>();
            box.center = Vector3.up * size.y * 0.5f;
            box.size = size;
            return box;
        }

        private static void Kinematic(GameObject root, float mass)
        {
            var body = root.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.mass = mass;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.constraints = RigidbodyConstraints.FreezeRotation;
        }

        private static void Box(Component owner, Vector3 center, Vector3 size)
        {
            var box = owner.gameObject.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
        }

        // A small flag held up in the right hand.
        private static void Flag(CrowdFigure figure, Material cloth)
        {
            var model = figure.transform.Find("Model");
            EventArt.Part(model, "FlagPole", new Vector3(0.34f, 1.25f, 0.05f), new Vector3(0.03f, 0.55f, 0.03f), Mat("StickGray", new Color(0.3f, 0.3f, 0.33f)), PrimitiveType.Cylinder);
            EventArt.Part(model, "Flag", new Vector3(0.5f, 1.65f, 0.05f), new Vector3(0.3f, 0.2f, 0.02f), cloth);
        }

        // The team truck model stretched along local Z on the ground, with a box collider; returns its length.
        private static Transform TruckModel(Transform parent, out float length)
        {
            var holder = EventArt.Child(parent, "Truck");
            var asset = ObjectModelInstaller.LoadModel(TruckModelPath);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, holder);
            instance.name = "Model";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one * 6.5f;
            var bounds = WorldBounds(instance);
            if (bounds.size.x > bounds.size.z)
            {
                instance.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                bounds = WorldBounds(instance);
            }
            // The holder sits at the origin, unrotated: shift the model so its footprint is centred and its wheels touch y 0.
            instance.transform.localPosition -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) - holder.position;
            bounds = WorldBounds(instance);
            Box(holder, bounds.center - holder.position, bounds.size);
            length = bounds.size.z;
            return holder;
        }

        private static Bounds WorldBounds(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) throw new InvalidOperationException("Truck model has no renderers");
            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        private static void SetEnum(Component component, string field, int index)
        {
            var data = new SerializedObject(component);
            var p = data.FindProperty(field) ?? throw new InvalidOperationException($"{component.GetType().Name} has no field {field}");
            p.enumValueIndex = index;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetArray<T>(Component component, string field, T[] values) where T : UnityEngine.Object
        {
            var data = new SerializedObject(component);
            var p = data.FindProperty(field) ?? throw new InvalidOperationException($"{component.GetType().Name} has no field {field}");
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetVectors(Component component, string field, Vector2[] values)
        {
            var data = new SerializedObject(component);
            var p = data.FindProperty(field) ?? throw new InvalidOperationException($"{component.GetType().Name} has no field {field}");
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).vector2Value = values[i];
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
