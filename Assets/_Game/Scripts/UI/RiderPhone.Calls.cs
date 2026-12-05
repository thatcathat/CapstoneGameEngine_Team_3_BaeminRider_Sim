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

        private const float MapHeight = 262f;

        private sealed class CallCard
        {
            public GameObject root;
            public TMP_Text order, reward, meta, route, zones, late;
        }

        private readonly CallCard[] calls = new CallCard[2];
        private RectTransform callsPanel, mapRect;
        private GameObject hintPanel;
        private TMP_Text callsTitle;
        private DeliveryMapSurface callsMapSurface;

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
            Place(callsPanel, Vector2.zero, Vector2.one, new Vector2(18f, 18f), new Vector2(-18f, -222f));
            callsTitle = Label("Title", callsPanel, 22f, Ink, true, TextAlignmentOptions.MidlineLeft);
            Place(callsTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(4f, -40f), new Vector2(-110f, 0f));
            var close = MakeButton("Close", callsPanel, SoftGray, 18f, "닫기", 17f, Ink);
            Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-96f, -40f), Vector2.zero);
            close.onClick.AddListener(() => session.CloseCall());
            var frozen = Label("Frozen", callsPanel, 14f, Muted, false, TextAlignmentOptions.MidlineLeft);
            frozen.text = "콜을 보는 동안 시간이 멈춰요 · Tab 으로 닫기";
            Place(frozen.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(4f, -66f), new Vector2(0f, -40f));

            var mapCard = Panel("MapCard", callsPanel, SoftGray, 20f);
            Place(mapCard.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -70f - MapHeight), new Vector2(0f, -70f));
            mapRect = MapPicture(mapCard.rectTransform);

            // The shared map surface draws the rider and numbered call pins.
            for (int i = 0; i < calls.Length; i++) calls[i] = BuildCall(i, 70f + MapHeight + 10f + i * 190f);
        }

        private CallCard BuildCall(int slot, float top)
        {
            var call = new CallCard();
            var card = Panel("Call" + (slot + 1), callsPanel, SoftGray, 22f);
            Place(card.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -top - 180f), new Vector2(0f, -top));
            call.root = card.gameObject;
            var rect = card.rectTransform;
            call.order = Label("Order", rect, 14f, Muted, false, TextAlignmentOptions.TopLeft);
            Place(call.order.rectTransform, new Vector2(0f, 1f), new Vector2(0.6f, 1f), new Vector2(16f, -36f), new Vector2(0f, -10f));
            call.meta = Label("Meta", rect, 15f, Muted, false, TextAlignmentOptions.TopRight);
            Place(call.meta.rectTransform, new Vector2(0.4f, 1f), new Vector2(1f, 1f), new Vector2(0f, -36f), new Vector2(-16f, -10f));
            call.reward = Label("Reward", rect, 30f, Ink, true, TextAlignmentOptions.TopLeft);
            Place(call.reward.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -80f), new Vector2(-16f, -32f));
            call.route = Label("Route", rect, 18f, Ink, true, TextAlignmentOptions.TopLeft);
            Place(call.route.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -106f), new Vector2(-16f, -76f));
            call.zones = Label("Zones", rect, 14f, Muted, false, TextAlignmentOptions.TopLeft);
            Place(call.zones.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -128f), new Vector2(-16f, -102f));
            var accept = MakeButton("Accept", rect, Mint, 18f, "수락하기", 20f, Ink);
            Place((RectTransform)accept.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(16f, 10f), new Vector2(-136f, 52f));
            int index = slot;
            accept.onClick.AddListener(() =>
            {
                var list = session.Candidates;
                if (index < list.Count) session.TryAcceptOrder(list[index]);
            });
            call.late = Label("Late", rect, 14f, Muted, false, TextAlignmentOptions.MidlineRight);
            Place(call.late.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-126f, 10f), new Vector2(-16f, 52f));
            var inspect = MakeButton("InspectMap", rect, ScreenColor, 8f, "지도 보기", 13f, Ink);
            Place((RectTransform)inspect.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-108f, -75f), new Vector2(-16f, -43f));
            inspect.onClick.AddListener(() => { session.SelectCandidate(index); callsMapSurface.FocusCurrentRoute(); });
            return call;
        }

        // Fill the available card and fit the selected route; the surface preserves the map's aspect.
        private RectTransform MapPicture(RectTransform card)
        {
            var root = Rect("Map", card); Stretch(root, 5f);
            var role = card.parent == callsPanel ? DeliveryMapSurface.Screen.Calls : DeliveryMapSurface.Screen.Order;
            var surface = CreateMapSurface(root, role);
            if (role == DeliveryMapSurface.Screen.Calls) callsMapSurface = surface;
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
            if (callsPanel.gameObject.activeSelf != open) callsPanel.gameObject.SetActive(open);
            bool hint = !open && !session.IsOrderViewOpen;
            if (hintPanel.activeSelf != hint) hintPanel.SetActive(hint);
            if (!open) return;
            var list = session.Candidates;
            callsTitle.text = $"새 콜 {list.Count}건";
            for (int i = 0; i < calls.Length; i++)
            {
                var call = calls[i];
                bool has = i < list.Count && list[i] != null;
                call.root.SetActive(has);
                if (!has) continue;
                var offer = list[i];
                call.order.text = $"{i + 1}번 · #{offer.Number:000} · {offer.FoodName}";
                call.meta.text = $"{offer.Distance:0}m · {offer.TimeLimitSeconds:0}초 · {offer.TierLabel}";
                call.reward.text = $"{offer.OnTimeReward:N0}원";
                call.route.text = $"{offer.RestaurantName} → {offer.CustomerName}님";
                call.zones.text = $"{ZoneLabel(offer.PickupZone)} → {ZoneLabel(offer.DestinationZone)}";
                call.late.text = $"지각 {offer.LateReward:N0}원";
                call.root.GetComponent<Image>().color = session.SelectedOrder == offer ? new Color32(230, 242, 219, 255) : ScreenColor;
            }
        }

        private string ZoneLabel(string zone)
            => string.IsNullOrEmpty(zone) ? "" : session.RouteTable != null ? $"{zone} {session.RouteTable.ZoneName(zone)}" : zone;

    }
}
