using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // events-trial pack Day: whole-day effects (list #88-96) and vehicles (#84 후진 트럭, #86 급정거 버스, #87 견인차).
    // Pool entries: the three vehicles and the film crowd that the film-shoot day (#96) multiplies. The day effects are not
    // pool events: their prefabs and the DayEffectSet asset are rebuilt here, and a "DayEffects" object (director, banner,
    // lane link) is added next to the HazardPlanner once and re-wired on every run. Every number here is a test value.
    public static class EventPackDay
    {
        private const string SetPath = "Assets/_Game/Settings/DayEffectSet.asset";
        private const string LinkPath = "Assets/_Game/Settings/TrafficLaneLink.asset";
        private const string TruckModel = "Assets/_Game/Art/Modeling/Objects/Car_Truck.fbx";
        private const string BusPrefab = "Assets/_Game/Prefabs/Traffic/Bus.prefab";
        private const string CelebrityPrefab = "Assets/_Game/Prefabs/Hazards/CelebrityCrowd.prefab";
        private const string CardPath = "Assets/_Game/Art/UI/RoundedCard.png";
        private const float TruckScale = 5.2f;

        public static IEnumerable<VarietyEventPool.Entry> Build(EventPackContext ctx)
        {
            var link = LoadOrCreate<TrafficLaneLink>(LinkPath);
            var entries = new List<VarietyEventPool.Entry>();
            void Add(string type, string label, string archetype, string candidate, float weight, Func<GameObject> make)
            {
                try { entries.Add(EventArt.Entry(type, label, archetype, make(), candidate, 1, weight)); }
                catch (Exception e) { ctx.Report.AppendLine($"Day: {type} FAILED {e.GetType().Name}: {e.Message}"); Debug.LogException(e); }
            }
            Add("reverse_truck", "후진 트럭", "vehicle", "chicken", 1f, ReverseTruck);
            Add("brake_bus", "급정거 버스", "vehicle", "tire", 0.8f, () => Bus(link));
            Add("tow_truck", "견인차", "vehicle", "chicken", 1f, TowTruck);
            // Rare on ordinary days; the film-shoot day raises it by its type bias.
            Add("film_crowd", "연예인 촬영 현장", "day", "celebrity", 0.02f, FilmCrowd);

            var set = LoadOrCreate<DayEffectSet>(SetPath);
            set.Configure(Effects(), 0f, 1, 3f);
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssetIfDirty(set);
            ctx.Report.AppendLine($"Day: {set.Effects.Length} day effects ({string.Join(", ", set.Effects.Select(e => e.id))}); {Wire(ctx, set, link)}");
            ReportBiasTypes(ctx, set);
            return entries;
        }

        // ---------- vehicles ----------

        private static GameObject ReverseTruck()
        {
            var root = EventArt.Root("reverse_truck");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(ObjectModelInstaller.LoadModel(TruckModel), root.transform);
            model.name = "Model";
            model.transform.localScale = Vector3.one * TruckScale;
            // Renderers report bounds only while active; the root holds nothing that wakes up yet.
            root.SetActive(true);
            var bounds = LocalBounds(root);
            // Centre the model on the root so the bumpers sit at +-half length.
            model.transform.localPosition = new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);
            bounds = LocalBounds(root);
            root.SetActive(false);
            var box = root.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size;
            Kinematic(root, 2500f);
            var lamp = Glow("Day_ReverseLamp", new Color(1f, 0.95f, 0.8f), 3f);
            var lights = new[] { -1f, 1f }.Select(side => EventArt.Part(root.transform, "ReverseLight", new Vector3(side * (bounds.extents.x - 0.25f), 0.75f, bounds.min.z - 0.03f),
                new Vector3(0.3f, 0.18f, 0.06f), lamp).GetComponent<Renderer>()).ToArray();
            foreach (var light in lights) light.enabled = false;
            var roof = EventArt.Child(root.transform, "Roof", new Vector3(0f, bounds.max.y, bounds.min.z + bounds.size.z * 0.3f));
            var truck = root.AddComponent<ReversingTruckHazard>();
            SetArray(truck, "reverseLights", lights);
            EventArt.Set(truck, ("roof", roof), ("halfWidth", bounds.extents.x), ("halfLength", bounds.extents.z));
            return EventArt.Save(root, "reverse_truck");
        }

        private static GameObject Bus(TrafficLaneLink link) => EventArt.Variant(BusPrefab, "brake_bus", bus =>
        {
            var car = bus.GetComponent<TrafficCar>();
            var data = new SerializedObject(car);
            var body = data.FindProperty("bodyRenderer").objectReferenceValue as Renderer;
            var brake = data.FindProperty("brakeLights").objectReferenceValue as Renderer;
            UnityEngine.Object.DestroyImmediate(car);
            var box = bus.GetComponent<BoxCollider>();
            var wake = Emitter(bus.transform, "Wake", new Vector3(0f, 1.1f, box.center.z - box.size.z * 0.5f - 0.4f), new Vector3(0f, 180f, 0f), 300);
            var main = wake.main;
            main.startLifetime = 0.5f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.07f);
            main.startColor = new Color(0.92f, 0.97f, 1f);
            var shape = wake.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(box.size.x * 0.8f, 1.6f, 0.1f);
            var emission = wake.emission;
            emission.rateOverTime = 0f;
            Stretch(wake, 0.12f);
            var hazard = bus.AddComponent<SuddenBrakeBusHazard>();
            EventArt.Set(hazard, ("lanes", link), ("bodyRenderer", body), ("brakeLights", brake), ("wake", wake));
        });

        private static GameObject TowTruck()
        {
            var root = EventArt.Root("tow_truck");
            var t = root.transform;
            var yellow = EventArt.Mat("Day_TowYellow", new Color(0.98f, 0.76f, 0.12f));
            var dark = EventArt.Mat("Day_TowDark", new Color(0.18f, 0.19f, 0.21f));
            var steel = EventArt.Mat("Day_TowSteel", new Color(0.55f, 0.57f, 0.6f));
            var glass = EventArt.Mat("Day_TowGlass", new Color(0.35f, 0.5f, 0.62f));
            var hookPaint = EventArt.Mat("Day_TowHook", new Color(0.92f, 0.36f, 0.12f));
            EventArt.Part(t, "Cab", new Vector3(0f, 1.3f, 1.55f), new Vector3(2f, 1.7f, 1.7f), yellow);
            EventArt.Part(t, "Windshield", new Vector3(0f, 1.65f, 2.41f), new Vector3(1.7f, 0.7f, 0.04f), glass);
            EventArt.Part(t, "Chassis", new Vector3(0f, 0.6f, 0f), new Vector3(1.9f, 0.4f, 5f), dark);
            EventArt.Part(t, "Bed", new Vector3(0f, 0.95f, -1f), new Vector3(2f, 0.3f, 2.9f), yellow);
            foreach (var z in new[] { 1.6f, -1.6f })
                foreach (var x in new[] { -0.95f, 0.95f })
                    EventArt.Part(t, "Wheel", new Vector3(x, 0.42f, z), new Vector3(0.84f, 0.12f, 0.84f), dark, PrimitiveType.Cylinder, new Vector3(0f, 0f, 90f));
            EventArt.Part(t, "Boom", new Vector3(0f, 1.75f, -2.05f), new Vector3(0.28f, 0.28f, 2.5f), steel, PrimitiveType.Cube, new Vector3(36f, 0f, 0f));
            EventArt.Part(t, "Cable", new Vector3(0f, 2.2f, -3.07f), new Vector3(0.05f, 0.45f, 0.05f), dark);
            var hook = EventArt.Child(t, "Hook", new Vector3(0f, 1.9f, -3.07f));
            EventArt.Part(hook, "HookBlock", Vector3.zero, new Vector3(0.3f, 0.22f, 0.22f), hookPaint);
            EventArt.Part(hook, "HookCurve", new Vector3(0f, -0.18f, 0.06f), new Vector3(0.08f, 0.22f, 0.08f), hookPaint);
            EventArt.Part(t, "BeaconBase", new Vector3(0f, 2.2f, 1.55f), new Vector3(0.6f, 0.08f, 0.3f), dark);
            var beacon = EventArt.Part(t, "Beacon", new Vector3(0f, 2.33f, 1.55f), new Vector3(0.5f, 0.18f, 0.25f), Glow("Day_TowBeacon", new Color(1f, 0.6f, 0.05f), 4f)).GetComponent<Renderer>();
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 1.15f, 0.05f);
            box.size = new Vector3(2f, 1.9f, 5f);
            Kinematic(root, 2200f);
            var tow = root.AddComponent<TowTruckHazard>();
            EventArt.Set(tow, ("beacon", beacon), ("hook", hook), ("halfWidth", 1f), ("halfLength", 2.5f));
            return EventArt.Save(root, "tow_truck");
        }

        // The team's celebrity gathering with a film crew around it (camera on a tripod, reflector, boom microphone).
        private static GameObject FilmCrowd() => EventArt.Variant(CelebrityPrefab, "film_crowd", crowd =>
        {
            var black = EventArt.Mat("Day_FilmBlack", new Color(0.1f, 0.1f, 0.11f));
            var white = EventArt.Mat("Day_FilmWhite", new Color(0.95f, 0.95f, 0.92f));
            var silver = EventArt.Mat("Day_FilmSilver", new Color(0.78f, 0.8f, 0.83f));
            var crew = EventArt.Child(crowd.transform, "FilmCrew");
            var camera = EventArt.Child(crew, "Camera", new Vector3(3.6f, 0f, 0.6f), new Vector3(0f, -100f, 0f));
            foreach (var angle in new[] { 0f, 120f, 240f })
            {
                var leg = Quaternion.Euler(0f, angle, 0f) * new Vector3(0.25f, 0f, 0f);
                EventArt.Part(camera, "Leg", leg + Vector3.up * 0.65f, new Vector3(0.04f, 0.68f, 0.04f), black, PrimitiveType.Cylinder, new Vector3(0f, angle, 0f) + new Vector3(0f, 0f, 12f));
            }
            EventArt.Part(camera, "Body", new Vector3(0f, 1.45f, 0f), new Vector3(0.35f, 0.4f, 0.6f), black);
            EventArt.Part(camera, "Lens", new Vector3(0f, 1.47f, 0.42f), new Vector3(0.2f, 0.14f, 0.2f), silver, PrimitiveType.Cylinder, new Vector3(90f, 0f, 0f));
            var rec = EventArt.Part(camera, "RecLamp", new Vector3(0.1f, 1.7f, 0.22f), new Vector3(0.07f, 0.07f, 0.07f), Glow("Day_FilmRec", new Color(1f, 0.1f, 0.08f), 4f));
            var reflector = EventArt.Child(crew, "Reflector", new Vector3(-3.2f, 0f, 1.4f), new Vector3(0f, 120f, 0f));
            EventArt.Part(reflector, "Stand", new Vector3(0f, 0.8f, 0f), new Vector3(0.05f, 0.8f, 0.05f), black, PrimitiveType.Cylinder);
            EventArt.Part(reflector, "Panel", new Vector3(0f, 1.75f, 0f), new Vector3(1.1f, 0.05f, 1.1f), silver, PrimitiveType.Cylinder, new Vector3(70f, 0f, 0f));
            var boom = EventArt.Child(crew, "BoomMic", new Vector3(0.8f, 0f, -3.4f), new Vector3(0f, 10f, 0f));
            EventArt.Part(boom, "Pole", new Vector3(0f, 2.4f, 1.1f), new Vector3(0.04f, 1.4f, 0.04f), silver, PrimitiveType.Cylinder, new Vector3(55f, 0f, 0f));
            EventArt.Part(boom, "Mic", new Vector3(0f, 3.15f, 2.2f), new Vector3(0.16f, 0.16f, 0.45f), white, PrimitiveType.Capsule, new Vector3(90f, 0f, 0f));
            var blink = crew.gameObject.AddComponent<DayBlinkLight>();
            SetArray(blink, "lamps", new[] { rec.GetComponent<Renderer>() });
        });

        // ---------- day effects ----------

        private static DayEffectSet.Effect[] Effects()
        {
            var umbrellaColors = new[] { new Color(0.86f, 0.22f, 0.24f), new Color(0.2f, 0.45f, 0.85f), new Color(0.98f, 0.8f, 0.2f), new Color(0.15f, 0.15f, 0.17f), new Color(0.3f, 0.7f, 0.45f) };
            return new[]
            {
                Effect("rain", "소나기", "오늘은 소나기 · 길이 미끄러워요", Rain(umbrellaColors),
                    A(("slip", 2.5f)), T(("umbrella_granny", 3f), ("carwashfoam", 1.5f))),
                Effect("wind", "강풍", "오늘은 강풍 · 바람 따라 달리면 빨라요", Wind(),
                    A(("fall", 2f), ("obscure", 1.5f)), T(("newspaper", 3f), ("balloonvendor", 2f), ("balloonarch", 1.5f), ("flyer", 1.5f), ("bubblemachine", 1.5f))),
                Effect("fog", "안개", "오늘은 짙은 안개 · 앞이 잘 안 보여요", Fog(),
                    A(("charge", 1.5f), ("chase", 1.5f), ("roll", 1.3f)), T()),
                Effect("blackout", "정전", "오늘은 정전 · 동네가 어둑해요", Blackout(),
                    A(("snatch", 2f)), T(("pickpocket", 2f), ("raccoon_thief", 2f))),
                Effect("festival", "축제 날", "오늘은 축제 날 · 거리에 사람이 두 배", Festival(),
                    A(("crowd", 2f), ("cross", 2f)), T(("parade", 4f), ("busking", 3f), ("fireworks", 3f), ("balloonvendor", 2f), ("balloonarch", 2f), ("food_queue", 2f))),
                Effect("heat", "폭염", "오늘은 폭염 · 더위에 조금 느려요", Heat(),
                    A(("pickup", 2.5f), ("slip", 1.5f)), T(("icecreamcart", 4f), ("vendingcans", 3f), ("gum", 2f), ("wetcement", 2f), ("acwind", 2f))),
                Effect("lowgravity", "저중력 날", "오늘은 저중력 · 점프도 날림도 두 배", LowGravity(),
                    A(("pad", 2f), ("roll", 1.5f)), T(("gymball", 2f), ("mattress", 2f))),
                Effect("zoo", "동물원 탈출 날", "오늘은 동물원 탈출 · 동물이 두 배", null,
                    A(), T(AnimalTypes.Select(id => (id, 2.2f)).ToArray())),
                Effect("film", "연예인 촬영 날", "오늘은 연예인 촬영 날 · 인파가 여러 곳에", null,
                    A(("crowd", 1.3f)), T(("film_crowd", 400f), ("selfie", 2f))),
            };
        }

        // Animal events from every pack (fill as packs add theirs; ids that do not exist do nothing).
        private static readonly string[] AnimalTypes =
        {
            "boar", "grabdog", "goose", "bees", "sheep_flock", "dog_thief", "gull_thief", "raccoon_thief", "crowdrop", "octopus", "dogleash",
        };

        private static DayEffectSet.Effect Effect(string id, string label, string banner, GameObject prefab, DayEffectSet.Bias[] archetypes, DayEffectSet.Bias[] types)
            => new DayEffectSet.Effect { id = id, label = label, banner = banner, prefab = prefab, unlockDay = 1, weight = 1f, archetypeBias = archetypes, typeBias = types };

        private static DayEffectSet.Bias[] A(params (string key, float factor)[] list) => list.Select(b => new DayEffectSet.Bias(b.key, b.factor)).ToArray();
        private static DayEffectSet.Bias[] T(params (string key, float factor)[] list) => A(list);

        private static GameObject Rain(Color[] umbrellaColors)
        {
            var root = EventArt.Root("day_rain");
            Atmosphere(root, sun: 0.55f, shadow: 0.4f, sky: (new Color(0.6f, 0.64f, 0.68f), 0.65f), clouds: 0.9f, fog: (8f, 120f, 0.4f), fogTint: (new Color(0.72f, 0.76f, 0.8f), 0.5f), ambient: 0.85f);
            EventArt.Set(root.AddComponent<DayRiderHandling>(), ("grip", 0.45f));
            var rain = Emitter(root.transform, "Rain", Vector3.zero, new Vector3(90f, 0f, 0f), 1400);
            var main = rain.main;
            main.startLifetime = 0.9f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(15f, 19f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.035f);
            main.startColor = new Color(0.78f, 0.84f, 0.92f);
            var shape = rain.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(32f, 32f, 0.1f);
            var emission = rain.emission;
            emission.rateOverTime = 900f;
            Stretch(rain, 0.05f);
            EventArt.Set(rain.gameObject.AddComponent<DayFollowView>(), ("offset", new Vector3(0f, 10f, 6f)));
            // Umbrellas for the walkers: a canopy (first renderer, painted per walker) on a stick.
            var umbrella = EventArt.Child(root.transform, "Umbrella");
            var canvas = EventArt.Mat("Day_UmbrellaCanopy", Color.white);
            EventArt.Part(umbrella, "Canopy", Vector3.zero, new Vector3(1.1f, 0.32f, 1.1f), canvas, PrimitiveType.Sphere);
            EventArt.Part(umbrella, "Stick", new Vector3(0f, -0.45f, 0f), new Vector3(0.035f, 0.45f, 0.035f), EventArt.Mat("Day_UmbrellaStick", new Color(0.2f, 0.18f, 0.16f)), PrimitiveType.Cylinder);
            umbrella.gameObject.SetActive(false);
            var props = root.AddComponent<DayWalkerProps>();
            EventArt.Set(props, ("prop", umbrella.gameObject), ("share", 0.7f));
            SetColors(props, "colors", umbrellaColors);
            return EventArt.Save(root, "day_rain");
        }

        private static GameObject Wind()
        {
            var root = EventArt.Root("day_wind");
            var litter = Emitter(root.transform, "Litter", Vector3.zero, Vector3.zero, 600);
            var main = litter.main;
            main.startLifetime = 2.6f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(10f, 16f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.28f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 0.05f;
            main.startColor = RandomColors(new Color(0.96f, 0.95f, 0.9f), new Color(0.55f, 0.68f, 0.3f), new Color(0.72f, 0.5f, 0.25f), new Color(0.9f, 0.88f, 0.8f));
            var shape = litter.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(40f, 3f, 40f);
            var emission = litter.emission;
            emission.rateOverTime = 30f;
            var spin = litter.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-8f, 8f);
            EventArt.Set(litter.gameObject.AddComponent<DayFollowView>(), ("offset", new Vector3(0f, -1.2f, 4f)));
            EventArt.Set(root.AddComponent<DayWind>(), ("litter", litter));
            return EventArt.Save(root, "day_wind");
        }

        private static GameObject Fog()
        {
            var root = EventArt.Root("day_fog");
            Atmosphere(root, sun: 0.7f, shadow: 0.3f, sky: (new Color(0.78f, 0.8f, 0.82f), 0.8f), clouds: 0.95f, fog: (2.5f, 36f, 0.05f), fogTint: (new Color(0.82f, 0.84f, 0.86f), 0.85f), ambient: 1f);
            root.AddComponent<DayHeadlamp>();
            return EventArt.Save(root, "day_fog");
        }

        private static GameObject Blackout()
        {
            var root = EventArt.Root("day_blackout");
            Atmosphere(root, sun: 0.45f, shadow: 0.6f, sky: (new Color(0.33f, 0.37f, 0.46f), 0.55f), clouds: 0.75f, fog: (10f, 140f, 0.5f), fogTint: (new Color(0.42f, 0.45f, 0.52f), 0.55f), ambient: 0.5f);
            root.AddComponent<DayStreetLightsOff>();
            root.AddComponent<DayHeadlamp>();
            return EventArt.Save(root, "day_blackout");
        }

        private static GameObject Festival()
        {
            var root = EventArt.Root("day_festival");
            EventArt.Set(root.AddComponent<DayExtraWalkers>(), ("extraShare", 1f));
            root.AddComponent<DayHitSound>();
            var confetti = Emitter(root.transform, "Confetti", Vector3.zero, new Vector3(90f, 0f, 0f), 900);
            var main = confetti.main;
            main.startLifetime = 6f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.18f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 0.12f;
            main.startColor = RandomColors(new Color(1f, 0.3f, 0.35f), new Color(1f, 0.85f, 0.2f), new Color(0.3f, 0.75f, 1f), new Color(0.45f, 0.9f, 0.45f), new Color(0.85f, 0.45f, 1f));
            var shape = confetti.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(18f, 18f, 0.5f);
            var emission = confetti.emission;
            emission.rateOverTime = 20f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(1f, new ParticleSystem.MinMaxCurve(160f), 0, 7f) });
            var spin = confetti.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
            EventArt.Set(confetti.gameObject.AddComponent<DayFollowView>(), ("offset", new Vector3(0f, 8f, 6f)));
            return EventArt.Save(root, "day_festival");
        }

        private static GameObject Heat()
        {
            var root = EventArt.Root("day_heat");
            var atmosphere = Atmosphere(root, sun: 1.15f, shadow: 1f, sky: (new Color(0.95f, 0.84f, 0.62f), 0.35f), clouds: 0.05f, fog: (8f, 120f, 0.5f), fogTint: (new Color(1f, 0.85f, 0.62f), 0.55f), ambient: 1.05f);
            EventArt.Set(atmosphere, ("sunTint", new Color(1f, 0.8f, 0.56f)), ("sunTintAmount", 0.35f), ("ambientTint", new Color(1f, 0.86f, 0.7f)), ("ambientTintAmount", 0.3f));
            EventArt.Set(root.AddComponent<DayRiderHandling>(), ("speed", 0.9f));
            return EventArt.Save(root, "day_heat");
        }

        private static GameObject LowGravity()
        {
            var root = EventArt.Root("day_lowgravity");
            EventArt.Set(root.AddComponent<DayGravity>(), ("scale", 0.5f));
            return EventArt.Save(root, "day_lowgravity");
        }

        private static DayAtmosphere Atmosphere(GameObject root, float sun, float shadow, (Color color, float amount) sky, float clouds,
            (float start, float end, float heightShare) fog, (Color color, float amount) fogTint, float ambient)
        {
            var atmosphere = root.AddComponent<DayAtmosphere>();
            EventArt.Set(atmosphere, ("sunIntensityScale", sun), ("shadowStrengthScale", shadow), ("ambientScale", ambient),
                ("skyTint", sky.color), ("skyTintAmount", sky.amount), ("cloudCoverage", clouds),
                ("overrideFogDistance", true), ("fogStart", fog.start), ("fogEnd", fog.end), ("fogHeightShare", fog.heightShare),
                ("fogTint", fogTint.color), ("fogTintAmount", fogTint.amount));
            return atmosphere;
        }

        // ---------- scene ----------

        // One DayEffects object next to the HazardPlanner: the director (picks and runs the day), its banner, and the
        // lane link the bus uses. Found again and re-wired on later runs.
        private static string Wire(EventPackContext ctx, DayEffectSet set, TrafficLaneLink link)
        {
            var all = ctx.Scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Component>(true)).Where(c => c != null).ToArray();
            var director = all.OfType<DayEffectDirector>().FirstOrDefault();
            var host = director != null ? director.gameObject : new GameObject("DayEffects");
            if (director == null) host.transform.SetParent(ctx.Planner.transform.parent, false);
            director = Ensure<DayEffectDirector>(host);
            var banner = Ensure<DayBanner>(host);
            var source = Ensure<TrafficLaneLinkSource>(host);
            var hud = all.OfType<GameHud>().FirstOrDefault();
            var font = hud != null ? (new SerializedObject(hud).FindProperty("objective")?.objectReferenceValue as TMP_Text)?.font : null;
            var card = AssetDatabase.LoadAllAssetsAtPath(CardPath).OfType<Sprite>().FirstOrDefault();
            var sky = all.OfType<DaySky>().FirstOrDefault();
            var lights = all.OfType<NeighborhoodEveningLights>().FirstOrDefault();
            var view = all.OfType<Camera>().FirstOrDefault(c => c.CompareTag("MainCamera")) ?? all.OfType<Camera>().FirstOrDefault();
            EventArt.Set(banner, ("session", ctx.Session), ("font", font), ("card", card));
            EventArt.Set(source, ("link", link), ("network", ctx.Traffic));
            EventArt.Set(director, ("effects", set), ("session", ctx.Session), ("sky", sky), ("eveningLights", lights), ("pedestrians", ctx.Pedestrians),
                ("traffic", ctx.Traffic), ("view", view), ("banner", banner));
            return $"scene {host.name}: sky {(sky != null ? "ok" : "MISSING")}, lights {(lights != null ? "ok" : "MISSING")}, camera {(view != null ? view.name : "MISSING")}, "
                + $"font {(font != null ? font.name : "MISSING")}, lanes {(ctx.Traffic != null ? ctx.Traffic.PathCount.ToString() : "MISSING")}, walkers {(ctx.Pedestrians != null ? "ok" : "MISSING")}";
        }

        // Which bias type ids have a pool prefab this run (Day builds last, so the other packs have saved theirs).
        private static void ReportBiasTypes(EventPackContext ctx, DayEffectSet set)
        {
            var missing = set.Effects.SelectMany(e => e.typeBias).Select(b => b.key).Distinct()
                .Where(id => AssetDatabase.LoadAssetAtPath<GameObject>(EventArt.PrefabPath(id)) == null).ToArray();
            if (missing.Length > 0) ctx.Report.AppendLine($"Day: bias types without a pool prefab yet (no effect until a pack adds them): {string.Join(", ", missing)}");
        }

        // ---------- helpers ----------

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static T Ensure<T>(GameObject host) where T : Component => host.TryGetComponent<T>(out var c) ? c : host.AddComponent<T>();

        private static void Kinematic(GameObject root, float mass)
        {
            var body = root.AddComponent<Rigidbody>();
            body.mass = mass;
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
        }

        // Bounds of the visible renderers in the root's space (the root sits at the origin, unrotated, while building).
        private static Bounds LocalBounds(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            var bounds = renderers[0].bounds;
            foreach (var r in renderers.Skip(1)) bounds.Encapsulate(r.bounds);
            bounds.center -= root.transform.position;
            return bounds;
        }

        // A CurvedLit material that glows (lamps, beacons).
        private static Material Glow(string name, Color color, float strength)
        {
            var material = EventArt.Mat(name, color);
            if (material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * strength);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                EditorUtility.SetDirty(material);
            }
            return material;
        }

        // Opaque unlit particles that take their colour from each particle (URP's particle shader, no texture).
        private static Material ParticleMaterial()
        {
            EventArt.EnsureFolder(EventArt.MaterialFolder);
            string path = $"{EventArt.MaterialFolder}/Day_Particle.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            material = new Material(shader) { name = "Day_Particle" };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static ParticleSystem Emitter(Transform parent, string name, Vector3 position, Vector3 euler, int maxParticles)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localEulerAngles = euler;
            var system = go.AddComponent<ParticleSystem>();
            var main = system.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = ParticleMaterial();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return system;
        }

        private static void Stretch(ParticleSystem system, float velocityScale)
        {
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = velocityScale;
            renderer.lengthScale = 1f;
        }

        private static ParticleSystem.MinMaxGradient RandomColors(params Color[] colors)
        {
            var gradient = new Gradient { mode = GradientMode.Fixed };
            var keys = new GradientColorKey[colors.Length];
            for (int i = 0; i < colors.Length; i++) keys[i] = new GradientColorKey(colors[i], (i + 1f) / colors.Length);
            gradient.SetKeys(keys, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return new ParticleSystem.MinMaxGradient(gradient) { mode = ParticleSystemGradientMode.RandomColor };
        }

        private static void SetArray(Component component, string field, UnityEngine.Object[] values)
        {
            var data = new SerializedObject(component);
            var list = data.FindProperty(field) ?? throw new InvalidOperationException($"{component.GetType().Name} has no field {field}");
            list.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetColors(Component component, string field, Color[] values)
        {
            var data = new SerializedObject(component);
            var list = data.FindProperty(field) ?? throw new InvalidOperationException($"{component.GetType().Name} has no field {field}");
            list.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) list.GetArrayElementAtIndex(i).colorValue = values[i];
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    // events-trial pack Day: behaviour smoke test for the parked vehicles, beyond "no errors". Plays the expanded scene,
    // puts the reversing truck behind the rider's path, a tow truck next to a standing rider and the bus ahead of a rider
    // kept in its wake, and logs what happened ([DayCheck] lines). Rider input is not simulated, so the bus smack is not
    // covered. Batch: Unity -batchmode -executeMethod DeliveryRider.Editor.DayPackBehaviourCheck.Batch
    [InitializeOnLoad]
    public static class DayPackBehaviourCheck
    {
        private const string RunningKey = "DayPackBehaviourCheck.Running";
        private static double startedAt, stepAt;
        private static int step = -1;
        private static GameObject spawned;
        private static Vector3 spawnedAt;
        private static bool held, thrown;
        private static float heldSeconds, boostSeen, slowest = float.MaxValue, fastest, farthest;
        private static Vector3 lastBusPosition;
        private static double lastBusTime;
        private static readonly List<string> lines = new List<string>();
        private static readonly List<string> phases = new List<string>();
        private static int errors;

        // The vehicle's private phase, read for the log only.
        private static void Trace(Component vehicle)
        {
            if (vehicle == null) return;
            var field = vehicle.GetType().GetField("phase", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            string phase = field?.GetValue(vehicle)?.ToString();
            if (phase != null && (phases.Count == 0 || phases[phases.Count - 1] != phase)) phases.Add(phase);
        }


        static DayPackBehaviourCheck()
        {
            if (!SessionState.GetBool(RunningKey, false)) return;
            startedAt = EditorApplication.timeSinceStartup;
            Application.logMessageReceived += OnLog;
            EditorApplication.update += Tick;
        }

        public static void Batch()
        {
            SessionState.SetBool(RunningKey, true);
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(EventPackInstaller.ScenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        private static void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if ((stack ?? "").Contains("UnityEditor.Search") || message.Contains("Licensing")) return;
            errors++;
            lines.Add($"error during step {step}: {message}");
        }

        private static void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now - startedAt > 300) { Finish("timeout"); return; }
            if (!EditorApplication.isPlaying || VarietyEventPlanner.Current == null || now - startedAt < 7) return;
            var session = UnityEngine.Object.FindFirstObjectByType<DeliverySession>();
            var rider = session.Player.GetComponent<RiderMotor>();
            var body = rider.GetComponent<Rigidbody>();
            if (step < 0) { Begin(0, session, rider, body, now); return; }
            float elapsed = (float)(now - stepAt);
            switch (step)
            {
                case 0: // reversing truck: rider waits behind it
                    var truck = spawned != null ? spawned.GetComponent<ReversingTruckHazard>() : null;
                    Trace(truck);
                    if (truck != null && rider.IsDayHeldBy(truck)) { held = true; heldSeconds += Time.unscaledDeltaTime; }
                    if (held && !rider.IsDayHeld && rider.ReactionState == RiderReactionState.Airborne) thrown = true;
                    farthest = Mathf.Max(farthest, Vector3.Distance(body.position, spawnedAt));
                    if (elapsed > 8f) { lines.Add($"reverse_truck: scooped {held}, carried {heldSeconds:0.0}s, thrown {thrown}, truck moved {Moved():0.0} m, rider got up to {farthest:0.0} m from the truck's spot, phases {string.Join(">", phases)}"); Begin(1, session, rider, body, now); }
                    break;
                case 1: // tow truck: rider stands still beside it
                    var tow = spawned != null ? spawned.GetComponent<TowTruckHazard>() : null;
                    Trace(tow);
                    if (tow != null && rider.IsDayHeldBy(tow)) { held = true; heldSeconds += Time.unscaledDeltaTime; farthest = Mathf.Max(farthest, Vector3.Distance(body.position, spawnedAt)); }
                    if (elapsed > 12f) { lines.Add($"tow_truck: hooked {held}, towed {heldSeconds:0.0}s, rider dragged up to {farthest:0.0} m from the tow spot (now {Vector3.Distance(body.position, spawnedAt):0.0} m), phases {string.Join(">", phases)}"); Begin(2, session, rider, body, now); }
                    break;
                case 2: // bus: rider kept 6 m behind it
                    if (spawned == null || !spawned.activeInHierarchy) { lines.Add("brake_bus: no lane found (bus switched off)"); Finish("done"); return; }
                    var bus = spawned.transform;
                    Trace(spawned.GetComponent<SuddenBrakeBusHazard>());
                    float dt = (float)(now - lastBusTime);
                    if (dt > 0.05f)
                    {
                        float speed = Vector3.Distance(bus.position, lastBusPosition) / dt;
                        if (elapsed > 2f) { slowest = Mathf.Min(slowest, speed); fastest = Mathf.Max(fastest, speed); }
                        lastBusPosition = bus.position;
                        lastBusTime = now;
                    }
                    body.position = bus.position - bus.forward * 11f + Vector3.up * 1.05f;
                    body.linearVelocity = Vector3.zero;
                    boostSeen = Mathf.Max(boostSeen, rider.VarietySpeedScale);
                    if (elapsed > 14f) { lines.Add($"brake_bus: speed {slowest:0.0}..{fastest:0.0} m/s (a stop shows as ~0), wake boost seen x{boostSeen:0.00}, phases {string.Join(">", phases)}"); Finish("done"); }
                    break;
            }
        }

        private static void Begin(int next, DeliverySession session, RiderMotor rider, Rigidbody body, double now)
        {
            if (spawned != null) UnityEngine.Object.Destroy(spawned);
            step = next;
            stepAt = now;
            held = thrown = false;
            heldSeconds = 0f;
            phases.Clear();
            farthest = 0f;
            string type = next == 0 ? "reverse_truck" : next == 1 ? "tow_truck" : "brake_bus";
            string from = next == 2 ? "tire" : "chicken";
            var data = new SerializedObject(UnityEngine.Object.FindFirstObjectByType<HazardPlanner>());
            var candidates = (HazardCandidates)data.FindProperty("candidates").objectReferenceValue;
            var ground = (RoadNetwork)data.FindProperty("ground").objectReferenceValue;
            var open = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
            var spot = candidates.Candidates.Where(c => c.type == from && !c.alley && open.PointOpen(c.position))
                .OrderBy(c => (c.position - body.position).sqrMagnitude).Skip(3).First();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EventArt.PrefabPath(type));
            spawned = UnityEngine.Object.Instantiate(prefab, spot.position, spot.rotation);
            spawned.SetActive(false);
            foreach (var h in spawned.GetComponents<IPlacedHazard>()) h.Place(session, ground, spot);
            spawned.AddComponent<HazardSlot>().Configure(type, HazardRole.Object, 1, candidates.Routes(spot.spot));
            spawned.SetActive(true);
            spawnedAt = spawned.transform.position;
            var t = spawned.transform;
            // Truck: 5 m behind its tail. Tow truck: 4 m to its side. Bus: handled every tick.
            if (next == 0) body.position = t.position - t.forward * 7.5f + Vector3.up * 1.05f;
            else if (next == 1) body.position = t.position + t.right * 4f + Vector3.up * 1.05f;
            body.linearVelocity = Vector3.zero;
            lastBusPosition = t.position;
            lastBusTime = now;
            slowest = float.MaxValue;
            fastest = 0f;
            boostSeen = 0f;
            lines.Add($"{type} placed at {spot.position} ({(spot.alley ? "alley" : "road")}), rider can move {session.CanMove}");
        }

        private static float Moved() => spawned != null ? Vector3.Distance(spawned.transform.position, spawnedAt) : -1f;

        private static void Finish(string why)
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            SessionState.SetBool(RunningKey, false);
            Debug.Log($"[DayCheck] {why}, errors {errors}");
            foreach (var line in lines) Debug.Log("[DayCheck] " + line);
            EditorApplication.isPlaying = false;
            int code = errors == 0 && why == "done" ? 0 : 1;
            EditorApplication.delayCall += () => EditorApplication.Exit(code);
        }
    }
}
