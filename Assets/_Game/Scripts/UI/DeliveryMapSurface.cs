using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeliveryRider
{
    // Shared map presentation for M, Tab calls and Tab's active order. No order or time rules are changed here.
    public sealed class DeliveryMapSurface : MonoBehaviour, IScrollHandler, IBeginDragHandler, IDragHandler
    {
        public enum Screen { Landscape, Calls, Order }
        private enum Kind { Player, Shop, Customer, Food, Crater }
        private const int PinSlots = 8;
        private sealed class Pin
        {
            public RectTransform root;
            public Image plate, glyph, badge;
            public TMP_Text number, caption;
            public Vector2 world, anchor, displayed;
            public string label;
            public Kind kind;
            public bool selected;
            public int candidate;
        }

        private DeliverySession session;
        private Texture picture;
        private TMP_FontAsset font;
        private Sprite rounded;
        private Sprite[] icons;
        private Screen screen;
        private Vector2 minimum, worldSize, center = Vector2.one * 0.5f;
        private float zoom = 1f, nextRefresh, nextRoute;
        private bool wasVisible, needsFit = true;
        private RectTransform viewport;
        private RawImage background, closedZones;
        private Texture2D zoneMask;
        private ZoneMap maskMap;
        private int maskDay = -1;
        private DeliveryMapLines lines;
        private TMP_Text context, zoomCaption, tooltip, callMapSizeCaption;
        private Image tooltipPlate;
        private RectTransform tooltipTail;
        private Sprite tooltipTailSprite, tooltipGlossSprite;
        private DeliveryMapRoute roads;
        private MeteorStrikeEvent meteor;
        private bool meteorLookup;
        private readonly List<Vector2> route = new List<Vector2>(96), future = new List<Vector2>(96);
        private readonly List<Vector2> distancePath = new List<Vector2>(96);
        private readonly List<Pin> pins = new List<Pin>(PinSlots);
        private int pinCount;
        private bool shownMeteor;
        private int shownClosedPaths;
        private DeliveryOrderOffer shownOrder;
        private DeliveryStage shownStage;
        private bool shownChasing;
        private int shownDay = -1;
        private Pin selected;
        private Vector2 lastViewport;
        private static readonly Color MeteorOrange = new Color32(238, 118, 40, 255);
        private static readonly Color CraterBrown = new Color32(82, 69, 55, 255);
        public event UnityEngine.Events.UnityAction CallMapSizeToggled;

        public void Initialize(DeliverySession source, Texture texture, Vector2 mapMinimum, Vector2 mapSize,
            TMP_FontAsset bodyFont, Sprite cardSprite, Sprite[] glyphs, Screen role)
        {
            session = source; picture = texture; minimum = mapMinimum; worldSize = mapSize;
            font = bodyFont; rounded = cardSprite; icons = glyphs; screen = role;
            roads = new DeliveryMapRoute(minimum, worldSize);
            Build();
        }

        private bool ComparingCalls => screen == Screen.Calls;
        private bool Visible => session != null && !session.IsPaused && !session.IsSettled && (ComparingCalls
            ? session.IsCallOpen : screen == Screen.Order ? session.IsOrderViewOpen : session.IsMapOpen && !session.IsCallOpen);

        private void Build()
        {
            viewport = Rect("Viewport", transform); Stretch(viewport, 0f, 28f);
            if (ComparingCalls) viewport.offsetMax = new Vector2(0f, -31f);
            var hit = viewport.gameObject.AddComponent<Image>(); hit.color = new Color32(255, 254, 248, 255);
            viewport.gameObject.AddComponent<RectMask2D>();
            background = Rect("MapPicture", viewport).gameObject.AddComponent<RawImage>();
            Stretch(background.rectTransform); background.texture = picture; background.raycastTarget = false;
            closedZones = Rect("ClosedZones", viewport).gameObject.AddComponent<RawImage>();
            Stretch(closedZones.rectTransform); closedZones.raycastTarget = false;
            lines = Rect("Routes", viewport).gameObject.AddComponent<DeliveryMapLines>();
            Stretch(lines.rectTransform); lines.raycastTarget = false;
            lines.CallPreview = ComparingCalls;
            for (int i = 0; i < PinSlots; i++) pins.Add(BuildPin(i));

            tooltipPlate = Plate("SelectedPlace", viewport, CartoonUiStyle.Paper);
            tooltipPlate.rectTransform.sizeDelta = new Vector2(116f, 28f);
            if (screen == Screen.Landscape && gameObject.scene.path == DestinationGuide.ExpandedScenePath)
                StyleTooltip();
            tooltip = Text("Place", tooltipPlate.transform, 13f, TextAlignmentOptions.Center);
            if (tooltipTail != null)
            {
                CartoonUiStyle.UseBubbleFont(tooltip, 8f);
            }
            Stretch(tooltip.rectTransform, 5f);
            tooltipPlate.gameObject.SetActive(false);
            context = Text("Context", transform, screen == Screen.Landscape ? 13f : 11f, TextAlignmentOptions.MidlineLeft);
            Box(context.rectTransform, new Vector2(0f, 1f), new Vector2(8f, -17f), new Vector2(185f, 25f));
            context.rectTransform.pivot = new Vector2(0f, 0.5f);
            context.color = CartoonUiStyle.Muted;
            // Controls live outside the mask; map geometry and pins are always clipped to the actual map viewport.
            if (ComparingCalls)
            {
                callMapSizeCaption = Control("CallMapSize", "큰 지도", Vector2.one,
                    new Vector2(-42f, -14f), new Vector2(75f, 24f), () => CallMapSizeToggled?.Invoke());
                var legend = Text("Legend", transform, 11f, TextAlignmentOptions.MidlineLeft);
                PlaceLegend(legend.rectTransform);
                legend.text = "···  내 위치 → 수령지       ━  수령지 → 배달지";
            }
            else if (screen == Screen.Landscape)
            {
                const float button = 30f;
                Control("ZoomIn", "+", new Vector2(1f, 1f), new Vector2(-button * 1.5f - 8f, -18f), new Vector2(button, 27f), () => Zoom(1.25f, Vector2.zero));
                Control("ZoomOut", "−", new Vector2(1f, 1f), new Vector2(-button * 0.5f - 4f, -18f), new Vector2(button, 27f), () => Zoom(0.8f, Vector2.zero));
                Control("FitRoute", "경로", new Vector2(0f, 0f), new Vector2(30f, 13f), new Vector2(56f, 24f), FitRoute);
                Control("FitAll", "전체", new Vector2(0f, 0f), new Vector2(90f, 13f), new Vector2(56f, 24f), FitAll);
                Control("FindMe", "내 위치", new Vector2(0f, 0f), new Vector2(158f, 13f), new Vector2(72f, 24f), FindMe);
            }
            else
            {
                var hint = Text("ReadOnlyHint", transform, 11f, TextAlignmentOptions.MidlineLeft);
                Box(hint.rectTransform, new Vector2(0f, 0f), new Vector2(108f, 13f), new Vector2(210f, 24f));
                hint.text = "M  큰 지도로 경로 확인"; hint.color = CartoonUiStyle.Muted;
            }
            if (screen == Screen.Landscape)
            {
                var legend = Text("Legend", transform, 11f, TextAlignmentOptions.Center);
                legend.rectTransform.anchorMin = new Vector2(0.4f, 0f); legend.rectTransform.anchorMax = new Vector2(0.9f, 0f);
                legend.rectTransform.offsetMin = new Vector2(0f, 0f); legend.rectTransform.offsetMax = new Vector2(-10f, 26f);
                legend.text = "<color=#5097DE>▲</color> 내 위치   <color=#BA8A27>●</color> 수령   <color=#25977B>■</color> 전달   <color=#EE7628>●</color> 운석";
            }
            zoomCaption = Text("Zoom", transform, 11f, TextAlignmentOptions.MidlineRight);
            Box(zoomCaption.rectTransform, new Vector2(1f, 0f), new Vector2(-28f, 13f), new Vector2(46f, 24f));
            zoomCaption.color = CartoonUiStyle.Muted;
        }

        private static void PlaceLegend(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.right;
            rect.offsetMin = new Vector2(5f, 0f);
            rect.offsetMax = new Vector2(-48f, 25f);
        }

        private Pin BuildPin(int slot)
        {
            var pin = new Pin { plate = Plate("Pin" + slot, viewport, CartoonUiStyle.Mint) };
            pin.root = pin.plate.rectTransform;
            pin.root.sizeDelta = ComparingCalls ? new Vector2(76f, 25f) : Vector2.one * 28f;
            var button = pin.root.gameObject.AddComponent<Button>(); button.targetGraphic = pin.plate;
            pin.plate.raycastTarget = true;
            button.onClick.AddListener(() =>
            {
                if (pin.candidate >= 0 && ComparingCalls)
                {
                    SelectCall(pin.candidate);
                    return;
                }
                selected = pin; Redraw();
            });
            pin.glyph = Rect("Icon", pin.root).gameObject.AddComponent<Image>();
            pin.glyph.raycastTarget = false; pin.glyph.preserveAspect = true;
            pin.glyph.rectTransform.sizeDelta = Vector2.one * 18f;
            pin.badge = Plate("Badge", pin.root, CartoonUiStyle.Paper);
            if (ComparingCalls)
            {
                Box(pin.badge.rectTransform, new Vector2(0f, 0.5f), new Vector2(13f, 0f), Vector2.one * 17f);
                pin.caption = Text("PinCaption", pin.root, 12f, TextAlignmentOptions.MidlineLeft);
            }
            else
            {
                pin.badge.rectTransform.sizeDelta = Vector2.one * 14f;
                pin.badge.rectTransform.anchoredPosition = new Vector2(12f, 12f);
            }
            pin.number = Text("Number", pin.badge.transform, ComparingCalls ? 12f : 10f, TextAlignmentOptions.Center);
            if (ComparingCalls) CartoonUiStyle.Display(pin.number);
            Stretch(pin.number.rectTransform); pin.root.gameObject.SetActive(false);
            return pin;
        }

        private void Update()
        {
            bool visible = Visible;
            if (!visible) { wasVisible = false; return; }
            if (!wasVisible) { needsFit = true; nextRoute = 0f; nextRefresh = 0f; }
            wasVisible = true;
            if (screen == Screen.Landscape && Keyboard.current != null)
            {
                var keys = Keyboard.current;
                if (keys.rKey.wasPressedThisFrame) FitRoute();
                if (keys.cKey.wasPressedThisFrame) FindMe();
                if (keys.digit0Key.wasPressedThisFrame) FitAll();
                if (keys.equalsKey.wasPressedThisFrame || keys.numpadPlusKey.wasPressedThisFrame) Zoom(1.25f, Vector2.zero);
                if (keys.minusKey.wasPressedThisFrame || keys.numpadMinusKey.wasPressedThisFrame) Zoom(0.8f, Vector2.zero);
                var pan = new Vector2((keys.rightArrowKey.isPressed ? 1f : 0f) - (keys.leftArrowKey.isPressed ? 1f : 0f),
                    (keys.upArrowKey.isPressed ? 1f : 0f) - (keys.downArrowKey.isPressed ? 1f : 0f));
                if (pan.sqrMagnitude > 0f)
                {
                    center += Vector2.Scale(pan * (Time.unscaledDeltaTime * 0.7f), Span);
                    needsFit = false; ClampCenter(); Redraw();
                }
            }
            if (Time.unscaledTime < nextRefresh) { PulseMeteor(); return; }
            nextRefresh = Time.unscaledTime + 0.12f;
            Refresh();
            PulseMeteor();
        }

        private void Refresh()
        {
            if (!meteorLookup)
            {
                meteorLookup = true;
                meteor = FindFirstObjectByType<MeteorStrikeEvent>();
            }
            var order = session.ActiveOrder ?? (session.IsCallOpen ? session.SelectedOrder : null);
            int day = session.Progress != null ? session.Progress.Day : 0;
            bool changed = order != shownOrder || session.Stage != shownStage || shownChasing != session.IsChasingFood || day != shownDay;
            if (changed)
            {
                shownOrder = order; shownStage = session.Stage; shownChasing = session.IsChasingFood; shownDay = day;
                selected = null;
                if (!ComparingCalls) needsFit = true;
                nextRoute = 0f;
            }
            bool marked = meteor != null && meteor.HasMapMark;
            int closedPaths = meteor != null ? meteor.ClosedTrafficPaths : 0;
            if (marked != shownMeteor || closedPaths != shownClosedPaths)
            {
                // The stage 4 traffic closure changing is also a reason to redraw the map detour at once.
                shownMeteor = marked;
                shownClosedPaths = closedPaths;
                needsFit = true;
                nextRoute = 0f;
            }
            pinCount = 0;
            if (session.Player != null) Add(Kind.Player, session.Player.position, "내 위치", 0, false);
            if (marked)
            {
                int seconds = Mathf.CeilToInt(meteor.WarningRemainingSeconds);
                Add(Kind.Crater, meteor.MapCentre, meteor.IsWarning
                    ? $"운석 경고 · {seconds}초" : "운석 크레이터", meteor.IsWarning ? seconds : 0, false);
            }
            if (session.IsCallOpen)
            {
                for (int i = 0; i < Mathf.Min(3, session.Candidates.Count); i++)
                {
                    var offer = session.Candidates[i];
                    if (offer == null) continue;
                    if (offer.PickupPoint != null) Add(Kind.Shop, offer.PickupPoint.position, offer.RestaurantName, i + 1, offer == order, i);
                    if (offer.DestinationPoint != null) Add(Kind.Customer, offer.DestinationPoint.position, offer.CustomerName + "님", i + 1, offer == order, i);
                }
            }
            else if (order != null)
            {
                if (order.PickupPoint != null) Add(Kind.Shop, order.PickupPoint.position, order.RestaurantName, 1, session.Stage == DeliveryStage.Pickup || session.IsRecoveringFood && !session.IsChasingFood);
                var recipient = order.Recipient != null ? order.Recipient.transform : order.DestinationPoint;
                if (recipient != null) Add(Kind.Customer, recipient.position, order.CustomerName + "님", 2, session.Stage == DeliveryStage.Carrying);
                if ((session.IsChasingFood || session.Stage == DeliveryStage.FoodDropped) && session.Target != null)
                    Add(Kind.Food, session.Target.position, session.IsChasingFood ? "음식 도둑" : "떨어진 음식", 0, true);
            }
            for (int i = pinCount; i < pins.Count; i++) pins[i].root.gameObject.SetActive(false);
            if (Time.unscaledTime >= nextRoute)
            {
                route.Clear(); future.Clear(); nextRoute = Time.unscaledTime + 0.5f;
                IReadOnlyList<Vector2> blocked = marked ? meteor.MapFootprint : null;
                if (order != null && session.Player != null)
                {
                    var target = session.ActiveOrder != null ? session.Target : order.PickupPoint;
                    if (target != null) roads.Find(session.Player.position, target.position, session, route, blocked);
                    bool fetching = session.ActiveOrder == null || session.Stage == DeliveryStage.Pickup || session.IsRecoveringFood && !session.IsChasingFood;
                    if (fetching && order.PickupPoint != null && order.DestinationPoint != null)
                        roads.Find(order.PickupPoint.position, order.DestinationPoint.position, session, future, blocked);
                }
            }
            RefreshMask();
            int selectedIndex = 0;
            for (int i = 0; i < session.Candidates.Count; i++) if (session.Candidates[i] == session.SelectedOrder) selectedIndex = i + 1;
            if (ComparingCalls && selectedIndex > 0)
                lines.RouteColor = selectedIndex == 1 ? new Color32(136, 82, 30, 255) : new Color32(22, 105, 87, 255);
            context.text = session.IsCallOpen ? selectedIndex > 0 ? $"{selectedIndex}번 콜 경로" : "콜 경로"
                : order == null ? "동네 지도" : session.IsChasingFood || session.Stage == DeliveryStage.FoodDropped ? "음식 회수 경로" : "현재 배달 경로";
            if (needsFit && viewport.rect.width > 1f)
            {
                if (ComparingCalls) FitAll();
                else FitRoute();
            }
            else Redraw();
        }

        private void Add(Kind kind, Vector3 world, string label, int number, bool highlight, int candidate = -1)
        {
            if (pinCount >= pins.Count) return;
            var pin = pins[pinCount++];
            pin.root.gameObject.SetActive(true); pin.kind = kind; pin.world = new Vector2(world.x, world.z);
            pin.label = label; pin.selected = highlight; pin.candidate = candidate;
            pin.root.localScale = Vector3.one;
            pin.plate.color = kind == Kind.Player ? new Color32(80, 151, 222, 255) : kind == Kind.Crater
                ? meteor != null && meteor.IsWarning ? MeteorOrange : CraterBrown : kind == Kind.Shop
                ? (session.HasPickedUp && session.ActiveOrder != null ? new Color32(219, 232, 209, 255) : CartoonUiStyle.Yellow)
                : kind == Kind.Food ? CartoonUiStyle.Coral : CartoonUiStyle.Mint;
            if (ComparingCalls)
            {
                bool crater = kind == Kind.Crater;
                if (!crater) pin.plate.color = highlight ? Color.white : CartoonUiStyle.Paper;
                pin.badge.color = crater ? CartoonUiStyle.Paper : CartoonUiStyle.CallBadge(candidate);
                bool player = kind == Kind.Player;
                Box(pin.glyph.rectTransform, new Vector2(0f, 0.5f), new Vector2(player ? 13f : 33f, 0f), Vector2.one * 14f);
                Box(pin.caption.rectTransform, new Vector2(0f, 0.5f), new Vector2(player ? 49f : 58f, 0f),
                    new Vector2(player ? 53f : 33f, 22f));
                pin.caption.text = player ? "내 위치" : crater ? "운석" : kind == Kind.Shop ? "수령" : "배달";
                pin.caption.color = crater ? Color.white : CartoonUiStyle.Ink;
            }
            pin.badge.gameObject.SetActive(number > 0);
            if (number > 0) pin.number.text = number.ToString();
            int icon = kind == Kind.Player ? 0 : kind == Kind.Crater ? 7 : kind == Kind.Shop ? 1 : kind == Kind.Food ? 9 : 2;
            pin.glyph.sprite = icons != null && icon < icons.Length ? icons[icon] : null;
            pin.glyph.color = kind == Kind.Player ? ComparingCalls ? new Color32(36, 94, 167, 255) : Color.white
                : kind == Kind.Crater ? Color.white : CartoonUiStyle.Ink;
            pin.glyph.rectTransform.localRotation = kind == Kind.Player && session.Player != null
                ? Quaternion.Euler(0f, 0f, 45f - session.Player.eulerAngles.y) : Quaternion.identity;
            if (selected == null && highlight) selected = pin;
        }

        // C: the warning pin blinks orange with the seconds left, while the crater sits still in brown.
        private void PulseMeteor()
        {
            if (meteor == null) return;
            bool warning = meteor.IsWarning;
            float pulse = 0.62f + 0.38f * Mathf.Sin(Time.unscaledTime * 7f);
            for (int i = 0; i < pinCount; i++)
            {
                var pin = pins[i];
                if (pin.kind != Kind.Crater || !pin.root.gameObject.activeSelf) continue;
                if (!warning) { pin.root.localScale = Vector3.one; continue; }
                var color = MeteorOrange;
                color.a = pulse;
                pin.plate.color = color;
                pin.root.localScale = Vector3.one * Mathf.Lerp(0.94f, 1.1f, pulse);
            }
        }

        public void FocusCurrentRoute()
        {
            needsFit = true;
            nextRoute = 0f;
            Refresh();
        }

        public void SelectCall(int index)
        {
            session.SelectCandidate(index);
            if (zoom > 1f) needsFit = true;
            nextRoute = 0f;
            Refresh();
        }

        public void SetCallMapExpanded(bool expanded, bool returnsToList = false)
        {
            callMapSizeCaption.text = expanded ? (returnsToList ? "콜 목록" : "작은 지도") : "큰 지도";
            FitAll();
        }

        public bool TryPickupDistance(DeliveryOrderOffer offer, out int metres)
        {
            metres = 0;
            if (session.Player == null || offer.PickupPoint == null) return false;
            if (!meteorLookup)
            {
                meteor = FindFirstObjectByType<MeteorStrikeEvent>();
                meteorLookup = true;
            }
            roads.Find(session.Player.position, offer.PickupPoint.position, session, distancePath,
                meteor != null && meteor.HasMapMark ? meteor.MapFootprint : null);
            if (distancePath.Count < 2) return false;
            float length = 0f;
            for (int i = 1; i < distancePath.Count; i++) length += Vector2.Distance(distancePath[i - 1], distancePath[i]);
            metres = Mathf.RoundToInt(length);
            return true;
        }

        public void FitRoute()
        {
            if (viewport == null || viewport.rect.width < 1f) { needsFit = true; return; }
            if (shownOrder == null) { FitAll(); return; }
            Vector2 low = Vector2.one * float.PositiveInfinity, high = Vector2.one * float.NegativeInfinity;
            void Include(Vector2 world) { var uv = Normalize(world); low = Vector2.Min(low, uv); high = Vector2.Max(high, uv); }
            foreach (var p in route) Include(p);
            foreach (var p in future) Include(p);
            for (int i = 0; i < pinCount; i++)
                if (pins[i].kind == Kind.Player || pins[i].kind == Kind.Crater || pins[i].selected) Include(pins[i].world);
            if (float.IsInfinity(low.x)) { FitAll(); return; }
            var span = BaseSpan;
            float padding = screen == Screen.Landscape ? 0.78f : 0.72f;
            var extent = Vector2.Max(high - low, new Vector2(0.12f, 0.12f));
            zoom = Mathf.Clamp(Mathf.Min(span.x / extent.x, span.y / extent.y) * padding, 1f, 4f);
            center = (low + high) * 0.5f; needsFit = false; ClampCenter(); Redraw();
        }

        public void FitAll() { zoom = 1f; center = Vector2.one * 0.5f; needsFit = false; Redraw(); }
        public void FindMe()
        {
            if (session?.Player == null) return;
            center = Normalize(new Vector2(session.Player.position.x, session.Player.position.z));
            zoom = Mathf.Max(zoom, 2.2f); ClampCenter();
            selected = pinCount > 0 ? pins[0] : null; Redraw();
        }

        private Vector2 BaseSpan
        {
            get
            {
                float mapAspect = worldSize.x / Mathf.Max(1f, worldSize.y);
                float viewAspect = viewport.rect.width / Mathf.Max(1f, viewport.rect.height);
                return viewAspect > mapAspect ? new Vector2(viewAspect / mapAspect, 1f) : new Vector2(1f, mapAspect / viewAspect);
            }
        }
        private Vector2 Span => BaseSpan / zoom;
        private Vector2 Normalize(Vector2 world) => new Vector2((world.x - minimum.x) / worldSize.x, (world.y - minimum.y) / worldSize.y);
        private static Vector2 Divide(Vector2 a, Vector2 b) => new Vector2(a.x / Mathf.Max(0.0001f, b.x), a.y / Mathf.Max(0.0001f, b.y));
        private Vector2 Project(Vector2 world) => Vector2.Scale(Divide(Normalize(world) - center, Span), viewport.rect.size);
        private Vector2 Inset(Vector2 point, Vector2 margin)
        {
            var half = Vector2.Max(Vector2.zero, viewport.rect.size * 0.5f - margin);
            return new Vector2(Mathf.Clamp(point.x, -half.x, half.x), Mathf.Clamp(point.y, -half.y, half.y));
        }
        private void ClampCenter()
        {
            var span = Span;
            center.x = span.x >= 1f ? 0.5f : Mathf.Clamp(center.x, span.x * 0.5f, 1f - span.x * 0.5f);
            center.y = span.y >= 1f ? 0.5f : Mathf.Clamp(center.y, span.y * 0.5f, 1f - span.y * 0.5f);
        }

        private void Redraw()
        {
            if (background == null || lines == null || zoomCaption == null || viewport.rect.width < 1f) return;
            var span = Span;
            var low = center - span * 0.5f;
            var cropLow = Vector2.Max(Vector2.zero, low);
            var cropHigh = Vector2.Min(Vector2.one, low + span);
            var uv = new Rect(cropLow, Vector2.Max(Vector2.zero, cropHigh - cropLow));
            background.uvRect = closedZones.uvRect = uv;
            // Keep the full map's aspect without smearing its edge pixels into letterboxed space.
            foreach (var image in new[] { background, closedZones })
            {
                image.rectTransform.anchorMin = Divide(cropLow - low, span);
                image.rectTransform.anchorMax = Divide(cropHigh - low, span);
                image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
            }
            lines.Route.Clear(); lines.Future.Clear(); lines.Leaders.Clear();
            foreach (var point in route) lines.Route.Add(Project(point));
            foreach (var point in future) lines.Future.Add(Project(point));
            for (int i = 0; i < pinCount; i++)
            {
                var pin = pins[i];
                var extent = ComparingCalls ? pin.root.sizeDelta * 0.5f + Vector2.one * 3f : Vector2.one * 23f;
                pin.anchor = Inset(Project(pin.world), ComparingCalls ? Vector2.one * 3f : extent);
                pin.displayed = ComparingCalls ? Inset(pin.anchor + new Vector2(33f, pin.kind == Kind.Player ? -16f : 9f), extent) : pin.anchor;
                for (int attempt = 0; attempt < 18; attempt++)
                {
                    bool overlaps = false;
                    for (int j = 0; j < i; j++)
                    {
                        var delta = pin.displayed - pins[j].displayed;
                        overlaps = ComparingCalls ? Mathf.Abs(delta.x) < extent.x * 2f && Mathf.Abs(delta.y) < extent.y * 2f
                            : delta.sqrMagnitude < 38f * 38f;
                        if (overlaps) break;
                    }
                    if (!overlaps) break;
                    float angle = attempt * 2.4f;
                    pin.displayed = Inset(pin.anchor + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (40f + attempt / 6 * 20f), extent);
                }
                pin.root.anchoredPosition = pin.displayed;
                if ((pin.displayed - pin.anchor).sqrMagnitude > 9f) { lines.Leaders.Add(pin.anchor); lines.Leaders.Add(pin.displayed); }
            }
            ShowTooltip(); lines.SetVerticesDirty();
            zoomCaption.text = Mathf.RoundToInt(zoom * 100f) + "%";
            lastViewport = viewport.rect.size;
        }

        private void StyleTooltip()
        {
            CartoonUiStyle.Frame(tooltipPlate, false, 2f);
            tooltipTailSprite = DestinationGuide.MakeJoinedTailGlyph();
            tooltipTail = Rect("Tail", tooltipPlate.transform);
            tooltipTail.pivot = new Vector2(0.5f, 1f);
            tooltipTail.sizeDelta = new Vector2(20f, 14f);
            var tailImage = tooltipTail.gameObject.AddComponent<Image>();
            tailImage.sprite = tooltipTailSprite;
            tailImage.raycastTarget = false;

            tooltipGlossSprite = DestinationGuide.MakeGlossGlyph();
            var gloss = Rect("Gloss", tooltipPlate.transform).gameObject.AddComponent<Image>();
            Box(gloss.rectTransform, new Vector2(0f, 1f), new Vector2(10f, -9f), new Vector2(14f, 14f));
            gloss.sprite = tooltipGlossSprite;
            gloss.color = new Color(1f, 1f, 1f, 0.75f);
            gloss.raycastTarget = false;
        }

        private void ShowTooltip()
        {
            bool show = selected != null && selected.root.gameObject.activeSelf && screen == Screen.Landscape;
            tooltipPlate.gameObject.SetActive(show);
            if (!show) return;
            if (tooltip.text != selected.label)
            {
                tooltip.text = selected.label;
                if (tooltipTail != null)
                {
                    float maxWidth = Mathf.Max(116f, Mathf.Min(180f, viewport.rect.width - 28f));
                    float preferredWidth = tooltip.GetPreferredValues(selected.label).x + 10f;
                    tooltipPlate.rectTransform.sizeDelta = new Vector2(Mathf.Clamp(preferredWidth, 116f, maxWidth), 28f);
                }
            }
            var size = tooltipPlate.rectTransform.sizeDelta;
            var offsets = new[] { new Vector2(0f, -42f), new Vector2(0f, 44f), new Vector2(-size.x * 0.5f - 27f, 0f), new Vector2(size.x * 0.5f + 27f, 0f) };
            Vector2 best = selected.displayed + offsets[0]; float score = float.PositiveInfinity;
            foreach (var offset in offsets)
            {
                float margin = tooltipTail != null ? 14f : 7f;
                var half = viewport.rect.size * 0.5f - size * 0.5f - Vector2.one * margin;
                var at = selected.displayed + offset;
                at.x = Mathf.Clamp(at.x, -half.x, half.x); at.y = Mathf.Clamp(at.y, -half.y + 24f, half.y - 28f);
                var box = new Rect(at - size * 0.5f, size); float overlap = 0f;
                for (int i = 0; i < pinCount; i++) if (box.Overlaps(new Rect(pins[i].displayed - Vector2.one * 22f, Vector2.one * 44f))) overlap++;
                if (overlap < score) { score = overlap; best = at; }
            }
            tooltipPlate.rectTransform.anchoredPosition = best;
            if (tooltipTail != null)
            {
                Vector2 direction = selected.displayed - best;
                bool vertical = Mathf.Abs(direction.y) / size.y >= Mathf.Abs(direction.x) / size.x;
                float sign = Mathf.Sign(vertical ? direction.y : direction.x);
                tooltipTail.anchoredPosition = vertical
                    ? new Vector2(Mathf.Clamp(direction.x, -size.x * 0.5f + 16f, size.x * 0.5f - 16f), sign * (size.y * 0.5f - 2f))
                    : new Vector2(sign * (size.x * 0.5f - 2f), 0f);
                tooltipTail.localRotation = Quaternion.Euler(0f, 0f, vertical ? (sign > 0f ? 180f : 0f) : sign * 90f);
            }
        }

        private void RefreshMask()
        {
            var map = session.ZoneMap;
            closedZones.gameObject.SetActive(map != null);
            int day = session.Progress != null ? session.Progress.Day : 0;
            if (map == null || maskMap == map && maskDay == day && zoneMask != null) return;
            if (zoneMask != null) Destroy(zoneMask);
            const int width = 384, height = 312;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                var world = new Vector3(minimum.x + worldSize.x * (x + 0.5f) / width, 0f, minimum.y + worldSize.y * (y + 0.5f) / height);
                string zone = map.ZoneAt(world);
                bool locked = zone != null && !session.IsZoneOpen(zone);
                bool stripe = (x + y) % 14 < 1;
                pixels[y * width + x] = locked ? stripe ? new Color32(197, 211, 185, 190) : new Color32(249, 250, 237, 185) : new Color32(255, 255, 255, 0);
            }
            zoneMask = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = "NavigationClosedZones", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            zoneMask.SetPixels32(pixels); zoneMask.Apply(false, true);
            closedZones.texture = zoneMask; maskMap = map; maskDay = day;
        }

        public void OnScroll(PointerEventData eventData)
        {
            if (!Visible || !RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, eventData.position, eventData.enterEventCamera ?? eventData.pressEventCamera, out var local)) return;
            Zoom(Mathf.Pow(1.18f, eventData.scrollDelta.y), local);
        }
        private void Zoom(float factor, Vector2 local)
        {
            var point = center + Vector2.Scale(Divide(local, viewport.rect.size), Span);
            zoom = Mathf.Clamp(zoom * factor, 1f, 5f);
            center = point - Vector2.Scale(Divide(local, viewport.rect.size), Span);
            needsFit = false; ClampCenter(); Redraw();
        }
        public void OnBeginDrag(PointerEventData eventData) { eventData.useDragThreshold = true; needsFit = false; }
        public void OnDrag(PointerEventData eventData)
        {
            if (!Visible || !RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, eventData.position, eventData.pressEventCamera, out var now)
                || !RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, eventData.position - eventData.delta, eventData.pressEventCamera, out var before)) return;
            center -= Vector2.Scale(Divide(now - before, viewport.rect.size), Span); ClampCenter(); Redraw();
        }
        private void OnRectTransformDimensionsChange() { if (viewport != null && lastViewport != viewport.rect.size) Redraw(); }
        private void OnDisable() { wasVisible = false; }
        private void OnDestroy()
        {
            if (zoneMask != null) Destroy(zoneMask);
            if (tooltipTailSprite != null) { Destroy(tooltipTailSprite.texture); Destroy(tooltipTailSprite); }
            if (tooltipGlossSprite != null) { Destroy(tooltipGlossSprite.texture); Destroy(tooltipGlossSprite); }
        }

        private RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = gameObject.layer }; go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }
        private Image Plate(string name, Transform parent, Color fill)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.sprite = rounded; image.type = Image.Type.Sliced; image.pixelsPerUnitMultiplier = 5f;
            image.color = fill; image.raycastTarget = false; CartoonUiStyle.Frame(image, false, 1f); return image;
        }
        private TMP_Text Text(string name, Transform parent, float size, TextAlignmentOptions align)
        {
            var text = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font; text.fontSize = size; text.color = CartoonUiStyle.Ink; text.alignment = align;
            text.textWrappingMode = TextWrappingModes.NoWrap; text.overflowMode = TextOverflowModes.Ellipsis; text.raycastTarget = false; return text;
        }
        private TMP_Text Control(string name, string caption, Vector2 anchor, Vector2 at, Vector2 size, UnityEngine.Events.UnityAction action)
        {
            var plate = Plate(name, transform, CartoonUiStyle.Paper); Box(plate.rectTransform, anchor, at, size);
            plate.raycastTarget = true; var button = plate.gameObject.AddComponent<Button>(); button.targetGraphic = plate; button.onClick.AddListener(action);
            var label = Text("Label", plate.transform, 12f, TextAlignmentOptions.Center); label.text = caption; Stretch(label.rectTransform);
            return label;
        }
        private static void Box(RectTransform rect, Vector2 anchor, Vector2 at, Vector2 size)
        { rect.anchorMin = rect.anchorMax = anchor; rect.pivot = Vector2.one * 0.5f; rect.anchoredPosition = at; rect.sizeDelta = size; }
        private static void Stretch(RectTransform rect, float inset = 0f, float bottom = 0f)
        { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = new Vector2(inset, inset + bottom); rect.offsetMax = -Vector2.one * inset; }
    }
}
