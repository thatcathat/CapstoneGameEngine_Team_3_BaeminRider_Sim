using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The receipt stays intact; the next-day controls share one paper surface with two interchangeable bodies.
    public sealed partial class DeliveryDayHud
    {
        private const float CardWidth = 1240f, CardHeight = 690f;
        private const float PrepBodyLeft = 32f, PrepBodyTop = 154f, PrepBodyWidth = 1176f, PrepBodyHeight = 428f;
        private const float PrepTabSeconds = .23f, PrepTabTravel = 18f;
        private static readonly Color PrepMutedPaper = new Color32(233, 233, 225, 255);
        private static readonly Color PrepInsetPaper = new Color32(249, 241, 216, 255);
        private static readonly Color QuietRule = new Color32(188, 184, 162, 255);
        private static readonly Color DispatchInk = new Color32(30, 97, 78, 255);
        private static readonly Color DispatchMint = new Color32(102, 210, 177, 255);
        private static readonly Color ActionGrey = new Color32(139, 147, 137, 255);
        private static Sprite plusGlyph, checkGlyph, backGlyph, dispatchDisc, departureTicket;
        private RectTransform growthWindow, growthTreePage;
        private TMP_Text growthDay, growthStars, growthPoints, growthTomorrow;
        private GameObject growthTomorrowDisplay;
        private Button growthReset, growthNextDay, growthVehicle, growthTreeTab;
        private CanvasGroup prepVisibleBody;
        private RectTransform prepBodyViewport, prepTabIndicator;
        private TornPaper preparationPaper;
        private float prepFadeStart, prepDirection, prepIndicatorFrom, prepIndicatorTo;
        private bool vehicleTab, useCompactGrowthHeader;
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
            if (IsGrowthWindowOpen) { FitGrowthWindow(); RefreshGrowthWindow(); }
            CoverSettlement(IsGrowthWindowOpen);
        }

        private void OpenGrowthWindow()
        {
            if (!session.IsSettled || session.IsEnding || session.Progress.IsEnded) return;
            bool fromPointer = CartoonButtonFeedback.WasPointerClick(buyInline);
            bool first = growthWindow == null;
            if (first) BuildGrowthWindow();
            growthWindow.gameObject.SetActive(true);
            growthWindow.SetAsLastSibling();
            CoverSettlement(true);
            FitGrowthWindow();
            SetPreparationTab(vehicleTab, false);
            if (first) ScrollTreeToTop();
            if (UnityEngine.EventSystems.EventSystem.current != null)
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(fromPointer ? null
                    : (vehicleTab ? growthVehicle : growthTreeTab).gameObject);
        }

        private void CloseGrowthWindow(bool fromPointer = false)
        {
            bool wasOpen = IsGrowthWindowOpen;
            HideGrowthPopups();
            if (growthWindow != null) growthWindow.gameObject.SetActive(false);
            CoverSettlement(false);
            if (wasOpen && settlementPanel.activeInHierarchy && buyInline != null && buyInline.gameObject.activeInHierarchy
                && UnityEngine.EventSystems.EventSystem.current != null)
                // A mouse click should not leave the restored button looking permanently hovered.
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(fromPointer ? null : buyInline.gameObject);
        }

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
            string day = run.IsEndless ? $"무한 {run.EndlessDay}일차" : $"{run.Day}일차";
            SetText(growthDay, $"배달 일지  /  {day} 정산");
            SetText(growthStars, $"누적 별 {run.Stars:N0}개 · 오늘 +{session.StarsToday:N0}개");
            SetText(growthPoints, $"남은 특성 포인트 {GrowthTree.RemainingPoints(run, settings):N0}개");
            int tomorrow = session.TomorrowVehicleTier;
            string tomorrowName = tomorrow == 0 ? "도보" : session.VehicleName(tomorrow);
            SetText(growthTomorrow, useCompactGrowthHeader ? tomorrowName : $"내일 출발 · {tomorrowName}");
            if (!vehicleTab) RefreshGrowthNodes(run, settings);
            growthReset.interactable = GrowthTree.SpentPoints(run) > 0;
            growthReset.image.color = growthReset.interactable ? new Color32(234, 228, 203, 255) : new Color32(241, 237, 222, 255);
            growthReset.GetComponentInChildren<TMP_Text>().color = growthReset.interactable ? CartoonUiStyle.Ink : CartoonUiStyle.Muted;
            string nextDay = run.IsEndless ? $"무한 {run.EndlessDay + 1}일차" : $"{run.Day + 1}일차";
            SetLabel(growthNextDay, $"다음 날 시작 · {nextDay}");
            RefreshVehicleWindow();
        }

        private void FitGrowthWindow()
        {
            var area = ((RectTransform)growthWindow.parent).rect;
            float fit = Mathf.Min(1f, (area.height - 24f) / CardHeight, (area.width - 24f) / CardWidth);
            fit = Mathf.Max(0.1f, fit);
            growthWindow.localScale = Vector3.one * fit;
            FitTreeLinkThickness(fit);
            preparationPaper.PatternScale = Mathf.Max(0.1f, ReceiptFit(area.width, area.height)) / fit;
            if (prepVisibleBody != null && prepVisibleBody.alpha < 1f)
                UpdatePreparationTransition((Time.unscaledTime - prepFadeStart) / PrepTabSeconds);
        }

        private void UpdatePreparationTransition(float time)
        {
            float t = Mathf.Clamp01(time);
            float eased = 1f - (1f - t) * (1f - t) * (1f - t);
            prepVisibleBody.alpha = eased;
            ((RectTransform)prepVisibleBody.transform).anchoredPosition = new Vector2(5f + prepDirection * PrepTabTravel * (1f - eased), -5f);

            var marker = prepTabIndicator.anchoredPosition;
            marker.x = Mathf.Lerp(prepIndicatorFrom, prepIndicatorTo, eased);
            prepTabIndicator.anchoredPosition = marker;
        }

        private void SetPreparationTab(bool showVehicles, bool animate)
        {
            bool changed = vehicleTab != showVehicles;
            if (changed || !animate) HideGrowthPopups();
            if (growthScroll != null) growthScroll.StopMovement();
            vehicleTab = showVehicles;
            growthTreePage.gameObject.SetActive(!showVehicles);
            growthVehicleWindow.gameObject.SetActive(showVehicles);
            growthTreeTab.GetComponentInChildren<TMP_Text>().color = showVehicles ? CartoonUiStyle.Muted : DispatchInk;
            growthVehicle.GetComponentInChildren<TMP_Text>().color = showVehicles ? DispatchInk : CartoonUiStyle.Muted;
            prepVisibleBody = (showVehicles ? growthVehicleWindow : growthTreePage).GetComponent<CanvasGroup>();
            prepDirection = showVehicles ? 1f : -1f;
            prepIndicatorFrom = prepTabIndicator.anchoredPosition.x;
            prepIndicatorTo = showVehicles ? 201f : 38f;
            growthTomorrowDisplay.SetActive(showVehicles);
            if (useCompactGrowthHeader) growthReset.gameObject.SetActive(!showVehicles);
            prepFadeStart = Time.unscaledTime;
            UpdatePreparationTransition(animate && changed && Application.isPlaying ? 0f : 1f);
            if (showVehicles) OpenVehiclePreview();
            RefreshGrowthWindow();
        }

        private void BuildGrowthWindow()
        {
            useCompactGrowthHeader = gameObject.scene.path == DestinationGuide.ExpandedScenePath;
            var look = CardLook();
            growthWindow = Panel("GrowthTreeWindow", settlementPanel.transform, Color.clear, null, false);
            var hitPlate = growthWindow.GetComponent<Image>();
            foreach (var outline in growthWindow.GetComponents<Outline>()) outline.enabled = false;
            hitPlate.raycastTarget = true;
            CartoonUiStyle.Box(growthWindow, new Vector2(.5f, .5f), Vector2.zero, new Vector2(CardWidth, CardHeight));
            preparationPaper = new GameObject("PreparationPaper", typeof(RectTransform), typeof(TornPaper)).GetComponent<TornPaper>();
            preparationPaper.transform.SetParent(growthWindow, false);
            Stretch(preparationPaper.rectTransform);
            preparationPaper.color = CartoonUiStyle.Paper;
            preparationPaper.raycastTarget = false;
            preparationPaper.Rules = new[] { 94f, 599f };
            preparationPaper.RuleSide = PrepBodyLeft;
            prepBodyViewport = new GameObject("PreparationBody", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            prepBodyViewport.SetParent(growthWindow, false);
            TopLeft(prepBodyViewport, PrepBodyLeft - 5f, PrepBodyTop - 5f, PrepBodyWidth + 10f, PrepBodyHeight + 12f);

            growthDay = PrepText("Day", growthWindow, 13f, false, 28f, 18f, 360f, 22f);
            growthDay.color = CartoonUiStyle.Muted;
            var title = PrepText("Title", growthWindow, 29f, true, 28f, 40f, 535f, 44f);
            title.text = "내일의 배달 준비";
            growthStars = PrepSummary("CumulativeStars", "탈것 해금 기준 · 차감 없음", 630f, 305f);
            growthPoints = PrepSummary("TraitPoints", "특성 강화에 사용", 945f, 267f);

            growthTreeTab = PrepButton("GrowthTraitTab", growthWindow, look, 32f, 103f, 150f, 32f, "특성 트리");
            growthVehicle = PrepButton("GrowthVehicleButton", growthWindow, look, 202f, 103f, 150f, 32f, "탈것");
            DispatchLink(growthTreeTab);
            DispatchLink(growthVehicle);
            SetDispatchLabel(growthTreeTab, 8f, 8f, TextAlignmentOptions.Center);
            SetDispatchLabel(growthVehicle, 8f, 8f, TextAlignmentOptions.Center);
            growthTreeTab.onClick.AddListener(() => SetPreparationTab(false, true));
            growthVehicle.onClick.AddListener(() => SetPreparationTab(true, true));
            BuildTomorrowVehicleDisplay(look);
            var tabLine = Part("TabRule", growthWindow, null, PrepBodyLeft, 144f, PrepBodyWidth, 1f, 0f);
            tabLine.color = new Color32(172, 174, 157, 255);
            var marker = Part("ActiveTabIndicator", growthWindow, null, 38f, 140f, 136f, 5f, 0f);
            marker.color = DispatchInk;
            prepTabIndicator = marker.rectTransform;

            growthTreePage = PrepBody("GrowthTraitPage");
            BuildGrowthTree(look);
            if (!useCompactGrowthHeader) BuildGrowthHelp();
            growthReset = useCompactGrowthHeader
                ? PrepButton("GrowthReset", growthWindow, look, 1018f, 103f, 190f, 32f, "특성 초기화(무료)")
                : PrepButton("GrowthReset", growthTreePage, look, 750f, 0f, 140f, 29f, "초기화(무료)");
            Round(growthReset.image, look, 2f);
            Unframe(growthReset.image);
            var resetBorder = growthReset.GetComponent<Outline>();
            resetBorder.enabled = true;
            resetBorder.effectDistance = Vector2.one * 1.1f;
            resetBorder.effectColor = new Color32(150, 127, 106, 255);
            var resetColors = growthReset.colors;
            resetColors.highlightedColor = new Color(.93f, .93f, .83f);
            resetColors.selectedColor = new Color(.93f, .93f, .83f);
            resetColors.pressedColor = new Color(.86f, .86f, .72f);
            growthReset.colors = resetColors;
            SetDispatchLabel(growthReset, 8f, 8f, TextAlignmentOptions.Center);
            growthReset.GetComponentInChildren<TMP_Text>().fontSizeMax = 15f;
            growthReset.onClick.AddListener(() => session.TryResetGrowth());
            BuildGrowthPopups(look);
            BuildVehicleWindow();

            var back = BottomButton("GrowthBackToSettlement", 32f, 256f, "정산으로 돌아가기", CartoonUiStyle.Paper, look);
            back.onClick.AddListener(() => CloseGrowthWindow(CartoonButtonFeedback.WasPointerClick(back)));
            growthNextDay = BottomButton("GrowthNextDay", 932f, 276f, "다음 날 시작", CartoonUiStyle.Mint, look);
            growthNextDay.onClick.RemoveListener(PlayResultClick);
            growthNextDay.onClick.AddListener(PlayNextDayClick);
            growthNextDay.onClick.AddListener(session.ContinueToNextDay);
        }

        private void BuildGrowthHelp()
        {
            var hint = PrepText("TraitControls", growthTreePage, 14f, false, 0f, 0f, 460f, 16f);
            hint.text = "왼쪽 클릭 투자 · 오른쪽 클릭 취소";
            hint.color = CartoonUiStyle.Muted;
            var legend = PrepText("TreeLegend", growthTreePage, 14f, false, 0f, 18f, 655f, 16f);
            legend.text = "민트 테두리: 선택 · 녹색 점: 투자 가능 · 회색: 잠김 · 노란 열: 1~3번 키";
            legend.color = CartoonUiStyle.Muted;
            var resetNote = PrepText("ResetNote", growthTreePage, 13f, false, 473f, 0f, 265f, 16f);
            resetNote.text = "특성만 초기화 · 별과 탈것은 유지";
            resetNote.color = CartoonUiStyle.Muted;
            resetNote.alignment = TextAlignmentOptions.MidlineRight;
        }

        private RectTransform PrepBody(string name)
        {
            var body = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            body.SetParent(prepBodyViewport, false);
            TopLeft(body, 0f, 0f, PrepBodyWidth, PrepBodyHeight);
            body.anchoredPosition = new Vector2(5f, -5f);
            return body;
        }

        private void BuildTomorrowVehicleDisplay(Image look)
        {
            if (!useCompactGrowthHeader)
            {
                growthTomorrow = PrepText("TomorrowVehicle", growthWindow, 16f, false, 867f, 103f, 341f, 32f);
                growthTomorrow.alignment = TextAlignmentOptions.MidlineRight;
                growthTomorrow.color = CartoonUiStyle.Muted;
                growthTomorrowDisplay = growthTomorrow.gameObject;
                return;
            }

            var card = Part("TomorrowDeparture", growthWindow, look, 965f, 100f, 243f, 36f, 17f);
            card.color = CartoonUiStyle.Paper;
            growthTomorrowDisplay = card.gameObject;
            var shadow = card.gameObject.AddComponent<Shadow>();
            shadow.effectColor = DispatchInk;
            shadow.effectDistance = new Vector2(0f, -2.5f);
            var outline = card.gameObject.AddComponent<Outline>();
            outline.effectColor = DispatchInk;
            outline.effectDistance = Vector2.one;
            var calendar = Part("Calendar", card.transform, look, 14f, 9f, 23f, 19f, 4f);
            calendar.color = DispatchInk;
            Part("Page", calendar.transform, look, 2f, 2f, 19f, 15f, 2f).color = CartoonUiStyle.Yellow;
            Part("Rule", calendar.transform, null, 2f, 7f, 19f, 1.5f, 0f).color = DispatchInk;
            Part("BindingLeft", calendar.transform, look, 5f, -3f, 3f, 7f, 1.5f).color = DispatchInk;
            Part("BindingRight", calendar.transform, look, 15f, -3f, 3f, 7f, 1.5f).color = DispatchInk;

            var caption = PrepText("Caption", card.transform, 17f, true, 47f, 0f, 94f, 36f);
            caption.text = "내일 출발";
            caption.alignment = TextAlignmentOptions.MidlineLeft;
            var badge = Part("VehicleBadge", card.transform, look, 143f, 5f, 90f, 26f, 13f);
            badge.color = CartoonUiStyle.Yellow;
            growthTomorrow = PrepText("TomorrowVehicle", badge.transform, 18f, true, 5f, 0f, 80f, 26f);
            growthTomorrow.alignment = TextAlignmentOptions.Center;
            growthTomorrow.textWrappingMode = TextWrappingModes.NoWrap;
        }

        private TMP_Text PrepText(string name, Transform parent, float size, bool display, float x, float y, float w, float h)
        {
            var text = PanelText(name, parent, size, display);
            TopLeft(text.rectTransform, x, y, w, h);
            return text;
        }

        private TMP_Text PrepSummary(string name, string description, float x, float w)
        {
            var card = Panel(name, growthWindow, Color.clear, null, false);
            TopLeft(card, x, 21f, w, 58f);
            card.GetComponent<Image>().raycastTarget = false;
            Color ink = name == "CumulativeStars" ? new Color32(199, 142, 47, 255) : DispatchInk;
            if (useCompactGrowthHeader)
            {
                Part("LedgerMark", card, null, 0f, 17f, 4f, 24f, 0f).color = ink;
                return PrepText("Value", card, 19f, true, 15f, 15f, w - 22f, 28f);
            }
            Part("LedgerMark", card, null, 0f, 8f, 4f, 40f, 0f).color = ink;
            var caption = PrepText("Caption", card, 13f, false, 15f, 5f, w - 22f, 17f);
            caption.text = description;
            caption.color = CartoonUiStyle.Muted;
            return PrepText("Value", card, 19f, true, 15f, 23f, w - 22f, 27f);
        }

        private Button PrepButton(string name, Transform parent, Image look, float x, float y, float w, float h, string label)
        {
            var button = PanelButton(name, parent, look);
            TopLeft((RectTransform)button.transform, x, y, w, h);
            SetLabel(button, label);
            CartoonUiStyle.Display(button.GetComponentInChildren<TMP_Text>());
            return button;
        }

        private Image CardLook()
        {
            var card = settlementPanel.transform.Find("Card");
            return card != null ? card.GetComponent<Image>() : null;
        }

        private Button BottomButton(string name, float left, float width, string label, Color color, Image look)
        {
            var button = PanelButton(name, growthWindow, look);
            bool primary = color == CartoonUiStyle.Mint;
            if (primary)
            {
                button.image.sprite = departureTicket != null ? departureTicket : departureTicket = CreateDepartureTicket();
                button.image.type = Image.Type.Simple;
                button.image.color = DispatchMint;
                var frame = button.GetComponent<Outline>();
                frame.effectColor = DispatchInk;
                frame.effectDistance = Vector2.one * 1.45f;
                foreach (var effect in button.GetComponents<Shadow>())
                    if (effect.GetType() == typeof(Shadow))
                    {
                        effect.effectColor = DispatchInk;
                        effect.effectDistance = new Vector2(0f, -2.5f);
                    }
                var colors = button.colors;
                colors.highlightedColor = new Color(.93f, 1f, .94f);
                colors.selectedColor = new Color(.93f, 1f, .94f);
                colors.pressedColor = new Color(.83f, .94f, .87f);
                button.colors = colors;
                SetDispatchLabel(button, 15f, 56f, TextAlignmentOptions.Center);
                var stub = Part("DepartureStub", button.transform, null, width - 48f, 0f, 43f, 48f, 0f);
                stub.color = Color.clear;
                for (int i = 0; i < 6; i++)
                    Part("Perforation", stub.transform, null, 0f, 5f + i * 7f, 1.4f, 3.5f, 0f).color = DispatchInk;
                DrawArrow(stub.transform, 11f, 24f, 18f, CartoonUiStyle.Ink);
            }
            else
            {
                DispatchLink(button);
                SetDispatchLabel(button, 42f, 8f, TextAlignmentOptions.MidlineLeft);
                BackTile(button, look);
            }
            CartoonUiStyle.Box((RectTransform)button.transform, Vector2.zero, new Vector2(left, 29f), new Vector2(width, 48f));
            SetLabel(button, label);
            CartoonUiStyle.Display(button.GetComponentInChildren<TMP_Text>());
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
            CartoonButtonFeedback.Configure(button, CartoonButtonFeedback.Style.Paper);
            var colors = button.colors;
            colors.disabledColor = Color.white;
            button.colors = colors;
            button.onClick.AddListener(PlayResultClick);
            var text = PanelText("Label", obj.transform, 19f, false);
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.Normal;
            var rect = text.rectTransform;
            rect.anchorMin = new Vector2(0.04f, 0.06f); rect.anchorMax = new Vector2(0.96f, 0.94f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return button;
        }

        private static void Unframe(Image image)
        {
            foreach (var effect in image.GetComponents<Shadow>()) effect.enabled = false;
        }

        private static void DispatchLink(Button button)
        {
            Unframe(button.image);
            button.image.color = Color.clear; // Keep the full hit area, but draw only ink.
            button.targetGraphic = button.GetComponentInChildren<TMP_Text>(true);
            CartoonButtonFeedback.Configure(button, CartoonButtonFeedback.Style.Link);
            var colors = button.colors;
            colors.highlightedColor = new Color(.49f, .90f, .76f);
            colors.selectedColor = new Color(.61f, .93f, .81f);
            colors.pressedColor = new Color(.40f, .72f, .58f);
            button.colors = colors;
        }

        private static void SetDispatchLabel(Button button, float left, float right, TextAlignmentOptions alignment)
        {
            var text = button.GetComponentInChildren<TMP_Text>(true);
            text.alignment = alignment;
            var rect = text.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, 0f);
            rect.offsetMax = new Vector2(-right, 0f);
        }

        // The main action of a page (invest, equip): a rounded card with an ink edge, like the trait cards. It lies flat
        // and grey while it cannot be used. Its corners are set once, by ActionShape.
        private static void DispatchAction(Button button, bool actionable, Color fill)
        {
            var face = button.image;
            Unframe(face);
            face.color = actionable ? fill : new Color32(227, 226, 208, 255);
            var outline = face.GetComponent<Outline>();
            if (outline != null)
            {
                outline.enabled = true;
                outline.effectDistance = Vector2.one * (actionable ? 2.3f : 1.6f);
                outline.effectColor = actionable ? CartoonUiStyle.Ink : ActionGrey;
            }
            foreach (var effect in face.GetComponents<Shadow>())
                if (effect.GetType() == typeof(Shadow))
                {
                    effect.enabled = actionable;
                    effect.effectColor = CartoonUiStyle.Ink;
                    effect.effectDistance = new Vector2(0f, -3.4f);
                }
            var label = button.GetComponentInChildren<TMP_Text>(true);
            label.color = actionable ? CartoonUiStyle.Ink : fill;
        }

        private static void ActionShape(Button button, Image look) => Round(button.image, look, 9f);

        // The small ink tile left of the invest label: + while a point can be spent, a check at the last rank.
        private static Image ActionTile(Button button, Image look)
        {
            var tile = Part("ActionTile", button.transform, look, 0f, 7f, 21f, 21f, 6f);
            StrokeGlyph(tile.transform, 4f, 13f).name = "Glyph";
            return tile;
        }

        private static void SetActionTile(Button button, Image tile, bool actionable, bool finished)
        {
            bool shown = actionable || finished;
            tile.gameObject.SetActive(shown);
            SetDispatchLabel(button, shown ? 30f : 0f, 0f, TextAlignmentOptions.Center);
            if (!shown) return;
            tile.color = actionable ? CartoonUiStyle.Ink : ActionGrey;
            var glyph = tile.transform.GetChild(0).GetComponent<Image>();
            glyph.sprite = actionable ? PlusGlyph : CheckGlyph;
            glyph.color = actionable ? CartoonUiStyle.Yellow : CartoonUiStyle.Paper;
            // Tile and label stay centred together.
            var label = button.GetComponentInChildren<TMP_Text>(true);
            float width = ((RectTransform)button.transform).sizeDelta.x;
            tile.rectTransform.anchoredPosition = new Vector2(Mathf.Max(6f, (width - 30f - label.preferredWidth) * 0.5f), -7f);
        }

        // "Back" reads as a key: a yellow tile with a thick round arrow that leans left under the pointer.
        private static void BackTile(Button button, Image look)
        {
            var tile = Part("BackTile", button.transform, look, 2f, 9f, 28f, 28f, 7.5f);
            tile.color = CartoonUiStyle.Yellow;
            CartoonUiStyle.Frame(tile, true, 2.3f);
            foreach (var effect in tile.GetComponents<Shadow>())
                if (effect.GetType() == typeof(Shadow)) effect.effectDistance = new Vector2(0f, -2.7f);
            var arrow = StrokeGlyph(tile.transform, 4.5f, 19f);
            arrow.sprite = BackGlyph;
            arrow.color = CartoonUiStyle.Ink;
            button.GetComponent<CartoonButtonFeedback>().Nudge = arrow.rectTransform;
        }

        private static Image StrokeGlyph(Transform tile, float inset, float size) => Part("Arrow", tile, null, inset, inset, size, size, 0f);

        private static Sprite PlusGlyph => plusGlyph != null ? plusGlyph : plusGlyph = CreateStrokes("Plus", 0.22f,
            new Vector2(.5f, .15f), new Vector2(.5f, .85f), new Vector2(.15f, .5f), new Vector2(.85f, .5f));
        private static Sprite CheckGlyph => checkGlyph != null ? checkGlyph : checkGlyph = CreateStrokes("Check", 0.22f,
            new Vector2(.15f, .475f), new Vector2(.4f, .225f), new Vector2(.4f, .225f), new Vector2(.85f, .75f));
        private static Sprite BackGlyph => backGlyph != null ? backGlyph : backGlyph = CreateStrokes("Back arrow", 0.18f,
            new Vector2(.86f, .5f), new Vector2(.17f, .5f), new Vector2(.47f, .8f), new Vector2(.17f, .5f), new Vector2(.17f, .5f), new Vector2(.47f, .2f));

        // A white square sprite of round-ended strokes. Each pair of points is one stroke, 0 to 1 with y up.
        private static Sprite CreateStrokes(string name, float thickness, params Vector2[] points)
        {
            const int n = 96;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true)
            {
                name = name, hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear
            };
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                var at = new Vector2(x + .5f, y + .5f) / n;
                float near = float.MaxValue;
                for (int i = 0; i < points.Length; i += 2)
                {
                    Vector2 way = points[i + 1] - points[i], from = at - points[i];
                    near = Mathf.Min(near, (from - way * Mathf.Clamp01(Vector2.Dot(from, way) / way.sqrMagnitude)).magnitude);
                }
                pixels[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(n * (thickness * .5f - near) + .5f)));
            }
            tex.SetPixels32(pixels);
            tex.Apply(true, true);
            var sprite = Sprite.Create(tex, new Rect(0f, 0f, n, n), Vector2.one * .5f);
            sprite.name = name;
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        // A tear-off departure ticket: both side notches cut through the material, not the label or click target.
        private static Sprite CreateDepartureTicket()
        {
            const int w = 276, h = 48;
            var pixels = new Color32[w * h];
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "Departure ticket", hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float a = x + .5f, b = y + .5f;
                float side = Mathf.Min(a, w - a);
                float notch = new Vector2(side, b - h * .5f).magnitude - 6.5f;
                float corner = side + Mathf.Min(b, h - b) - 3.8f;
                pixels[y * w + x] = new Color32(255, 255, 255,
                    (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(Mathf.Min(notch, corner) + .5f)));
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0f, 0f, w, h), Vector2.one * .5f);
            sprite.name = tex.name;
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        private static void DispatchDisc(Image image)
        {
            image.sprite = dispatchDisc != null ? dispatchDisc : dispatchDisc = CreateDisc();
            image.type = Image.Type.Simple;
        }

        private static Sprite CreateDisc()
        {
            const int n = 96;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                name = "Dispatch ink spot",
                hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + .5f) / n, v = (y + .5f) / n;
                float edge = .493f - new Vector2(u - .5f, v - .5f).magnitude;
                byte alpha = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(n * edge + .5f));
                pixels[y * n + x] = new Color32(255, 255, 255, alpha);
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0f, 0f, n, n), Vector2.one * .5f);
            sprite.name = tex.name;
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        private static void DrawArrow(Transform parent, float x, float y, float length, Color color)
        {
            float a = x, b = x + length;
            float wing = (b - a) * .44f;
            Segment((RectTransform)parent, new Vector2(a, y), new Vector2(b, y), 2.2f).color = color;
            Segment((RectTransform)parent, new Vector2(b - wing, y - 5f), new Vector2(b, y), 2.2f).color = color;
            Segment((RectTransform)parent, new Vector2(b - wing, y + 5f), new Vector2(b, y), 2.2f).color = color;
        }

        private static void LedgerRule(Transform parent, float x, float y, float w, float h = 1f)
            => Part("LedgerRule", parent, null, x, y, w, h, 0f).color = QuietRule;

        private static GameObject PaperLock(Transform parent, float x, float y, float size, Color ink, Color paper)
        {
            var holder = Part("Lock", parent, null, x, y, size, size, 0f);
            holder.color = Color.clear;
            var handle = Part("Shackle", holder.transform, null, size * .22f, 0f, size * .56f, size * .64f, 0f);
            handle.color = ink;
            var hole = Part("ShackleHole", handle.transform, null, size * .15f, size * .14f, size * .26f, size * .47f, 0f);
            hole.color = paper;
            var body = Part("LockBody", holder.transform, null, 0f, size * .48f, size, size * .52f, 0f);
            body.color = ink;
            return holder.gameObject;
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
