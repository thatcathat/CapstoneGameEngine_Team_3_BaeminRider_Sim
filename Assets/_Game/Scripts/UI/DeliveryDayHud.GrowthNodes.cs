using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The tree inside the growth window (tree v2), in the scrolling frame of DeliveryDayHud.GrowthScroll.cs: five rows
    // on GrowthTreeLayout's grid with the skill spine in the middle column, a thick line from each node to each node it
    // hangs from (GrowthTreeLayout.Route: level and upright pieces between the cards, a bracket under the row for a
    // skill's upgrades beside it), a row caption with the points the rows above still need, and the node cards
    // (GrowthNodeView: icon, name, rank). Left click spends a rank, right click gives one back; a refused click shakes
    // the card and says why above it for a moment. Hovering shows the node's text in a box beside the card. Coordinates
    // here are tree pixels from the tree's top-left corner, y down, unless they say window.
    public sealed partial class DeliveryDayHud
    {
        private const float RefusalSeconds = 1.4f;
        // A line not linked yet: solid (overlapping pieces stay even), between the frame's paper and the ink.
        // Unconnected links: a warm grey at 3.1:1 on the tree paper (user 12/11: thin lines kept, faint ones darker; 2.1:1 before).
        private static readonly Color LinkOff = new Color32(142, 136, 118, 255), RefusalInk = new Color32(120, 44, 30, 255);
        private RectTransform growthTree, growthLinkLayer, growthRefusal;
        private TMP_Text selectedTraitName, selectedTraitRank, growthDetail, growthCondition, growthRefusalText;
        private Image traitDetailIcon, traitDetailPlate;
        private GrowthIconSet traitDetailIcons;
        private readonly HashSet<GrowthNode> inspectPath = new HashSet<GrowthNode>();
        private Button investSelectedTrait;
        private ScrollRect traitEffectScroll;
        private TMP_Text traitEffectCue;
        private GrowthNode selectedTrait = GrowthNode.FastFeet;
        private readonly TMP_Text[] rowCaptions = new TMP_Text[GrowthTree.RowCount];
        private readonly GameObject[] rowLocks = new GameObject[GrowthTree.RowCount];
        private GrowthNodeView[] nodeViews;
        private readonly List<(GrowthNode parent, GrowthNode child, RectTransform link, Image[] segments)> growthLinks
            = new List<(GrowthNode, GrowthNode, RectTransform, Image[])>();
        private GrowthNodeView hoveredView;
        private GrowthNode refusedNode;
        private Coroutine refusalTimer;

        private static Rect NodeBox(GrowthNode node) => GrowthTreeLayout.NodeBox(node);

        private void BuildGrowthTree(Image look)
        {
            growthTree = BuildTreeScroll(look);
            var top = NodeBox(GrowthNode.Unstoppable);
            float bottom = NodeBox(GrowthNode.Jetpack).yMax + GrowthTreeLayout.BracketDrop + GrowthTreeLayout.LineWidth + 6f;
            var spine = Part("Spine", growthTree, look, top.x - 12f, top.y - 8f, top.width + 24f, bottom - top.y + 8f, 14f);
            spine.color = new Color(CartoonUiStyle.Yellow.r, CartoonUiStyle.Yellow.g, CartoonUiStyle.Yellow.b, 0.32f);
            growthLinkLayer = new GameObject("Links", typeof(RectTransform)).GetComponent<RectTransform>();
            growthLinkLayer.SetParent(growthTree, false);
            TopLeft(growthLinkLayer, 0f, 0f, GrowthTreeLayout.Width, GrowthTreeLayout.Height);
            for (int r = 0; r < GrowthTree.RowCount; r++)
            {
                float y = GrowthTreeLayout.RowY(r);
                var caption = PanelText("RowLabel" + r, growthTree, 18f, false);
                caption.fontSizeMin = 15f;
                caption.lineSpacing = 1f;
                caption.alignment = TextAlignmentOptions.TopLeft;
                TopLeft(caption.rectTransform, 3f, y + 12f, GrowthTreeLayout.GridLeft - 5f, 61f);
                if (r > 0)
                {
                    rowLocks[r] = PaperLock(growthTree, 44f, y + 10f, 14f, new Color32(111, 57, 47, 255), PrepInsetPaper);
                    for (int i = 0; i < 4; i++)
                    {
                        var dash = Part("TierRule", growthTree, null, 4f + i * 15f, y - 6f, 9f, 2f, 0f);
                        dash.color = CartoonUiStyle.Muted;
                    }
                }
                rowCaptions[r] = caption;
            }
            var icons = GrowthIconSet.Load();
            nodeViews = new GrowthNodeView[GrowthTree.NodeCount];
            for (int i = 0; i < nodeViews.Length; i++) nodeViews[i] = BuildNode((GrowthNode)i, look, icons);
            growthLinks.Clear();
            for (int i = 0; i < nodeViews.Length; i++)
                foreach (var parent in GrowthTree.Info((GrowthNode)i).Parents) growthLinks.Add(BuildLink(parent, (GrowthNode)i));
        }

        private GrowthNodeView BuildNode(GrowthNode node, Image look, GrowthIconSet icons)
        {
            var info = GrowthTree.Info(node);
            var box = NodeBox(node);
            var obj = new GameObject("GrowthNode_" + node, typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)obj.transform;
            rect.SetParent(growthTree, false);
            TopLeft(rect, box.x, box.y, box.width, box.height);
            var card = obj.GetComponent<Image>();
            Round(card, look, 12f);
            var button = obj.GetComponent<Button>();
            button.targetGraphic = card;
            CartoonUiStyle.Button(button);
            float middle = box.width * 0.5f;
            var plate = Part("Plate", rect, look, middle - 20f, 8f, 40f, 40f, 10f);
            var icon = Part("Icon", rect, null, middle - 15f, 13f, 30f, 30f, 0f);
            icon.sprite = icons != null ? icons.For(node) : null;
            icon.preserveAspect = true;
            var name = PanelText("Name", rect, 17f, false);
            name.text = info.Name;
            name.fontSizeMin = 9f;
            name.alignment = TextAlignmentOptions.Center;
            TopLeft(name.rectTransform, 2f, 51f, box.width - 4f, 22f);
            var badge = Part("RankBadge", rect, look, box.width - 28f, 3f, 26f, 15f, 6f);
            var rank = PanelText("Rank", badge.transform, 11f, false);
            rank.fontSizeMin = 7f;
            rank.alignment = TextAlignmentOptions.Center;
            Stretch(rank.rectTransform);
            if (info.Kind == GrowthNodeKind.Skill)
            {
                var keyBadge = Part("KeyBadge", rect, look, 3f, 3f, 18f, 18f, 6f);
                keyBadge.color = CartoonUiStyle.Ink;
                var key = PanelText("Key", keyBadge.transform, 13f, true);
                key.color = CartoonUiStyle.Yellow;
                key.alignment = TextAlignmentOptions.Center;
                key.text = GrowthTree.SkillKey(node).ToString();
                Stretch(key.rectTransform);
            }
            var ready = Part("InvestableMark", rect, null, 4f, 38f, 7f, 7f, 0f);
            DispatchDisc(ready);
            ready.color = DispatchInk;
            ready.enabled = false;
            var view = obj.AddComponent<GrowthNodeView>();
            view.Bind(node, plate, icon, badge, name, rank);
            button.onClick.AddListener(() => SpendFromTree(view));
            view.RightClicked += RefundFromTree;
            view.HoverStarted += ShowNodeDetail;
            view.HoverEnded += HideNodeDetail;
            return view;
        }

        // The line along GrowthTreeLayout.Route, one piece per stretch between corners. The cards are drawn over the line
        // layer, and the route keeps clear of every other card, so no line hides behind one.
        private (GrowthNode, GrowthNode, RectTransform, Image[]) BuildLink(GrowthNode parent, GrowthNode child)
        {
            var link = new GameObject($"GrowthLink_{parent}_{child}", typeof(RectTransform)).GetComponent<RectTransform>();
            link.SetParent(growthLinkLayer, false);
            TopLeft(link, 0f, 0f, GrowthTreeLayout.Width, GrowthTreeLayout.Height);
            var points = GrowthTreeLayout.Route(parent, child);
            int pathCount = points.Count - 1;
            var segments = new Image[pathCount + 2];
            for (int i = 0; i < pathCount; i++) segments[i] = Segment(link, points[i], points[i + 1]);
            Vector2 end = points[pathCount], approach = (end - points[pathCount - 1]).normalized;
            Vector2 tip = end - approach * 3f, back = tip - approach * 7f;
            Vector2 wing = Vector2.Perpendicular(approach) * 5.5f;
            segments[pathCount] = Segment(link, back + wing, tip, 2.7f);
            segments[pathCount + 1] = Segment(link, back - wing, tip, 2.7f);
            return (parent, child, link, segments);
        }

        // A piece LineWidth thick, half a width longer at each end so the corners close (the end under a card is hidden).
        private static Image Segment(RectTransform link, Vector2 from, Vector2 to, float thickness = GrowthTreeLayout.LineWidth * .75f)
        {
            Vector2 a = new Vector2(from.x, -from.y), b = new Vector2(to.x, -to.y);
            var rect = new GameObject("Segment", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            rect.SetParent(link, false);
            if (thickness < GrowthTreeLayout.LineWidth * .75f) rect.name = "ArrowWing";
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = (a + b) * 0.5f;
            rect.sizeDelta = new Vector2((b - a).magnitude + thickness, thickness);
            rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg);
            var image = rect.GetComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        private static Image Part(string name, Transform parent, Image look, float left, float top, float width, float height, float radius)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            if (look != null) Round(image, look, radius);
            image.raycastTarget = false;
            TopLeft(image.rectTransform, left, top, width, height);
            return image;
        }

        private void RefreshGrowthNodes(RunProgress run, GrowthSettings settings)
        {
            for (int r = 0; r < GrowthTree.RowCount; r++)
            {
                int missing = GrowthTree.PointsToUnlock(run, settings, r);
                SetText(rowCaptions[r], missing == 0 ? $"{r + 1}줄" : $"{r + 1}줄\n<color=#793E34><b>{missing}</b>점 필요</color>");
                if (rowLocks[r] != null) rowLocks[r].SetActive(missing > 0);
            }
            foreach (var view in nodeViews)
            {
                var info = GrowthTree.Info(view.Node);
                int rank = run.GrowthRank(view.Node);
                bool open = GrowthTree.RowUnlocked(run, settings, info.Row) && GrowthTree.ParentsSatisfied(run, view.Node);
                view.Show(rank >= info.MaxRank ? GrowthNodeView.State.Full : rank > 0 ? GrowthNodeView.State.Taken
                    : open ? GrowthNodeView.State.Open : GrowthNodeView.State.Locked, rank, info.MaxRank, session.CanSpendGrowth(view.Node));
            }
            RefreshTraitDetail(hoveredView != null ? hoveredView.Node : selectedTrait);
        }

        private void SpendFromTree(GrowthNodeView view)
        {
            selectedTrait = view.Node;
            RefreshTraitDetail(view.Node);
            string reason = GrowthTree.SpendRefusal(session.Progress, session.GrowthSettings, view.Node);
            if (reason == null && session.TrySpendGrowth(view.Node))
            {
                AudioManager.Instance?.PlaySFX("ui_upgrade");
                return;
            }
            Refuse(view, reason ?? "지금은 못 찍어요");
        }

        private void RefundFromTree(GrowthNodeView view)
        {
            selectedTrait = view.Node;
            RefreshTraitDetail(view.Node);
            string reason = GrowthTree.RefundRefusal(session.Progress, session.GrowthSettings, view.Node);
            if (reason == null && session.IsSettled && GrowthTree.TryRefund(session.Progress, session.GrowthSettings, view.Node))
            {
                PlayResultClick();
                return;
            }
            Refuse(view, reason ?? "지금은 못 내려요");
        }

        // The card shakes and the reason shows above it (below it near the frame's top) for a moment.
        private void Refuse(GrowthNodeView view, string reason)
        {
            PlayResultClick();
            view.Shake();
            growthRefusalText.text = reason;
            refusedNode = view.Node;
            PlaceRefusal();
            growthRefusal.gameObject.SetActive(true);
            growthRefusal.SetAsLastSibling();
            if (refusalTimer != null) StopCoroutine(refusalTimer);
            refusalTimer = StartCoroutine(HideRefusal());
        }

        // Window pixels from where the card is drawn now, so the note follows the card when the tree scrolls.
        private void PlaceRefusal()
        {
            float width = Mathf.Clamp(growthRefusalText.GetPreferredValues(growthRefusalText.text).x + 28f, 96f, 360f);
            var card = NodeInWindow(refusedNode);
            float left = Mathf.Clamp(card.center.x - width * 0.5f, TreeLeft + 4f, TreeLeft + TreeViewWidth - width - 4f);
            float top = card.y - TreeTop >= 40f ? card.y - 36f : card.yMax + 6f;
            top = Mathf.Clamp(top, TreeTop + 4f, TreeTop + TreeViewHeight - 38f);
            TopLeft(growthRefusal, left - PrepBodyLeft, top - PrepBodyTop, width, 32f);
        }

        private IEnumerator HideRefusal()
        {
            yield return new WaitForSecondsRealtime(RefusalSeconds);
            growthRefusal.gameObject.SetActive(false);
            refusalTimer = null;
        }

        private void ShowNodeDetail(GrowthNodeView view)
        {
            if (IsVehicleWindowOpen) return;
            hoveredView = view;
            RefreshTraitDetail(view.Node);
        }

        private void HideNodeDetail(GrowthNodeView view)
        {
            if (hoveredView != view) return;
            hoveredView = null;
            RefreshTraitDetail(selectedTrait);
        }

        private void HighlightTraitPath(GrowthNode displayed)
        {
            inspectPath.Clear();
            Visit(displayed);
            foreach (var view in nodeViews) view.SetInspectFocus(view.Node == displayed);
            foreach (var (parent, child, link, segments) in growthLinks)
            {
                bool onPath = inspectPath.Contains(child) && inspectPath.Contains(parent);
                bool fulfilled = session.Progress.GrowthRank(parent) >= (GrowthTree.Info(child).ParentsNeedFull ? GrowthTree.Info(parent).MaxRank : 1);
                Color ink = onPath ? (fulfilled ? DispatchInk : new Color32(63, 130, 111, 255))
                    : fulfilled ? new Color32(106, 126, 110, 255) : LinkOff;
                foreach (var segment in segments) segment.color = ink;
                if (onPath) link.SetAsLastSibling();
            }

            void Visit(GrowthNode node)
            {
                if (!inspectPath.Add(node)) return;
                foreach (var parent in GrowthTree.Info(node).Parents) Visit(parent);
            }
        }

        private void RefreshTraitDetail(GrowthNode node)
        {
            if (investSelectedTrait == null || session.Progress == null) return;
            HighlightTraitPath(node);
            var info = GrowthTree.Info(node);
            int rank = session.Progress.GrowthRank(node);
            var settings = session.GrowthSettings;
            bool canSpend = session.CanSpendGrowth(node);
            string key = info.Kind == GrowthNodeKind.Skill ? $" · {GrowthTree.SkillKey(node)}번 키" : "";
            SetText(selectedTraitName, info.Name);
            traitDetailIcon.sprite = traitDetailIcons != null ? traitDetailIcons.For(node) : null;
            traitDetailPlate.color = GrowthNodeView.ThemeColor(info.Theme);
            SetText(selectedTraitRank, $"{rank} / {info.MaxRank}{key}");
            string reason = GrowthTree.SpendRefusal(session.Progress, settings, node);
            string description = GrowthTree.Describe(node, settings, session.GrowthBases, rank, verticalRanks: true)
                .Replace(" / ", "\n\n").TrimEnd();
            if (growthDetail.text != description)
            {
                SetText(growthDetail, description);
                var box = growthDetail.rectTransform;
                float height = growthDetail.GetPreferredValues(description, box.rect.width, 0f).y + 4f;
                float visible = traitEffectScroll.viewport.rect.height;
                box.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(visible, height));
                traitEffectScroll.vertical = height > visible;
                traitEffectCue.gameObject.SetActive(traitEffectScroll.vertical);
                traitEffectScroll.StopMovement();
                box.anchoredPosition = Vector2.zero;
            }
            var parents = new List<string>(info.Parents.Length);
            foreach (var parent in info.Parents) parents.Add(GrowthTree.Info(parent).Name);
            string prerequisites = parents.Count == 0 ? "선행 특성 없음" :
                "선행: " + string.Join(" · ", parents) + (info.ParentsNeedFull ? " (최대 단계)" : "");
            SetText(growthCondition, prerequisites + (string.IsNullOrEmpty(reason) ? "" : $"\n{reason}"));
            investSelectedTrait.interactable = canSpend;
            DispatchAction(investSelectedTrait, canSpend, canSpend ? DispatchMint : CartoonUiStyle.Muted);
            SetLabel(investSelectedTrait, canSpend ? "1포인트 투자" : rank >= info.MaxRank ? "최대 단계" : "지금 투자할 수 없어요");
        }

        private void BuildGrowthPopups(Image look)
        {
            var detail = Panel("TraitDetail", growthTreePage, Color.clear, null, false);
            detail.GetComponent<Image>().raycastTarget = false;
            LedgerRule(growthTreePage, 898f, 7f, 1f, PrepBodyHeight - 14f);
            TopLeft(detail, 907f, 0f, 269f, PrepBodyHeight);
            var caption = PrepText("Selected", detail, 13f, false, 12f, 10f, 248f, 25f);
            caption.text = "선택한 특성";
            caption.color = CartoonUiStyle.Muted;
            traitDetailIcons = GrowthIconSet.Load();
            traitDetailPlate = Part("TraitStamp", detail, look, 12f, 42f, 53f, 53f, 10f);
            traitDetailIcon = Part("Icon", traitDetailPlate.transform, null, 8f, 8f, 37f, 37f, 0f);
            traitDetailIcon.preserveAspect = true;
            selectedTraitName = PrepText("Name", detail, 23f, true, 78f, 39f, 181f, 37f);
            selectedTraitRank = PrepText("Rank", detail, 16f, true, 78f, 75f, 181f, 28f);
            LedgerRule(detail, 12f, 108f, 245f);
            var effectTitle = PrepText("EffectHeading", detail, 14f, false, 12f, 113f, 245f, 22f);
            effectTitle.text = "특성 효과";
            effectTitle.color = CartoonUiStyle.Muted;
            var effect = new GameObject("Effects", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            effect.transform.SetParent(detail, false);
            var effectRect = (RectTransform)effect.transform;
            TopLeft(effectRect, 12f, 142f, 245f, 151f);
            effect.GetComponent<Image>().color = Color.clear;
            traitEffectScroll = effect.GetComponent<ScrollRect>();
            traitEffectScroll.viewport = effectRect;
            traitEffectScroll.horizontal = false;
            traitEffectScroll.movementType = ScrollRect.MovementType.Clamped;
            traitEffectScroll.scrollSensitivity = 5f;
            growthDetail = PrepText("Description", effectRect, 16f, false, 0f, 0f, 241f, 151f);
            traitEffectScroll.content = growthDetail.rectTransform;
            growthDetail.enableAutoSizing = false;
            growthDetail.textWrappingMode = TextWrappingModes.Normal;
            growthDetail.alignment = TextAlignmentOptions.TopLeft;
            growthDetail.lineSpacing = 2f;
            traitEffectCue = PrepText("EffectScrollCue", detail, 13f, false, 12f, 296f, 245f, 18f);
            traitEffectCue.text = "휠로 설명 더 보기";
            traitEffectCue.color = CartoonUiStyle.Muted;
            traitEffectCue.gameObject.SetActive(false);
            var separator = Part("ConditionRule", detail, null, 12f, 319f, 245f, 1f, 0f);
            separator.color = new Color32(188, 188, 172, 255);
            growthCondition = PrepText("Condition", detail, 14f, false, 12f, 326f, 245f, 42f);
            growthCondition.color = CartoonUiStyle.Muted;
            growthCondition.alignment = TextAlignmentOptions.TopLeft;
            growthCondition.textWrappingMode = TextWrappingModes.Normal;
            investSelectedTrait = PrepButton("InvestSelectedTrait", detail, look, 12f, 377f, 245f, 35f, "1포인트 투자");
            LedgerRule(detail, 12f, 369f, 245f);
            investSelectedTrait.onClick.AddListener(() => SpendFromTree(nodeViews[(int)selectedTrait]));
            growthRefusal = Panel("GrowthRefusal", growthTreePage, CartoonUiStyle.Coral, look, true);
            growthRefusal.GetComponent<Image>().raycastTarget = false;
            growthRefusalText = PanelText("Reason", growthRefusal, 17f, false);
            growthRefusalText.fontStyle = FontStyles.Bold;
            growthRefusalText.enableAutoSizing = false;
            growthRefusalText.color = RefusalInk;
            growthRefusalText.alignment = TextAlignmentOptions.Center;
            Stretch(growthRefusalText.rectTransform);
            growthRefusal.gameObject.SetActive(false);
        }

        private void HideGrowthPopups()
        {
            hoveredView = null;
            if (growthRefusal != null) growthRefusal.gameObject.SetActive(false);
        }
    }
}
