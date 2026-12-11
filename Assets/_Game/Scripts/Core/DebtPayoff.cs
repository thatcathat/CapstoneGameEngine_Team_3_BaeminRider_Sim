using System;
using UnityEngine;

namespace DeliveryRider
{
    // The ending (user-approved HTML 「빚을 다 갚은 엔딩」, Tools/IncidentViewer/payoff.html): paying off the debt drops the
    // receipt away, and the rider comes out of the sunset in sunglasses to pay the grandfather with a money gun, down to
    // the last coin. Presentation only: the debt is already paid (DeliverySession.TryRepayDebt) and the game's clock
    // stands still behind the settlement. It plays in the street before the rider's house, works every picture out from
    // the time alone, with the preview's numbers, and then stays as the view behind the ending card
    // (DeliveryDayHud.ShowEnding) until the scene is left. Any key or a click skips to the card.
    [DefaultExecutionOrder(6)] // After the sky, the game camera and EndingCinematic, whose values it replaces.
    public sealed partial class DebtPayoff : DebtScene
    {
        private enum Phase { Drop, Film, Card }

        // Where the scenes change, in seconds.
        private const float Feet = 2.7f, Come = 4.2f, Gun = 8.2f, Fire = 10f, Blast = 11.9f, Face = 13.2f, Daze = 15f;
        private const float Coin = 18.6f, Paid = 21f, Leave = 23f, End = 27.6f;
        // First and last bill, the coin's toss and landing, the grandfather's fall and the stamp.
        private const float First = Fire + .15f, Last = Daze - .15f, Flip = 19.75f, Land = 20.5f, Fall = 25f, Stamp = Paid + .75f;
        private const float DropSeconds = .6f, SkipFadeSeconds = .25f;
        // Places as the preview writes them: x along the street, away from the sunset; z out of the house.
        private static readonly Vector3 HeroSpot = new Vector3(-1.75f, 0f, 5.6f), OldSpot = new Vector3(1.75f, 0f, 5.6f);
        private static readonly int WalkState = Animator.StringToHash("Base Layer.Walk");
        private static readonly string[] PutAway = { "FoodBag", "HeldPhone", "JetpackSocket", "UmbrellaSocket" };

        private readonly Word[] words =
        {
            new Word { start = 7.3f, picture = "Glint", width = 413f, x = .46f, y = .5f, size = .95f, tilt = -6f },
            new Word { start = 9.35f, picture = "Clack", width = 415f, x = -.1f, y = .52f, size = .95f, tilt = -6f },
            new Word { start = 10.15f, picture = "Flutter", width = 621f, x = -.02f, y = .6f, size = 1.1f, tilt = -5f },
            new Word { start = 18.95f, picture = "Flick", width = 444f, x = -.02f, y = .42f, size = .75f, tilt = -5f },
            new Word { start = 20.55f, picture = "Tap", width = 317f, x = .02f, y = .52f, size = .8f, tilt = -6f },
            // The last coin comes down from the head onto the heap.
            new Word { start = Land + .46f, picture = "Clang", width = 521f, x = .66f, y = -.36f, size = .7f, tilt = -8f },
        };

        // The steps are where the rider's feet come down. The result screen's music plays on underneath.
        private readonly CinematicSounds sounds = new CinematicSounds(
            (.2f, "ending_clock_tick"), (.36f, "ending_foot_tap"), (.64f, "step_street_far_1"), (.7f, "ending_clock_tick"), (.78f, "ending_foot_tap"),
            (1.2f, "step_street_far_2"), (1.2f, "ending_foot_tap"), (1.2f, "ending_clock_tick"), (1.62f, "ending_foot_tap"), (1.7f, "ending_clock_tick"),
            (1.8f, "step_street_far_1"), (2.05f, "ending_notice"), (2.36f, "step_street_far_2"),
            (2.8f, "step_street_1"), (3.54f, "step_street_2"), (4.24f, "step_street_1"), (4.66f, "step_street_2"), (5.18f, "step_street_1"), (5.72f, "step_street_2"),
            (7.25f, "ending_glint"), (8.45f, "ending_gun_spin"), (9.35f, "ending_gun_cock"), (First, "ending_money"),
            (16.03f, "ending_clock_fall"), (16.05f, "ending_soul"), (18.85f, "ending_gun_empty"),
            (Flip, "ending_coin_flick"), (Land, "ending_coin_head"), (Land + .46f, "ending_coin_heap"), (Stamp, "ending_stamp"),
            (23.46f, "step_street_mid_1"), (24.1f, "step_street_mid_2"), (24.66f, "step_street_mid_1"), (25.24f, "step_street_mid_2"), (Fall + .45f, "ending_fall"),
            (25.84f, "step_street_far_1"), (26.42f, "step_street_far_2"), (26.96f, "step_street_far_1"),
            // With the card (DeliveryDayHud.Receipt, EndingWait).
            (End + 1.25f, "ending_fanfare"));

        private DeliverySession session;
        private DeliveryDayHud hud;
        private DaySky sky;
        private Transform set;
        private Performer hero, elder;
        private Phase phase;
        private long debt, shownOwed = -1;
        private float dropped, nextHideAt, skipped = -1f, waited;
        private int warmFrames;

        // As the debt is paid; debt is what was owed. False when it cannot play: the ending card then opens at once.
        public static bool Begin(DeliverySession session, long debt, bool playOnDevelopmentSave = false)
        {
            // Automatic checks on their own saves go straight to the card.
            if ((!playOnDevelopmentSave && RunProgress.SaveFileName != "save.json") || session.Player == null || Camera.main == null) return false;
            var hud = FindFirstObjectByType<DeliveryDayHud>();
            var sky = FindFirstObjectByType<DaySky>();
            var shader = Shader.Find("DeliveryRider/Curved Lit");
            var elderModel = FindElder();
            if (hud == null || hud.SettlementCanvas == null || sky == null || sky.Sun == null || shader == null || elderModel == null
                || !session.Player.TryGetComponent<RiderMotor>(out var rider) || GameObject.Find(OpeningCinematic.HouseName) == null) return false;
            var riderModel = rider.GetComponentInChildren<RiderModelVisual>(true);
            if (riderModel == null || riderModel.ModelRoot == null) return false;
            var payoff = new GameObject("Debt payoff").AddComponent<DebtPayoff>();
            payoff.session = session;
            payoff.hud = hud;
            payoff.sky = sky;
            payoff.lit = shader;
            payoff.debt = debt;
            payoff.lens = Camera.main;
            // The set's own axes are the preview's, seen from the house out to the street.
            payoff.transform.SetPositionAndRotation(OpeningCinematic.HouseGround + StreetWay(0f, 0f, StreetLine), Quaternion.Euler(0f, 90f, 0f));
            try { payoff.Build(elderModel, riderModel, rider.BodyScale); }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                payoff.session = null; // It is only gone at the end of this frame.
                Destroy(payoff.gameObject);
                return false;
            }
            AudioManager.Instance?.PlaySFX("ending_receipt_tear");
            // The day's end has nothing left to do: its camera rests, and HideHud takes over from its own.
            var dayEnd = FindFirstObjectByType<EndingCinematic>();
            if (dayEnd != null) dayEnd.enabled = false;
            return true;
        }

        private void Build(GameObject elderModel, RiderModelVisual rider, float riderScale)
        {
            fx = IncidentFx.For(this);
            set = Group(transform, "Set", 0f, 0f, 0f);
            BuildProps();
            elder = Cast("Grandfather", elderModel, set, copy => copy.transform.localScale = Vector3.one);
            // The rider may be riding, lying down or a giant just now; the copy is none of it.
            var turn = Quaternion.Inverse(rider.ModelRoot.rotation) * rider.transform.rotation;
            var size = rider.transform.lossyScale / Mathf.Max(.01f, riderScale);
            hero = Cast("Rider", rider.gameObject, set, copy =>
            {
                copy.transform.localRotation = turn;
                copy.transform.localScale = size;
                foreach (var part in copy.GetComponentsInChildren<Transform>(true))
                    if (Array.IndexOf(PutAway, part.name) >= 0) part.gameObject.SetActive(false);
                // Hide serialized equipment on the inactive copy before Cast strips its gameplay components.
                copy.GetComponent<RiderModelVisual>().HideSkatesForCinematicCopy();
                foreach (var vehicle in copy.GetComponentsInChildren<RiderVehicleVisual>(true))
                    vehicle.HideForCinematicCopy();
                foreach (var view in copy.GetComponentsInChildren<ParticleSystemRenderer>(true))
                    view.enabled = false;
            });
            BuildScreen();
            set.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (session == null || lens == null || SceneController.IsLoading) return;
            // The game's clock stands still. A long frame must not jump ahead.
            float step = Mathf.Min(Time.unscaledDeltaTime, .05f);
            if (Time.unscaledTime >= nextHideAt) { nextHideAt = Time.unscaledTime + .25f; HideHud(); }
            if (phase == Phase.Drop)
            {
                dropped += step / DropSeconds;
                hud.DropReceipt(Mathf.Clamp01(dropped));
                ShowScreen(1f - Smooth(.35f, 1f, dropped), Vector2.one * .5f);
                if (dropped >= 1f) StartFilm();
                return;
            }
            // The first frames of the set are slow to draw; they pass while the circle is still closed.
            if (phase == Phase.Film && time == 0f && (++warmFrames < 4 || Time.unscaledDeltaTime > .04f && waited < .6f)) { waited += step; step = 0f; }
            time += step;
            if (phase == Phase.Film)
            {
                // A skip goes through black too.
                if (skipped < 0f && time > .3f && time < End - 1f && SkipPressed()) skipped = 0f;
                if (skipped >= 0f) cover.color = new Color(0f, 0f, 0f, Mathf.Clamp01((skipped += step) / SkipFadeSeconds));
                if (skipped >= SkipFadeSeconds) sounds.Skip(End);
                if (time >= End || skipped >= SkipFadeSeconds) ShowCard();
            }
            if (skipped < 0f || phase == Phase.Card) sounds.Play(time);
            Pose();
        }

        private void StartFilm()
        {
            phase = Phase.Film;
            time = 0f;
            set.gameObject.SetActive(true);
            TakeLens();
            // The town's lamps and clouds as at closing time; this scene's own sunset goes on top (SetSunset).
            sky.PreviewSpeed = 0f;
            sky.Preview = 1f;
            ClearStreet();
            Cursor.visible = false;
        }

        private void ShowCard()
        {
            phase = Phase.Card;
            time = End;
            cover.color = Color.clear; // The circle is closed here.
            Cursor.visible = true;
            session.EndPayoff();
        }

        private void OnDestroy()
        {
            if (sky != null && phase != Phase.Drop) sky.Preview = null;
            Release();
        }

        private void HideHud()
        {
            foreach (var other in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (other.enabled && other.isRootCanvas && other.renderMode != RenderMode.WorldSpace && other != hud.SettlementCanvas
                    && other.gameObject.scene == gameObject.scene && !other.transform.IsChildOf(transform)) other.enabled = false;
        }

        // Nobody and nothing of the day stands in this street. All of it is frozen, so once is enough.
        private void ClearStreet()
        {
            const float clear = 30f;
            var middle = P(-5f, 0f, 5.6f);
            void Clear(Component item)
            {
                if (item == null || item.transform.IsChildOf(transform)) return;
                if (Vector3.ProjectOnPlane(item.transform.position - middle, Vector3.up).sqrMagnitude < clear * clear) HideAll(item);
            }
            HideAll(session.Player);
            foreach (var car in FindObjectsByType<TrafficCar>(FindObjectsSortMode.None)) Clear(car);
            // People, animals and what they wear and hold.
            foreach (var actor in FindObjectsByType<Animator>(FindObjectsSortMode.None)) Clear(actor);
            foreach (var part in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)) if (part is IPlacedHazard) Clear(part);
        }

        // ---- The preview's places and ways in the world
        private Vector3 P(float x, float y, float z) => transform.TransformPoint(Along(x, y, z));
        private Vector3 P(Vector3 at) => P(at.x, at.y, at.z);
        private Vector3 D(float x, float y, float z) => transform.rotation * Along(x, y, z);
        private void Stand(Transform prop, Vector3 place, Quaternion turn) => prop.SetPositionAndRotation(place, transform.rotation * turn);

        private void Pose()
        {
            PoseCamera(); // Before the marks that face it and the bills that make room for it.
            SetSunset();
            PoseHero();
            PoseElder();
            PoseCoin();
            PoseShine();
            PoseMoney(elder.OnHead(0f, .12f, .2f), time >= Face && time < Coin ? Mix(.3f, .62f, Smooth(14f, 15.2f, time)) : 0f);
            // Closes to a small ring around the leaving rider, waits there, shuts; then opens from the middle, where half the
            // screen's diagonal already shows every corner.
            float open = phase == Phase.Card ? (time >= End + 1.4f ? 1f : .55f * Smooth(End + .2f, End + 1.4f, time))
                : Smooth(0f, .45f, time) * Mix(1f, .07f, Smooth(26f, 26.85f, time)) * (1f - Smooth(27.05f, 27.4f, time));
            ShowScreen(open, phase == Phase.Film && time >= Leave ? (Vector2)lens.WorldToViewportPoint(hero.spine.position) : Vector2.one * .5f);
        }

        // ---- The rider
        private void PoseHero()
        {
            float t = time, yaw = Mathf.PI / 2f, seconds = t, gone = 0f, stand = 1f;
            var p = HeroSpot;
            bool walking = false;
            void Stride(float from, float far) { p.x = from + far; seconds = Mathf.Abs(far) / 1.45f * 1.03f; walking = true; stand = 0f; }
            if (t < Feet) Stride(-11f, t * 1.25f);
            else if (t < Come) Stride(-5.1f, (t - Feet) * .95f);
            else if (t < 5.75f)
            {
                float k = (t - Come) / 1.55f;
                Stride(-3.75f, (HeroSpot.x + 3.75f) * (1f - Mathf.Pow(1f - k, 1.5f)));
                stand = Smooth(5.25f, 5.75f, t);
            }
            if (t > Leave)
            {
                gone = Mathf.Max(0f, t - 23.2f);
                yaw -= Mathf.PI * Smooth(22.95f, 23.5f, t);
                if (gone > 0f) { Stride(HeroSpot.x, -1.25f * (gone < .5f ? gone * gone : gone - .25f)); stand = 1f - Smooth(0f, .4f, gone); }
            }
            bool firing = t > First && t < Last;
            float kick = firing ? .5f + .5f * Mathf.Sin(t * 62f) : 0f, flip = Window(Flip - .28f, Flip - .12f, Flip - .06f, Flip + .05f, t);
            hero.Begin(walking ? WalkState : IdleState, seconds, P(p), yaw, -.05f * Window(Flip - .3f, Flip - .15f, Flip - .06f, Flip + .05f, t), firing ? -.05f - .02f * kick : 0f);
            if (walking) hero.MixIn(IdleState, t, stand);
            if (stand > 0f)
            {
                float wide = firing || t > Gun && t < Coin ? .26f : .17f;
                for (int i = 0; i < 2; i++)
                {
                    int side = hero.legs[i].side;
                    hero.Foot(i, P(p) + hero.left * (side * wide * .75f) + hero.forward * (i == 1 ? -.24f : -.1f) + Vector3.up * .2f, stand);
                    hero.Toes(i, hero.forward + hero.left * (side * .35f) - Vector3.up * .6f, stand);
                }
            }
            void Hip(int i, float weight = 1f) => hero.Arm(i, .42f, -.62f, .06f, weight);

            // The sunglasses slip a little as the rider stops; a finger pushes them up.
            float settle = Smooth(5.6f, 6.3f, t), push = Window(6.4f, 6.9f, 7.4f, 7.9f, t), up = Smooth(6.95f, 7.3f, t), low = Smooth(5.5f, 6.05f, t) * (1f - up);
            if (t >= 5.5f && t < Gun)
            {
                hero.Bow(-.04f * settle);
                hero.Nod(Mix(.2f, -.1f, up) * settle);
                Hip(0, settle);
                Hip(1, settle * (1f - push));
                if (push > 0f) hero.Hand(1, hero.OnHead(-.2f, .02f + .05f * up, .33f), push);
            }
            PoseGun(yaw, firing, kick);
            // The last coin, flicked with the left hand.
            if (t >= Coin && t < Leave)
            {
                float ready = Smooth(Coin + .8f, Coin + 1.1f, t) * (1f - Smooth(20.6f, 20.9f, t));
                hero.Nod(.1f * Window(Coin + .1f, Coin + .3f, Coin + .7f, Coin + .9f, t) - .25f * Window(Flip, Flip + .25f, 20.35f, 20.6f, t));
                Hip(0, 1f - ready);
                hero.Arm(0, .1f, Mix(-.18f, .38f, flip), .62f, ready);
            }
            // Waves without looking back.
            if (gone > 0f) hero.Arm(0, .42f + .16f * Mathf.Sin(t * 8.5f), .92f, .05f, Smooth(.35f, .7f, gone) * (1f - Smooth(3.4f, 3.8f, gone)));
            // After every turn of the head they sit on.
            Wear(glasses, hero, .145f - .052f * low, .006f + .022f * low, .13f * low);
            for (float q = Feet + .35f; q < 5.8f; q += .55f)
                Smoke(q, P(q < Come ? -5.1f + (q - Feet) * .95f : Mix(-3.6f, HeroSpot.x, (q - Come) / 1.5f), 0f, 5.6f), 5, .3f, .16f, .7f, D(-.2f, .05f, 0f));
            Smoke(5.72f, P(HeroSpot), 12, .95f, .24f, .9f);
        }

        private static void Wear(Transform prop, Performer person, float y, float z, float tilt)
        {
            prop.SetPositionAndRotation(person.OnHead(0f, y, z), person.HeadTurn(tilt));
            prop.localScale = Vector3.one * person.head.localScale.x;
        }

        // Out from behind the back, twice around the finger, and aimed.
        private void PoseGun(float yaw, bool firing, float kick)
        {
            float t = time, draw = Smooth(8.45f, 8.85f, t), rest = Smooth(Coin + .9f, Coin + 1.15f, t);
            gun.gameObject.SetActive(t > 8.4f);
            if (t < Gun) return;
            if (t < Coin) hero.Arm(0, .42f, -.62f, .06f);
            hero.Nod(-.1f + .06f * kick);
            hero.Arm(1, Mix(.35f, .16f, draw), Mix(-.6f, -.3f, draw) + .02f * kick, Mix(-.5f, .82f, draw) - .05f * kick, 1f - rest);
            hero.Arm(1, .36f, .02f, .3f, rest);
            float spin = Smooth(8.8f, 9.3f, t);
            Stand(gun, hero.arms[1].end.position + hero.forward * .07f + Vector3.up * .03f,
                Turn(0f, yaw, 0f) * Turn((1f - spin) * -4f * Mathf.PI - .03f * kick - 1.95f * rest, 0f, 0f));
            gun.localScale = Vector3.one * Mix(.3f, 1.12f, draw);
            gunWheel.localRotation = Turn(firing ? t * 40f : 0f, 0f, Mathf.PI / 2f);
            LoadGun(Mathf.Clamp01(1f - (t - First) / (Last - First)));
            var muzzle = gun.TransformPoint(Along(0f, .2f, .5f));
            if (firing)
                for (int i = 0; i < 2; i++) Mark(IncidentFx.Look.Sparkle, muzzle + D(.04f, 0f, 0f), .34f + .2f * Mathf.Sin(t * 71f + i * 2f), t * 13f + i, .85f);
            for (int n = 0; n < 3; n++)
            {
                float s = (t - (n == 0 ? Last + .1f : n == 1 ? Coin + .25f : Coin + .6f)) / .7f;
                if (s <= 0f || s >= 1f) continue;
                for (int i = 0; i < 3; i++) Puff(muzzle + D(.1f * i * s, s * .4f + i * .05f, 0f), .13f * (1f - s * .4f), s, Color.white, Quaternion.Euler(i * 70f, i * 110f, 0f));
            }
        }

        // ---- The grandfather
        private void PoseElder()
        {
            float t = time, see = Smooth(2f, 2.3f, t), limp = Smooth(13.1f, 13.9f, t), gape = Smooth(12.6f, 13.3f, t), lost = Smooth(14.4f, 15.4f, t);
            float fall = Mathf.Pow(Smooth(Fall, Fall + .55f, t), 1.6f), shot = t > First + .2f ? 1f - Smooth(Last, Last + .4f, t) : 0f;
            float calm = Smooth(8.6f, 8.85f, t), angry = 1f - calm, jolt = shot * Mathf.Sin(t * 58f) * .03f, startled = Window(8.75f, 8.95f, 9.9f, 10.2f, t), yaw = -Mathf.PI / 2f + .95f * (1f - see);
            elder.Begin(IdleState, t < Daze ? t * 1.2f : Daze * 1.2f + (t - Daze) * .4f, P(OldSpot.x + .1f * shot + .35f * fall + .05f * startled, 0f, OldSpot.z), yaw, .42f * fall,
                -.12f * shot + jolt - .1f * startled - 1.32f * fall, lost * Mathf.Sin(t * 1.9f) * .035f);
            elder.Redden(angry * (.15f + .3f * Smooth(2.6f, 3f, t)), lost * .8f);
            elder.head.localScale = Vector3.one * (1f + angry * .04f * Mathf.Sin(t * 15f) * see + .08f * gape);
            if (t < Feet + .1f)
            {
                // Taps a foot over the alarm clock.
                float tap = Mathf.Max(0f, Mathf.Sin(Mathf.Repeat(t, .42f) / .42f * Mathf.PI)) * (1f - see);
                elder.Foot(0, elder.legs[0].end.position + elder.forward * .04f + Vector3.up * (.09f * tap));
                elder.Bow(.06f * (1f - see));
                elder.Nod(Mix(.24f, -.02f, see), -.15f * (1f - see));
                elder.Arm(1, Mix(.12f, .35f, see), Mix(-.12f, -.35f, see), .62f);
                elder.Arm(0, .42f, -.6f, .06f);
            }
            else if (t < First + .2f)
            {
                // Furious, until the gun comes out.
                elder.Nod(Mix(-.06f, -.05f, calm), 0f, .03f * Mathf.Sin(t * 43f) * angry + .12f * startled);
                if (angry > 0f)
                {
                    elder.Arm(0, .3f, .28f + .16f * Mathf.Sin(t * 17f), .55f);
                    elder.Arm(1, .34f, -.35f, .5f);
                }
                for (int i = 0; i < 2; i++) elder.Arm(i, .42f, .12f * startled - .2f, .5f, calm);
            }
            else
            {
                elder.Nod(Mix(-.18f, -.3f, lost) - .05f * shot + jolt * 2f, .25f * jolt, .1f * Mathf.Sin(t * 1.3f) * lost);
                for (int i = 0; i < 2; i++)
                {
                    elder.Arm(i, .3f, .45f + .25f * Mathf.Sin(t * 29f + i * 2f), .6f, shot * (1f - limp));
                    elder.Arm(i, .2f + .05f * Mathf.Sin(t * 1.9f + i), -.96f, .02f, limp * (1f - fall));
                    elder.Arm(i, .85f, .15f, -.1f, fall);
                }
            }
            elder.ShowPart("Eyes", gape < .02f);
            elder.ShowPart("Beard", gape < .02f);
            Wear(daze, elder, 0f, 0f, 0f);
            SetDaze(gape * (.55f + .45f * lost));
            if (t > 2.05f && t < 2.7f) Mark(IncidentFx.Look.Alarm, elder.OnHead(0f, .82f, 0f), .42f * Overshoot((t - 2.05f) / .25f), .1f * Mathf.Sin(t * 34f) * (1f - Smooth(2.1f, 2.5f, t)));
            if (angry > .5f && t > Come) Mark(IncidentFx.Look.EmoteVein, elder.OnHead(.17f, .42f, .22f), .24f + .05f * Mathf.Exp(-Mathf.Repeat(t, .4f) * 12f), .1f);
            if (startled > .02f)
            {
                Mark(IncidentFx.Look.EmoteQuestion, elder.OnHead(0f, .85f, 0f), .44f * startled, .15f * Mathf.Sin(t * 4f));
                for (int i = 0; i < 3; i++)
                {
                    float k = Mathf.Repeat(t * 1.5f + i / 3f, 1f);
                    Mark(IncidentFx.Look.EmoteDrop, elder.OnHead((i - 1) * .24f, .42f - k * .36f, .2f), .12f * Smooth(0f, .2f, k), -.1f, 1f - Smooth(.75f, 1f, k));
                }
            }
            // One bill sticks to the forehead.
            stuck.gameObject.SetActive(t > 13.6f);
            if (t > 13.6f)
            {
                stuck.SetPositionAndRotation(Vector3.Lerp(P(-.5f, 1.6f, 5.8f), elder.OnHead(.1f, .395f, .205f), (t - 13.6f) / .12f),
                    elder.HeadTurn() * Turn(-.62f, .42f, .35f + .04f * Mathf.Sin(t * 7f)));
                stuck.localScale = Vector3.one * .82f;
            }
            PoseClock(yaw, see, jolt);
            PoseSoul(fall);
            Smoke(Fall + .5f, P(2.6f, .4f, 5.6f), 16, 1.2f, .3f, .8f);
        }

        // Held until it slips out of the hand.
        private void PoseClock(float yaw, float see, float jolt)
        {
            float drop = time - 15.65f;
            clock.localScale = Vector3.one * .62f;
            if (drop < 0f)
            {
                Stand(clock, elder.arms[1].end.position + elder.forward * .1f + Vector3.up * .05f,
                    Turn(0f, yaw + Mathf.PI / 2f - .1f + (time < Feet ? .9f - 1.5f * (1f - see) : 1.2f), jolt * 2f));
                RunClock(time < Daze ? time * .25f : 0f);
                return;
            }
            float k = Mathf.Clamp01(drop / .38f), b = Mathf.Clamp01((drop - .38f) / .4f);
            Stand(clock, P(Mix(1.5f, 1.05f, k) - .35f * b, Mix(.75f, .62f, k * k) + .88f * b * (1f - b) - .28f * b, Mix(5.2f, 6.15f, k) + .3f * b), Turn(.3f * k, -.9f - 1.1f * b, 1.1f * b));
        }

        private void PoseSoul(float fall)
        {
            float t = time, s = t - 16.05f;
            soul.gameObject.SetActive(s > 0f);
            if (s <= 0f) return;
            float k = Smooth(0f, 1.5f, s), bob = .06f * Mathf.Sin(t * 2.1f), bow = Mathf.Sin(k * Mathf.PI);
            var hover = Vector3.Lerp(elder.OnHead(.05f, .98f, .2f) + Vector3.up * bob, P(OldSpot.x + .35f, 1.95f + bob, phase == Phase.Card ? 4.35f : 5.6f), fall);
            Stand(soul, Vector3.Lerp(elder.OnHead(0f, -.05f, .34f), hover, k) + D(-.22f * bow, 0f, .1f * bow),
                Turn(0f, (t > Leave ? 1.05f : Mix(-Mathf.PI / 2f, -.75f, Smooth(.3f, 1.6f, s))) + .12f * Mathf.Sin(t * 1.4f), .07f * Mathf.Sin(t * 1.7f)));
            soul.localScale = new Vector3(Mix(.2f, .78f, k), Mix(.35f, .78f, k), Mix(.2f, .78f, k));
            SwaySoul(Smooth(Fall + .7f, Fall + 1f, t));
        }

        // ---- The last coin and the glint
        private void PoseCoin()
        {
            float t = time;
            coin.gameObject.SetActive(t > Coin + .95f);
            if (t <= Coin + .95f) return;
            coin.localScale = Vector3.one * 1.15f;
            if (t < Flip) { Stand(coin, hero.arms[0].end.position + D(.09f, .08f, 0f), Turn(Mathf.PI / 2f, 0f, 0f)); return; }
            if (t < Land)
            {
                float k = (t - Flip) / (Land - Flip);
                var place = Vector3.Lerp(P(-.95f, 1.35f, 5.4f), elder.OnHead(0f, .55f, -.02f), k) + Vector3.up * (5.8f * k * (1f - k));
                Stand(coin, place, Turn((t - Flip) * 24f, .4f, 0f));
                Mark(IncidentFx.Look.Sparkle, place + D(.03f, .05f, .08f), .3f + .12f * Mathf.Sin(t * 40f), t * 5f, .9f);
                return;
            }
            float b = Mathf.Clamp01((t - Land) / .5f);
            Stand(coin, P(Mix(1.7f, 1.25f, b), Mix(1.78f, .55f, b) + 1.8f * b * (1f - b), Mix(5.6f, 6.25f, b)), Turn(b < 1f ? b * 14f : 1.2f, .4f, 0f));
        }

        private void PoseShine()
        {
            float t = time, k = Window(7f, 7.3f, 7.9f, 8.2f, t), s = Mathf.Clamp01((t - 7.25f) / .6f);
            rays.enabled = k > .01f;
            if (rays.enabled)
            {
                rays.transform.SetPositionAndRotation(hero.OnHead(0f, .1f, -.7f), lens.transform.rotation * Spin(t * .4f, Vector3.forward));
                rays.transform.localScale = Vector3.one * (4.4f * (.75f + .25f * k));
                rays.color = new Color(1f, 1f, 1f, .8f * k);
            }
            if (s <= 0f || s >= 1f) return;
            var glint = hero.OnHead(.15f, .19f, .33f);
            Mark(IncidentFx.Look.Sparkle, glint, .62f * Mathf.Sin(s * Mathf.PI), s * 1.6f);
            Mark(IncidentFx.Look.Sparkle, glint, .3f * Mathf.Sin(s * Mathf.PI), -s * 2f + .4f);
        }
    }
}
