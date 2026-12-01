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
        private static readonly Color ShopPin = new Color32(255, 214, 92, 255);
        private static readonly Color RiderPin = new Color32(66, 133, 244, 255);

        private sealed class CallCard
        {
            public GameObject root;
            public TMP_Text order, reward, meta, route, zones, late;
            public RectTransform shopPin, doorPin;
            public TMP_Text shopPinText, doorPinText;
        }

        private readonly CallCard[] calls = new CallCard[2];
        private RectTransform callsPanel, mapRect, riderPin;
        private GameObject hintPanel;
        private TMP_Text callsTitle;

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

            // The rider's pin first, so the call pins draw over it where they meet.
            riderPin = Pin("Me", mapRect, RiderPin, "나", Color.white, out _);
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
            call.shopPin = Pin($"Shop{slot + 1}", mapRect, ShopPin, $"{slot + 1} 가게", Ink, out call.shopPinText);
            call.doorPin = Pin($"Door{slot + 1}", mapRect, Mint, $"{slot + 1} 손님", Ink, out call.doorPinText);
            return call;
        }

        // The map picture, as large as its card allows at the map's own aspect.
        private RectTransform MapPicture(RectTransform card)
        {
            var picture = Rect("Map", card).gameObject.AddComponent<RawImage>();
            picture.texture = mapPicture;
            picture.raycastTarget = false;
            var rect = picture.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            float aspect = mapSize.y > 0f ? mapSize.x / mapSize.y : 1f;
            rect.sizeDelta = new Vector2((MapHeight - 12f) * aspect, MapHeight - 12f);
            return rect;
        }

        private RectTransform Pin(string name, RectTransform map, Color fill, string label, Color ink, out TMP_Text text)
        {
            var pin = Panel(name, map, fill, 10f);
            var rect = pin.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(label.Length > 1 ? 62f : 34f, 26f);
            text = Label("Label", rect, 13f, ink, true, TextAlignmentOptions.Center);
            text.text = label;
            Stretch(text.rectTransform, 0f);
            return rect;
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
                call.shopPin.gameObject.SetActive(has);
                call.doorPin.gameObject.SetActive(has);
                if (!has) continue;
                var offer = list[i];
                call.order.text = $"#{offer.Number:000} · {offer.FoodName}";
                call.meta.text = $"{offer.Distance:0}m · {offer.TimeLimitSeconds:0}초 · {offer.TierLabel}";
                call.reward.text = $"{offer.OnTimeReward:N0}원";
                call.route.text = $"{offer.RestaurantName} → {offer.CustomerName}님";
                call.zones.text = $"{ZoneLabel(offer.PickupZone)} → {ZoneLabel(offer.DestinationZone)}";
                call.late.text = $"지각 {offer.LateReward:N0}원";
                if (offer.PickupPoint != null) call.shopPin.anchoredPosition = MapPoint(offer.PickupPoint.position, mapRect);
                if (offer.DestinationPoint != null) call.doorPin.anchoredPosition = MapPoint(offer.DestinationPoint.position, mapRect);
            }
            if (session.Player != null) riderPin.anchoredPosition = MapPoint(session.Player.position, mapRect);
        }

        private string ZoneLabel(string zone)
            => string.IsNullOrEmpty(zone) ? "" : session.RouteTable != null ? $"{zone} {session.RouteTable.ZoneName(zone)}" : zone;

        // World x/z to the map picture, north up (as DeliveryMapView draws it).
        private Vector2 MapPoint(Vector3 world, RectTransform map)
        {
            var size = map.sizeDelta;
            float u = mapSize.x > 0f ? (world.x - mapMinimum.x) / mapSize.x : 0.5f;
            float v = mapSize.y > 0f ? (world.z - mapMinimum.y) / mapSize.y : 0.5f;
            return new Vector2((Mathf.Clamp01(u) - 0.5f) * size.x, (Mathf.Clamp01(v) - 0.5f) * size.y);
        }
    }
}
