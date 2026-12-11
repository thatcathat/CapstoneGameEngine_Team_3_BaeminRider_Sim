using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The full tree fits the preparation body; the clipped viewport can scroll if future rows extend it.
    public sealed partial class DeliveryDayHud
    {
        // The frame in window pixels (the vehicle window covers the same place).
        private const float TreeWidth = 890f;
        private const float TreeViewportLeft = 9f, TreeViewportTop = 7f, TreeViewportBottom = 7f;
        private const float TreeLeft = PrepBodyLeft + TreeViewportLeft;
        private float TreeToolbar => useCompactGrowthHeader ? 0f : 42f;
        private float TreeHeight => PrepBodyHeight - TreeToolbar;
        private float TreeTop => PrepBodyTop + TreeToolbar + TreeViewportTop + TreeCenterInset;
        private float TreeViewWidth => TreeWidth - TreeViewportLeft - (useCompactGrowthHeader ? 11f : 27f);
        private float TreeContentHeight => GrowthTreeLayout.Height(useCompactGrowthHeader);
        private float TreeAvailableHeight => TreeHeight - TreeViewportTop - TreeViewportBottom;
        private float TreeViewHeight => useCompactGrowthHeader
            ? Mathf.Min(TreeAvailableHeight, TreeContentHeight * TreeScale)
            : TreeAvailableHeight;
        private float TreeCenterInset => (TreeAvailableHeight - TreeViewHeight) * 0.5f;
        private float TreeScale => TreeViewWidth / GrowthTreeLayout.Width;
        // InputSystemUIInputModule sends 6 per wheel tick here (its scrollDeltaPerTick): about 40 px a tick.
        private const float ScrollSensitivity = 7f, ScrollBarWidth = 8f, ScrollBarInset = 8f;
        private static readonly Color ScrollTrack = new Color32(232, 223, 199, 255);
        private ScrollRect growthScroll;

        public float GrowthTreeScroll01 => growthScroll != null ? growthScroll.verticalNormalizedPosition : 1f;

        // The frame "Tree" with its scrolling content, which is returned: everything of the tree goes in it.
        private RectTransform BuildTreeScroll(Image look)
        {
            var frame = Panel("Tree", growthTreePage, PrepInsetPaper, look, false);
            Unframe(frame.GetComponent<Image>());
            TopLeft(frame, 0f, TreeToolbar, TreeWidth, TreeHeight);
            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            viewport.SetParent(frame, false);
            TopLeft(viewport, TreeViewportLeft, TreeViewportTop + TreeCenterInset, TreeViewWidth, TreeViewHeight);
            var content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(viewport, false);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(0f, 1f);
            content.pivot = new Vector2(0f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(GrowthTreeLayout.Width, TreeContentHeight);
            content.localScale = Vector3.one * TreeScale;
            growthScroll = frame.gameObject.AddComponent<ScrollRect>();
            growthScroll.viewport = viewport;
            growthScroll.content = content;
            growthScroll.horizontal = false;
            bool overflows = TreeContentHeight * TreeScale > TreeViewHeight;
            growthScroll.vertical = overflows;
            growthScroll.movementType = ScrollRect.MovementType.Clamped;
            growthScroll.scrollSensitivity = ScrollSensitivity;
            if (overflows) growthScroll.verticalScrollbar = BuildScrollBar(frame, look);
            growthScroll.onValueChanged.AddListener(_ => OnTreeScrolled());
            OnTreeScrolled();
            return content;
        }

        // A rounded ink handle on a light track, inside the frame's right margin (no nodes there).
        private Scrollbar BuildScrollBar(RectTransform frame, Image look)
        {
            var track = Part("ScrollBar", frame, look, TreeWidth - ScrollBarInset - ScrollBarWidth, ScrollBarInset,
                ScrollBarWidth, TreeHeight - 2f * ScrollBarInset, ScrollBarWidth * 0.5f);
            track.color = ScrollTrack;
            track.raycastTarget = true;
            var area = new GameObject("SlidingArea", typeof(RectTransform)).GetComponent<RectTransform>();
            area.SetParent(track.transform, false);
            Stretch(area);
            var handle = Part("Handle", area, look, 0f, 0f, 0f, 0f, ScrollBarWidth * 0.5f);
            handle.color = new Color32(113, 125, 105, 255);
            handle.raycastTarget = true;
            Stretch(handle.rectTransform);
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = handle.rectTransform;
            bar.targetGraphic = handle;
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.navigation = new Navigation { mode = Navigation.Mode.None };
            return bar;
        }

        private void ScrollTreeToTop()
        {
            if (growthScroll == null) return;
            growthScroll.StopMovement();
            growthScroll.verticalNormalizedPosition = 1f;
            OnTreeScrolled();
        }

        // The hover text and a refusal note follow their card; a note whose card left the frame goes.
        private void OnTreeScrolled()
        {
            if (!useCompactGrowthHeader && growthRefusal != null && growthRefusal.gameObject.activeSelf)
            {
                if (VisibleInWindow(refusedNode).width > 0f) PlaceRefusal();
                else growthRefusal.gameObject.SetActive(false);
            }
        }

        // A node's card in window pixels (y down) where it is drawn now; it may lie partly outside the frame.
        private Rect NodeInWindow(GrowthNode node)
        {
            var box = NodeBox(node);
            float scroll = growthTree != null ? growthTree.anchoredPosition.y : 0f;
            return new Rect(TreeLeft + box.x * TreeScale, TreeTop + box.y * TreeScale - scroll,
                box.width * TreeScale, box.height * TreeScale);
        }

        // The part of a card the frame shows (zero size when it is scrolled out of sight).
        private Rect VisibleInWindow(GrowthNode node)
        {
            var card = NodeInWindow(node);
            float x = Mathf.Max(card.x, TreeLeft), y = Mathf.Max(card.y, TreeTop);
            float right = Mathf.Min(card.xMax, TreeLeft + TreeViewWidth), bottom = Mathf.Min(card.yMax, TreeTop + TreeViewHeight);
            return right > x && bottom > y ? Rect.MinMaxRect(x, y, right, bottom) : Rect.zero;
        }
    }
}
