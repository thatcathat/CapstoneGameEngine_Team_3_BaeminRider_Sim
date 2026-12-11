using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The approved HTML HUD: delivery state above the world, payment at the bottom right,
    // and short comic reactions near the rider. The phone retains app notifications.
    public sealed partial class RiderPhone
    {
        [Header("HTML situation HUD")]
        [SerializeField] private bool enableSituationHud;
        [SerializeField] private Sprite[] situationIcons;
        [SerializeField, Min(0f)] private float objectiveTop = 16f;
        [SerializeField, Min(1f)] private float situationSeconds = 4.2f;
        public bool UsesSituationHud => enableSituationHud;

        private enum HudIcon { Navigation, Store, Flag, Timer, Sun, Sunset, Check, Alert, Recovery, Package }
        private static readonly Color HudMint = CartoonUiStyle.Mint;
        private static readonly Color HudOrange = CartoonUiStyle.Yellow;
        private static readonly Color HudBlue = new Color32(118, 179, 238, 255);
        private Canvas situationCanvas, escapeHudCanvas;
        internal Canvas EscapeHudCanvas => escapeHudCanvas;
        private RectTransform objectiveRoot, directionIcon, dayFill, rewardRoot, dayRoot;
        private sealed class EscapeCue
        {
            public RectTransform Root, FirstKey, SecondKey;
            public Image Fill;
            public float FirstImpact, SecondImpact;
        }

        private EscapeCue chickenEscape, monkeyEscape;
        private bool animateEscapeCues;
        private const float EscapeImpactSeconds = 0.30f, AnimatedEscapeStackGap = 184f, EscapeKeyHeight = 38f;
        private const float EscapeHudBottom = 138f, EscapeHudStackGap = 96f;
        private Image directionPlate, objectiveClockPlate, dayIcon;
        private static readonly Color ObjectiveCapsuleColor = new Color32(248, 230, 188, 255);
        private static readonly Color ObjectiveCapsuleInk = new Color32(22, 18, 14, 255);
        private TMP_Text objectiveTitle, objectiveDetail, objectiveClock, dayCaption, rewardAmount, rewardDetail, rewardStars;
        private CanvasGroup rewardOpacity;
        private float rewardLeft;
        private DeliveryOrderOffer hudOrder;
        private DeliveryStage hudStage;
        private bool hudChasing, hudLate, hudPicked;
        private int hudMeters = -1, hudSeconds = -1, hudPhase = int.MinValue;

        internal (Sprite Food, Sprite Warning, TMP_FontAsset BodyFont) TutorialArt
            => (SituationIcon(HudIcon.Package), SituationIcon(HudIcon.Alert), font);

        private Sprite SituationIcon(HudIcon icon)
        {
            int index = (int)icon;
            return situationIcons != null && index < situationIcons.Length ? situationIcons[index] : null;
        }

        private Image HudGlyph(string name, Transform parent, HudIcon icon, Color color)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.sprite = SituationIcon(icon);
            image.preserveAspect = true;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static void HudBox(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private void BuildSituationHud()
        {
            if (!enableSituationHud) return;
            var root = Rect("SituationHUD", transform);
            situationCanvas = CreateHudCanvas(root, 0);

            bool cartoonObjective = noticeGlossSprite != null;
            var objectiveShadow = Panel("ObjectiveShadow", root, new Color(0f, 0f, 0f, 0.12f), 34f);
            objectiveRoot = Rect("Objective", root);
            HudBox(objectiveRoot, new Vector2(0.5f, 1f), new Vector2(0f, -objectiveTop), new Vector2(560f, 68f));
            objectiveShadow.transform.SetParent(objectiveRoot, false);
            Stretch(objectiveShadow.rectTransform, 0f);
            objectiveShadow.rectTransform.anchoredPosition = new Vector2(0f, -4f);
            var plate = Panel("Card", objectiveRoot, CartoonUiStyle.Paper, 18f);
            Stretch(plate.rectTransform, 0f);
            if (cartoonObjective)
            {
                objectiveShadow.enabled = false;
                foreach (var effect in plate.GetComponents<Shadow>())
                    if (effect.GetType() == typeof(Shadow)) effect.enabled = false;
                CartoonUiStyle.Frame(plate, false, 3.5f);
                plate.pixelsPerUnitMultiplier = 48f / 14f;
                AddObjectiveGloss(plate.rectTransform, new Vector2(9f, -4f), 23f, 0.72f);
            }
            directionPlate = Panel("DirectionPlate", plate.transform, HudMint, 23f);
            HudBox(directionPlate.rectTransform, new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(46f, 46f));
            if (cartoonObjective)
            {
                directionPlate.pixelsPerUnitMultiplier = 48f / 23f;
                CartoonUiStyle.Frame(directionPlate, false, 2f);
                AddObjectiveGloss(directionPlate.rectTransform, new Vector2(3f, -3f), 20f, 0.8f);
            }
            directionIcon = HudGlyph("Direction", directionPlate.transform, HudIcon.Navigation, Ink).rectTransform;
            Stretch(directionIcon, 11f);
            objectiveTitle = Label("Target", plate.transform, 20f, Ink, true, TextAlignmentOptions.MidlineLeft);
            Place(objectiveTitle.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(70f, -23f), new Vector2(cartoonObjective ? -258f : -248f, 23f));
            if (cartoonObjective)
            {
                var distancePlate = Panel("DistanceCapsule", plate.rectTransform, ObjectiveCapsuleColor, 18f, applyStyle: false);
                HudBox(distancePlate.rectTransform, new Vector2(1f, 0.5f), new Vector2(-175f, 0f), new Vector2(74f, 36f));
                AddObjectiveGloss(distancePlate.rectTransform, new Vector2(3f, -2f), 17f, 0.76f);
            }
            objectiveDetail = Label("Distance", plate.transform, 21f, Ink, true, TextAlignmentOptions.MidlineRight);
            if (cartoonObjective)
            {
                HudBox(objectiveDetail.rectTransform, new Vector2(1f, 0.5f), new Vector2(-179f, 0f), new Vector2(66f, 36f));
                objectiveDetail.alignment = TextAlignmentOptions.Center;
                objectiveDetail.color = ObjectiveCapsuleInk;
                objectiveDetail.enableAutoSizing = true;
                objectiveDetail.fontSizeMin = 10f;
                objectiveDetail.fontSizeMax = 21f;
                objectiveDetail.overflowMode = TextOverflowModes.Overflow;
            }
            else
            {
                HudBox(objectiveDetail.rectTransform, new Vector2(1f, 0.5f), new Vector2(-180f, 0f), new Vector2(68f, 44f));
                var divider = Panel("Divider", plate.transform, new Color32(230, 233, 235, 255), 1f);
                HudBox(divider.rectTransform, new Vector2(1f, 0.5f), new Vector2(-164f, 0f), new Vector2(1f, 26f));
            }
            objectiveClockPlate = Panel("Deadline", plate.transform, SoftGray, 22f);
            HudBox(objectiveClockPlate.rectTransform, new Vector2(1f, 0.5f), new Vector2(-12f, 0f), new Vector2(140f, 44f));
            if (cartoonObjective)
            {
                objectiveClockPlate.pixelsPerUnitMultiplier = 48f / 22f;
                AddObjectiveGloss(objectiveClockPlate.rectTransform, new Vector2(3f, -2f), 19f, 0.76f);
            }
            var timer = HudGlyph("Timer", objectiveClockPlate.transform, HudIcon.Timer, Ink);
            HudBox(timer.rectTransform, new Vector2(0f, 0.5f), new Vector2(12f, 0f), new Vector2(20f, 20f));
            objectiveClock = Label("Time", objectiveClockPlate.transform, 20f, Ink, true, TextAlignmentOptions.Center);
            if (cartoonObjective)
            {
                objectiveClock.color = ObjectiveCapsuleInk;
            }
            objectiveClock.enableAutoSizing = true;
            objectiveClock.fontSizeMin = 15f;
            objectiveClock.fontSizeMax = 20f;
            Place(objectiveClock.rectTransform, Vector2.zero, Vector2.one, new Vector2(36f, 0f), new Vector2(-8f, 0f));

            dayRoot = Rect("DayCue", root);
            HudBox(dayRoot, new Vector2(0f, 1f), new Vector2(24f, -22f), new Vector2(176f, 64f));
            var dayCard = Panel("Card", dayRoot, CartoonUiStyle.Paper, 16f);
            Stretch(dayCard.rectTransform, 0f);
            dayIcon = HudGlyph("Sun", dayRoot, HudIcon.Sun, Ink);
            HudBox(dayIcon.rectTransform, new Vector2(0f, 1f), new Vector2(14f, -10f), new Vector2(26f, 26f));
            dayCaption = Label("Phase", dayRoot, 18f, Ink, true, TextAlignmentOptions.MidlineLeft);
            HudBox(dayCaption.rectTransform, new Vector2(0f, 1f), new Vector2(50f, -6f), new Vector2(114f, 36f));
            var track = Panel("DayTrack", dayRoot, new Color32(222, 229, 225, 255), 3f);
            Place(track.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(16f, 12f), new Vector2(-16f, 17f));
            dayFill = Panel("Progress", track.transform, HudOrange, 3f).rectTransform;
            Stretch(dayFill, 0f);

            var reward = Panel("DeliveryReward", root, CartoonUiStyle.Paper, 18f);
            rewardRoot = reward.rectTransform;
            HudBox(rewardRoot, new Vector2(1f, 0f), new Vector2(-36f, 36f), new Vector2(440f, 80f));
            rewardOpacity = rewardRoot.gameObject.AddComponent<CanvasGroup>();
            var checkPlate = Panel("CheckPlate", rewardRoot, HudMint, 25f);
            HudBox(checkPlate.rectTransform, new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(50f, 50f));
            var check = HudGlyph("Check", checkPlate.transform, HudIcon.Check, Ink);
            Stretch(check.rectTransform, 12f);
            var done = Label("Completed", rewardRoot, 20f, Ink, true, TextAlignmentOptions.MidlineLeft);
            done.text = "배달 완료";
            HudBox(done.rectTransform, new Vector2(0f, 1f), new Vector2(78f, -6f), new Vector2(148f, 36f));
            rewardDetail = Label("Result", rewardRoot, 14f, Muted, false, TextAlignmentOptions.MidlineLeft);
            HudBox(rewardDetail.rectTransform, Vector2.zero, new Vector2(78f, 9f), new Vector2(148f, 26f));
            rewardAmount = Label("Payment", rewardRoot, 26f, Ink, true, TextAlignmentOptions.MidlineRight);
            HudBox(rewardAmount.rectTransform, new Vector2(1f, 1f), new Vector2(-22f, -4f), new Vector2(192f, 40f));
            // Growth stars from this call, under the pay, so each delivery shows both rewards at once. Box 30 for size 18:
            // under ~1.5x the font size the Korean line does not fit and the ellipsis hides it (see Label).
            rewardStars = Label("Stars", rewardRoot, 18f, Ink, true, TextAlignmentOptions.MidlineRight);
            HudBox(rewardStars.rectTransform, new Vector2(1f, 0f), new Vector2(-22f, 5f), new Vector2(192f, 30f));
            objectiveRoot.gameObject.SetActive(false);
            rewardRoot.gameObject.SetActive(false);
            BuildComicEffects();
        }

        private void AddObjectiveGloss(RectTransform parent, Vector2 inset, float size, float opacity)
        {
            var gloss = NoteDecoration("Gloss", parent, noticeGlossSprite);
            HudBox(gloss.rectTransform, new Vector2(0f, 1f), inset, Vector2.one * size);
            gloss.color = new Color(1f, 1f, 1f, opacity);
        }

        private static Canvas CreateHudCanvas(RectTransform root, int sortingOrder)
        {
            var canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = root.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            return canvas;
        }

        private void BuildEscapeHud()
        {
            var root = Rect("EscapeHUD", transform);
            escapeHudCanvas = CreateHudCanvas(root, 51);
            animateEscapeCues = gameObject.scene.path == DestinationGuide.ExpandedScenePath;
            chickenEscape = BuildEscapeCue(root, "ChickenEscape", "닭 떼어내기 · 연타", animateEscapeCues ? HudMint : HudOrange, "SPACE");
            monkeyEscape = BuildEscapeCue(root, "MonkeyEscape", "원숭이 탈출 · 연타", HudMint, "A", "D");
        }

        private EscapeCue BuildEscapeCue(RectTransform canvas, string name, string prompt,
            Color color, string firstKey, string secondKey = null)
        {
            var root = Rect(name, canvas);
            HudBox(root, new Vector2(0.5f, 0f), new Vector2(0f, EscapeHudBottom), new Vector2(316f, 82f));
            var card = Panel("Card", root, CartoonUiStyle.Paper, 16f);
            Stretch(card.rectTransform, 0f);
            var cue = new EscapeCue { Root = root };
            var caption = Label("EscapePrompt", root, animateEscapeCues ? 23f : 20f,
                animateEscapeCues ? new Color32(23, 23, 20, 255) : Ink, true,
                animateEscapeCues ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft);
            caption.text = prompt;
            if (animateEscapeCues)
            {
                CartoonUiStyle.UseBubbleFont(caption, 17f);
                Place(caption.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(16f, -47f), new Vector2(-16f, -7f));
                cue.FirstKey = BuildEscapeKey(root, firstKey, secondKey == null ? 0f : -39f,
                    secondKey == null ? 114f : 54f, color);
                if (secondKey != null) cue.SecondKey = BuildEscapeKey(root, secondKey, 39f, 54f, color);
            }
            else if (secondKey == null) BuildEscapeKey(root, firstKey, -16f, 80f, color);
            else
            {
                BuildEscapeKey(root, firstKey, -58f, 34f, color);
                BuildEscapeKey(root, secondKey, -16f, 34f, color);
            }

            var track = Panel("DayTrack", root, SoftGray, 6f);
            Place(track.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(16f, animateEscapeCues ? 13f : 14f),
                new Vector2(-16f, animateEscapeCues ? 31f : 27f));
            cue.Fill = Panel("Progress", track.transform, color, 6f);
            Stretch(cue.Fill.rectTransform, 0f);
            root.gameObject.SetActive(false);
            return cue;
        }

        private RectTransform BuildEscapeKey(RectTransform root, string key, float x, float width, Color color)
        {
            var chip = Panel("Key" + key, root, color, animateEscapeCues ? 8f : 6f);
            if (animateEscapeCues)
            {
                var rect = chip.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
                rect.pivot = Vector2.one * 0.5f;
                rect.anchoredPosition = new Vector2(x, EscapeKeyHeight);
                rect.sizeDelta = new Vector2(width, 50f);
                CartoonUiStyle.Frame(chip, true, 3f);
            }
            else HudBox(chip.rectTransform, Vector2.one, new Vector2(x, -8f), new Vector2(width, 34f));
            var text = Label("KeyLabel", chip.rectTransform, animateEscapeCues ? 25f : 18f,
                animateEscapeCues ? Color.black : Ink, true, TextAlignmentOptions.Center);
            if (animateEscapeCues) CartoonUiStyle.UseBubbleFont(text, 17f);
            text.text = key;
            Stretch(text.rectTransform, 0f);
            return chip.rectTransform;
        }

        private void RefreshEscapeHud(float dt)
        {
            bool visible = rider != null && session.CanMove && !SceneController.IsLoading;
            float chickens = visible ? rider.ChickenEscapeRemaining : 0f;
            float monkey = visible ? rider.MonkeyEscapeRemaining : 0f;
            var keyboard = animateEscapeCues && visible ? Keyboard.current : null;
            ShowEscapeCue(monkeyEscape, monkey, EscapeHudBottom, dt,
                keyboard?.aKey.wasPressedThisFrame == true, keyboard?.dKey.wasPressedThisFrame == true);
            float gap = animateEscapeCues ? AnimatedEscapeStackGap : EscapeHudStackGap;
            ShowEscapeCue(chickenEscape, chickens, EscapeHudBottom + (monkey > 0f ? gap : 0f), dt,
                keyboard?.spaceKey.wasPressedThisFrame == true, false);
        }

        private static void ShowEscapeCue(EscapeCue cue, float remaining, float height, float dt, bool firstPressed, bool secondPressed)
        {
            cue.Root.gameObject.SetActive(remaining > 0f);
            if (remaining <= 0f)
            {
                cue.FirstImpact = cue.SecondImpact = 0f;
                return;
            }
            cue.Root.anchoredPosition = new Vector2(0f, height);
            cue.Fill.rectTransform.anchorMax = new Vector2(remaining, 1f);
            if (cue.FirstKey == null) return;

            cue.FirstImpact = firstPressed ? EscapeImpactSeconds : Mathf.Max(0f, cue.FirstImpact - dt);
            cue.SecondImpact = secondPressed ? EscapeImpactSeconds : Mathf.Max(0f, cue.SecondImpact - dt);
            AnimateEscapeKey(cue.FirstKey, cue.FirstImpact);
            if (cue.SecondKey != null) AnimateEscapeKey(cue.SecondKey, cue.SecondImpact);
        }

        private static void AnimateEscapeKey(RectTransform key, float impact)
        {
            float strength = impact / EscapeImpactSeconds;
            float phase = (1f - strength) * 2f * Mathf.PI;
            float bounce = -Mathf.Cos(phase) * strength;
            float lift = bounce * (bounce > 0f ? 24f : 7f);
            key.anchoredPosition = new Vector2(key.anchoredPosition.x, EscapeKeyHeight + lift);
            key.localScale = new Vector3(1f - 0.23f * bounce, 1f + 0.36f * bounce, 1f);
            key.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(phase) * strength * 15f);
        }

        private void DeliverySituation(int reward, bool late, int stars)
        {
            if (rewardAmount == null) return;
            rewardAmount.text = $"+{reward:N0}원";
            rewardStars.text = stars > 0 ? $"별 +{stars}" : "";
            rewardDetail.text = late ? "지각 보상 지급" : "정시 배달!";
            rewardLeft = situationSeconds;
        }

        private void RefreshSituationHud(float dt)
        {
            if (!enableSituationHud || situationCanvas == null) return;
            bool covered = session.IsPaused || session.IsSettled || session.IsMapOpen || session.IsCallOpen || session.IsOrderViewOpen;
            var order = session.ActiveOrder;
            objectiveRoot.gameObject.SetActive(!covered && order != null);
            dayRoot.gameObject.SetActive(!session.IsPaused && !session.IsSettled && !(session.IsMapOpen && !session.IsCallOpen));
            float share = Mathf.Clamp01((float)session.DayProgress);
            int phase = !session.HasDayStarted ? -1 : Mathf.Min(4, Mathf.FloorToInt(share * 4f));
            if (hudPhase != phase)
            {
                hudPhase = phase;
                dayCaption.text = PhaseName(share, session.HasDayStarted);
                int icon = (int)(share >= 0.75f ? HudIcon.Sunset : HudIcon.Sun);
                if (situationIcons != null && icon < situationIcons.Length) dayIcon.sprite = situationIcons[icon];
            }
            dayFill.anchorMax = new Vector2(share, 1f);
            dayFill.offsetMin = dayFill.offsetMax = Vector2.zero;
            if (!covered)
            {
                rewardLeft = Mathf.Max(0f, rewardLeft - dt);
            }
            rewardRoot.gameObject.SetActive(!covered && rewardLeft > 0f);
            rewardOpacity.alpha = Mathf.Clamp01(rewardLeft / 0.35f);
            if (order == null) { hudOrder = null; return; }
            bool lost = session.Stage == DeliveryStage.FoodLost || session.Stage == DeliveryStage.FoodDropped;
            bool pickup = session.Stage == DeliveryStage.Pickup || session.IsRecoveringFood && !session.IsChasingFood;
            bool changed = hudOrder != order || hudStage != session.Stage || hudChasing != session.IsChasingFood;
            if (changed)
            {
                string action = session.Stage == DeliveryStage.FoodDropped ? "회수" : session.IsChasingFood ? "추격" : session.IsRecoveringFood ? "재수령" : pickup ? "수령" : "전달";
                string target = session.Stage == DeliveryStage.FoodDropped ? "떨어진 음식" : session.IsChasingFood ? "음식 도둑" : pickup ? order.RestaurantName : order.CustomerName + "님";
                objectiveTitle.text = $"<size=80%><color=#68757B>{action}</color></size>  {target}";
                directionPlate.color = lost ? new Color32(255, 215, 207, 255) : pickup ? HudOrange : HudMint;
            }
            if (session.Target != null) directionIcon.localRotation = Quaternion.Euler(0f, 0f, 45f - TargetBearing(session.Target.position));
            int meters = Mathf.RoundToInt(session.TargetDistance);
            if (changed || hudMeters != meters)
            {
                objectiveDetail.SetText(CartoonUiStyle.DistanceTextFormat, meters);
                hudMeters = meters;
            }
            double seconds = !session.HasPickedUp ? order.TimeLimitSeconds : session.IsOrderLate ? session.OrderOverdueSeconds : session.OrderRemainingSeconds;
            int whole = Mathf.CeilToInt((float)seconds);
            if (changed || hudSeconds != whole || hudLate != session.IsOrderLate || hudPicked != session.HasPickedUp)
            {
                objectiveClock.text = (!session.HasPickedUp ? "제한 " : session.IsOrderLate ? "지각 +" : "") + Clock(seconds);
                objectiveClockPlate.color = session.IsOrderLate ? new Color32(255, 215, 207, 255)
                    : !session.HasPickedUp ? SoftGray : seconds <= 5d ? CartoonUiStyle.Coral : seconds <= 20d ? HudOrange
                    : noticeGlossSprite != null ? ObjectiveCapsuleColor : new Color32(210, 249, 238, 255);
                hudSeconds = whole;
                hudLate = session.IsOrderLate;
                hudPicked = session.HasPickedUp;
            }
            // The plate grows around its middle (its pivot is the right edge) with the beats of ScreenFx.
            var clockPlate = objectiveClockPlate.rectTransform;
            clockPlate.localScale = Vector3.one * (1f + ScreenFx.ClockBump);
            clockPlate.anchoredPosition = new Vector2(-12f + clockPlate.rect.width * 0.5f * ScreenFx.ClockBump + ScreenFx.ClockShake, 0f);
            hudOrder = order;
            hudStage = session.Stage;
            hudChasing = session.IsChasingFood;
        }

        private RectTransform SituationMapPin(string name, RectTransform map, out TMP_Text text)
        {
            bool player = name == "Me", shop = name.StartsWith("Shop");
            var pin = Panel(name, map, player ? HudBlue : shop ? HudOrange : HudMint, player || shop ? 18f : 9f);
            var rect = pin.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            bool numbered = name.Length > 0 && char.IsDigit(name[name.Length - 1]);
            rect.sizeDelta = new Vector2(numbered ? 40f : 28f, 28f);
            var outline = pin.gameObject.AddComponent<Outline>();
            outline.effectColor = Color.white;
            outline.effectDistance = new Vector2(1.5f, 1.5f);
            var glyph = HudGlyph("Icon", rect, player ? HudIcon.Navigation : shop ? HudIcon.Store : HudIcon.Flag, player ? Color.white : Ink);
            HudBox(glyph.rectTransform, new Vector2(0f, 0.5f), new Vector2(5f, 0f), new Vector2(18f, 18f));
            if (player) glyph.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            text = Label("Label", rect, 13f, Ink, true, TextAlignmentOptions.Center);
            Place(text.rectTransform, Vector2.zero, Vector2.one, new Vector2(23f, 0f), new Vector2(-3f, 0f));
            text.text = numbered ? name[name.Length - 1].ToString() : "";
            return rect;
        }
    }
}
