using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The growth tree window: it opens by itself once each settlement, over the settlement card. Title, stars and points,
    // the tree (DeliveryDayHud.GrowthNodes.cs) and the buttons: free reset, back to the settlement, the vehicle window
    // (DeliveryDayHud.Vehicle.cs) and the next day. Built at runtime in the HUD's paper/ink/mint/yellow look.
    public sealed partial class DeliveryDayHud
    {
        // On the settlement canvas (1280×720 reference) the window keeps scale 1 at 1920×1080.
        private const float CardWidth = 1240f, CardHeight = 690f;
        private RectTransform growthWindow;
        private TMP_Text growthTitle, growthStatus;
        private Button growthReset, growthNextDay, growthVehicle;
        private bool growthShownThisSettlement;
        // The settlement parts hidden behind the open tree window, with the CanvasGroup values to give back.
        private readonly List<(CanvasGroup group, float alpha, bool raycasts, bool interactable)> coveredSettlement
            = new List<(CanvasGroup, float, bool, bool)>();

        public bool IsGrowthWindowOpen => growthWindow != null && growthWindow.gameObject.activeSelf;

        private void RefreshGrowth()
        {
            if (!session.IsSettled || session.Progress.IsEnded)
            {
                if (growthWindow != null) CloseGrowthWindow();
                CoverSettlement(false);
                return;
            }
            if (!growthShownThisSettlement) { growthShownThisSettlement = true; OpenGrowthWindow(); }
            else if (IsGrowthWindowOpen) { FitGrowthWindow(); RefreshGrowthWindow(); }
            CoverSettlement(IsGrowthWindowOpen);
        }

        private void OpenGrowthWindow()
        {
            if (!session.IsSettled || session.Progress.IsEnded) return;
            if (growthWindow == null) BuildGrowthWindow();
            growthWindow.gameObject.SetActive(true);
            growthWindow.SetAsLastSibling();
            CoverSettlement(true);
            FitGrowthWindow();
            RefreshGrowthWindow();
            ScrollTreeToTop();
        }

        private void CloseGrowthWindow()
        {
            CloseVehicleWindow();
            HideGrowthPopups();
            if (growthWindow != null) growthWindow.gameObject.SetActive(false);
            CoverSettlement(false);
        }

        // The tree window is smaller than the settlement card, which would show past its sides: while the window is
        // open every other part of the settlement panel is made invisible and unclickable (CanvasGroup, so the
        // settlement's own SetActive calls are untouched), and 「정산 보기」 gives the values back.
        private void CoverSettlement(bool cover)
        {
            if (!cover)
            {
                foreach (var (group, alpha, raycasts, interactable) in coveredSettlement)
                    if (group != null) { group.alpha = alpha; group.blocksRaycasts = raycasts; group.interactable = interactable; }
                coveredSettlement.Clear();
                return;
            }
            if (coveredSettlement.Count > 0 || growthWindow == null) return;
            foreach (Transform part in settlementPanel.transform)
            {
                if (part == growthWindow) continue;
                var group = part.GetComponent<CanvasGroup>();
                if (group == null) group = part.gameObject.AddComponent<CanvasGroup>();
                coveredSettlement.Add((group, group.alpha, group.blocksRaycasts, group.interactable));
                group.alpha = 0f;
                group.blocksRaycasts = false;
                group.interactable = false;
            }
        }

        private void RefreshGrowthWindow()
        {
            var run = session.Progress;
            var settings = session.GrowthSettings;
            growthTitle.text = $"{run.Day}일차 정산 끝 · 특성";
            // One star is one point, so the stars left to the next point are always 1: only the maximum is worth a word.
            string line = $"별 {run.Stars:N0}개 (+{session.StarsToday})   ·   포인트 {GrowthTree.RemainingPoints(run, settings)}개 남음"
                + (GrowthTree.StarsToNextPoint(run.Stars, settings) > 0 ? "" : "   ·   포인트 최대");
            growthStatus.text = line + "\n" + VehicleLine(run, settings);
            RefreshGrowthNodes(run, settings);
            growthReset.interactable = GrowthTree.SpentPoints(run) > 0;
            SetLabel(growthNextDay, $"다음 날 시작  ({run.Day + 1}일차)");
            RefreshVehicleWindow();
        }

        // The settlement canvas is laid out at 1280×720 (by width and height): shrink the card to fit with a margin,
        // never grow it.
        private void FitGrowthWindow()
        {
            var area = ((RectTransform)growthWindow.parent).rect;
            float fit = Mathf.Min(1f, (area.height - 24f) / CardHeight, (area.width - 24f) / CardWidth);
            growthWindow.localScale = Vector3.one * Mathf.Max(0.1f, fit);
        }

        // Tomorrow's vehicle is the equipped one (탈것 창); a vehicle just unlocked is put on by itself and shows as new.
        private string VehicleLine(RunProgress run, GrowthSettings settings)
        {
            int today = session.TodayVehicleTier, tomorrow = session.TomorrowVehicleTier, unlocked = session.UnlockedVehicleTier;
            string text = tomorrow != today
                ? $"새 탈것: {session.VehicleName(tomorrow)} (내일부터 {session.VehicleSpeed(tomorrow):0.#}m/s)"
                : $"탈것: {session.VehicleName(today)} ({session.VehicleSpeed(today):0.#}m/s)";
            if (unlocked + 1 >= settings.Vehicles.Count) return text + "   ·   마지막 탈것";
            var next = settings.VehicleAt(unlocked + 1);
            return text + $"   ·   {next.name}까지 별 {next.stars - run.Stars:N0}개";
        }

        private void BuildGrowthWindow()
        {
            var look = CardLook();
            growthWindow = Panel("GrowthTreeWindow", settlementPanel.transform, CartoonUiStyle.Paper, look, true);
            CartoonUiStyle.Box(growthWindow, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(CardWidth, CardHeight));
            growthTitle = PanelText("Title", growthWindow, 36f, true);
            TopLeft(growthTitle.rectTransform, 28f, 14f, 640f, 48f);
            var hint = PanelText("Hint", growthWindow, 17f, false);
            hint.color = CartoonUiStyle.Muted;
            hint.alignment = TextAlignmentOptions.MidlineRight;
            hint.text = "왼쪽 클릭 찍기  ·  오른쪽 클릭 한 단계 취소  ·  마우스를 올리면 설명  ·  휠로 아래 줄";
            TopLeft(hint.rectTransform, 680f, 22f, 532f, 30f);
            growthStatus = PanelText("Status", growthWindow, 19f, false);
            TopLeft(growthStatus.rectTransform, 28f, 62f, 1184f, 54f);
            BuildGrowthTree(look);
            growthReset = BottomButton("GrowthReset", 20f, 250f, "초기화(무료)", CartoonUiStyle.Paper, look);
            growthReset.onClick.AddListener(() => session.TryResetGrowth());
            var back = BottomButton("GrowthBackToSettlement", 282f, 250f, "정산 보기", CartoonUiStyle.Paper, look);
            back.onClick.AddListener(CloseGrowthWindow);
            growthVehicle = BottomButton("GrowthVehicleButton", 544f, 250f, "탈것", CartoonUiStyle.Paper, look);
            growthVehicle.onClick.AddListener(ToggleVehicleWindow);
            growthNextDay = BottomButton("GrowthNextDay", 806f, 414f, "다음 날 시작", CartoonUiStyle.Mint, look);
            growthNextDay.onClick.AddListener(session.ContinueToNextDay);
            BuildGrowthPopups(look);
        }

        private Image CardLook()
        {
            var card = settlementPanel.transform.Find("Card");
            return card != null ? card.GetComponent<Image>() : null;
        }

        private Button BottomButton(string name, float left, float width, string label, Color color, Image look)
        {
            var button = PanelButton(name, growthWindow, look);
            ((Image)button.targetGraphic).color = color;
            CartoonUiStyle.Box((RectTransform)button.transform, Vector2.zero, new Vector2(left, 18f), new Vector2(width, 56f));
            SetLabel(button, label);
            return button;
        }

        private static RectTransform Panel(string name, Transform parent, Color color, Image look, bool shadow)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image));
            obj.transform.SetParent(parent, false);
            var image = obj.GetComponent<Image>();
            CopyLook(image, look);
            image.color = color;
            CartoonUiStyle.Frame(image, shadow, shadow ? 2.5f : 1.8f);
            return (RectTransform)obj.transform;
        }

        private TMP_Text PanelText(string name, Transform parent, float size, bool display)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            obj.transform.SetParent(parent, false);
            var text = obj.GetComponent<TextMeshProUGUI>();
            text.font = summary.font; text.fontSize = size; text.enableAutoSizing = true; text.fontSizeMin = 13f; text.fontSizeMax = size;
            if (display) CartoonUiStyle.Display(text);
            text.color = CartoonUiStyle.Ink; text.raycastTarget = false;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            return text;
        }

        private Button PanelButton(string name, Transform parent, Image look)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            obj.transform.SetParent(parent, false);
            var image = obj.GetComponent<Image>();
            CopyLook(image, buyInline != null ? buyInline.GetComponent<Image>() : look);
            image.color = CartoonUiStyle.Paper;
            var button = obj.GetComponent<Button>();
            button.targetGraphic = image;
            CartoonUiStyle.Button(button);
            var text = PanelText("Label", obj.transform, 19f, false);
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.Normal;
            var rect = text.rectTransform;
            rect.anchorMin = new Vector2(0.04f, 0.06f); rect.anchorMax = new Vector2(0.96f, 0.94f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return button;
        }

        private static void CopyLook(Image image, Image look)
        {
            if (look == null) return;
            image.sprite = look.sprite; image.type = look.type; image.pixelsPerUnitMultiplier = look.pixelsPerUnitMultiplier;
        }

        // The look's rounded sprite with this corner radius (the card sprite's border is its corner, as HudStyleInstaller sets it).
        private static void Round(Image image, Image look, float radius)
        {
            CopyLook(image, look);
            if (look != null && look.sprite != null && look.type == Image.Type.Sliced && look.sprite.border.x > 0f)
                image.pixelsPerUnitMultiplier = look.sprite.border.x / Mathf.Max(1f, radius);
        }

        // Pixel layout from the window's top-left corner, like the cartoon settlement card.
        private static void TopLeft(RectTransform rect, float left, float top, float width, float height)
            => CartoonUiStyle.Box(rect, new Vector2(0f, 1f), new Vector2(left, -top), new Vector2(width, height));
    }
}
