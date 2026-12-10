using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The growth tree window: it opens by itself once each settlement. The tree's five rows, a node per button in tree
    // order; hovering a node shows every rank; resetting is free. A plain functional screen in the existing
    // paper/mint/yellow look, built at runtime, for the UI team to restyle.
    public sealed partial class DeliveryDayHud
    {
        private const float CardWidth = 1120f, CardHeight = 850f, TreeWidth = 1044f, RowHeight = 104f, NodeGap = 6f;
        private RectTransform growthWindow;
        private TMP_Text growthTitle, growthStatus, growthDetail;
        private readonly TMP_Text[] rowCaptions = new TMP_Text[GrowthTree.RowCount];
        private Button[] nodeButtons;
        private Button growthReset, growthNextDay;
        private bool growthShownThisSettlement;
        private int hoveredNode = -1;
        // The settlement parts hidden behind the open tree window, with the CanvasGroup values to give back.
        private readonly List<(CanvasGroup group, float alpha, bool raycasts, bool interactable)> coveredSettlement
            = new List<(CanvasGroup, float, bool, bool)>();

        public bool IsGrowthWindowOpen => growthWindow != null && growthWindow.gameObject.activeSelf;

        private void RefreshGrowth()
        {
            if (!session.IsSettled || session.Progress.IsEnded)
            {
                if (growthWindow != null) growthWindow.gameObject.SetActive(false);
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
        }

        private void CloseGrowthWindow()
        {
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
            long toNext = GrowthTree.StarsToNextPoint(run.Stars, settings);
            string line = $"별 {run.Stars:N0}개 (+{session.StarsToday})   ·   포인트 {GrowthTree.RemainingPoints(run, settings)}개 남음   ·   "
                + (toNext > 0 ? $"다음 포인트까지 별 {toNext}개" : "포인트 최대");
            growthStatus.text = line + "\n" + VehicleLine(run, settings);
            for (int r = 0; r < GrowthTree.RowCount; r++)
            {
                int missing = GrowthTree.PointsToUnlock(run, settings, r);
                rowCaptions[r].text = missing == 0 ? $"{r + 1}줄" : $"{r + 1}줄 잠김: 윗줄 {missing}포인트 더";
            }
            for (int i = 0; i < nodeButtons.Length; i++)
            {
                var node = (GrowthNode)i;
                var info = GrowthTree.Info(node);
                int rank = run.GrowthRank(node);
                string key = info.Kind == GrowthNodeKind.Skill ? $"[{GrowthTree.SkillKey(node)}] " : "";
                SetLabel(nodeButtons[i], $"{key}{info.Name}\n{rank}/{info.MaxRank}");
                // Grey means locked (row or link); a full node or no points left just ignores clicks.
                nodeButtons[i].interactable = GrowthTree.RowUnlocked(run, settings, info.Row) && GrowthTree.ParentsSatisfied(run, node);
                ((Image)nodeButtons[i].targetGraphic).color = rank > 0 ? CartoonUiStyle.Yellow : CartoonUiStyle.Paper;
            }
            growthReset.interactable = GrowthTree.SpentPoints(run) > 0;
            SetLabel(growthNextDay, $"다음 날 시작  ({run.Day + 1}일차)");
            ShowNodeDetail(hoveredNode);
        }

        // The settlement canvas is laid out at 1280×720 (by width and height): shrink the card to fit with a margin,
        // never grow it.
        private void FitGrowthWindow()
        {
            var area = ((RectTransform)growthWindow.parent).rect;
            float fit = Mathf.Min(1f, (area.height - 24f) / CardHeight, (area.width - 24f) / CardWidth);
            growthWindow.localScale = Vector3.one * Mathf.Max(0.1f, fit);
        }

        private string VehicleLine(RunProgress run, GrowthSettings settings)
        {
            int today = session.TodayVehicleTier, tomorrow = session.TomorrowVehicleTier;
            string text = tomorrow > today
                ? $"새 탈것: {session.VehicleName(tomorrow)} (내일부터 {session.VehicleSpeed(tomorrow):0.#}m/s)"
                : $"탈것: {session.VehicleName(today)} ({session.VehicleSpeed(today):0.#}m/s)";
            if (tomorrow + 1 >= settings.Vehicles.Count) return text + "   ·   마지막 탈것";
            var next = settings.VehicleAt(tomorrow + 1);
            return text + $"   ·   {next.name}까지 별 {next.stars - run.Stars:N0}개";
        }

        private void ShowNodeDetail(int index)
        {
            hoveredNode = index;
            if (index < 0) { growthDetail.text = "칸에 마우스를 올리면 단계별 효과가 보여요. 칸을 누르면 포인트 1개를 씁니다. 초기화는 무료예요."; return; }
            var node = (GrowthNode)index;
            var info = GrowthTree.Info(node);
            int rank = session.Progress.GrowthRank(node);
            growthDetail.text = $"<b>{info.Name} {rank}/{info.MaxRank}</b>   "
                + GrowthTree.Describe(node, session.GrowthSettings, session.GrowthBases, rank);
        }

        private void BuildGrowthWindow()
        {
            var card = settlementPanel.transform.Find("Card");
            var look = card != null ? card.GetComponent<Image>() : null;
            growthWindow = Panel("GrowthTreeWindow", settlementPanel.transform, CartoonUiStyle.Paper, look, true);
            CartoonUiStyle.Box(growthWindow, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(CardWidth, CardHeight));
            growthTitle = PanelText("Title", growthWindow, 40f, true);
            TopLeft(growthTitle.rectTransform, 38f, 26f, 1044f, 56f);
            growthStatus = PanelText("Status", growthWindow, 22f, false);
            TopLeft(growthStatus.rectTransform, 38f, 88f, 1044f, 72f);
            nodeButtons = new Button[GrowthTree.NodeCount];
            var tree = Panel("Tree", growthWindow, CartoonUiStyle.SoftPaper, look, false);
            TopLeft(tree, 38f, 172f, TreeWidth, RowHeight * GrowthTree.RowCount);
            for (int r = 0; r < GrowthTree.RowCount; r++)
            {
                float top = 6f + r * RowHeight;
                var caption = PanelText("Row" + r, tree, 16f, false);
                caption.color = CartoonUiStyle.Muted;
                TopLeft(caption.rectTransform, 14f, top, TreeWidth - 28f, 22f);
                rowCaptions[r] = caption;
                int inRow = 0, count = 0;
                for (int i = 0; i < GrowthTree.NodeCount; i++) if (GrowthTree.Info((GrowthNode)i).Row == r) count++;
                float width = (TreeWidth - 28f - (count - 1) * NodeGap) / Mathf.Max(1, count);
                for (int i = 0; i < GrowthTree.NodeCount; i++)
                {
                    if (GrowthTree.Info((GrowthNode)i).Row != r) continue;
                    var button = PanelButton("GrowthNode_" + (GrowthNode)i, tree, look);
                    TopLeft((RectTransform)button.transform, 14f + inRow++ * (width + NodeGap), top + 24f, width, 72f);
                    var node = (GrowthNode)i;
                    button.onClick.AddListener(() => session.TrySpendGrowth(node));
                    Hover(button.gameObject, i);
                    nodeButtons[i] = button;
                }
            }
            growthDetail = PanelText("Detail", growthWindow, 19f, false);
            growthDetail.textWrappingMode = TextWrappingModes.Normal;
            growthDetail.fontSizeMin = 14f;
            TopLeft(growthDetail.rectTransform, 38f, 704f, 1044f, 48f);
            growthReset = BottomButton("GrowthReset", 38f, 300f, "초기화(무료)", CartoonUiStyle.Paper, look);
            growthReset.onClick.AddListener(() => session.TryResetGrowth());
            var back = BottomButton("GrowthBackToSettlement", 360f, 300f, "정산 보기", CartoonUiStyle.Paper, look);
            back.onClick.AddListener(CloseGrowthWindow);
            growthNextDay = BottomButton("GrowthNextDay", 682f, 400f, "다음 날 시작", CartoonUiStyle.Mint, look);
            growthNextDay.onClick.AddListener(session.ContinueToNextDay);
        }

        private void Hover(GameObject target, int index)
        {
            var trigger = target.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => ShowNodeDetail(index));
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => { if (hoveredNode == index) ShowNodeDetail(-1); });
            trigger.triggers.Add(enter);
            trigger.triggers.Add(exit);
        }

        private Button BottomButton(string name, float left, float width, string label, Color color, Image look)
        {
            var button = PanelButton(name, growthWindow, look);
            ((Image)button.targetGraphic).color = color;
            CartoonUiStyle.Box((RectTransform)button.transform, Vector2.zero, new Vector2(left, 28f), new Vector2(width, 62f));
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

        // Pixel layout from the window's top-left corner, like the cartoon settlement card.
        private static void TopLeft(RectTransform rect, float left, float top, float width, float height)
            => CartoonUiStyle.Box(rect, new Vector2(0f, 1f), new Vector2(left, -top), new Vector2(width, height));
    }
}
