using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // events-trial pack Fall: falling things (list #49, 51-56) and screen covers (#58-62), plus the shared
    // mash-to-escape component on the rider (also speeds up shaking chickens off, #29). Models are primitive shapes
    // in the MonkeyInstaller style; every number set here is a test value.
    public static class EventPackFall
    {
        private static EventPackContext context;

        public static IEnumerable<VarietyEventPool.Entry> Build(EventPackContext ctx)
        {
            context = ctx;
            InstallMash(ctx);
            var entries = new List<VarietyEventPool.Entry>();
            Add(entries, "crowdrop", "까마귀 낙하물", "fall", "manhole", Crow);
            Add(entries, "flowerpot", "화분", "fall", "chicken", Flowerpot);
            Add(entries, "roofsnow", "지붕 눈더미", "fall", "melon", RoofSnow);
            Add(entries, "dronebox", "택배 상자", "fall", "tire", DroneBox);
            Add(entries, "fallingsign", "간판", "fall", "hydrant", FallingSign);
            Add(entries, "craneload", "크레인 짐", "fall", "duck", CraneLoad);
            Add(entries, "blanket", "이불", "fall", "monkey", Blanket);
            Add(entries, "bubblemachine", "비눗방울 기계", "obscure", "hydrant", BubbleMachine);
            Add(entries, "newspaper", "신문지 바람", "obscure", "chicken", Newspaper);
            Add(entries, "grillsmoke", "고깃집 연기", "obscure", "melon", GrillSmoke);
            Add(entries, "fireworks", "축제 폭죽", "obscure", "pigeonflock", Fireworks);
            Add(entries, "octopus", "문어", "obscure", "theft", Octopus);
            return entries;
        }

        // One failing model must not take the other entries down with it.
        private static void Add(List<VarietyEventPool.Entry> entries, string type, string label, string archetype, string candidate,
            Func<string, GameObject> build, bool beneficial = false)
        {
            try { entries.Add(EventArt.Entry(type, label, archetype, build(type), candidate, beneficial: beneficial)); }
            catch (Exception e)
            {
                Debug.LogException(e);
                context.Report.AppendLine($"Fall: {type} FAILED {e.GetType().Name}: {e.Message}");
            }
        }

        private static void InstallMash(EventPackContext ctx)
        {
            if (!ctx.Rider.TryGetComponent(out MashEscape mash)) mash = ctx.Rider.gameObject.AddComponent<MashEscape>();
            EditorUtility.SetDirty(mash);
        }

        private static Material M(string name, Color color) => EventArt.Mat("Fall_" + name, color);
        private static Transform T(Transform parent, string name, Vector3 position = default, Vector3? euler = null) => EventArt.Child(parent, name, position, euler);
        private static GameObject P(Transform parent, string name, Vector3 position, Vector3 scale, Material material,
            PrimitiveType shape = PrimitiveType.Cube, Vector3? euler = null) => EventArt.Part(parent, name, position, scale, material, shape, euler);
        private static GameObject Ball(Transform parent, string name, Vector3 position, Vector3 scale, Material material, Vector3? euler = null)
            => P(parent, name, position, scale, material, PrimitiveType.Sphere, euler);
        private static GameObject Rod(Transform parent, string name, Vector3 position, Vector3 scale, Material material, Vector3? euler = null)
            => P(parent, name, position, scale, material, PrimitiveType.Cylinder, euler);

        private static Transform ShadowDisc(Transform root, string name = "Shadow")
            => Rod(root, name, Vector3.zero, new Vector3(1f, 0.01f, 1f), M("Shadow", new Color(0.07f, 0.07f, 0.09f))).transform;

        private static FallDebris Debris(Transform root, string name, int count, Func<int, Material> material, Vector3 size,
            PrimitiveType shape = PrimitiveType.Cube, params (string, object)[] values)
        {
            var holder = T(root, name);
            var parts = new Transform[count];
            for (int i = 0; i < count; i++)
                parts[i] = P(holder, $"{name}_{i:00}", Vector3.zero, size * (0.75f + 0.5f * (i % 3) / 2f), material(i), shape).transform;
            var debris = root.gameObject.AddComponent<FallDebris>();
            debris.Configure(parts);
            if (values.Length > 0) EventArt.Set(debris, values);
            return debris;
        }

        private static Transform Star(Transform parent, string name, Vector3 position, float size, Material material)
        {
            var star = T(parent, name, position);
            P(star, "A", Vector3.zero, new Vector3(size, size, size * 0.3f), material);
            P(star, "B", Vector3.zero, new Vector3(size, size, size * 0.3f), material, euler: new Vector3(0f, 0f, 45f));
            return star;
        }

        // #49 ---------------------------------------------------------------------------------------------------
        private static GameObject Crow(string type)
        {
            var black = M("CrowBlack", new Color(0.06f, 0.06f, 0.08f));
            var beak = M("CrowBeak", new Color(0.25f, 0.24f, 0.22f));
            var white = M("White", new Color(0.95f, 0.95f, 0.93f));
            var nutBrown = M("Walnut", new Color(0.55f, 0.37f, 0.18f));
            var yellow = M("StarYellow", new Color(1f, 0.85f, 0.2f));
            var root = EventArt.Root(type);
            var crow = T(root.transform, "Crow", new Vector3(0f, 9f, 0f));
            crow.localScale = Vector3.one * 1.6f;
            Ball(crow, "Body", Vector3.zero, new Vector3(0.36f, 0.3f, 0.6f), black);
            Ball(crow, "Head", new Vector3(0f, 0.13f, 0.32f), Vector3.one * 0.26f, black);
            P(crow, "Beak", new Vector3(0f, 0.1f, 0.5f), new Vector3(0.08f, 0.07f, 0.2f), beak);
            P(crow, "Tail", new Vector3(0f, 0.02f, -0.38f), new Vector3(0.22f, 0.04f, 0.26f), black);
            for (int side = -1; side <= 1; side += 2)
                Ball(crow, "Eye", new Vector3(side * 0.1f, 0.18f, 0.42f), Vector3.one * 0.05f, white);
            var left = T(crow, "LeftWing", new Vector3(-0.14f, 0.06f, 0f));
            P(left, "Feathers", new Vector3(-0.32f, 0f, 0f), new Vector3(0.62f, 0.04f, 0.32f), black);
            var right = T(crow, "RightWing", new Vector3(0.14f, 0.06f, 0f));
            P(right, "Feathers", new Vector3(0.32f, 0f, 0f), new Vector3(0.62f, 0.04f, 0.32f), black);
            var nut = T(root.transform, "Walnut", new Vector3(0f, 8f, 0f));
            Ball(nut, "Shell", Vector3.zero, new Vector3(0.36f, 0.32f, 0.4f), nutBrown);
            P(nut, "Seam", Vector3.zero, new Vector3(0.38f, 0.04f, 0.42f), beak);
            var shadow = ShadowDisc(root.transform);
            var stars = T(root.transform, "Stars", new Vector3(0f, 2.3f, 0f));
            for (int i = 0; i < 5; i++)
            {
                float a = i * Mathf.PI * 2f / 5f;
                Star(stars, $"Star_{i}", new Vector3(Mathf.Cos(a) * 0.45f, Mathf.Sin(a * 2f) * 0.06f, Mathf.Sin(a) * 0.45f), 0.18f, yellow);
            }
            var shell = Debris(root.transform, "ShellBits", 6, i => i % 2 == 0 ? nutBrown : beak, Vector3.one * 0.12f);
            var hazard = root.AddComponent<CrowDropHazard>();
            EventArt.Set(hazard, ("crow", crow), ("leftWing", left), ("rightWing", right), ("nut", nut), ("shadow", shadow),
                ("stars", stars), ("shell", shell), ("triggerRadius", 14f), ("rearmSeconds", 14f));
            return EventArt.Save(root, type);
        }

        // #51 ---------------------------------------------------------------------------------------------------
        private static GameObject Flowerpot(string type)
        {
            var clay = M("Terracotta", new Color(0.78f, 0.38f, 0.2f));
            var leaf = M("Leaf", new Color(0.2f, 0.62f, 0.25f));
            var flower = M("FlowerPink", new Color(1f, 0.45f, 0.65f));
            var dirt = M("Dirt", new Color(0.3f, 0.2f, 0.12f));
            var concrete = M("Concrete", new Color(0.72f, 0.72f, 0.7f));
            var rail = M("RailGreen", new Color(0.18f, 0.35f, 0.3f));
            var root = EventArt.Root(type);
            Rod(root.transform, "Pole", new Vector3(1.5f, 2.5f, 0f), new Vector3(0.18f, 2.5f, 0.18f), concrete);
            P(root.transform, "Balcony", new Vector3(1.1f, 5f, 0f), new Vector3(1.4f, 0.14f, 2.2f), concrete);
            P(root.transform, "RailFront", new Vector3(0.42f, 5.4f, 0f), new Vector3(0.05f, 0.06f, 2.2f), rail);
            for (int i = -2; i <= 2; i++) P(root.transform, "RailBar", new Vector3(0.42f, 5.2f, i * 0.5f), new Vector3(0.05f, 0.4f, 0.05f), rail);
            var pots = new Transform[3];
            var shadows = new Transform[3];
            for (int i = 0; i < 3; i++)
            {
                pots[i] = T(root.transform, $"Pot_{i}", new Vector3(0.62f, 5.25f, (i - 1) * 0.7f));
                Rod(pots[i], "Clay", Vector3.zero, new Vector3(0.36f, 0.18f, 0.36f), clay);
                Ball(pots[i], "Plant", new Vector3(0f, 0.3f, 0f), new Vector3(0.42f, 0.38f, 0.42f), leaf);
                Ball(pots[i], "Bloom", new Vector3(0.08f, 0.48f, 0.05f), Vector3.one * 0.16f, flower);
                shadows[i] = ShadowDisc(root.transform, $"Shadow_{i}");
            }
            var helmet = T(root.transform, "Helmet", new Vector3(0f, 2.1f, 0f));
            Rod(helmet, "Clay", new Vector3(0f, 0.16f, 0f), new Vector3(0.6f, 0.16f, 0.6f), clay);
            Ball(helmet, "Plant", new Vector3(0f, 0.48f, 0f), new Vector3(0.55f, 0.5f, 0.55f), leaf);
            Ball(helmet, "Bloom", new Vector3(0.1f, 0.72f, 0.08f), Vector3.one * 0.2f, flower);
            P(helmet, "Leaf", new Vector3(0.3f, 0.5f, 0f), new Vector3(0.35f, 0.04f, 0.12f), leaf, euler: new Vector3(0f, 0f, 25f));
            var shards = Debris(root.transform, "Shards", 9, i => i < 5 ? clay : i < 7 ? dirt : leaf, Vector3.one * 0.14f);
            var hazard = root.AddComponent<FlowerpotHazard>();
            EventArt.Set(hazard, ("helmet", helmet), ("shards", shards), ("triggerRadius", 9f), ("rearmSeconds", 12f), ("alignOutward", true));
            SetArray(hazard, "pots", pots);
            SetArray(hazard, "shadows", shadows);
            return EventArt.Save(root, type);
        }

        // #54 ---------------------------------------------------------------------------------------------------
        private static GameObject RoofSnow(string type)
        {
            var snow = M("Snow", new Color(0.96f, 0.98f, 1f));
            var red = M("AwningRed", new Color(0.85f, 0.22f, 0.2f));
            var cream = M("AwningCream", new Color(0.98f, 0.94f, 0.82f));
            var post = M("PostGray", new Color(0.45f, 0.47f, 0.5f));
            var coal = M("Coal", new Color(0.05f, 0.05f, 0.05f));
            var carrot = M("Carrot", new Color(1f, 0.5f, 0.1f));
            var stick = M("Stick", new Color(0.4f, 0.25f, 0.12f));
            var root = EventArt.Root(type);
            Rod(root.transform, "Post", new Vector3(0.9f, 1.6f, -0.9f), new Vector3(0.12f, 1.6f, 0.12f), post);
            Rod(root.transform, "Post", new Vector3(0.9f, 1.6f, 0.9f), new Vector3(0.12f, 1.6f, 0.12f), post);
            var awning = T(root.transform, "Awning", new Vector3(-0.1f, 3.25f, 0f), new Vector3(0f, 0f, 12f));
            for (int i = 0; i < 5; i++) P(awning, "Stripe", new Vector3(0f, 0f, -0.8f + i * 0.4f), new Vector3(2.2f, 0.1f, 0.4f), i % 2 == 0 ? red : cream);
            for (int i = 0; i < 5; i++) P(awning, "Icicle", new Vector3(-1.1f, -0.2f, -0.8f + i * 0.4f), new Vector3(0.06f, 0.35f + (i % 2) * 0.15f, 0.06f), snow);
            var mound = T(awning, "Mound", new Vector3(0f, 0.25f, 0f));
            Ball(mound, "Lump", new Vector3(0.2f, 0f, -0.3f), new Vector3(1.2f, 0.45f, 1f), snow);
            Ball(mound, "Lump", new Vector3(-0.3f, 0.05f, 0.4f), new Vector3(1.1f, 0.5f, 0.9f), snow);
            Ball(mound, "Lump", new Vector3(-0.1f, 0.15f, 0f), new Vector3(0.9f, 0.5f, 0.8f), snow);
            var snowball = T(root.transform, "Snowball", new Vector3(-0.5f, 3f, 0f));
            Ball(snowball, "Clump", Vector3.zero, new Vector3(1.4f, 1.1f, 1.3f), snow);
            Ball(snowball, "Clump", new Vector3(0.3f, 0.3f, 0.2f), Vector3.one * 0.7f, snow);
            var man = T(root.transform, "Snowman", new Vector3(-0.5f, 0f, 0f));
            Ball(man, "Bottom", new Vector3(0f, 0.72f, 0f), Vector3.one * 1.5f, snow);
            Ball(man, "Middle", new Vector3(0f, 1.62f, 0f), Vector3.one * 1.18f, snow);
            Ball(man, "Head", new Vector3(0f, 2.38f, 0f), Vector3.one * 0.82f, snow);
            for (int side = -1; side <= 1; side += 2)
            {
                Ball(man, "Eye", new Vector3(side * 0.14f, 2.48f, 0.35f), Vector3.one * 0.1f, coal);
                P(man, "Arm", new Vector3(side * 0.85f, 1.75f, 0f), new Vector3(0.75f, 0.06f, 0.06f), stick, euler: new Vector3(0f, 0f, side * 25f));
            }
            Rod(man, "Nose", new Vector3(0f, 2.38f, 0.5f), new Vector3(0.09f, 0.16f, 0.09f), carrot, new Vector3(90f, 0f, 0f));
            for (int i = 0; i < 3; i++) Ball(man, "Button", new Vector3(0f, 1.45f + i * 0.22f, 0.56f - Mathf.Abs(i - 1) * 0.03f), Vector3.one * 0.1f, coal);
            Rod(man, "Scarf", new Vector3(0f, 2.02f, 0f), new Vector3(0.92f, 0.07f, 0.92f), red);
            var shadow = ShadowDisc(root.transform);
            var lumps = Debris(root.transform, "Lumps", 9, i => snow, Vector3.one * 0.32f, PrimitiveType.Sphere, ("spread", 3.5f), ("lift", 5f));
            var hazard = root.AddComponent<RoofSnowHazard>();
            EventArt.Set(hazard, ("mound", mound), ("snowball", snowball), ("snowman", man), ("shadow", shadow), ("lumps", lumps),
                ("dropPoint", new Vector3(-0.6f, 0f, 0f)), ("triggerRadius", 2.4f), ("rearmSeconds", 10f), ("alignOutward", true));
            return EventArt.Save(root, type);
        }

        // #55 ---------------------------------------------------------------------------------------------------
        private static GameObject DroneBox(string type)
        {
            var body = M("DroneBody", new Color(0.2f, 0.22f, 0.25f));
            var rotor = M("RotorGray", new Color(0.75f, 0.78f, 0.8f));
            var mint = M("DroneMint", new Color(0.47f, 0.87f, 0.78f));
            var led = M("LedRed", new Color(1f, 0.15f, 0.1f));
            var card = M("Cardboard", new Color(0.72f, 0.52f, 0.32f));
            var tape = M("Tape", new Color(0.86f, 0.74f, 0.5f));
            var label = M("LabelRed", new Color(0.85f, 0.2f, 0.2f));
            var root = EventArt.Root(type);
            var drone = T(root.transform, "Drone", new Vector3(0f, 6f, 0f));
            P(drone, "Body", Vector3.zero, new Vector3(0.75f, 0.2f, 0.75f), body);
            P(drone, "Stripe", new Vector3(0f, 0.11f, 0f), new Vector3(0.5f, 0.03f, 0.5f), mint);
            Ball(drone, "Led", new Vector3(0f, 0f, 0.4f), Vector3.one * 0.1f, led);
            var rotors = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                float a = (45f + i * 90f) * Mathf.Deg2Rad;
                var end = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.75f;
                P(drone, "Arm", end * 0.5f, new Vector3(0.08f, 0.06f, 0.75f), body, euler: new Vector3(0f, 90f - (45f + i * 90f), 0f));
                rotors[i] = T(drone, $"Rotor_{i}", end + Vector3.up * 0.1f);
                P(rotors[i], "Blade", Vector3.zero, new Vector3(0.7f, 0.02f, 0.1f), rotor);
                P(rotors[i], "Blade", Vector3.zero, new Vector3(0.1f, 0.02f, 0.7f), rotor);
            }
            var box = T(drone, "Box", new Vector3(0f, -2.35f, 0f));
            P(box, "Carton", new Vector3(0f, 1.1f, 0f), new Vector3(1.5f, 2.2f, 1.5f), card);
            P(box, "TapeTop", new Vector3(0f, 2.21f, 0f), new Vector3(0.3f, 0.02f, 1.52f), tape);
            P(box, "TapeSide", new Vector3(0f, 1.6f, 0f), new Vector3(1.52f, 0.25f, 1.52f), tape);
            P(box, "Label", new Vector3(0.3f, 0.9f, 0.76f), new Vector3(0.5f, 0.35f, 0.02f), label);
            var shadow = ShadowDisc(root.transform);
            var flaps = Debris(root.transform, "Flaps", 6, i => i < 4 ? card : tape, new Vector3(0.75f, 0.04f, 0.6f), PrimitiveType.Cube, ("lift", 6f));
            var hazard = root.AddComponent<DroneBoxHazard>();
            EventArt.Set(hazard, ("drone", drone), ("box", box), ("shadow", shadow), ("flaps", flaps), ("triggerRadius", 16f), ("rearmSeconds", 14f));
            SetArray(hazard, "rotors", rotors);
            return EventArt.Save(root, type);
        }

        // #52 ---------------------------------------------------------------------------------------------------
        private static GameObject FallingSign(string type)
        {
            var post = M("PostGray", new Color(0.45f, 0.47f, 0.5f));
            var frame = M("SignFrame", new Color(0.18f, 0.18f, 0.22f));
            var face = M("SignYellow", new Color(1f, 0.82f, 0.25f));
            var red = M("SignRed", new Color(0.86f, 0.2f, 0.18f));
            var root = EventArt.Root(type);
            Rod(root.transform, "Post", new Vector3(0f, 2.2f, 0f), new Vector3(0.16f, 2.2f, 0.16f), post);
            P(root.transform, "Arm", new Vector3(0f, 4.35f, 1.4f), new Vector3(0.1f, 0.1f, 2.8f), post);
            var sign = T(root.transform, "Sign", new Vector3(0f, 4.25f, 1.75f));
            P(sign, "Frame", new Vector3(0f, -0.65f, 0f), new Vector3(0.14f, 1.08f, 2.68f), frame);
            P(sign, "Face", new Vector3(0f, -0.65f, 0f), new Vector3(0.16f, 0.92f, 2.5f), face);
            for (int side = -1; side <= 1; side += 2)
            {
                Rod(sign, "Badge", new Vector3(side * 0.085f, -0.65f, 0.75f), new Vector3(0.62f, 0.01f, 0.62f), red, new Vector3(0f, 0f, 90f));
                P(sign, "Bar", new Vector3(side * 0.085f, -0.5f, -0.4f), new Vector3(0.01f, 0.16f, 1.2f), red);
                P(sign, "Bar", new Vector3(side * 0.085f, -0.82f, -0.4f), new Vector3(0.01f, 0.12f, 0.9f), frame);
                Rod(sign, "Chain", new Vector3(0f, 0.03f, side * 0.9f), new Vector3(0.03f, 0.1f, 0.03f), frame);
            }
            var wall = sign.gameObject.AddComponent<BoxCollider>();
            wall.center = new Vector3(0f, -0.65f, 0f);
            wall.size = new Vector3(0.3f, 1f, 2.6f);
            wall.enabled = false;
            var hazard = root.AddComponent<FallingSignHazard>();
            EventArt.Set(hazard, ("sign", sign), ("wall", wall), ("triggerRadius", 9f), ("rearmSeconds", 14f));
            return EventArt.Save(root, type);
        }

        // #53 ---------------------------------------------------------------------------------------------------
        private static GameObject CraneLoad(string type)
        {
            var yellow = M("CraneYellow", new Color(1f, 0.75f, 0.1f));
            var black = M("CraneBlack", new Color(0.1f, 0.1f, 0.1f));
            var steel = M("Steel", new Color(0.5f, 0.52f, 0.55f));
            var concrete = M("Concrete", new Color(0.72f, 0.72f, 0.7f));
            var brick = M("Brick", new Color(0.72f, 0.28f, 0.2f));
            var brick2 = M("BrickDark", new Color(0.6f, 0.22f, 0.16f));
            var wood = M("Pallet", new Color(0.6f, 0.45f, 0.28f));
            const float rope = 7.9f;
            var root = EventArt.Root(type);
            var mast = T(root.transform, "Mast", new Vector3(4.7f, 0f, 0f));
            P(mast, "Base", new Vector3(0f, 0.25f, 0f), new Vector3(1.6f, 0.5f, 1.6f), concrete);
            P(mast, "Tower", new Vector3(0f, 4.8f, 0f), new Vector3(0.7f, 9.2f, 0.7f), yellow);
            for (int i = 0; i < 6; i++)
                for (int side = -1; side <= 1; side += 2)
                    P(mast, "Brace", new Vector3(0f, 1.2f + i * 1.45f, side * 0.36f), new Vector3(0.9f, 0.08f, 0.03f), black, euler: new Vector3(0f, 0f, 35f));
            P(mast, "CounterJib", new Vector3(1f, 9.3f, 0f), new Vector3(2f, 0.3f, 0.35f), yellow);
            P(mast, "Counterweight", new Vector3(1.6f, 8.9f, 0f), new Vector3(0.9f, 0.7f, 0.8f), concrete);
            P(mast, "Cab", new Vector3(-0.6f, 8.7f, 0f), new Vector3(0.6f, 0.6f, 0.7f), steel);
            var jib = T(root.transform, "Jib", new Vector3(4.7f, 9.3f, 0f));
            jib.localScale = new Vector3(5.7f, 1f, 1f);
            P(jib, "Beam", new Vector3(-0.5f, 0f, 0f), new Vector3(1f, 0.4f, 0.4f), yellow);
            var pivot = T(root.transform, "Pivot", new Vector3(0f, 9.1f, 0f));
            P(pivot, "Trolley", new Vector3(0f, 0.05f, 0f), new Vector3(0.6f, 0.25f, 0.5f), steel);
            Rod(pivot, "Rope", new Vector3(0f, -rope * 0.5f, 0f), new Vector3(0.05f, rope * 0.5f, 0.05f), black);
            var load = T(pivot, "Load", new Vector3(0f, -rope, 0f));
            P(load, "Hook", new Vector3(0f, -0.05f, 0f), new Vector3(0.2f, 0.15f, 0.2f), steel);
            P(load, "Pallet", new Vector3(0f, -0.78f, 0f), new Vector3(1.5f, 0.14f, 1.2f), wood);
            for (int y = 0; y < 2; y++)
                for (int x = -1; x <= 1; x++)
                    for (int z = 0; z < 2; z++)
                        P(load, "Brick", new Vector3(x * 0.48f, -0.58f + y * 0.26f, -0.28f + z * 0.56f), new Vector3(0.46f, 0.24f, 0.54f), (x + y + z) % 2 == 0 ? brick : brick2);
            var hazard = root.AddComponent<CraneLoadHazard>();
            EventArt.Set(hazard, ("mast", mast), ("jib", jib), ("pivot", pivot), ("load", load), ("triggerRadius", 30f), ("rearmSeconds", 2.5f), ("alignOutward", true));
            return EventArt.Save(root, type);
        }

        // #56 ---------------------------------------------------------------------------------------------------
        private static GameObject Blanket(string type)
        {
            var cloth = M("BlanketRed", new Color(0.86f, 0.33f, 0.38f));
            var cream = M("BlanketCream", new Color(0.98f, 0.86f, 0.55f));
            var pole = M("PostGray", new Color(0.45f, 0.47f, 0.5f));
            var peg = M("Pallet", new Color(0.6f, 0.45f, 0.28f));
            var root = EventArt.Root(type);
            for (int side = -1; side <= 1; side += 2) Rod(root.transform, "Pole", new Vector3(side * 1.3f, 1.1f, 0f), new Vector3(0.06f, 1.1f, 0.06f), pole);
            Rod(root.transform, "Line", new Vector3(0f, 2.18f, 0f), new Vector3(0.025f, 1.3f, 0.025f), pole, new Vector3(0f, 0f, 90f));
            var blanket = T(root.transform, "Blanket", new Vector3(0f, 2.15f, 0f));
            P(blanket, "Cloth", new Vector3(0f, -0.7f, 0f), new Vector3(2f, 1.4f, 0.05f), cloth);
            for (int i = 0; i < 2; i++) P(blanket, "Band", new Vector3(0f, -0.35f - i * 0.7f, 0f), new Vector3(2.02f, 0.14f, 0.06f), cream);
            for (int x = 0; x < 4; x++)
                for (int face = -1; face <= 1; face += 2)
                    Ball(blanket, "Dot", new Vector3(-0.75f + x * 0.5f, -0.7f, face * 0.03f), new Vector3(0.18f, 0.18f, 0.06f), cream);
            for (int side = -1; side <= 1; side += 2) P(blanket, "Peg", new Vector3(side * 0.7f, 0f, 0f), new Vector3(0.06f, 0.16f, 0.08f), peg);
            var drape = T(root.transform, "Drape", new Vector3(0f, 0f, 2f));
            Ball(drape, "Hood", new Vector3(0f, 1.75f, 0f), new Vector3(1.25f, 1.1f, 1.25f), cloth);
            Rod(drape, "Sheet", new Vector3(0f, 1.05f, 0f), new Vector3(1.3f, 0.7f, 1.3f), cloth);
            Rod(drape, "Band", new Vector3(0f, 1.3f, 0f), new Vector3(1.32f, 0.07f, 1.32f), cream);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 2f / 8f;
                Ball(drape, "Hem", new Vector3(Mathf.Cos(a) * 0.62f, 0.38f, Mathf.Sin(a) * 0.62f), new Vector3(0.42f, 0.3f, 0.42f), cloth);
                Ball(drape, "Dot", new Vector3(Mathf.Cos(a) * 0.6f, 1.75f, Mathf.Sin(a) * 0.6f), new Vector3(0.16f, 0.16f, 0.16f), cream);
            }
            var hazard = root.AddComponent<BlanketHazard>();
            EventArt.Set(hazard, ("blanket", blanket), ("drape", drape), ("triggerRadius", 9f), ("rearmSeconds", 12f));
            return EventArt.Save(root, type);
        }

        // #58 ---------------------------------------------------------------------------------------------------
        private static GameObject BubbleMachine(string type)
        {
            var pink = M("MachinePink", new Color(1f, 0.55f, 0.75f));
            var gray = M("PostGray", new Color(0.45f, 0.47f, 0.5f));
            var cyan = M("BubbleCyan", new Color(0.7f, 0.95f, 1f));
            var tints = new[] { cyan, M("BubblePink", new Color(1f, 0.85f, 0.96f)), M("BubbleLilac", new Color(0.86f, 0.82f, 1f)) };
            var root = EventArt.Root(type);
            P(root.transform, "Stand", new Vector3(0f, 0.3f, 0f), new Vector3(0.4f, 0.6f, 0.4f), gray);
            P(root.transform, "Machine", new Vector3(0f, 0.82f, 0f), new Vector3(0.7f, 0.45f, 0.55f), pink);
            Rod(root.transform, "Ring", new Vector3(0f, 0.85f, 0.3f), new Vector3(0.42f, 0.03f, 0.42f), cyan, new Vector3(90f, 0f, 0f));
            P(root.transform, "Handle", new Vector3(0f, 1.1f, 0f), new Vector3(0.4f, 0.06f, 0.08f), gray);
            var nozzle = T(root.transform, "Nozzle", new Vector3(0f, 0.85f, 0.35f));
            var bubbles = new Transform[12];
            for (int i = 0; i < bubbles.Length; i++)
                bubbles[i] = Ball(root.transform, $"Bubble_{i:00}", new Vector3(0f, 1f, 0.5f), Vector3.one * (0.25f + (i % 4) * 0.1f), tints[i % 3]).transform;
            var hazard = root.AddComponent<BubbleMachineHazard>();
            EventArt.Set(hazard, ("nozzle", nozzle), ("rearmSeconds", 9f));
            SetArray(hazard, "bubbles", bubbles);
            return EventArt.Save(root, type);
        }

        // #59 ---------------------------------------------------------------------------------------------------
        private static GameObject Newspaper(string type)
        {
            var paper = M("Newsprint", new Color(0.93f, 0.92f, 0.87f));
            var ink = M("Ink", new Color(0.15f, 0.15f, 0.17f));
            var photo = M("PhotoGray", new Color(0.55f, 0.56f, 0.58f));
            var twine = M("Twine", new Color(0.55f, 0.4f, 0.22f));
            var root = EventArt.Root(type);
            P(root.transform, "Bundle", new Vector3(0.9f, 0.18f, 0f), new Vector3(0.5f, 0.36f, 0.65f), photo);
            P(root.transform, "Twine", new Vector3(0.9f, 0.18f, 0f), new Vector3(0.52f, 0.38f, 0.04f), twine);
            P(root.transform, "Twine", new Vector3(0.9f, 0.18f, 0f), new Vector3(0.04f, 0.38f, 0.67f), twine);
            var sheets = new Transform[6];
            for (int i = 0; i < sheets.Length; i++)
            {
                sheets[i] = T(root.transform, $"Sheet_{i}", new Vector3(0.9f + (i % 2) * 0.05f, 0.38f + i * 0.015f, (i % 3 - 1) * 0.04f), new Vector3(0f, i * 25f, 0f));
                P(sheets[i], "Page", Vector3.zero, new Vector3(0.6f, 0.012f, 0.8f), paper);
                P(sheets[i], "Head", new Vector3(0f, 0.008f, 0.3f), new Vector3(0.55f, 0.006f, 0.1f), ink);
                P(sheets[i], "Photo", new Vector3(-0.12f, 0.008f, 0f), new Vector3(0.25f, 0.006f, 0.25f), photo);
            }
            var hazard = root.AddComponent<NewspaperGustHazard>();
            EventArt.Set(hazard, ("triggerRadius", 8f), ("rearmSeconds", 12f), ("alignOutward", true));
            SetArray(hazard, "sheets", sheets);
            return EventArt.Save(root, type);
        }

        // #60 ---------------------------------------------------------------------------------------------------
        private static GameObject GrillSmoke(string type)
        {
            var black = M("GrillBlack", new Color(0.08f, 0.08f, 0.09f));
            var steel = M("Steel", new Color(0.5f, 0.52f, 0.55f));
            var coal = M("CoalRed", new Color(1f, 0.25f, 0.1f));
            var ember = M("Ember", new Color(1f, 0.6f, 0.15f));
            var meat = M("Meat", new Color(0.55f, 0.25f, 0.15f));
            var smoke = M("Smoke", new Color(0.62f, 0.62f, 0.6f));
            var smokeLight = M("SmokeLight", new Color(0.8f, 0.8f, 0.78f));
            var root = EventArt.Root(type);
            Rod(root.transform, "Drum", new Vector3(0.6f, 0.85f, 0f), new Vector3(0.75f, 0.5f, 0.75f), black, new Vector3(90f, 0f, 0f));
            P(root.transform, "Grate", new Vector3(0.6f, 1.12f, 0f), new Vector3(0.6f, 0.04f, 0.95f), steel);
            for (int i = 0; i < 6; i++) P(root.transform, "Coal", new Vector3(0.45f + (i % 3) * 0.15f, 1.16f, -0.3f + (i / 3) * 0.6f), new Vector3(0.14f, 0.08f, 0.14f), i % 2 == 0 ? coal : ember);
            for (int side = -1; side <= 1; side += 2) P(root.transform, "Skewer", new Vector3(0.6f, 1.2f, side * 0.15f), new Vector3(0.62f, 0.06f, 0.08f), meat);
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    Rod(root.transform, "Leg", new Vector3(0.6f + x * 0.25f, 0.3f, z * 0.35f), new Vector3(0.05f, 0.3f, 0.05f), steel);
            var vent = T(root.transform, "Vent", new Vector3(0.6f, 1.2f, 0f));
            var puffs = new Transform[10];
            for (int i = 0; i < puffs.Length; i++)
                puffs[i] = Ball(root.transform, $"Puff_{i:00}", new Vector3(0.6f, 1.6f, 0f), Vector3.one * (0.7f + (i % 3) * 0.25f), i % 2 == 0 ? smoke : smokeLight).transform;
            var hazard = root.AddComponent<GrillSmokeHazard>();
            EventArt.Set(hazard, ("vent", vent), ("rearmSeconds", 4f), ("alignOutward", true));
            SetArray(hazard, "puffs", puffs);
            return EventArt.Save(root, type);
        }

        // #61 ---------------------------------------------------------------------------------------------------
        private static GameObject Fireworks(string type)
        {
            var red = M("CrateRed", new Color(0.8f, 0.15f, 0.15f));
            var gold = M("Gold", new Color(1f, 0.8f, 0.25f));
            var dark = M("TubeDark", new Color(0.15f, 0.15f, 0.18f));
            var spark = new[] { M("SparkRed", new Color(1f, 0.3f, 0.4f)), M("SparkBlue", new Color(0.3f, 0.8f, 1f)), gold, M("SparkGreen", new Color(0.4f, 1f, 0.5f)), M("White", new Color(0.95f, 0.95f, 0.93f)) };
            var root = EventArt.Root(type);
            var launcher = T(root.transform, "Launcher", new Vector3(4.3f, 0f, 0f));
            P(launcher, "Crate", new Vector3(0f, 0.3f, 0f), new Vector3(0.9f, 0.6f, 0.9f), red);
            P(launcher, "Trim", new Vector3(0f, 0.62f, 0f), new Vector3(0.95f, 0.06f, 0.95f), gold);
            for (int i = 0; i < 6; i++) Rod(launcher, "Tube", new Vector3(-0.25f + (i % 3) * 0.25f, 0.78f, i < 3 ? -0.18f : 0.18f), new Vector3(0.15f, 0.16f, 0.15f), dark);
            var rockets = new Transform[3];
            for (int i = 0; i < rockets.Length; i++)
            {
                rockets[i] = T(launcher, $"Rocket_{i}", new Vector3(-0.25f + i * 0.25f, 1f, -0.18f));
                Rod(rockets[i], "Body", Vector3.zero, new Vector3(0.12f, 0.18f, 0.12f), spark[i]);
                Ball(rockets[i], "Tip", new Vector3(0f, 0.22f, 0f), Vector3.one * 0.12f, gold);
                P(rockets[i], "Fin", new Vector3(0f, -0.15f, 0f), new Vector3(0.24f, 0.06f, 0.02f), dark);
            }
            var sparksA = Debris(root.transform, "SparksA", 14, i => spark[i % spark.Length], Vector3.one * 0.22f, PrimitiveType.Sphere, ("spread", 7f), ("lift", 3f), ("gravity", 5f), ("seconds", 1.4f));
            var sparksB = Debris(root.transform, "SparksB", 14, i => spark[(i + 2) % spark.Length], Vector3.one * 0.22f, PrimitiveType.Sphere, ("spread", 7f), ("lift", 3f), ("gravity", 5f), ("seconds", 1.4f));
            var hazard = root.AddComponent<FireworksHazard>();
            EventArt.Set(hazard, ("launcher", launcher), ("triggerRadius", 11f), ("rearmSeconds", 14f), ("alignOutward", true));
            SetArray(hazard, "rockets", rockets);
            SetArray(hazard, "sparks", new UnityEngine.Object[] { sparksA, sparksB });
            return EventArt.Save(root, type);
        }

        // #62 ---------------------------------------------------------------------------------------------------
        private static GameObject Octopus(string type)
        {
            var skin = M("OctopusSkin", new Color(0.78f, 0.27f, 0.42f));
            var white = M("White", new Color(0.95f, 0.95f, 0.93f));
            var pupil = M("Coal", new Color(0.05f, 0.05f, 0.05f));
            var glass = M("TankGlass", new Color(0.55f, 0.8f, 0.9f));
            var water = M("TankWater", new Color(0.25f, 0.55f, 0.75f));
            var dark = M("TubeDark", new Color(0.15f, 0.15f, 0.18f));
            var orange = M("FishOrange", new Color(1f, 0.55f, 0.15f));
            var root = EventArt.Root(type);
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    Rod(root.transform, "Leg", new Vector3(x * 0.55f, 0.35f, z * 0.3f), new Vector3(0.06f, 0.35f, 0.06f), dark);
            P(root.transform, "Shelf", new Vector3(0f, 0.72f, 0f), new Vector3(1.3f, 0.08f, 0.8f), dark);
            P(root.transform, "Tank", new Vector3(0f, 1.1f, 0f), new Vector3(1.2f, 0.7f, 0.7f), glass);
            P(root.transform, "Water", new Vector3(0f, 1.44f, 0f), new Vector3(1.18f, 0.04f, 0.68f), water);
            P(root.transform, "FishSign", new Vector3(0f, 1.9f, 0f), new Vector3(0.7f, 0.3f, 0.05f), orange);
            var octopus = T(root.transform, "Octopus", new Vector3(0f, 1.5f, 0f));
            Ball(octopus, "Head", new Vector3(0f, 0.28f, 0f), new Vector3(0.5f, 0.6f, 0.5f), skin);
            for (int side = -1; side <= 1; side += 2)
            {
                Ball(octopus, "Eye", new Vector3(side * 0.12f, 0.2f, 0.21f), new Vector3(0.14f, 0.14f, 0.08f), white);
                Ball(octopus, "Pupil", new Vector3(side * 0.12f, 0.19f, 0.25f), new Vector3(0.06f, 0.08f, 0.04f), pupil);
            }
            var arms = new Transform[8];
            for (int i = 0; i < arms.Length; i++)
            {
                float a = i * 360f / arms.Length;
                arms[i] = T(octopus, $"Arm_{i}", Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0.02f, 0.15f), new Vector3(0f, a, 0f));
                P(arms[i], "Limb", new Vector3(0f, -0.04f, 0.25f), new Vector3(0.1f, 0.25f, 0.1f), skin, PrimitiveType.Capsule, new Vector3(90f, 0f, 0f));
            }
            var hazard = root.AddComponent<OctopusHazard>();
            EventArt.Set(hazard, ("octopus", octopus), ("triggerRadius", 6f), ("rearmSeconds", 12f));
            SetArray(hazard, "arms", arms);
            return EventArt.Save(root, type);
        }

        private static void SetArray(Component component, string field, UnityEngine.Object[] values)
        {
            var data = new SerializedObject(component);
            var array = data.FindProperty(field) ?? throw new InvalidOperationException($"{component.GetType().Name} has no field {field}");
            array.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
