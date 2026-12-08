using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // events-trial pack Roll (A): things that roll in (14-20), chargers (22-28) and chasers (30-38). Every prefab is
    // built from primitives in the MonkeyInstaller style around a script in Scripts/Events/Variety/Roll; the numbers
    // live on those scripts as serialized test values. One failing builder is reported and skipped, not fatal.
    public static class EventPackRoll
    {
        private delegate GameObject Maker(EventPackContext ctx);

        public static IEnumerable<VarietyEventPool.Entry> Build(EventPackContext ctx)
        {
            var list = new List<VarietyEventPool.Entry>();
            Add(list, ctx, "drum", "드럼통", "roll", "tire", Drum);
            Add(list, ctx, "carts", "쇼핑카트 행렬", "roll", "duck", Carts);
            Add(list, ctx, "bowling", "볼링공", "roll", "duck", Bowling);
            Add(list, ctx, "pipes", "공사장 파이프", "roll", "tire", Pipes);
            Add(list, ctx, "gymball", "대형 짐볼", "roll", "tire", GymBall, beneficial: true);
            Add(list, ctx, "keg", "맥주 케그", "roll", "tire", Keg);
            Add(list, ctx, "bin", "바퀴 달린 쓰레기통", "roll", "tire", Bin);
            Add(list, ctx, "runcrew", "러닝크루", "charge", "duck", RunCrew);
            Add(list, ctx, "kickboard", "킥보드 학생", "charge", "hydrant", Kickboard);
            Add(list, ctx, "commuters", "출근 인파", "charge", "hydrant", Commuters);
            Add(list, ctx, "boar", "멧돼지", "charge", "melon", Boar);
            Add(list, ctx, "rivalbike", "경쟁 배달 오토바이", "charge", "tire", RivalBike);
            Add(list, ctx, "rollers", "롤러 커플", "charge", "duck", Rollers);
            Add(list, ctx, "football", "미식축구 동아리", "charge", "boxercat", Football, needsFood: true);
            Add(list, ctx, "grabdog", "안 무는 개", "chase", "chicken", Dog);
            Add(list, ctx, "clones", "복제 라이더", "chase", "theft", Clones, needsFood: true);
            Add(list, ctx, "goose", "거위", "chase", "chicken", Goose);
            Add(list, ctx, "bees", "벌떼", "chase", "monkey", Bees);
            Add(list, ctx, "guard", "경비원", "chase", "melon", Guard);
            Add(list, ctx, "flyer", "전단지 알바", "chase", "muscleman", Flyer);
            return list;
        }

        private static void Add(List<VarietyEventPool.Entry> list, EventPackContext ctx, string type, string label, string archetype,
            string candidate, Maker make, int unlockDay = 1, float weight = 1f, bool needsFood = false, bool beneficial = false)
        {
            try { list.Add(EventArt.Entry(type, label, archetype, make(ctx), candidate, unlockDay, weight, needsFood, beneficial)); }
            catch (Exception e)
            {
                ctx.Report.AppendLine($"Roll: {type} FAILED {e.GetType().Name}: {e.Message}");
                Debug.LogException(e);
            }
        }

        // ---- 14-20 rolling things ----

        private static GameObject Drum(EventPackContext ctx)
        {
            var root = EventArt.Root("drum");
            var lamp = Lamp(root.transform, 1.8f);
            var drum = EventArt.Child(root.transform, "Drum");
            var blue = M("DrumBlue", new Color(0.12f, 0.32f, 0.72f));
            var rim = M("DrumRim", new Color(0.16f, 0.18f, 0.22f));
            Cyl(drum, "Body", Vector3.zero, new Vector3(0.9f, 0.6f, 0.9f), blue, Vector3.forward * 90f);
            foreach (float x in new[] { -0.58f, -0.2f, 0.2f, 0.58f })
                Cyl(drum, "Band", new Vector3(x, 0f, 0f), new Vector3(0.94f, 0.03f, 0.94f), rim, Vector3.forward * 90f);
            EventArt.Part(drum, "Bung", new Vector3(0.61f, 0.25f, 0f), Vector3.one * 0.12f, M("Yellow", new Color(0.98f, 0.8f, 0.1f)));
            var hazard = root.AddComponent<DrumHazard>();
            Wire(hazard, lamp, true, drum);
            EventArt.Set(hazard, ("triggerRadius", 14f), ("warningSeconds", 0.3f), ("maximumActiveSeconds", 6f));
            return EventArt.Save(root, "drum");
        }

        private static GameObject Carts(EventPackContext ctx)
        {
            var root = EventArt.Root("carts");
            var lamp = Lamp(root.transform, 2.2f);
            var steel = M("CartSteel", new Color(0.72f, 0.75f, 0.8f));
            var red = M("CartRed", new Color(0.85f, 0.12f, 0.1f));
            var black = M("Black", new Color(0.06f, 0.06f, 0.07f));
            var carts = new Transform[10];
            for (int i = 0; i < carts.Length; i++)
            {
                var cart = EventArt.Child(root.transform, "Cart_" + i);
                EventArt.Part(cart, "Basket", new Vector3(0f, 0.65f, 0f), new Vector3(0.62f, 0.45f, 0.85f), steel);
                EventArt.Part(cart, "Inside", new Vector3(0f, 0.72f, 0f), new Vector3(0.5f, 0.35f, 0.73f), black);
                EventArt.Part(cart, "Frame", new Vector3(0f, 0.22f, 0f), new Vector3(0.5f, 0.05f, 0.75f), steel);
                EventArt.Part(cart, "Handle", new Vector3(0f, 1f, -0.47f), new Vector3(0.64f, 0.06f, 0.06f), red);
                for (int w = 0; w < 4; w++)
                    EventArt.Part(cart, "Wheel", new Vector3(w < 2 ? -0.22f : 0.22f, 0.07f, w % 2 == 0 ? -0.3f : 0.3f), Vector3.one * 0.14f, black, PrimitiveType.Sphere);
                carts[i] = cart;
            }
            var hazard = root.AddComponent<CartTrainHazard>();
            Wire(hazard, lamp, true, carts);
            EventArt.Set(hazard, ("triggerRadius", 22f), ("warningSeconds", 0.4f), ("maximumActiveSeconds", 9f));
            return EventArt.Save(root, "carts");
        }

        private static GameObject Bowling(EventPackContext ctx)
        {
            var root = EventArt.Root("bowling");
            var lamp = Lamp(root.transform, 1.4f);
            var ball = EventArt.Child(root.transform, "Ball");
            EventArt.Part(ball, "Body", Vector3.zero, Vector3.one * 0.48f, M("BowlingPurple", new Color(0.36f, 0.12f, 0.55f)), PrimitiveType.Sphere);
            EventArt.Part(ball, "Swirl", Vector3.zero, new Vector3(0.49f, 0.06f, 0.49f), M("BowlingSwirl", new Color(0.85f, 0.4f, 0.9f)), PrimitiveType.Sphere, new Vector3(30f, 0f, 20f));
            var hole = M("Black", new Color(0.06f, 0.06f, 0.07f));
            EventArt.Part(ball, "Hole", new Vector3(-0.06f, 0.2f, 0.1f), Vector3.one * 0.07f, hole, PrimitiveType.Sphere);
            EventArt.Part(ball, "Hole", new Vector3(0.06f, 0.2f, 0.1f), Vector3.one * 0.07f, hole, PrimitiveType.Sphere);
            EventArt.Part(ball, "Hole", new Vector3(0f, 0.14f, 0.18f), Vector3.one * 0.08f, hole, PrimitiveType.Sphere);
            var hazard = root.AddComponent<BowlingBallHazard>();
            Wire(hazard, lamp, true, ball);
            EventArt.Set(hazard, ("triggerRadius", 24f), ("warningSeconds", 0.45f), ("maximumActiveSeconds", 5f));
            return EventArt.Save(root, "bowling");
        }

        private static GameObject Pipes(EventPackContext ctx)
        {
            var root = EventArt.Root("pipes");
            var lamp = Lamp(root.transform, 2.2f);
            var orange = M("PipeOrange", new Color(0.95f, 0.45f, 0.1f));
            var end = M("PipeEnd", new Color(0.25f, 0.12f, 0.05f));
            var pipes = new Transform[4];
            for (int i = 0; i < pipes.Length; i++)
            {
                pipes[i] = EventArt.Child(root.transform, "Pipe_" + i);
                Pipe(pipes[i], Vector3.zero, orange, end);
            }
            var stack = EventArt.Child(root.transform, "Stack");
            EventArt.Part(stack, "Pallet", new Vector3(0f, 0.08f, 0f), new Vector3(3.4f, 0.16f, 1.1f), M("Pallet", new Color(0.55f, 0.38f, 0.2f)));
            Pipe(stack, new Vector3(0f, 0.36f, -0.22f), orange, end);
            Pipe(stack, new Vector3(0f, 0.36f, 0.22f), orange, end);
            Pipe(stack, new Vector3(0f, 0.72f, 0f), orange, end);
            var hazard = root.AddComponent<PipeSpillHazard>();
            Wire(hazard, lamp, true, pipes);
            EventArt.Set(hazard, ("stack", stack), ("triggerRadius", 20f), ("warningSeconds", 0.5f), ("maximumActiveSeconds", 9f));
            return EventArt.Save(root, "pipes");
        }

        // A 3.2 m pipe lying along local X (it rolls about X).
        private static void Pipe(Transform parent, Vector3 at, Material body, Material ends)
        {
            Cyl(parent, "Pipe", at, new Vector3(0.4f, 1.6f, 0.4f), body, Vector3.forward * 90f);
            Cyl(parent, "End", at + Vector3.right * 1.6f, new Vector3(0.42f, 0.02f, 0.42f), ends, Vector3.forward * 90f);
            Cyl(parent, "End", at - Vector3.right * 1.6f, new Vector3(0.42f, 0.02f, 0.42f), ends, Vector3.forward * 90f);
        }

        private static GameObject GymBall(EventPackContext ctx)
        {
            var root = EventArt.Root("gymball");
            var lamp = Lamp(root.transform, 2.4f);
            var ball = EventArt.Child(root.transform, "Ball");
            EventArt.Part(ball, "Body", Vector3.zero, Vector3.one * 1.6f, M("GymPink", new Color(0.98f, 0.42f, 0.7f)), PrimitiveType.Sphere);
            EventArt.Part(ball, "Band", Vector3.zero, new Vector3(1.62f, 0.12f, 1.62f), M("White", new Color(0.96f, 0.96f, 0.96f)), PrimitiveType.Sphere);
            EventArt.Part(ball, "Valve", new Vector3(0f, 0f, 0.8f), Vector3.one * 0.1f, M("White", new Color(0.96f, 0.96f, 0.96f)), PrimitiveType.Sphere);
            var hazard = root.AddComponent<GymBallHazard>();
            Wire(hazard, lamp, true, ball);
            EventArt.Set(hazard, ("triggerRadius", 14f), ("warningSeconds", 0.3f), ("maximumActiveSeconds", 7f));
            return EventArt.Save(root, "gymball");
        }

        private static GameObject Keg(EventPackContext ctx)
        {
            var root = EventArt.Root("keg");
            var lamp = Lamp(root.transform, 1.6f);
            var keg = EventArt.Child(root.transform, "Keg");
            var steel = M("KegSteel", new Color(0.78f, 0.8f, 0.84f));
            var band = M("KegBand", new Color(0.35f, 0.37f, 0.4f));
            Cyl(keg, "Body", Vector3.zero, new Vector3(0.6f, 0.4f, 0.6f), steel, Vector3.right * 90f);
            Cyl(keg, "Band", new Vector3(0f, 0f, 0.28f), new Vector3(0.63f, 0.03f, 0.63f), band, Vector3.right * 90f);
            Cyl(keg, "Band", new Vector3(0f, 0f, -0.28f), new Vector3(0.63f, 0.03f, 0.63f), band, Vector3.right * 90f);
            Cyl(keg, "Tap", new Vector3(0f, 0f, -0.43f), new Vector3(0.18f, 0.05f, 0.18f), M("KegRed", new Color(0.85f, 0.15f, 0.1f)), Vector3.right * 90f);
            var foam = EventArt.Child(keg, "Foam", new Vector3(0f, 0f, -0.75f));
            var white = M("Foam", new Color(0.98f, 0.96f, 0.86f));
            EventArt.Part(foam, "Puff", Vector3.zero, Vector3.one * 0.45f, white, PrimitiveType.Sphere);
            EventArt.Part(foam, "Puff", new Vector3(0.12f, 0.05f, -0.35f), Vector3.one * 0.38f, white, PrimitiveType.Sphere);
            EventArt.Part(foam, "Puff", new Vector3(-0.1f, -0.06f, -0.65f), Vector3.one * 0.3f, white, PrimitiveType.Sphere);
            foam.gameObject.SetActive(false);
            var hazard = root.AddComponent<KegRocketHazard>();
            Wire(hazard, lamp, true, keg);
            EventArt.Set(hazard, ("foam", foam.gameObject), ("triggerRadius", 14f), ("warningSeconds", 0.3f), ("maximumActiveSeconds", 6f));
            return EventArt.Save(root, "keg");
        }

        private static GameObject Bin(EventPackContext ctx)
        {
            var root = EventArt.Root("bin");
            var lamp = Lamp(root.transform, 1.8f);
            var bin = EventArt.Child(root.transform, "Bin");
            var green = M("BinGreen", new Color(0.12f, 0.45f, 0.2f));
            var dark = M("BinDark", new Color(0.07f, 0.22f, 0.1f));
            EventArt.Part(bin, "Body", new Vector3(0f, 0.6f, 0f), new Vector3(0.64f, 1f, 0.68f), green);
            EventArt.Part(bin, "Rim", new Vector3(0f, 1.1f, 0f), new Vector3(0.68f, 0.06f, 0.72f), dark);
            EventArt.Part(bin, "Handle", new Vector3(0f, 1.02f, -0.4f), new Vector3(0.5f, 0.05f, 0.05f), dark);
            var lid = EventArt.Child(bin, "LidHinge", new Vector3(0f, 1.14f, -0.36f));
            EventArt.Part(lid, "Lid", new Vector3(0f, 0.02f, 0.36f), new Vector3(0.68f, 0.06f, 0.74f), dark);
            var black = M("Black", new Color(0.06f, 0.06f, 0.07f));
            Cyl(bin, "Wheel", new Vector3(-0.33f, 0.13f, -0.28f), new Vector3(0.26f, 0.04f, 0.26f), black, Vector3.forward * 90f);
            Cyl(bin, "Wheel", new Vector3(0.33f, 0.13f, -0.28f), new Vector3(0.26f, 0.04f, 0.26f), black, Vector3.forward * 90f);
            var hazard = root.AddComponent<WheelieBinHazard>();
            Wire(hazard, lamp, true, bin);
            EventArt.Set(hazard, ("lid", lid), ("triggerRadius", 14f), ("warningSeconds", 0.3f), ("maximumActiveSeconds", 8f));
            return EventArt.Save(root, "bin");
        }

        // ---- 22-28 chargers ----

        private static GameObject RunCrew(EventPackContext ctx)
        {
            var root = EventArt.Root("runcrew");
            var lamp = Lamp(root.transform, 3f);
            var shirts = new[] { M("NeonGreen", new Color(0.45f, 0.95f, 0.2f)), M("NeonOrange", new Color(1f, 0.5f, 0.1f)), M("NeonCyan", new Color(0.15f, 0.85f, 0.95f)) };
            var shorts = M("Shorts", new Color(0.1f, 0.1f, 0.12f));
            var runners = new Transform[12];
            for (int i = 0; i < runners.Length; i++)
            {
                runners[i] = Person(root.transform, "Runner_" + i, shirts[i % shirts.Length], shorts, Skin(i), Hair(i));
                EventArt.Part(runners[i].Find("Model"), "Band", new Vector3(0f, 1.66f, 0f), new Vector3(0.32f, 0.05f, 0.32f), shirts[(i + 1) % shirts.Length], PrimitiveType.Cylinder);
            }
            var hazard = root.AddComponent<RunningCrewHazard>();
            Wire(hazard, lamp, true, runners);
            EventArt.Set(hazard, ("triggerRadius", 24f), ("warningSeconds", 0.4f), ("maximumActiveSeconds", 10f));
            return EventArt.Save(root, "runcrew");
        }

        private static GameObject Kickboard(EventPackContext ctx)
        {
            var root = EventArt.Root("kickboard");
            var rider = EventArt.Child(root.transform, "Kid");
            var kid = Person(rider, "Body", M("KidYellow", new Color(1f, 0.85f, 0.15f)), M("KidBlue", new Color(0.2f, 0.35f, 0.8f)), Skin(1), null, 0.68f);
            kid.localPosition = new Vector3(0f, 0.12f, -0.05f);
            EventArt.Part(kid.Find("Model"), "Helmet", new Vector3(0f, 1.66f, 0f), new Vector3(0.36f, 0.24f, 0.38f), M("HelmetRed", new Color(0.9f, 0.15f, 0.15f)), PrimitiveType.Sphere);
            var metal = M("ScooterMetal", new Color(0.75f, 0.78f, 0.82f));
            var black = M("Black", new Color(0.06f, 0.06f, 0.07f));
            EventArt.Part(rider, "Deck", new Vector3(0f, 0.1f, 0f), new Vector3(0.18f, 0.05f, 0.72f), M("ScooterDeck", new Color(0.15f, 0.75f, 0.45f)));
            EventArt.Part(rider, "Stem", new Vector3(0f, 0.55f, 0.33f), new Vector3(0.05f, 0.9f, 0.05f), metal);
            EventArt.Part(rider, "Bar", new Vector3(0f, 1f, 0.33f), new Vector3(0.45f, 0.04f, 0.04f), metal);
            EventArt.Part(rider, "Front", new Vector3(0f, 0.07f, 0.36f), Vector3.one * 0.13f, black, PrimitiveType.Sphere);
            EventArt.Part(rider, "Back", new Vector3(0f, 0.07f, -0.36f), Vector3.one * 0.13f, black, PrimitiveType.Sphere);
            var hazard = root.AddComponent<KickboardHazard>();
            Wire(hazard, null, true, rider);
            EventArt.Set(hazard, ("spotFacesRoad", true), ("triggerRadius", 7f), ("warningSeconds", 0.2f), ("maximumActiveSeconds", 5f));
            return EventArt.Save(root, "kickboard");
        }

        private static GameObject Commuters(EventPackContext ctx)
        {
            var root = EventArt.Root("commuters");
            var exit = EventArt.Child(root.transform, "SubwayExit", new Vector3(0f, 0f, -1.5f));
            var frame = M("ExitGreen", new Color(0.12f, 0.32f, 0.22f));
            EventArt.Part(exit, "WallL", new Vector3(-1.15f, 1.2f, 0f), new Vector3(0.12f, 2.4f, 1.6f), frame);
            EventArt.Part(exit, "WallR", new Vector3(1.15f, 1.2f, 0f), new Vector3(0.12f, 2.4f, 1.6f), frame);
            EventArt.Part(exit, "Roof", new Vector3(0f, 2.45f, 0f), new Vector3(2.45f, 0.12f, 1.7f), frame);
            var step = M("ExitStep", new Color(0.4f, 0.41f, 0.43f));
            for (int i = 0; i < 4; i++) EventArt.Part(exit, "Step", new Vector3(0f, 0.04f + i * 0.02f, 0.5f - i * 0.35f), new Vector3(2.1f, 0.08f, 0.34f), step);
            EventArt.Part(exit, "Sign", new Vector3(0f, 2.8f, 0.8f), new Vector3(0.9f, 0.5f, 0.06f), M("SignBlue", new Color(0.1f, 0.3f, 0.75f)));
            var lampObject = Cyl(exit, "SignDot", new Vector3(0f, 2.8f, 0.84f), new Vector3(0.32f, 0.02f, 0.32f), M("Warning", new Color(1f, 0.65f, 0.08f)), Vector3.right * 90f);
            var lamp = lampObject.GetComponent<Renderer>();
            lamp.enabled = false;
            var suits = new[] { M("SuitGray", new Color(0.35f, 0.36f, 0.38f)), M("SuitNavy", new Color(0.12f, 0.15f, 0.3f)), M("SuitCharcoal", new Color(0.18f, 0.18f, 0.2f)) };
            var case_ = M("Briefcase", new Color(0.4f, 0.24f, 0.12f));
            var people = new Transform[10];
            for (int i = 0; i < people.Length; i++)
            {
                people[i] = Person(root.transform, "Commuter_" + i, suits[i % suits.Length], suits[(i + 1) % suits.Length], Skin(i), Hair(i + 1));
                EventArt.Part(people[i].Find("Model"), "Case", new Vector3(0.36f, 0.72f, 0f), new Vector3(0.08f, 0.28f, 0.38f), case_);
            }
            var hazard = root.AddComponent<CommuterRushHazard>();
            Wire(hazard, lamp, true, people);
            EventArt.Set(hazard, ("spotFacesRoad", true), ("triggerRadius", 12f), ("warningSeconds", 0.6f), ("maximumActiveSeconds", 5f));
            return EventArt.Save(root, "commuters");
        }

        private static GameObject Boar(EventPackContext ctx)
        {
            var root = EventArt.Root("boar");
            var boar = EventArt.Child(root.transform, "Boar");
            var brown = M("BoarBrown", new Color(0.3f, 0.2f, 0.12f));
            var dark = M("BoarDark", new Color(0.14f, 0.09f, 0.06f));
            var snout = M("BoarSnout", new Color(0.62f, 0.42f, 0.38f));
            var white = M("White", new Color(0.96f, 0.96f, 0.96f));
            EventArt.Part(boar, "Body", new Vector3(0f, 0.6f, 0f), new Vector3(0.7f, 0.7f, 1.35f), brown, PrimitiveType.Sphere);
            EventArt.Part(boar, "Mane", new Vector3(0f, 0.95f, 0.15f), new Vector3(0.18f, 0.16f, 0.9f), dark);
            EventArt.Part(boar, "Head", new Vector3(0f, 0.62f, 0.72f), new Vector3(0.46f, 0.42f, 0.46f), brown);
            Cyl(boar, "Snout", new Vector3(0f, 0.55f, 0.98f), new Vector3(0.22f, 0.08f, 0.22f), snout, Vector3.right * 90f);
            for (int s = -1; s <= 1; s += 2)
            {
                EventArt.Part(boar, "Tusk", new Vector3(s * 0.13f, 0.5f, 0.98f), new Vector3(0.05f, 0.2f, 0.05f), white, PrimitiveType.Cube, new Vector3(-30f, 0f, s * -20f));
                EventArt.Part(boar, "Ear", new Vector3(s * 0.17f, 0.88f, 0.62f), new Vector3(0.1f, 0.16f, 0.06f), dark);
                EventArt.Part(boar, "Eye", new Vector3(s * 0.12f, 0.72f, 0.95f), Vector3.one * 0.05f, M("Black", new Color(0.06f, 0.06f, 0.07f)), PrimitiveType.Sphere);
                EventArt.Part(boar, "LegF", new Vector3(s * 0.2f, 0.2f, 0.4f), new Vector3(0.13f, 0.4f, 0.13f), dark);
                EventArt.Part(boar, "LegB", new Vector3(s * 0.2f, 0.2f, -0.4f), new Vector3(0.13f, 0.4f, 0.13f), dark);
            }
            var stars = EventArt.Child(boar, "Stars", new Vector3(0f, 1.25f, 0.5f));
            var yellow = M("Yellow", new Color(0.98f, 0.8f, 0.1f));
            for (int i = 0; i < 3; i++)
            {
                float a = i * Mathf.PI * 2f / 3f;
                EventArt.Part(stars, "Star", new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.3f, Vector3.one * 0.14f, yellow, PrimitiveType.Sphere);
            }
            stars.gameObject.SetActive(false);
            var hazard = root.AddComponent<BoarHazard>();
            Punchable(boar, hazard, 0, new Vector3(0.7f, 0.9f, 1.5f), new Vector3(0f, 0.55f, 0.1f));
            Wire(hazard, null, false, boar);
            EventArt.Set(hazard, ("stars", stars), ("triggerRadius", 14f), ("warningSeconds", 0.8f), ("maximumActiveSeconds", 14f));
            return EventArt.Save(root, "boar");
        }

        private static GameObject RivalBike(EventPackContext ctx)
        {
            var root = EventArt.Root("rivalbike");
            var bike = EventArt.Child(root.transform, "Bike");
            var body = M("BikeBody", new Color(0.2f, 0.2f, 0.23f));
            var black = M("Black", new Color(0.06f, 0.06f, 0.07f));
            var jacket = M("RivalPurple", new Color(0.45f, 0.15f, 0.65f));
            EventArt.Part(bike, "Frame", new Vector3(0f, 0.55f, 0f), new Vector3(0.3f, 0.35f, 1.25f), body);
            EventArt.Part(bike, "Seat", new Vector3(0f, 0.78f, -0.15f), new Vector3(0.3f, 0.1f, 0.55f), black);
            EventArt.Part(bike, "Bar", new Vector3(0f, 1f, 0.5f), new Vector3(0.6f, 0.05f, 0.05f), black);
            EventArt.Part(bike, "Light", new Vector3(0f, 0.85f, 0.65f), Vector3.one * 0.14f, M("Yellow", new Color(0.98f, 0.8f, 0.1f)), PrimitiveType.Sphere);
            Cyl(bike, "WheelF", new Vector3(0f, 0.3f, 0.55f), new Vector3(0.58f, 0.06f, 0.58f), black, Vector3.forward * 90f);
            Cyl(bike, "WheelB", new Vector3(0f, 0.3f, -0.55f), new Vector3(0.58f, 0.06f, 0.58f), black, Vector3.forward * 90f);
            EventArt.Part(bike, "Torso", new Vector3(0f, 1.2f, -0.05f), new Vector3(0.46f, 0.6f, 0.3f), jacket, PrimitiveType.Cube, new Vector3(20f, 0f, 0f));
            EventArt.Part(bike, "ArmL", new Vector3(-0.25f, 1.15f, 0.25f), new Vector3(0.11f, 0.11f, 0.5f), jacket);
            EventArt.Part(bike, "ArmR", new Vector3(0.25f, 1.15f, 0.25f), new Vector3(0.11f, 0.11f, 0.5f), jacket);
            EventArt.Part(bike, "Helmet", new Vector3(0f, 1.62f, 0.05f), new Vector3(0.36f, 0.36f, 0.4f), jacket, PrimitiveType.Sphere);
            EventArt.Part(bike, "Visor", new Vector3(0f, 1.6f, 0.2f), new Vector3(0.28f, 0.12f, 0.1f), black);
            EventArt.Part(bike, "Box", new Vector3(0f, 1.1f, -0.6f), new Vector3(0.55f, 0.5f, 0.5f), M("RivalBox", new Color(0.55f, 0.85f, 0.15f)));
            var hazard = root.AddComponent<RivalBikeHazard>();
            Wire(hazard, null, true, bike);
            EventArt.Set(hazard, ("triggerRadius", 14f), ("warningSeconds", 0.2f), ("maximumActiveSeconds", 7f));
            return EventArt.Save(root, "rivalbike");
        }

        private static GameObject Rollers(EventPackContext ctx)
        {
            var root = EventArt.Root("rollers");
            var lamp = Lamp(root.transform, 2.6f);
            var skate = M("Skate", new Color(0.97f, 0.97f, 0.97f));
            var left = Person(root.transform, "SkaterL", M("SkaterPink", new Color(0.98f, 0.45f, 0.65f)), M("Jeans", new Color(0.25f, 0.35f, 0.6f)), Skin(2), Hair(0));
            var right = Person(root.transform, "SkaterR", M("SkaterBlue", new Color(0.25f, 0.6f, 0.98f)), M("Jeans", new Color(0.25f, 0.35f, 0.6f)), Skin(0), Hair(2));
            foreach (var skater in new[] { left, right })
                for (int s = -1; s <= 1; s += 2)
                    EventArt.Part(skater.Find("Model"), "Skate", new Vector3(s * 0.12f, 0.06f, 0.05f), new Vector3(0.16f, 0.12f, 0.34f), skate);
            var link = EventArt.Child(root.transform, "Arms");
            EventArt.Part(link, "Arm", Vector3.zero, new Vector3(2.4f, 0.09f, 0.09f), Skin(1));
            EventArt.Part(link, "Hands", Vector3.zero, Vector3.one * 0.16f, Skin(1), PrimitiveType.Sphere);
            var hazard = root.AddComponent<RollerCoupleHazard>();
            Wire(hazard, lamp, true, left, right, link);
            EventArt.Set(hazard, ("triggerRadius", 22f), ("warningSeconds", 0.3f), ("maximumActiveSeconds", 10f));
            return EventArt.Save(root, "rollers");
        }

        private static GameObject Football(EventPackContext ctx)
        {
            var root = EventArt.Root("football");
            var jersey = M("Jersey", new Color(0.5f, 0.08f, 0.12f));
            var pants = M("White", new Color(0.96f, 0.96f, 0.96f));
            var players = new Transform[4];
            var hazard = root.AddComponent<FootballTackleHazard>();
            for (int i = 0; i < players.Length; i++)
            {
                float a = i * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                var player = Person(root.transform, "Player_" + i, jersey, pants, Skin(i), null, 1.08f);
                player.localPosition = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.75f;
                player.localRotation = Quaternion.LookRotation(-player.localPosition);
                var model = player.Find("Model");
                EventArt.Part(model, "Pads", new Vector3(0f, 1.36f, 0f), new Vector3(0.72f, 0.18f, 0.38f), jersey);
                EventArt.Part(model, "Stripe", new Vector3(0f, 1.1f, 0.145f), new Vector3(0.3f, 0.08f, 0.01f), pants);
                EventArt.Part(model, "Helmet", new Vector3(0f, 1.6f, 0f), Vector3.one * 0.38f, pants, PrimitiveType.Sphere);
                EventArt.Part(model, "Mask", new Vector3(0f, 1.55f, 0.18f), new Vector3(0.26f, 0.12f, 0.05f), M("MaskGray", new Color(0.45f, 0.45f, 0.48f)));
                Punchable(player, hazard, i, new Vector3(0.7f, 1.9f, 0.5f), new Vector3(0f, 0.95f, 0f));
                players[i] = player;
            }
            Wire(hazard, null, false, players);
            EventArt.Set(hazard, ("triggerRadius", 15f), ("warningSeconds", 0.6f), ("maximumActiveSeconds", 9f));
            return EventArt.Save(root, "football");
        }

        // ---- 30-38 chasers ----

        private static GameObject Dog(EventPackContext ctx)
        {
            var root = EventArt.Root("grabdog");
            var dog = EventArt.Child(root.transform, "Dog");
            var gold = M("DogGold", new Color(0.86f, 0.62f, 0.3f));
            var ear = M("DogEar", new Color(0.55f, 0.36f, 0.15f));
            var black = M("Black", new Color(0.06f, 0.06f, 0.07f));
            EventArt.Part(dog, "Body", new Vector3(0f, 0.45f, 0f), new Vector3(0.34f, 0.32f, 0.78f), gold);
            EventArt.Part(dog, "Head", new Vector3(0f, 0.68f, 0.45f), new Vector3(0.3f, 0.3f, 0.3f), gold);
            EventArt.Part(dog, "Snout", new Vector3(0f, 0.62f, 0.64f), new Vector3(0.17f, 0.14f, 0.18f), gold);
            EventArt.Part(dog, "Nose", new Vector3(0f, 0.66f, 0.74f), Vector3.one * 0.06f, black, PrimitiveType.Sphere);
            EventArt.Part(dog, "Tongue", new Vector3(0f, 0.55f, 0.68f), new Vector3(0.07f, 0.02f, 0.1f), M("Tongue", new Color(0.95f, 0.45f, 0.5f)));
            EventArt.Part(dog, "Collar", new Vector3(0f, 0.6f, 0.3f), new Vector3(0.32f, 0.06f, 0.1f), M("CollarRed", new Color(0.85f, 0.12f, 0.1f)));
            for (int s = -1; s <= 1; s += 2)
            {
                EventArt.Part(dog, "Ear", new Vector3(s * 0.15f, 0.74f, 0.42f), new Vector3(0.06f, 0.18f, 0.12f), ear);
                EventArt.Part(dog, "Eye", new Vector3(s * 0.08f, 0.73f, 0.6f), Vector3.one * 0.045f, black, PrimitiveType.Sphere);
                EventArt.Part(dog, "LegF", new Vector3(s * 0.11f, 0.15f, 0.28f), new Vector3(0.09f, 0.3f, 0.09f), gold);
                EventArt.Part(dog, "LegB", new Vector3(s * 0.11f, 0.15f, -0.28f), new Vector3(0.09f, 0.3f, 0.09f), gold);
            }
            var tail = EventArt.Child(dog, "Tail", new Vector3(0f, 0.55f, -0.38f));
            EventArt.Part(tail, "Tail", new Vector3(0f, 0f, -0.17f), new Vector3(0.07f, 0.07f, 0.35f), gold);
            var hazard = root.AddComponent<GrabbyDogHazard>();
            Wire(hazard, null, false, dog);
            EventArt.Set(hazard, ("tail", tail), ("triggerRadius", 12f), ("warningSeconds", 0.5f), ("maximumActiveSeconds", 14f));
            return EventArt.Save(root, "grabdog");
        }

        private static GameObject Clones(EventPackContext ctx)
        {
            var root = EventArt.Root("clones");
            var hazard = root.AddComponent<CloneRiderHazard>();
            var clones = new Transform[3];
            FoodThief thief = null;
            for (int i = 0; i < clones.Length; i++)
            {
                var clone = EventArt.Child(root.transform, i == 0 ? "Leader" : "Clone_" + i);
                CopyRiderLook(ctx, clone);
                var shape = clone.gameObject.AddComponent<CapsuleCollider>();
                shape.radius = 0.35f;
                shape.height = 1.8f;
                shape.center = new Vector3(0f, 0.9f, 0f);
                var body = clone.gameObject.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.constraints = RigidbodyConstraints.FreezeRotation;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                if (i == 0)
                {
                    thief = clone.gameObject.AddComponent<FoodThief>();
                    var bag = EventArt.Part(clone, "StolenFood", new Vector3(0f, 1.1f, -0.35f), new Vector3(0.4f, 0.32f, 0.4f), M("StolenFood", new Color(0.95f, 0.6f, 0.2f)));
                    bag.SetActive(false);
                }
                else EventArt.Set(clone.gameObject.AddComponent<RollPunchTarget>(), ("owner", hazard), ("index", i));
                clones[i] = clone;
            }
            var route = new Transform[16];
            for (int i = 0; i < route.Length; i++) route[i] = EventArt.Child(root.transform, "Escape_" + i);
            var data = new SerializedObject(hazard);
            var list = data.FindProperty("route");
            list.arraySize = route.Length;
            for (int i = 0; i < route.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = route[i];
            data.FindProperty("thief").objectReferenceValue = thief;
            data.ApplyModifiedPropertiesWithoutUndo();
            Wire(hazard, null, true, clones);
            EventArt.Set(hazard, ("triggerRadius", 16f), ("warningSeconds", 0.4f), ("maximumActiveSeconds", 45f));
            return EventArt.Save(root, "clones");
        }

        // Copies every mesh of the player rider (relative to their feet) so the clones look exactly like them.
        private static void CopyRiderLook(EventPackContext ctx, Transform clone)
        {
            var rider = ctx.Rider != null ? ctx.Rider.transform : null;
            var capsule = rider != null ? rider.GetComponent<CapsuleCollider>() : null;
            int copied = 0;
            if (rider != null && capsule != null)
            {
                var feet = rider.TransformPoint(capsule.center) - Vector3.up * (capsule.height * 0.5f * Mathf.Abs(rider.lossyScale.y));
                var unturn = Quaternion.Inverse(rider.rotation);
                foreach (var filter in rider.GetComponentsInChildren<MeshFilter>(false))
                {
                    var renderer = filter.GetComponent<MeshRenderer>();
                    // Only saved meshes: runtime-built ones (text, effects) would be missing from the prefab.
                    if (filter.sharedMesh == null || renderer == null || !renderer.enabled || !EditorUtility.IsPersistent(filter.sharedMesh)) continue;
                    var part = new GameObject(filter.name, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                    part.SetParent(clone, false);
                    part.localPosition = unturn * (filter.transform.position - feet);
                    part.localRotation = unturn * filter.transform.rotation;
                    part.localScale = filter.transform.lossyScale;
                    part.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                    part.GetComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
                    copied++;
                }
            }
            if (copied == 0) Person(clone, "Model", M("CloneShirt", new Color(0.2f, 0.55f, 0.95f)), M("Jeans", new Color(0.25f, 0.35f, 0.6f)), Skin(0), Hair(0));
        }

        private static GameObject Goose(EventPackContext ctx)
        {
            var root = EventArt.Root("goose");
            var goose = EventArt.Child(root.transform, "Goose");
            var white = M("White", new Color(0.96f, 0.96f, 0.96f));
            var orange = M("BeakOrange", new Color(0.98f, 0.55f, 0.1f));
            EventArt.Part(goose, "Body", new Vector3(0f, 0.42f, 0f), new Vector3(0.46f, 0.42f, 0.72f), white, PrimitiveType.Sphere);
            EventArt.Part(goose, "Tail", new Vector3(0f, 0.5f, -0.38f), new Vector3(0.2f, 0.12f, 0.18f), white, PrimitiveType.Sphere);
            for (int s = -1; s <= 1; s += 2)
            {
                EventArt.Part(goose, "Wing", new Vector3(s * 0.2f, 0.47f, -0.05f), new Vector3(0.08f, 0.24f, 0.5f), M("Wing", new Color(0.86f, 0.87f, 0.9f)), PrimitiveType.Sphere);
                EventArt.Part(goose, "Leg", new Vector3(s * 0.1f, 0.12f, 0.02f), new Vector3(0.04f, 0.24f, 0.04f), orange);
                EventArt.Part(goose, "Foot", new Vector3(s * 0.1f, 0.01f, 0.07f), new Vector3(0.12f, 0.02f, 0.14f), orange);
            }
            var neck = EventArt.Child(goose, "Neck", new Vector3(0f, 0.55f, 0.28f));
            EventArt.Part(neck, "Neck", new Vector3(0f, 0.22f, 0f), new Vector3(0.11f, 0.46f, 0.11f), white);
            EventArt.Part(neck, "Head", new Vector3(0f, 0.47f, 0.05f), Vector3.one * 0.17f, white, PrimitiveType.Sphere);
            EventArt.Part(neck, "Beak", new Vector3(0f, 0.45f, 0.17f), new Vector3(0.07f, 0.05f, 0.16f), orange);
            EventArt.Part(neck, "Eye", new Vector3(0.06f, 0.5f, 0.1f), Vector3.one * 0.035f, M("Black", new Color(0.06f, 0.06f, 0.07f)), PrimitiveType.Sphere);
            var hazard = root.AddComponent<GooseHazard>();
            Punchable(goose, hazard, 0, new Vector3(0.6f, 0.95f, 0.85f), new Vector3(0f, 0.48f, 0f));
            Wire(hazard, null, false, goose);
            EventArt.Set(hazard, ("neck", neck), ("triggerRadius", 12f), ("warningSeconds", 0.6f), ("maximumActiveSeconds", 20f));
            return EventArt.Save(root, "goose");
        }

        private static GameObject Bees(EventPackContext ctx)
        {
            var root = EventArt.Root("bees");
            var stand = EventArt.Child(root.transform, "FlowerStand", new Vector3(0f, 0f, -0.4f));
            EventArt.Part(stand, "Cart", new Vector3(0f, 0.38f, 0f), new Vector3(1.6f, 0.7f, 0.8f), M("StandGreen", new Color(0.22f, 0.5f, 0.28f)));
            var petals = new[] { M("FlowerRed", new Color(0.92f, 0.15f, 0.2f)), M("FlowerPink", new Color(0.98f, 0.5f, 0.75f)), M("Yellow", new Color(0.98f, 0.8f, 0.1f)), M("White", new Color(0.96f, 0.96f, 0.96f)) };
            for (int i = 0; i < 10; i++)
                EventArt.Part(stand, "Flower", new Vector3(-0.65f + (i % 5) * 0.32f, 0.82f + (i % 2) * 0.06f, i < 5 ? -0.18f : 0.18f), Vector3.one * 0.2f, petals[i % petals.Length], PrimitiveType.Sphere);
            var pole = M("Pole", new Color(0.32f, 0.32f, 0.34f));
            EventArt.Part(stand, "Pole", new Vector3(0.85f, 1.2f, 0f), new Vector3(0.06f, 2.4f, 0.06f), pole);
            EventArt.Part(stand, "Arm", new Vector3(0.55f, 2.35f, 0f), new Vector3(0.65f, 0.05f, 0.05f), pole);
            var hive = EventArt.Child(root.transform, "Hive", new Vector3(0.3f, 2.3f, -0.4f));
            var comb = M("Hive", new Color(0.9f, 0.68f, 0.2f));
            var band = M("HiveBand", new Color(0.45f, 0.3f, 0.1f));
            EventArt.Part(hive, "Body", new Vector3(0f, -0.4f, 0f), new Vector3(0.55f, 0.62f, 0.55f), comb, PrimitiveType.Sphere);
            for (int i = 0; i < 3; i++) Cyl(hive, "Band", new Vector3(0f, -0.25f - i * 0.15f, 0f), new Vector3(0.56f - Mathf.Abs(i - 1) * 0.05f, 0.02f, 0.56f - Mathf.Abs(i - 1) * 0.05f), band, Vector3.zero);
            EventArt.Part(hive, "Door", new Vector3(0f, -0.45f, 0.26f), Vector3.one * 0.09f, M("Black", new Color(0.06f, 0.06f, 0.07f)), PrimitiveType.Sphere);
            var swarm = EventArt.Child(root.transform, "Swarm");
            var bees = new Transform[14];
            var stripe = new[] { M("Yellow", new Color(0.98f, 0.8f, 0.1f)), M("Black", new Color(0.06f, 0.06f, 0.07f)) };
            for (int i = 0; i < bees.Length; i++) bees[i] = EventArt.Part(swarm, "Bee", Vector3.zero, new Vector3(0.1f, 0.09f, 0.13f), stripe[i % 2], PrimitiveType.Sphere).transform;
            var hazard = root.AddComponent<BeeSwarmHazard>();
            Punchable(hive, hazard, 1, new Vector3(0.6f, 0.7f, 0.6f), new Vector3(0f, -0.4f, 0f));
            Wire(hazard, null, false, swarm, hive);
            var data = new SerializedObject(hazard);
            var list = data.FindProperty("bees");
            list.arraySize = bees.Length;
            for (int i = 0; i < bees.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = bees[i];
            data.ApplyModifiedPropertiesWithoutUndo();
            swarm.gameObject.SetActive(false);
            EventArt.Set(hazard, ("spotFacesRoad", true), ("triggerRadius", 2.2f), ("warningSeconds", 0.3f), ("maximumActiveSeconds", 16f));
            return EventArt.Save(root, "bees");
        }

        private static GameObject Guard(EventPackContext ctx)
        {
            var root = EventArt.Root("guard");
            var lawn = M("Lawn", new Color(0.3f, 0.72f, 0.25f));
            EventArt.Part(root.transform, "Lawn", new Vector3(0f, 0.03f, 0f), new Vector3(1.6f, 0.05f, 3.4f), lawn);
            var post = M("Pole", new Color(0.32f, 0.32f, 0.34f));
            EventArt.Part(root.transform, "SignPost", new Vector3(0.65f, 0.35f, -1.55f), new Vector3(0.05f, 0.7f, 0.05f), post);
            EventArt.Part(root.transform, "Sign", new Vector3(0.65f, 0.72f, -1.55f), new Vector3(0.42f, 0.26f, 0.03f), M("White", new Color(0.96f, 0.96f, 0.96f)));
            EventArt.Part(root.transform, "SignMark", new Vector3(0.65f, 0.72f, -1.535f), new Vector3(0.3f, 0.06f, 0.01f), lawn);
            var navy = M("Uniform", new Color(0.12f, 0.16f, 0.32f));
            var guard = Person(root.transform, "Guard", navy, navy, Skin(1), null, 1f, rightArm: true);
            guard.localPosition = new Vector3(0f, 0f, 2.1f);
            guard.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var model = guard.Find("Model");
            EventArt.Part(model, "Vest", new Vector3(0f, 1.12f, 0f), new Vector3(0.5f, 0.5f, 0.3f), M("Vest", new Color(0.8f, 0.95f, 0.15f)));
            Cyl(model, "Cap", new Vector3(0f, 1.74f, 0f), new Vector3(0.33f, 0.05f, 0.33f), navy, Vector3.zero);
            EventArt.Part(model, "Visor", new Vector3(0f, 1.72f, 0.17f), new Vector3(0.24f, 0.02f, 0.12f), navy);
            var arm = model.Find("ArmR");
            EventArt.Part(arm, "Whistle", new Vector3(0f, -0.58f, 0.05f), Vector3.one * 0.07f, M("Silver", new Color(0.8f, 0.82f, 0.86f)), PrimitiveType.Sphere);
            var hazard = root.AddComponent<GuardHazard>();
            Wire(hazard, null, false, guard);
            EventArt.Set(hazard, ("arm", arm), ("triggerRadius", 2f), ("warningSeconds", 0.4f), ("maximumActiveSeconds", 14f));
            return EventArt.Save(root, "guard");
        }

        private static GameObject Flyer(EventPackContext ctx)
        {
            var root = EventArt.Root("flyer");
            var man = Person(root.transform, "Man", M("Shirt", new Color(0.92f, 0.92f, 0.9f)), M("Jeans", new Color(0.25f, 0.35f, 0.6f)), Skin(2), Hair(1), 1f, rightArm: true);
            var model = man.Find("Model");
            EventArt.Part(model, "Vest", new Vector3(0f, 1.12f, 0f), new Vector3(0.5f, 0.5f, 0.3f), M("VestOrange", new Color(1f, 0.45f, 0.05f)));
            var paper = M("Paper", new Color(0.98f, 0.98f, 0.95f));
            var print = M("Print", new Color(0.9f, 0.2f, 0.25f));
            EventArt.Part(model, "Stack", new Vector3(-0.34f, 0.85f, 0.15f), new Vector3(0.22f, 0.16f, 0.3f), paper);
            var arm = model.Find("ArmR");
            EventArt.Part(arm, "Flyer", new Vector3(0f, -0.6f, 0.08f), new Vector3(0.2f, 0.02f, 0.28f), paper, PrimitiveType.Cube, new Vector3(90f, 0f, 0f));
            var sheet = EventArt.Child(root.transform, "FlyerInHand");
            EventArt.Part(sheet, "Paper", Vector3.zero, new Vector3(0.24f, 0.02f, 0.32f), paper);
            EventArt.Part(sheet, "Print", new Vector3(0f, 0.012f, 0.04f), new Vector3(0.16f, 0.01f, 0.12f), print);
            var hazard = root.AddComponent<FlyerHazard>();
            Punchable(man, hazard, 0, new Vector3(0.6f, 1.8f, 0.45f), new Vector3(0f, 0.9f, 0f));
            Wire(hazard, null, false, man, sheet);
            sheet.gameObject.SetActive(false);
            EventArt.Set(hazard, ("arm", arm), ("triggerRadius", 10f), ("warningSeconds", 0.3f), ("maximumActiveSeconds", 9f));
            return EventArt.Save(root, "flyer");
        }

        // ---- shared helpers ----

        // A blocky person about 1.75 m tall (times scale), feet at the origin, facing +Z, inside a "Model" child.
        // With rightArm the right arm hangs from a shoulder pivot named ArmR (pitch it to wave or point).
        private static Transform Person(Transform parent, string name, Material shirt, Material pants, Material skin, Material hair,
            float scale = 1f, bool rightArm = false)
        {
            var root = EventArt.Child(parent, name);
            var model = EventArt.Child(root, "Model");
            model.localScale = Vector3.one * scale;
            EventArt.Part(model, "LegL", new Vector3(-0.12f, 0.42f, 0f), new Vector3(0.17f, 0.84f, 0.2f), pants);
            EventArt.Part(model, "LegR", new Vector3(0.12f, 0.42f, 0f), new Vector3(0.17f, 0.84f, 0.2f), pants);
            EventArt.Part(model, "Body", new Vector3(0f, 1.12f, 0f), new Vector3(0.46f, 0.6f, 0.27f), shirt);
            EventArt.Part(model, "ArmL", new Vector3(-0.3f, 1.1f, 0f), new Vector3(0.12f, 0.56f, 0.14f), shirt);
            if (rightArm)
            {
                var arm = EventArt.Child(model, "ArmR", new Vector3(0.3f, 1.38f, 0f));
                EventArt.Part(arm, "Sleeve", new Vector3(0f, -0.28f, 0f), new Vector3(0.12f, 0.56f, 0.14f), shirt);
                EventArt.Part(arm, "Hand", new Vector3(0f, -0.58f, 0f), Vector3.one * 0.1f, skin, PrimitiveType.Sphere);
            }
            else EventArt.Part(model, "ArmR", new Vector3(0.3f, 1.1f, 0f), new Vector3(0.12f, 0.56f, 0.14f), shirt);
            EventArt.Part(model, "Head", new Vector3(0f, 1.58f, 0f), Vector3.one * 0.3f, skin, PrimitiveType.Sphere);
            if (hair != null) EventArt.Part(model, "Hair", new Vector3(0f, 1.66f, -0.02f), new Vector3(0.32f, 0.18f, 0.32f), hair, PrimitiveType.Sphere);
            return root;
        }

        private static Material Skin(int i)
        {
            var tones = new[] { new Color(0.96f, 0.8f, 0.66f), new Color(0.86f, 0.66f, 0.5f), new Color(0.62f, 0.43f, 0.3f) };
            return M("Skin" + (i % tones.Length), tones[i % tones.Length]);
        }

        private static Material Hair(int i)
        {
            var tones = new[] { new Color(0.1f, 0.08f, 0.07f), new Color(0.35f, 0.22f, 0.12f), new Color(0.75f, 0.6f, 0.35f) };
            return M("Hair" + (i % tones.Length), tones[i % tones.Length]);
        }

        // A solid collider the rider's punch can find (the rider passes through it), plus the hand-off to the event.
        private static void Punchable(Transform actor, RollActorHazard owner, int index, Vector3 size, Vector3 center)
        {
            var box = actor.gameObject.AddComponent<BoxCollider>();
            box.size = size;
            box.center = center;
            var body = actor.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            EventArt.Set(actor.gameObject.AddComponent<RollPunchTarget>(), ("owner", owner), ("index", index));
        }

        // ---- shared helpers (materials, shapes, wiring) ----

        private static Material M(string name, Color color) => EventArt.Mat("Roll" + name, color);

        private static GameObject Cyl(Transform parent, string name, Vector3 at, Vector3 scale, Material material, Vector3 euler)
            => EventArt.Part(parent, name, at, scale, material, PrimitiveType.Cylinder, euler);

        // A flat orange disc that blinks at the spot while the event winds up.
        private static Renderer Lamp(Transform parent, float size)
        {
            var lamp = EventArt.Part(parent, "Warning", new Vector3(0f, 0.13f, 0f), new Vector3(size, 0.02f, size), M("Warning", new Color(1f, 0.65f, 0.08f)), PrimitiveType.Cylinder);
            var renderer = lamp.GetComponent<Renderer>();
            renderer.enabled = false;
            return renderer;
        }

        private static void Wire(RollActorHazard hazard, Renderer lamp, bool hideWhenIdle, params Transform[] actors)
        {
            var data = new SerializedObject(hazard);
            var list = data.FindProperty("actors");
            list.arraySize = actors.Length;
            for (int i = 0; i < actors.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = actors[i];
            data.FindProperty("warningLamp").objectReferenceValue = lamp;
            data.FindProperty("hideWhenIdle").boolValue = hideWhenIdle;
            data.ApplyModifiedPropertiesWithoutUndo();
            if (hideWhenIdle) foreach (var actor in actors) actor.gameObject.SetActive(false);
        }
    }
}
