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
        [Tooltip("How far above the screen's middle the turned phone sits, so the pocket watch's top stays clear below it.")]
        [SerializeField] private float mapLift = 60f;
        [Tooltip("Tilt while showing the map: z 90 lays it on its side with its top to the left.")]
        [SerializeField] private Vector3 mapTilt = new Vector3(0f, 0f, 90f);
        [SerializeField, Min(0.5f)] private float mapScale = 1.55f;

        // The phone's screen turned a quarter: its long side runs across.
        private const float LandscapeWidth = PhoneHeight - 2f * Bezel, LandscapeHeight = PhoneWidth - 2f * Bezel;
        private const float MapInfoWidth = 360f;
        private static readonly Color MapShop = new Color32(240, 170, 45, 255);
        private static readonly Color MapCustomer = new Color32(40, 197, 177, 255);

        private RectTransform canvasArea, portraitRoot, mapScreen, mapHost;
        private CanvasGroup portraitGroup, mapGroup;
        private TMP_Text mapStatusLeft, mapStatusRight, mapTitle, mapSubtitle, mapTimerText, mapZones;
        private Image mapTimerChip;
        // 0 the usual portrait phone, 1 on its side showing the map (a damped spring like the raise).
        private float mapAmount, mapVelocity;
        private int zonesDay = -1;

        private bool OnMap => mapOnPhone && session.IsMapOpen && !session.IsCallOpen;

        private void BuildMap()
        {
            // Everything built on the screen so far is the portrait screen, kept in its own order.
            portraitRoot = Rect("Portrait", screenRoot);
            Stretch(portraitRoot, 0f);
            var parts = new List<Transform>();
            foreach (Transform child in screenRoot) if (child != portraitRoot) parts.Add(child);
            foreach (var part in parts) part.SetParent(portraitRoot, false);
            portraitGroup = portraitRoot.gameObject.AddComponent<CanvasGroup>();

            mapScreen = Rect("Landscape", screenRoot);
            mapScreen.sizeDelta = new Vector2(LandscapeWidth, LandscapeHeight);
            // Turned against the phone's own turn, so it reads upright once the phone lies on its side.
            mapScreen.localRotation = Quaternion.Euler(0f, 0f, -mapTilt.z);
            mapGroup = mapScreen.gameObject.AddComponent<CanvasGroup>();
            mapGroup.alpha = 0f;
            mapGroup.blocksRaycasts = mapGroup.interactable = false;

            var bar = Rect("StatusBar", mapScreen);
            Band(bar, 0f, 46f);
            mapStatusLeft = Label("Cash", bar, 17f, Ink, true, TextAlignmentOptions.MidlineLeft);
            Place(mapStatusLeft.rectTransform, Vector2.zero, new Vector2(0.5f, 1f), new Vector2(48f, 0f), Vector2.zero);
            mapStatusRight = Label("Debt", bar, 17f, Ink, true, TextAlignmentOptions.MidlineRight);
            Place(mapStatusRight.rectTransform, new Vector2(0.5f, 0f), Vector2.one, Vector2.zero, new Vector2(-48f, 0f));

            // The map card on the left, as wide as the map's own shape allows; the information gets the rest.
            float aspect = mapSize.y > 0f ? mapSize.x / mapSize.y : 1.234f;
            float cardHeight = LandscapeHeight - 46f - 24f;
            float cardWidth = Mathf.Min((cardHeight - 16f) * aspect + 16f, LandscapeWidth - MapInfoWidth - 72f);
            var mapCard = Panel("MapCard", mapScreen, SoftGray, 22f);
            Place(mapCard.rectTransform, Vector2.zero, new Vector2(0f, 1f), new Vector2(28f, 24f), new Vector2(28f + cardWidth, -46f));
            mapHost = Rect("MapHost", mapCard.rectTransform);
            Stretch(mapHost, 8f);

            var info = Rect("Info", mapScreen);
            Place(info, Vector2.zero, Vector2.one, new Vector2(28f + cardWidth + 28f, 28f), new Vector2(-40f, -52f));
            mapTitle = Label("Route", info, 24f, Ink, true, TextAlignmentOptions.TopLeft);
            Place(mapTitle.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -38f), Vector2.zero);
            mapSubtitle = Label("Detail", info, 17f, Muted, false, TextAlignmentOptions.TopLeft);
            Place(mapSubtitle.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -68f), new Vector2(0f, -40f));
            mapTimerChip = Panel("TimerChip", info, SoftGray, 20f);
            Place(mapTimerChip.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -122f), new Vector2(122f, -80f));
            mapTimerText = Label("Timer", mapTimerChip.rectTransform, 17f, Ink, true, TextAlignmentOptions.Center);
            Stretch(mapTimerText.rectTransform, 4f);
            mapZones = Label("Zones", info, 16f, Muted, false, TextAlignmentOptions.TopLeft);
            Place(mapZones.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -166f), new Vector2(0f, -140f));
            var legend = Label("Legend", info, 16f, Ink, false, TextAlignmentOptions.TopLeft);
            legend.text = $"▲ 나    <color=#{ColorUtility.ToHtmlStringRGB(MapShop)}>●</color> 가게    <color=#{ColorUtility.ToHtmlStringRGB(MapCustomer)}>●</color> 손님";
            Place(legend.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -200f), new Vector2(0f, -174f));
            var flowing = Label("TimeRuns", info, 14f, Muted, false, TextAlignmentOptions.BottomLeft);
            flowing.text = "지도를 보는 동안에도 시간이 흘러요";
            Place(flowing.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(0f, 58f), new Vector2(0f, 82f));
            var close = MakeButton("Close", info, SoftGray, 20f, "M  닫기", 18f, Ink);
            Place((RectTransform)close.transform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(132f, 46f));
            close.onClick.AddListener(() => session.ToggleMap());

            PutMapOnPhone(aspect);
        }

        // In play the scene's own map view moves in, with everything it draws (its aspect fitter keeps its shape in
        // the new host). In edit mode nothing in the scene is touched: a plain map picture stands in for previews.
        private void PutMapOnPhone(float aspect)
        {
            if (mapView == null) mapView = FindFirstObjectByType<DeliveryMapView>();
            if (mapOnPhone && Application.isPlaying && mapView != null && mapView.MapArea != null)
            {
                mapView.MapArea.SetParent(mapHost, false);
                return;
            }
            var picture = Rect("MapPreview", mapHost).gameObject.AddComponent<RawImage>();
            picture.texture = mapPicture;
            picture.raycastTarget = false;
            var fitter = picture.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = aspect;
        }

        // Called after RefreshScreen: the strip's own texts, turned onto the landscape screen while it shows.
        private void RefreshMapScreen()
        {
            if (mapScreen == null || mapAmount < 0.01f && !OnMap) return;
            mapStatusLeft.text = statusLeft.text;
            mapStatusRight.text = statusRight.text;
            mapTitle.text = title.text;
            mapSubtitle.text = subtitle.text;
            bool chip = timerChip.gameObject.activeSelf;
            if (mapTimerChip.gameObject.activeSelf != chip) mapTimerChip.gameObject.SetActive(chip);
            if (chip)
            {
                mapTimerText.text = timerText.text;
                mapTimerText.color = timerText.color;
                mapTimerChip.color = timerChip.color;
            }
            int day = session.Progress != null ? session.Progress.Day : 0;
            if (day != zonesDay)
            {
                zonesDay = day;
                mapZones.text = session.OpenZones != null && session.OpenZones.Count > 0 ? "오늘 열린 구역 " + string.Join("·", session.OpenZones) : "";
            }
        }

        // Steps the turn and returns how far it is (0 portrait, 1 on its side); crossfades the two screens.
        private float TurnForMap(float dt)
        {
            mapVelocity += (-raiseStiffness * (mapAmount - (OnMap ? 1f : 0f)) - raiseDamping * mapVelocity) * dt;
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
