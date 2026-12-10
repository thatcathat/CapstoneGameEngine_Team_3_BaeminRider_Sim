using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The tree inside the growth window (tree v2): five rows on GrowthTreeLayout's grid with the skill spine in the middle
    // column, a line from each node to each node it hangs from (a bracket under the row for a skill's upgrades beside
    // it), a row caption with the points the rows above still need, and the node cards (GrowthNodeView: icon, name,
    // rank). Left click spends a rank, right click gives one back; a refused click shakes the card and says why above it
    // for a moment. Hovering shows the node's text in a box beside the card. Coordinates here are tree pixels from the
    // tree's top-left corner, y down; the grid has equal margins so the spine column is the tree's middle.
    public sealed partial class DeliveryDayHud
    {
        private const float TreeLeft = 20f, TreeTop = 122f, TreeWidth = 1200f, TreeHeight = 480f, GridLeft = 88f, GridRight = 88f;
        private const float RowTop = 12f, RowPitch = 94f, NodeWidth = 72f, NodeHeight = 74f, LinkWidth = 4f, BusDrop = 8f;
        private const float TooltipWidth = 340f, HeaderTipLeft = 400f, RefusalSeconds = 1.4f;
        private static readonly Color LinkOff = new Color32(99, 113, 105, 110), RefusalInk = new Color32(120, 44, 30, 255);
        private RectTransform growthTree, growthLinkLayer, growthTooltip, growthRefusal;
        private TMP_Text growthDetail, growthRefusalText;
        private readonly TMP_Text[] rowCaptions = new TMP_Text[GrowthTree.RowCount];
        private GrowthNodeView[] nodeViews;
        private readonly List<(GrowthNode parent, GrowthNode child, RectTransform link, Image[] segments)> growthLinks
            = new List<(GrowthNode, GrowthNode, RectTransform, Image[])>();
        private GrowthNodeView hoveredView;
        private Coroutine refusalTimer;

        private static float RowY(int row) => RowTop + row * RowPitch;

        private static Rect NodeBox(GrowthNode node)
        {
            float pitch = (TreeWidth - GridLeft - GridRight) / GrowthTreeLayout.Columns;
            float left = GridLeft + GrowthTreeLayout.Column(node) * pitch + (pitch - NodeWidth) * 0.5f;
            return new Rect(left, RowY(GrowthTree.Info(node).Row), NodeWidth, NodeHeight);
        }

        private void BuildGrowthTree(Image look)
        {
            growthTree = Panel("Tree", growthWindow, CartoonUiStyle.SoftPaper, look, false);
            TopLeft(growthTree, TreeLeft, TreeTop, TreeWidth, TreeHeight);
            var top = NodeBox(GrowthNode.Unstoppable);
            float bottom = NodeBox(GrowthNode.Jetpack).yMax + BusDrop + 6f;
            var spine = Part("Spine", growthTree, look, top.x - 9f, top.y - 6f, NodeWidth + 18f, bottom - top.y + 6f, 14f);
            spine.color = new Color(CartoonUiStyle.Yellow.r, CartoonUiStyle.Yellow.g, CartoonUiStyle.Yellow.b, 0.32f);
            growthLinkLayer = new GameObject("Links", typeof(RectTransform)).GetComponent<RectTransform>();
            growthLinkLayer.SetParent(growthTree, false);
            TopLeft(growthLinkLayer, 0f, 0f, TreeWidth, TreeHeight);
            for (int r = 0; r < GrowthTree.RowCount; r++)
            {
                var caption = PanelText("RowLabel" + r, growthTree, 18f, true);
                caption.fontSizeMin = 10f;
                caption.lineSpacing = -6f;
                TopLeft(caption.rectTransform, 12f, RowY(r), GridLeft - 18f, NodeHeight);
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
            var plate = Part("Plate", rect, look, 16f, 7f, 40f, 40f, 10f);
            var icon = Part("Icon", rect, null, 21f, 12f, 30f, 30f, 0f);
            icon.sprite = icons != null ? icons.For(node) : null;
            icon.preserveAspect = true;
            var name = PanelText("Name", rect, 14f, false);
            name.text = info.Name;
            name.fontSizeMin = 9f;
            name.alignment = TextAlignmentOptions.Center;
            TopLeft(name.rectTransform, 3f, 50f, NodeWidth - 6f, 21f);
            var badge = Part("RankBadge", rect, look, 44f, 3f, 26f, 15f, 6f);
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
            var view = obj.AddComponent<GrowthNodeView>();
            view.Bind(node, plate, icon, badge, name, rank);
            button.onClick.AddListener(() => SpendFromTree(view));
            view.RightClicked += RefundFromTree;
            view.HoverStarted += ShowNodeDetail;
            view.HoverEnded += HideNodeDetail;
            return view;
        }

        // A line from the parent's bottom to the child's top; a skill's upgrade in the same row hangs from a bracket under it.
        private (GrowthNode, GrowthNode, RectTransform, Image[]) BuildLink(GrowthNode parent, GrowthNode child)
        {
            var link = new GameObject($"GrowthLink_{parent}_{child}", typeof(RectTransform)).GetComponent<RectTransform>();
            link.SetParent(growthLinkLayer, false);
            TopLeft(link, 0f, 0f, TreeWidth, TreeHeight);
            Rect from = NodeBox(parent), to = NodeBox(child);
            var start = new Vector2(from.center.x, from.yMax);
            Image[] segments;
            if (GrowthTree.Info(parent).Row < GrowthTree.Info(child).Row)
                segments = new[] { Segment(link, start, new Vector2(to.center.x, to.yMin), false) };
            else
            {
                float bus = from.yMax + BusDrop;
                var end = new Vector2(to.center.x, to.yMax);
                segments = new[]
                {
                    Segment(link, start, new Vector2(start.x, bus), false),
                    Segment(link, new Vector2(start.x, bus), new Vector2(end.x, bus), true),
                    Segment(link, new Vector2(end.x, bus), end, false),
                };
            }
            return (parent, child, link, segments);
        }

        private static Image Segment(RectTransform link, Vector2 from, Vector2 to, bool capped)
        {
            Vector2 a = new Vector2(from.x, -from.y), b = new Vector2(to.x, -to.y);
            var rect = new GameObject("Segment", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            rect.SetParent(link, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = (a + b) * 0.5f;
            rect.sizeDelta = new Vector2((b - a).magnitude + (capped ? LinkWidth : 0f), LinkWidth);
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
                SetText(rowCaptions[r], missing == 0 ? $"{r + 1}줄" : $"{r + 1}줄\n<size=68%><color=#A8493A>윗줄\n{missing}포인트 더</color></size>");
            }
            foreach (var view in nodeViews)
            {
                var info = GrowthTree.Info(view.Node);
                int rank = run.GrowthRank(view.Node);
                bool open = GrowthTree.RowUnlocked(run, settings, info.Row) && GrowthTree.ParentsSatisfied(run, view.Node);
                view.Show(rank >= info.MaxRank ? GrowthNodeView.State.Full : rank > 0 ? GrowthNodeView.State.Taken
                    : open ? GrowthNodeView.State.Open : GrowthNodeView.State.Locked, rank, info.MaxRank);
            }
            foreach (var (parent, child, link, segments) in growthLinks)
            {
                var info = GrowthTree.Info(child);
                bool on = run.GrowthRank(parent) >= (info.ParentsNeedFull ? GrowthTree.Info(parent).MaxRank : 1);
                foreach (var segment in segments) segment.color = on ? CartoonUiStyle.Ink : LinkOff;
                // Shared bracket pieces: the linked ones draw last, on top.
                if (on) link.SetAsLastSibling();
            }
            if (hoveredView != null) ShowNodeDetail(hoveredView);
        }

        private void SpendFromTree(GrowthNodeView view)
        {
            string reason = GrowthTree.SpendRefusal(session.Progress, session.GrowthSettings, view.Node);
            if (reason == null && session.TrySpendGrowth(view.Node)) return;
            Refuse(view, reason ?? "지금은 못 찍어요");
        }

        private void RefundFromTree(GrowthNodeView view)
        {
            string reason = GrowthTree.RefundRefusal(session.Progress, session.GrowthSettings, view.Node);
            if (reason == null && session.IsSettled && GrowthTree.TryRefund(session.Progress, session.GrowthSettings, view.Node)) return;
            Refuse(view, reason ?? "지금은 못 내려요");
        }

        // The card shakes and the reason shows above it (below it on the top row) for a moment.
        private void Refuse(GrowthNodeView view, string reason)
        {
            view.Shake();
            growthRefusalText.text = reason;
            float width = Mathf.Clamp(growthRefusalText.GetPreferredValues(reason).x + 28f, 96f, 360f);
            var box = NodeBox(view.Node);
            float left = Mathf.Clamp(box.center.x - width * 0.5f, 4f, TreeWidth - width - 4f);
            float top = box.y >= 40f ? box.y - 36f : box.yMax + 6f;
            TopLeft(growthRefusal, TreeLeft + left, TreeTop + top, width, 32f);
            growthRefusal.gameObject.SetActive(true);
            growthRefusal.SetAsLastSibling();
            if (refusalTimer != null) StopCoroutine(refusalTimer);
            refusalTimer = StartCoroutine(HideRefusal());
        }

        private IEnumerator HideRefusal()
        {
            yield return new WaitForSecondsRealtime(RefusalSeconds);
            growthRefusal.gameObject.SetActive(false);
            refusalTimer = null;
        }

        // The node's name, rank and spec text, next to the card where it hides the fewest other cards (TooltipSpot).
        private void ShowNodeDetail(GrowthNodeView view)
        {
            hoveredView = view;
            if (IsVehicleWindowOpen) return;
            var node = view.Node;
            var info = GrowthTree.Info(node);
            int rank = session.Progress.GrowthRank(node);
            string key = info.Kind == GrowthNodeKind.Skill ? $"   ·   {GrowthTree.SkillKey(node)}번 키" : "";
            string text = $"<size=124%><b>{info.Name}</b></size>   {rank}/{info.MaxRank}{key}\n"
                + GrowthTree.Describe(node, session.GrowthSettings, session.GrowthBases, rank);
            growthDetail.text = text;
            var spot = TooltipSpot(node, width => Mathf.Ceil(growthDetail.GetPreferredValues(text, width - 28f, 0f).y) + 2f + 24f);
            TopLeft(growthDetail.rectTransform, 14f, 12f, spot.width - 28f, spot.height - 24f);
            TopLeft(growthTooltip, spot.x, spot.y, spot.width, spot.height);
            growthTooltip.gameObject.SetActive(true);
            growthTooltip.SetAsLastSibling();
        }

        // Window pixels (y down) for the text box, sized by heightFor(width): beside the card on either side, above or
        // below it slid along its edges, or wide in the header's empty right half above the tree (the title and the
        // star/vehicle lines are on the left) when the text fits there whole. Kept inside the window and clear of the
        // bottom buttons. The spot that
        // covers the least card area wins, so a spine card's text no longer hides its neighbours; ties keep the earlier
        // spot (beside, on the side with more room). A spot over the hovered card is never used.
        private static Rect TooltipSpot(GrowthNode hovered, System.Func<float, float> heightFor)
        {
            const float gap = 12f, edge = 8f, buttonsTop = CardHeight - 18f - 56f;
            float width = TooltipWidth, height = heightFor(width);
            float headerWidth = CardWidth - HeaderTipLeft - 20f, headerHeight = heightFor(headerWidth);
            var box = NodeBox(hovered);
            var card = new Rect(TreeLeft + box.x, TreeTop + box.y, box.width, box.height);
            bool rightFirst = box.center.x < TreeWidth * 0.5f;
            float near = rightFirst ? card.xMax + gap : card.x - gap - width, far = rightFirst ? card.x - gap - width : card.xMax + gap;
            float below = card.yMax + gap, above = card.y - gap - height, middle = card.center.x - width * 0.5f;
            var spots = new[]
            {
                new Vector2(near, card.y), new Vector2(near, card.yMax - height), new Vector2(far, card.y), new Vector2(far, card.yMax - height),
                new Vector2(middle, below), new Vector2(card.x, below), new Vector2(card.xMax - width, below),
                new Vector2(middle, above), new Vector2(card.x, above), new Vector2(card.xMax - width, above),
            };
            var rects = new System.Collections.Generic.List<Rect>();
            foreach (var spot in spots)
                rects.Add(new Rect(Mathf.Clamp(spot.x, edge, CardWidth - width - edge), Mathf.Clamp(spot.y, edge, buttonsTop - gap - height), width, height));
            if (edge + headerHeight <= TreeTop + RowTop - 4f) rects.Add(new Rect(HeaderTipLeft, edge, headerWidth, headerHeight));
            var best = Rect.zero;
            float bestCover = float.MaxValue;
            foreach (var rect in rects)
            {
                if (rect.Overlaps(card)) continue;
                float cover = 0f;
                foreach (GrowthNode other in System.Enum.GetValues(typeof(GrowthNode)))
                {
                    if (other == hovered) continue;
                    var b = NodeBox(other);
                    cover += OverlapArea(rect, new Rect(TreeLeft + b.x, TreeTop + b.y, b.width, b.height));
                }
                if (cover < bestCover - 0.5f) { bestCover = cover; best = rect; }
            }
            if (bestCover == float.MaxValue) best = new Rect(Mathf.Clamp(near, edge, CardWidth - width - edge), edge, width, height);
            return best;
        }

        private static float OverlapArea(Rect a, Rect b)
            => Mathf.Max(0f, Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.x, b.x)) * Mathf.Max(0f, Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.y, b.y));

        private void HideNodeDetail(GrowthNodeView view)
        {
            if (hoveredView != view) return;
            hoveredView = null;
            growthTooltip.gameObject.SetActive(false);
        }

        private void BuildGrowthPopups(Image look)
        {
            growthTooltip = Panel("Tooltip", growthWindow, CartoonUiStyle.Paper, look, true);
            growthTooltip.GetComponent<Image>().raycastTarget = false;
            growthDetail = PanelText("Detail", growthTooltip, 17f, false);
            growthDetail.enableAutoSizing = false;
            growthDetail.textWrappingMode = TextWrappingModes.Normal;
            growthDetail.alignment = TextAlignmentOptions.TopLeft;
            growthDetail.lineSpacing = 4f;
            growthTooltip.gameObject.SetActive(false);
            growthRefusal = Panel("GrowthRefusal", growthWindow, CartoonUiStyle.Coral, look, true);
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
            if (growthTooltip != null) growthTooltip.gameObject.SetActive(false);
            if (growthRefusal != null) growthRefusal.gameObject.SetActive(false);
        }
    }
}
