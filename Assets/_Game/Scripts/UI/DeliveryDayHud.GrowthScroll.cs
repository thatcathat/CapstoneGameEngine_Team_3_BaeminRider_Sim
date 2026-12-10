using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The tree's frame in the growth window (사용자 12/10: "너무 타이트하고, 라인들이 잘 안보이는 … 스크롤하는형태로"). The rows
    // are spaced out more than the frame is tall, so the tree scrolls up and down inside it: mouse wheel, dragging the
    // tree, or the bar on the right. The row captions are part of the tree and scroll with their rows. Window pixels
    // (y down) for a node take the scroll into account, so the hover text and the refusal sit by the card wherever it is.
    public sealed partial class DeliveryDayHud
    {
        // The frame in window pixels (the vehicle window covers the same place).
        private const float TreeLeft = 20f, TreeTop = 122f, TreeWidth = GrowthTreeLayout.Width, TreeHeight = 480f;
        // InputSystemUIInputModule sends 6 per wheel tick here (its scrollDeltaPerTick): about 40 px a tick.
        private const float ScrollSensitivity = 7f, ScrollBarWidth = 10f, ScrollBarInset = 12f;
        private static readonly Color ScrollTrack = new Color32(221, 223, 199, 255);
        private ScrollRect growthScroll;

        public float GrowthTreeScroll01 => growthScroll != null ? growthScroll.verticalNormalizedPosition : 1f;

        // The frame "Tree" with its scrolling content, which is returned: everything of the tree goes in it.
        private RectTransform BuildTreeScroll(Image look)
        {
            var frame = Panel("Tree", growthWindow, CartoonUiStyle.SoftPaper, look, false);
            TopLeft(frame, TreeLeft, TreeTop, TreeWidth, TreeHeight);
            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            viewport.SetParent(frame, false);
            Stretch(viewport);
            var content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(viewport, false);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, GrowthTreeLayout.Height);
            growthScroll = frame.gameObject.AddComponent<ScrollRect>();
            growthScroll.viewport = viewport;
            growthScroll.content = content;
            growthScroll.horizontal = false;
            growthScroll.vertical = true;
            growthScroll.movementType = ScrollRect.MovementType.Clamped;
            growthScroll.scrollSensitivity = ScrollSensitivity;
            growthScroll.verticalScrollbar = BuildScrollBar(frame, look);
            growthScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            growthScroll.onValueChanged.AddListener(_ => OnTreeScrolled());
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
            handle.color = CartoonUiStyle.Ink;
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
        }

        // The hover text and a refusal note follow their card; a note whose card left the frame goes.
        private void OnTreeScrolled()
        {
            if (growthRefusal != null && growthRefusal.gameObject.activeSelf)
            {
                if (VisibleInWindow(refusedNode).width > 0f) PlaceRefusal();
                else growthRefusal.gameObject.SetActive(false);
            }
            if (hoveredView != null && growthTooltip != null && growthTooltip.gameObject.activeSelf) ShowNodeDetail(hoveredView);
        }

        // A node's card in window pixels (y down) where it is drawn now; it may lie partly outside the frame.
        private Rect NodeInWindow(GrowthNode node)
        {
            var box = GrowthTreeLayout.NodeBox(node);
            float scroll = growthTree != null ? growthTree.anchoredPosition.y : 0f;
            return new Rect(TreeLeft + box.x, TreeTop + box.y - scroll, box.width, box.height);
        }

        // The part of a card the frame shows (zero size when it is scrolled out of sight).
        private Rect VisibleInWindow(GrowthNode node)
        {
            var card = NodeInWindow(node);
            float x = Mathf.Max(card.x, TreeLeft), y = Mathf.Max(card.y, TreeTop);
            float right = Mathf.Min(card.xMax, TreeLeft + TreeWidth), bottom = Mathf.Min(card.yMax, TreeTop + TreeHeight);
            return right > x && bottom > y ? Rect.MinMaxRect(x, y, right, bottom) : Rect.zero;
        }
    }
}
