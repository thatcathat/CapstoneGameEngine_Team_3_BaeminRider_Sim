using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace DeliveryRider
{
    // The big map (M) on the phone (user decision 2026-11-30): instead of the map card in the middle of the screen,
    // the phone comes up to the middle, turns on its side (top to the left) and grows, and its screen becomes a
    // landscape map app: money along the top, the scene's own map (DeliveryMapView, with its closed zones, route
    // lines and markers) on the left, the current order and today's open zones on the right. M or Esc puts it back;
    // Tab goes straight on to the call or order screen. The portrait screen fades out while it turns and the
    // landscape one fades in, as on a real phone. Time keeps running, as it did with the map card.
    public sealed partial class RiderPhone
    {
        [Header("Big map (M)")]
        [Tooltip("On: the scene's map view moves into the phone, which turns on its side for the map, and the map card in the middle of the screen stays closed (GameHud.mapOnPhone).")]
        [SerializeField] private bool mapOnPhone = true;
        [SerializeField] private DeliveryMapView mapView;
        [Tooltip("How far above the screen's middle the turned phone sits.")]
        [SerializeField] private float mapLift = 60f;
        [Tooltip("Tilt while showing the map: z 90 lays it on its side with its top to the left.")]
        [SerializeField] private Vector3 mapTilt = new Vector3(0f, 0f, 90f);
        [SerializeField, Min(0.5f)] private float mapScale = 1.55f;

        // The phone's screen turned a quarter: its long side runs across.
        private const float LandscapeWidth = PhoneHeight - 2f * Bezel, LandscapeHeight = PhoneWidth - 2f * Bezel;
        private const float MapInfoWidth = 222f;
        private static readonly Color MapShop = new Color32(240, 170, 45, 255);
        private static readonly Color MapCustomer = new Color32(40, 197, 177, 255);

        private RectTransform canvasArea, portraitRoot, mapScreen, mapHost, landscapeMapBody;
        private CanvasGroup portraitGroup, mapGroup;
        private TMP_Text mapStatusLeft, mapStatusRight, mapTitle, mapSubtitle, mapTimerText, mapZones;
        private DeliveryMapSurface mainMapSurface;
        private TMP_Text mapDistance, mapPhase, mapAction, mapPickup, mapDropoff;
        private RectTransform legacyMapWallet;
        private TMP_Text mapWalletDay, mapWalletCash, mapWalletDebt;
        private Image mapTimerPlate;
        private bool useDeliveryMapCards;
        // 0 the usual portrait phone, 1 on its side showing the map (a damped spring like the raise).
        private float mapAmount, mapVelocity;
        private int zonesDay = -1;

        private bool OnMap => mapOnPhone && session.IsMapOpen && !session.IsCallOpen;

        private void BuildMap()
        {
            portraitRoot = Rect("Portrait", screenRoot);
            Stretch(portraitRoot, 0f);
            var parts = new List<Transform>();
            foreach (Transform child in screenRoot) if (child != portraitRoot) parts.Add(child);
            foreach (var part in parts) part.SetParent(portraitRoot, false);
            portraitGroup = portraitRoot.gameObject.AddComponent<CanvasGroup>();

            mapScreen = Rect("Landscape", screenRoot);
            mapScreen.sizeDelta = new Vector2(LandscapeWidth, LandscapeHeight);
            mapScreen.localRotation = Quaternion.Euler(0f, 0f, -mapTilt.z);
            mapGroup = mapScreen.gameObject.AddComponent<CanvasGroup>();
            mapGroup.alpha = 0f;
            mapGroup.blocksRaycasts = mapGroup.interactable = false;

            var bar = Rect("StatusBar", mapScreen); Band(bar, 0f, 38f);
            legacyMapWallet = bar;
            useDeliveryMapCards = gameObject.scene.path == DestinationGuide.ExpandedScenePath;
            mapStatusLeft = Label("Cash", bar, 13f, Muted, false, TextAlignmentOptions.MidlineLeft);
            Place(mapStatusLeft.rectTransform, Vector2.zero, new Vector2(0.5f, 1f), new Vector2(28f, 0f), Vector2.zero);
            mapStatusRight = Label("Debt", bar, 13f, Muted, false, TextAlignmentOptions.MidlineRight);
            Place(mapStatusRight.rectTransform, new Vector2(0.5f, 0f), Vector2.one, Vector2.zero, new Vector2(-28f, 0f));

            landscapeMapBody = Rect("LandscapeMapBody", mapScreen);
            Stretch(landscapeMapBody, 0f);
            if (useDeliveryMapCards) BuildDeliveryMapWallet();
            var heading = Label("Title", landscapeMapBody, 24f, Ink, true, TextAlignmentOptions.MidlineLeft);
            heading.text = "배달 지도";
            Place(heading.rectTransform, Vector2.up, Vector2.up,
                new Vector2(28f, useDeliveryMapCards ? -107f : -82f), new Vector2(180f, useDeliveryMapCards ? -63f : -40f));
            mapZones = Label("Zones", landscapeMapBody, 12f, Muted, false, TextAlignmentOptions.MidlineLeft);
            if (useDeliveryMapCards)
            {
                Place(mapZones.rectTransform, Vector2.up, Vector2.up, new Vector2(145f, -102f), new Vector2(287f, -68f));
                mapZones.enableAutoSizing = true;
                mapZones.fontSizeMin = 8f;
                mapZones.fontSizeMax = 12f;
                var reminder = Label("TimeRuns", landscapeMapBody, 18f, Ink, true, TextAlignmentOptions.Center);
                Place(reminder.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(-185f, -105f), new Vector2(185f, -64f));
                reminder.text = "지도를 보는 동안에도 시간이 흘러요";
            }
            else
                Place(mapZones.rectTransform, Vector2.up, Vector2.one, new Vector2(188f, -78f), new Vector2(-150f, -42f));
            var close = MakeButton("Close", landscapeMapBody, ScreenColor, 10f, "M  닫기", 13f, Ink);
            Place((RectTransform)close.transform, Vector2.one, Vector2.one,
                new Vector2(useDeliveryMapCards ? -126f : -100f, useDeliveryMapCards ? -103f : -72f),
                new Vector2(-28f, useDeliveryMapCards ? -65f : -44f));
            close.onClick.AddListener(() => session.ToggleMap());

            float cardWidth = LandscapeWidth - (useDeliveryMapCards ? 282f : MapInfoWidth) - 76f;
            float contentTop = useDeliveryMapCards ? 116f : 92f;
            float contentBottom = useDeliveryMapCards ? 22f : 30f;
            var mapCard = Panel("MapCard", landscapeMapBody, new Color32(237, 242, 229, 255), 16f);
            if (useDeliveryMapCards) CartoonUiStyle.Frame(mapCard, false, 3f);
            Place(mapCard.rectTransform, Vector2.zero, Vector2.up, new Vector2(28f, contentBottom), new Vector2(28f + cardWidth, -contentTop));
            mapHost = Rect("MapHost", mapCard.rectTransform); Stretch(mapHost, 5f);
            mainMapSurface = CreateMapSurface(mapHost, DeliveryMapSurface.Screen.Landscape);
            // The new surface owns presentation. Preserve the old serialized map for legacy scenes/installers.
            if (Application.isPlaying && mapOnPhone && mapView != null) mapView.enabled = false;

            var info = Rect("Info", landscapeMapBody);
            Place(info, Vector2.zero, Vector2.one,
                new Vector2(28f + cardWidth + 24f, contentBottom), new Vector2(-28f, -contentTop));
            if (useDeliveryMapCards)
            {
                BuildDeliveryMapInfo(info);
                return;
            }
            mapPhase = Label("Phase", info, 13f, Muted, false, TextAlignmentOptions.MidlineLeft);
            Band(mapPhase.rectTransform, 0f, 22f);
            mapTitle = Label("Title", info, 23f, Ink, true, TextAlignmentOptions.MidlineLeft);
            Band(mapTitle.rectTransform, 24f, 38f);
            mapSubtitle = Label("Detail", info, 13f, Muted, false, TextAlignmentOptions.MidlineLeft);
            Band(mapSubtitle.rectTransform, 62f, 24f);

            var clockLabel = Label("ClockLabel", info, 11f, Muted, false, TextAlignmentOptions.MidlineLeft);
            clockLabel.text = "남은 시간";
            Place(clockLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0.55f, 1f), new Vector2(0f, -112f), new Vector2(0f, -90f));
            mapTimerText = Label("Clock", info, 27f, MapCustomer, true, TextAlignmentOptions.MidlineLeft);
            Place(mapTimerText.rectTransform, new Vector2(0f, 1f), new Vector2(0.55f, 1f), new Vector2(0f, -151f), new Vector2(0f, -110f));
            mapTimerText.enableAutoSizing = true; mapTimerText.fontSizeMin = 15f; mapTimerText.fontSizeMax = 27f;
            var distanceLabel = Label("DistanceLabel", info, 11f, Muted, false, TextAlignmentOptions.MidlineLeft);
            distanceLabel.text = "목적지까지";
            Place(distanceLabel.rectTransform, new Vector2(0.57f, 1f), new Vector2(1f, 1f), new Vector2(0f, -112f), new Vector2(0f, -90f));
            mapDistance = Label("Distance", info, 27f, Ink, true, TextAlignmentOptions.MidlineLeft);
            Place(mapDistance.rectTransform, new Vector2(0.57f, 1f), new Vector2(1f, 1f), new Vector2(0f, -151f), new Vector2(0f, -110f));
            mapPickup = Label("PickupStep", info, 14f, Muted, false, TextAlignmentOptions.MidlineLeft);
            Band(mapPickup.rectTransform, 163f, 32f);
            mapDropoff = Label("DeliveryStep", info, 15f, Ink, true, TextAlignmentOptions.MidlineLeft);
            Band(mapDropoff.rectTransform, 202f, 32f);
            mapAction = Label("Action", info, 12f, Muted, false, TextAlignmentOptions.MidlineLeft);
            Band(mapAction.rectTransform, 242f, 27f);
            var flowing = Label("TimeRuns", info, 11f, Muted, false, TextAlignmentOptions.BottomLeft);
            flowing.text = "지도를 보는 동안에도 시간이 흘러요";
            Place(flowing.rectTransform, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 25f));
        }

        private void BuildDeliveryMapWallet()
        {
            var wallet = Rect("DeliveryMapWallet", landscapeMapBody);
            var centerTop = new Vector2(0.5f, 1f);
            Place(wallet, centerTop, centerTop, new Vector2(-315f, -49f), new Vector2(315f, -10f));
            (mapWalletDay, mapWalletCash, mapWalletDebt) = BuildPhoneWallet(wallet, 39f, 15f);
        }

        private void BuildDeliveryMapInfo(RectTransform info)
        {
            var state = CallPanel("DeliveryState", info, new Color32(255, 237, 187, 255), 15f,
                new Vector2(0f, 0.683f), Vector2.one, true);
            mapPhase = CallLabel("Phase", state.rectTransform, 13f, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.06f, 0.70f), new Vector2(0.94f, 0.94f));
            mapTitle = CallLabel("Title", state.rectTransform, 24f, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.06f, 0.30f), new Vector2(0.94f, 0.70f));
            mapSubtitle = CallLabel("Detail", state.rectTransform, 14f, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.06f, 0.06f), new Vector2(0.94f, 0.32f), false);

            var metrics = CallPanel("DeliveryMetrics", info, ScreenColor, 15f,
                new Vector2(0f, 0.355f), new Vector2(1f, 0.65f), true);
            mapTimerPlate = CallPanel("TimeCapsule", metrics.rectTransform, new Color32(218, 244, 235, 255), 12f,
                new Vector2(0.04f, 0.13f), new Vector2(0.55f, 0.87f));
            var distancePlate = CallPanel("DistanceCapsule", metrics.rectTransform, new Color32(248, 230, 188, 255), 12f,
                new Vector2(0.58f, 0.13f), new Vector2(0.96f, 0.87f));
            var clockLabel = CallLabel("ClockLabel", mapTimerPlate.rectTransform, 13f, TextAlignmentOptions.Center,
                new Vector2(0.04f, 0.57f), new Vector2(0.96f, 0.98f), false);
            clockLabel.text = "남은 시간";
            mapTimerText = CallLabel("Timer", mapTimerPlate.rectTransform, 25f, TextAlignmentOptions.Center,
                new Vector2(0.05f, 0.03f), new Vector2(0.95f, 0.62f));
            var distanceLabel = CallLabel("DistanceLabel", distancePlate.rectTransform, 12f, TextAlignmentOptions.Center,
                new Vector2(0.04f, 0.57f), new Vector2(0.96f, 0.98f), false);
            distanceLabel.text = "목적지까지";
            mapDistance = CallLabel("Distance", distancePlate.rectTransform, 27f, TextAlignmentOptions.Center,
                new Vector2(0.05f, 0.03f), new Vector2(0.95f, 0.62f));

            var steps = CallPanel("DeliverySteps", info, ScreenColor, 15f,
                Vector2.zero, new Vector2(1f, 0.322f), true);
            mapPickup = BuildMapChecklistRow(steps.rectTransform, "PickupStep", "1", 0.53f);
            mapDropoff = BuildMapChecklistRow(steps.rectTransform, "DeliveryStep", "2", 0.08f);
        }

        private TMP_Text BuildMapChecklistRow(RectTransform parent, string name, string number, float bottom)
        {
            var row = Rect(name, parent);
            SetCallBox(row, new Vector2(0.06f, bottom), new Vector2(0.94f, bottom + 0.39f));
            var badgeSlot = Rect("StepBadge", row);
            SetCallBox(badgeSlot, new Vector2(0f, 0.06f), new Vector2(0.14f, 0.94f));
            BuildCallNumberBadge(badgeSlot).text = number;
            return CallLabel("StepText", row, 16f, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.18f, 0f), Vector2.one);
        }

        private DeliveryMapSurface CreateMapSurface(RectTransform parent, DeliveryMapSurface.Screen role)
        {
            var root = Rect("NavigationMap", parent); Stretch(root, 0f);
            var surface = root.gameObject.AddComponent<DeliveryMapSurface>();
            surface.Initialize(session, mapPicture, mapMinimum, mapSize, font, rounded, situationIcons, role);
            return surface;
        }

        private (DeliveryOrderOffer order, DeliveryStage stage, bool fetching, bool chasing, bool late, string pickup, string destination, bool table)? shownMapDetails;
        private (DeliveryOrderOffer order, int meters)? shownMapDistance;
        private (int mode, int seconds)? shownMapTimer;

        private void RefreshMapScreen()
        {
            if (mapScreen == null || mapAmount < 0.01f && !OnMap)
            {
                shownMapDetails = null; shownMapDistance = null; shownMapTimer = null;
                return;
            }
            if (useDeliveryMapCards) legacyMapWallet.gameObject.SetActive(callsWide);
            mapStatusLeft.text = statusLeft.text; mapStatusRight.text = statusRight.text;
            if (callsWide) return;
            var order = session.ActiveOrder;
            bool fetching = session.Stage == DeliveryStage.Pickup || session.IsRecoveringFood && !session.IsChasingFood;
            bool recovery = session.IsChasingFood || session.Stage == DeliveryStage.FoodDropped;
            var details = (order, session.Stage, fetching, session.IsChasingFood, session.IsOrderLate,
                order != null && session.RouteTable != null ? session.RouteTable.ZoneName(order.PickupZone) : null,
                order != null && session.RouteTable != null ? session.RouteTable.ZoneName(order.DestinationZone) : null, session.RouteTable != null);
            if (shownMapDetails != details)
            {
                shownMapDetails = details;
                mapPhase.text = order == null ? "주변 둘러보기" : recovery ? "음식 회수" : fetching ? "수령 전" : session.IsOrderLate ? "지각 · 전달 가능" : "전달 중";
                mapTitle.text = order == null ? "다음 배달을 준비해요" : recovery ? session.IsChasingFood ? "음식 도둑 추격" : "떨어진 음식 회수"
                    : fetching ? order.RestaurantName + "에서 수령" : order.CustomerName + "님에게 전달";
                mapSubtitle.text = order == null ? "Tab으로 새 콜을 확인하세요" : recovery ? "음식을 되찾아 배달을 이어가요" : fetching ? ZoneLabel(order.PickupZone) : ZoneLabel(order.DestinationZone);
                string pickup = order == null ? "가게에서 음식 받기"
                    : (fetching ? "수령  " : "수령 완료  ") + order.RestaurantName;
                string dropoff = order == null ? "손님에게 전달하기" : "전달  " + order.CustomerName + "님";
                mapPickup.text = useDeliveryMapCards ? pickup : (order != null && !fetching ? "✓  " : "1  ") + pickup;
                mapDropoff.text = useDeliveryMapCards ? dropoff : "2  " + dropoff;
                if (useDeliveryMapCards)
                {
                    mapPickup.color = order != null && fetching ? Ink : Muted;
                    mapDropoff.color = order != null && !fetching && !recovery ? Ink : Muted;
                }
                if (mapAction != null) mapAction.text = order == null ? "드래그로 이동 · 휠로 확대" : session.Stage == DeliveryStage.FoodDropped ? "음식에 닿으면 회수해요" : session.IsChasingFood ? "도둑을 쳐서 음식을 되찾아요" : fetching ? "가게에 도착하면 자동 수령" : "손님을 주먹으로 쳐서 전달";
            }
            int meters = order != null ? Mathf.RoundToInt(session.TargetDistance) : 0;
            if (shownMapDistance != (order, meters))
            {
                shownMapDistance = (order, meters);
                if (order == null) mapDistance.text = "—";
                else if (useDeliveryMapCards) mapDistance.SetText(CartoonUiStyle.DistanceTextFormat, meters);
                else mapDistance.text = meters + "<size=50%>m</size>";
            }
            int mode = order == null ? 0 : !session.HasPickedUp ? 1 : session.IsOrderLate ? 3 : 2;
            int seconds = mode < 2 ? 0 : Mathf.CeilToInt((float)System.Math.Max(0d,
                mode == 3 ? session.OrderOverdueSeconds : session.OrderRemainingSeconds));
            if (shownMapTimer != (mode, seconds))
            {
                shownMapTimer = (mode, seconds);
                mapTimerText.text = mode == 0 ? "—" : mode == 1 ? "수령 후 시작" : mode == 3 ? "+" + Clock(seconds) : Clock(seconds);
                if (mapTimerPlate != null)
                {
                    mapTimerText.color = Ink;
                    mapTimerPlate.color = mode == 3 ? new Color32(255, 215, 207, 255)
                        : mode == 2 && seconds <= 20 ? CartoonUiStyle.Yellow : new Color32(218, 244, 235, 255);
                }
                else mapTimerText.color = session.IsOrderLate ? new Color32(192, 94, 70, 255) : MapCustomer;
            }
            int day = session.Progress != null ? session.Progress.Day : 0;
            if (day != zonesDay)
            {
                zonesDay = day;
                mapZones.text = session.OpenZones != null && session.OpenZones.Count > 0 ? "오늘 열린 구역  " + string.Join(" · ", session.OpenZones) : "";
            }
        }

        // Steps the turn and returns how far it is (0 portrait, 1 on its side); crossfades the two screens.
        private float TurnForMap(float dt)
        {
            mapVelocity += (-raiseStiffness * (mapAmount - (OnMap || callsWide ? 1f : 0f)) - raiseDamping * mapVelocity) * dt;
            mapAmount += mapVelocity * dt;
            float turned = Mathf.Clamp01(mapAmount);
            float portrait = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.45f, turned));
            float landscape = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.7f, turned));
            portraitGroup.alpha = portrait;
            portraitGroup.blocksRaycasts = portrait > 0.5f;
            mapGroup.alpha = landscape;
            mapGroup.blocksRaycasts = mapGroup.interactable = landscape > 0.5f;
            return turned;
        }

        // The turned phone's centre: the middle of the screen, a little up, measured from the bottom right corner.
        private Vector2 MapPosition => new Vector2(-(canvasArea != null ? canvasArea.rect.width : 1920f) / 2f, 540f + mapLift);
    }
}
