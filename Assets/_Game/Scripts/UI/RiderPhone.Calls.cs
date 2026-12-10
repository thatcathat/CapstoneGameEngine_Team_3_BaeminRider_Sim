using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace DeliveryRider
{
    // The call screen on the phone (step 2, 2026-11-29). Tab raises the phone close to upright on the right of the
    // screen with the calls inside: a heading with a close button, the map with each call's shop and customer pins and
    // the rider, and one card per call (reward, distance, time limit, where from and to) with an accept button.
    // Calls are accepted by clicking only; accepting closes the call screen and the phone drops back to its top bar.
    public sealed partial class RiderPhone
    {
        [Header("Call screen (Tab)")]
        [Tooltip("The map picture and the world area it covers (the scene's DeliveryMapView values).")]
        [SerializeField] private Texture mapPicture;
        [SerializeField] private Vector2 mapMinimum = new Vector2(-90f, -150f);
        [SerializeField] private Vector2 mapSize = new Vector2(290f, 235f);
        [Tooltip("Where the phone's centre sits while the call screen is open, from the bottom right corner.")]
        [SerializeField] private Vector2 openPosition = new Vector2(-330f, 540f);
        [SerializeField] private Vector3 openTilt = new Vector3(0f, 6f, 0f);

        private const float MapHeight = 286f;
        private const float CallCardHeight = 163f;
        private const float WideCallCardWidth = 352f;

        private sealed class CallCard
        {
            public Image plate, inspect;
            public TMP_Text order, reward, meta, route, total, legs, late;
            public DeliveryOrderOffer shownOffer;
            public (bool found, int pickup, int delivery)? shownDistance;
        }

        private readonly CallCard[] calls = new CallCard[2];
        private RectTransform callsPanel, callMapCard;
        private GameObject hintPanel;
        private TMP_Text callsTitle;
        private DeliveryMapSurface callsMapSurface;
        private bool callsWide;
        private Vector3 lastCallOrigin;
        private int shownCallCount = -1;

        // Under the app header: a hint while closed, the calls while open.
        private void BuildCalls()
        {
            var hint = Panel("Body", screenRoot, SoftGray, 26f);
            Place(hint.rectTransform, Vector2.zero, Vector2.one, new Vector2(18f, 18f), new Vector2(-18f, -230f));
            var hintText = Label("Hint", hint.rectTransform, 17f, Muted, false, TextAlignmentOptions.Top);
            hintText.text = "Tab 을 누르면 콜 화면이 열려요";
            Stretch(hintText.rectTransform, 24f);
            hintPanel = hint.gameObject;

            callsPanel = Rect("Calls", screenRoot);
            callsTitle = Label("Title", callsPanel, 22f, Ink, true, TextAlignmentOptions.MidlineLeft);
            Place(callsTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(4f, -34f), new Vector2(-110f, 0f));
            var close = MakeButton("Close", callsPanel, SoftGray, 18f, "닫기", 17f, Ink);
            Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-83f, -33f), Vector2.zero);
            close.onClick.AddListener(() => session.CloseCall());
            var frozen = Label("Frozen", callsPanel, 14f, Muted, false, TextAlignmentOptions.MidlineLeft);
            frozen.text = "콜을 보는 동안 시간이 멈춰요.";
            Place(frozen.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(4f, -54f), new Vector2(0f, -33f));

            callMapCard = Panel("MapCard", callsPanel, SoftGray, 20f).rectTransform;
            var mapRoot = Rect("Map", callMapCard);
            Stretch(mapRoot, 5f);
            callsMapSurface = CreateMapSurface(mapRoot, DeliveryMapSurface.Screen.Calls);
            callsMapSurface.CallMapSizeToggled += () => SetCallsWide(!callsWide);
            for (int i = 0; i < calls.Length; i++) calls[i] = BuildCall(i);
            LayoutCalls();
        }

        private void SetCallsWide(bool wide)
        {
            callsWide = wide;
            callsPanel.SetParent(wide ? mapScreen : portraitRoot, false);
            landscapeMapBody.gameObject.SetActive(!wide);
            LayoutCalls();
            callsMapSurface.SetCallMapExpanded(wide);
        }

        private void LayoutCalls()
        {
            float top = callsWide ? 59f : 64f;
            if (callsWide)
            {
                Place(callsPanel, Vector2.zero, Vector2.one, new Vector2(24f, 12f), new Vector2(-24f, -40f));
                Place(callMapCard, Vector2.zero, new Vector2(1f, 1f), Vector2.zero, new Vector2(-WideCallCardWidth - 12f, -top));
            }
            else
            {
                Place(callsPanel, Vector2.zero, Vector2.one, new Vector2(18f, 18f), new Vector2(-18f, -222f));
                Band(callMapCard, top, MapHeight);
                top += MapHeight + 10f;
            }

            foreach (var call in calls)
            {
                if (callsWide)
                    Place(call.plate.rectTransform, Vector2.one, Vector2.one, new Vector2(-WideCallCardWidth, -top - CallCardHeight), new Vector2(0f, -top));
                else
                    Band(call.plate.rectTransform, top, CallCardHeight);
                top += CallCardHeight + 8f;
            }
        }

        private CallCard BuildCall(int slot)
        {
            var card = Panel("Call" + (slot + 1), callsPanel, SoftGray, 22f);
            var call = new CallCard { plate = card };
            var rect = card.rectTransform;
            card.raycastTarget = true;
            var select = card.gameObject.AddComponent<Button>();
            select.transition = Selectable.Transition.None;
            select.navigation = new Navigation { mode = Navigation.Mode.None };
            select.onClick.AddListener(() => callsMapSurface.SelectCall(slot));
            var badge = Panel("CallNumber", rect, CartoonUiStyle.CallBadge(slot), 5f);
            CartoonUiStyle.Frame(badge, false, 1f);
            Place(badge.rectTransform, Vector2.up, Vector2.up, new Vector2(13f, -32f), new Vector2(36f, -9f));
            var number = Label("Number", badge.rectTransform, 15f, Ink, true, TextAlignmentOptions.Center);
            CartoonUiStyle.Display(number);
            Stretch(number.rectTransform, 0f);
            number.text = (slot + 1).ToString();
            call.order = Label("Order", rect, 14f, Muted, false, TextAlignmentOptions.MidlineLeft);
            Place(call.order.rectTransform, Vector2.up, Vector2.one, new Vector2(43f, -33f), new Vector2(-105f, -8f));
            call.meta = Label("Meta", rect, 14f, Muted, false, TextAlignmentOptions.MidlineRight);
            Place(call.meta.rectTransform, Vector2.one, Vector2.one, new Vector2(-100f, -33f), new Vector2(-13f, -8f));
            call.reward = Label("Reward", rect, 30f, Ink, true, TextAlignmentOptions.TopLeft);
            Place(call.reward.rectTransform, Vector2.up, Vector2.one, new Vector2(13f, -79f), new Vector2(-110f, -31f));
            call.route = Label("Route", rect, 16f, Ink, true, TextAlignmentOptions.MidlineLeft);
            Place(call.route.rectTransform, Vector2.up, Vector2.one, new Vector2(13f, -94f), new Vector2(-101f, -67f));
            call.total = Label("Total", rect, 15f, Ink, true, TextAlignmentOptions.MidlineRight);
            Place(call.total.rectTransform, Vector2.one, Vector2.one, new Vector2(-104f, -94f), new Vector2(-13f, -67f));
            call.legs = Label("Legs", rect, 14f, Muted, false, TextAlignmentOptions.MidlineLeft);
            Place(call.legs.rectTransform, Vector2.up, Vector2.one, new Vector2(13f, -116f), new Vector2(-13f, -91f));
            var accept = MakeButton("Accept", rect, Mint, 10f, "수락하기", 18f, Ink);
            Place((RectTransform)accept.transform, Vector2.zero, Vector2.right, new Vector2(13f, 11f), new Vector2(-123f, 42f));
            accept.onClick.AddListener(() =>
            {
                var list = session.Candidates;
                if (slot < list.Count) session.TryAcceptOrder(list[slot]);
            });
            call.late = Label("Late", rect, 14f, Muted, false, TextAlignmentOptions.MidlineRight);
            Place(call.late.rectTransform, Vector2.right, Vector2.right, new Vector2(-114f, 11f), new Vector2(-13f, 42f));
            var inspect = MakeButton("InspectMap", rect, ScreenColor, 8f, "지도 보기", 13f, Ink);
            Place((RectTransform)inspect.transform, Vector2.one, Vector2.one, new Vector2(-104f, -64f), new Vector2(-13f, -37f));
            inspect.onClick.AddListener(() => callsMapSurface.SelectCall(slot));
            call.inspect = (Image)inspect.targetGraphic;
            return call;
        }

        private RectTransform MapPicture(RectTransform card)
        {
            var root = Rect("Map", card); Stretch(root, 5f);
            CreateMapSurface(root, DeliveryMapSurface.Screen.Order);
            return root;
        }

        private Button MakeButton(string name, Transform parent, Color fill, float radius, string label, float size, Color ink)
        {
            var image = Panel(name, parent, fill, radius);
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = new Color(0.9f, 0.9f, 0.9f);
            colors.pressedColor = new Color(0.75f, 0.75f, 0.75f);
            colors.selectedColor = Color.white;
            button.colors = colors;
            var text = Label("Label", image.rectTransform, size, ink, true, TextAlignmentOptions.Center);
            text.text = label;
            Stretch(text.rectTransform, 0f);
            CartoonUiStyle.Display(text);
            CartoonUiStyle.Button(button);
            return button;
        }

        private void RefreshCalls()
        {
            bool open = session.IsCallOpen;
            bool wasOpen = callsPanel.gameObject.activeSelf;
            if (wasOpen != open) callsPanel.gameObject.SetActive(open);
            if (!open && callsWide) SetCallsWide(false);
            bool hint = !open && !session.IsOrderViewOpen;
            if (hintPanel.activeSelf != hint) hintPanel.SetActive(hint);
            if (!open) return;
            var list = session.Candidates;
            if (!wasOpen || shownCallCount != list.Count)
            {
                shownCallCount = list.Count;
                callsTitle.text = $"새 콜 {list.Count}건";
            }
            var origin = session.Player != null ? session.Player.position : Vector3.zero;
            bool moved = !wasOpen || origin != lastCallOrigin;
            lastCallOrigin = origin;
            for (int i = 0; i < calls.Length; i++)
            {
                var call = calls[i];
                bool has = i < list.Count && list[i] != null;
                call.plate.gameObject.SetActive(has);
                if (!has) { call.shownOffer = null; continue; }
                var offer = list[i];
                bool changed = !wasOpen || offer != call.shownOffer;
                if (changed)
                {
                    call.shownOffer = offer;
                    call.order.text = $"#{offer.Number:000} · {offer.FoodName}";
                    call.meta.text = $"제한 {offer.TimeLimitSeconds:0}초";
                    call.reward.text = $"{offer.OnTimeReward:N0}원";
                    call.route.text = $"{offer.RestaurantName} → {offer.CustomerName}님";
                    call.late.text = $"지각 {offer.LateReward:N0}원";
                }
                if (moved || changed)
                {
                    int delivery = Mathf.RoundToInt(offer.Distance);
                    bool found = callsMapSurface.TryPickupDistance(offer, out int pickup);
                    var distance = (found, pickup, delivery);
                    if (changed || call.shownDistance != distance)
                    {
                        call.shownDistance = distance;
                        call.legs.text = found ? $"수령까지 {pickup}m · 배달 {delivery}m" : $"수령까지 — · 배달 {delivery}m";
                        call.total.text = found ? $"총 {pickup + delivery}m" : "총 —";
                    }
                }
                bool selected = session.SelectedOrder == offer;
                call.plate.color = selected ? new Color32(230, 242, 219, 255) : ScreenColor;
                call.inspect.color = selected ? SoftGray : ScreenColor;
            }
        }

        private string ZoneLabel(string zone)
            => string.IsNullOrEmpty(zone) ? "" : session.RouteTable != null ? $"{zone} {session.RouteTable.ZoneName(zone)}" : zone;

    }
}
