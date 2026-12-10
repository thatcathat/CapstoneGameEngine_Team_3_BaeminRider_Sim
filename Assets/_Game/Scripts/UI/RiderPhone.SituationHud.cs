using TMPro;
using UnityEngine;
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
        private (RectTransform Root, RectTransform Fill) chickenEscape, monkeyEscape;
        private const float EscapeHudBottom = 138f, EscapeHudStackGap = 96f;
        private Image directionPlate, objectiveClockPlate, dayIcon;
        private TMP_Text objectiveTitle, objectiveDetail, objectiveClock, dayCaption, rewardAmount, rewardDetail, rewardStars;
        private CanvasGroup rewardOpacity;
        private float rewardLeft;
        private DeliveryOrderOffer hudOrder;
        private DeliveryStage hudStage;
        private bool hudChasing, hudLate, hudPicked;
        private int hudMeters = -1, hudSeconds = -1, hudPhase = int.MinValue;

        private Image HudGlyph(string name, Transform parent, HudIcon icon, Color color)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            int index = (int)icon;
            image.sprite = situationIcons != null && index < situationIcons.Length ? situationIcons[index] : null;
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

            var objectiveShadow = Panel("ObjectiveShadow", root, new Color(0f, 0f, 0f, 0.12f), 34f);
            objectiveRoot = Rect("Objective", root);
            HudBox(objectiveRoot, new Vector2(0.5f, 1f), new Vector2(0f, -objectiveTop), new Vector2(560f, 68f));
            objectiveShadow.transform.SetParent(objectiveRoot, false);
            Stretch(objectiveShadow.rectTransform, 0f);
            objectiveShadow.rectTransform.anchoredPosition = new Vector2(0f, -4f);
            var plate = Panel("Card", objectiveRoot, CartoonUiStyle.Paper, 18f);
            Stretch(plate.rectTransform, 0f);
            directionPlate = Panel("DirectionPlate", plate.transform, HudMint, 23f);
            HudBox(directionPlate.rectTransform, new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(46f, 46f));
            directionIcon = HudGlyph("Direction", directionPlate.transform, HudIcon.Navigation, Ink).rectTransform;
            Stretch(directionIcon, 11f);
            objectiveTitle = Label("Target", plate.transform, 20f, Ink, true, TextAlignmentOptions.MidlineLeft);
            Place(objectiveTitle.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(70f, -23f), new Vector2(-248f, 23f));
            objectiveDetail = Label("Distance", plate.transform, 21f, Ink, true, TextAlignmentOptions.MidlineRight);
            HudBox(objectiveDetail.rectTransform, new Vector2(1f, 0.5f), new Vector2(-180f, 0f), new Vector2(68f, 44f));
            var divider = Panel("Divider", plate.transform, new Color32(230, 233, 235, 255), 1f);
            HudBox(divider.rectTransform, new Vector2(1f, 0.5f), new Vector2(-164f, 0f), new Vector2(1f, 26f));
            objectiveClockPlate = Panel("Deadline", plate.transform, SoftGray, 22f);
            HudBox(objectiveClockPlate.rectTransform, new Vector2(1f, 0.5f), new Vector2(-12f, 0f), new Vector2(140f, 44f));
            var timer = HudGlyph("Timer", objectiveClockPlate.transform, HudIcon.Timer, Ink);
            HudBox(timer.rectTransform, new Vector2(0f, 0.5f), new Vector2(12f, 0f), new Vector2(20f, 20f));
            objectiveClock = Label("Time", objectiveClockPlate.transform, 20f, Ink, true, TextAlignmentOptions.Center);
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
            chickenEscape = BuildEscapeCue(root, "ChickenEscape", "닭 떼어내기 · 연타", HudOrange, "SPACE");
            monkeyEscape = BuildEscapeCue(root, "MonkeyEscape", "원숭이 탈출 · 연타", HudMint, "A", "D");
        }

        private (RectTransform Root, RectTransform Fill) BuildEscapeCue(RectTransform canvas, string name, string prompt,
            Color color, string firstKey, string secondKey = null)
        {
            var root = Rect(name, canvas);
            HudBox(root, new Vector2(0.5f, 0f), new Vector2(0f, EscapeHudBottom), new Vector2(316f, 82f));
            var card = Panel("Card", root, CartoonUiStyle.Paper, 16f);
            Stretch(card.rectTransform, 0f);
            var caption = Label("EscapePrompt", root, 20f, Ink, true, TextAlignmentOptions.MidlineLeft);
            caption.text = prompt;
            HudBox(caption.rectTransform, new Vector2(0f, 1f), new Vector2(16f, -8f), new Vector2(194f, 34f));
            if (secondKey == null) BuildEscapeKey(root, firstKey, -16f, 80f, color);
            else
            {
                BuildEscapeKey(root, firstKey, -58f, 34f, color);
                BuildEscapeKey(root, secondKey, -16f, 34f, color);
            }
            var track = Panel("DayTrack", root, SoftGray, 6f);
            Place(track.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(16f, 14f), new Vector2(-16f, 27f));
            var fill = Panel("Progress", track.transform, color, 6f);
            Stretch(fill.rectTransform, 0f);
            root.gameObject.SetActive(false);
            return (root, fill.rectTransform);
        }

        private void BuildEscapeKey(RectTransform root, string key, float x, float width, Color color)
        {
            var chip = Panel("Key" + key, root, color, 6f);
            HudBox(chip.rectTransform, Vector2.one, new Vector2(x, -8f), new Vector2(width, 34f));
            var text = Label("KeyLabel", chip.rectTransform, 18f, Ink, true, TextAlignmentOptions.Center);
            text.text = key;
            Stretch(text.rectTransform, 0f);
        }

        private void RefreshEscapeHud()
        {
            bool visible = rider != null && session.CanMove && !SceneController.IsLoading;
            float chickens = visible ? rider.ChickenEscapeRemaining : 0f;
            float monkey = visible ? rider.MonkeyEscapeRemaining : 0f;
            ShowEscapeCue(monkeyEscape, monkey, EscapeHudBottom);
            ShowEscapeCue(chickenEscape, chickens, EscapeHudBottom + (monkey > 0f ? EscapeHudStackGap : 0f));
        }

        private static void ShowEscapeCue((RectTransform Root, RectTransform Fill) cue, float remaining, float height)
        {
            cue.Root.gameObject.SetActive(remaining > 0f);
            if (remaining <= 0f) return;
            cue.Root.anchoredPosition = new Vector2(0f, height);
            cue.Fill.anchorMax = new Vector2(remaining, 1f);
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
                objectiveDetail.text = $"{meters}<size=65%>m</size>";
                hudMeters = meters;
            }
            double seconds = !session.HasPickedUp ? order.TimeLimitSeconds : session.IsOrderLate ? session.OrderOverdueSeconds : session.OrderRemainingSeconds;
            int whole = Mathf.CeilToInt((float)seconds);
            if (changed || hudSeconds != whole || hudLate != session.IsOrderLate || hudPicked != session.HasPickedUp)
            {
                objectiveClock.text = (!session.HasPickedUp ? "제한 " : session.IsOrderLate ? "지각 +" : "") + Clock(seconds);
                objectiveClockPlate.color = session.IsOrderLate ? new Color32(255, 215, 207, 255)
                    : !session.HasPickedUp ? SoftGray : seconds <= 20d ? HudOrange : new Color32(210, 249, 238, 255);
                hudSeconds = whole;
                hudLate = session.IsOrderLate;
                hudPicked = session.HasPickedUp;
            }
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
