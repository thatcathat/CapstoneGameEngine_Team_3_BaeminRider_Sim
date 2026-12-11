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
            public Image plate, inspect, pickupIcon, dropoffIcon;
            public RectTransform distanceBand, badgeSlot, limitCapsule, rewardCapsule, acceptButton;
            public TMP_Text order, food, reward, meta, route, dropoff, total, legs, late;
            public DeliveryOrderOffer shownOffer;
            public (bool found, int pickup, int delivery)? shownDistance;
        }

        private readonly CallCard[] calls = new CallCard[2];
        private RectTransform callsPanel, callMapCard;
        private GameObject hintPanel;
        private TMP_Text callsTitle, wideCallsTitle, callWalletDay, callWalletCash, callWalletDebt;
        // 「★ 39」 at the end of every wallet band (call, order, map): the stars hidden with the status bar (user 12/11).
        private readonly System.Collections.Generic.List<TMP_Text> walletStars = new System.Collections.Generic.List<TMP_Text>();
        private RectTransform callPortraitHeader, callPortraitFooter, callWideHeader;
        private Sprite callMegaphoneSprite, callCoinSprite, callBadgeGlossSprite;
        private bool usePortraitCallCards;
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
            usePortraitCallCards = gameObject.scene.path == DestinationGuide.ExpandedScenePath;
            if (usePortraitCallCards) BuildPortraitCallHeader();
            else BuildOriginalCallHeader();

            callMapCard = Panel("MapCard", callsPanel, SoftGray, 20f).rectTransform;
            var mapRoot = Rect("Map", callMapCard);
            Stretch(mapRoot, 5f);
            callsMapSurface = CreateMapSurface(mapRoot, DeliveryMapSurface.Screen.Calls);
            callsMapSurface.CallMapSizeToggled += () => SetCallsWide(!callsWide);
            for (int i = 0; i < calls.Length; i++) calls[i] = BuildCall(i);
            LayoutCalls();
        }

        private void BuildOriginalCallHeader()
        {
            callsTitle = Label("Title", callsPanel, 22f, Ink, true, TextAlignmentOptions.MidlineLeft);
            Place(callsTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(4f, -34f), new Vector2(-110f, 0f));
            var close = MakeButton("Close", callsPanel, SoftGray, 18f, "닫기", 17f, Ink);
            Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-83f, -33f), Vector2.zero);
            close.onClick.AddListener(() => session.CloseCall());
            var frozen = Label("Frozen", callsPanel, 14f, Muted, false, TextAlignmentOptions.MidlineLeft);
            frozen.text = "콜을 보는 동안 시간이 멈춰요.";
            Place(frozen.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(4f, -54f), new Vector2(0f, -33f));

        }

        private void SetCallsWide(bool wide)
        {
            callsWide = wide;
            callsPanel.SetParent(wide ? mapScreen : portraitRoot, false);
            landscapeMapBody.gameObject.SetActive(!wide);
            LayoutCalls();
            callsMapSurface.SetCallMapExpanded(wide, usePortraitCallCards);
        }

        private void LayoutCalls()
        {
            if (usePortraitCallCards)
            {
                callPortraitHeader.gameObject.SetActive(!callsWide);
                callPortraitFooter.gameObject.SetActive(!callsWide);
                callWideHeader.gameObject.SetActive(callsWide);
                callMapCard.gameObject.SetActive(callsWide);
                foreach (var call in calls) LayoutCallDetails(call, callsWide);
                if (!callsWide)
                {
                    Place(callsPanel, Vector2.zero, Vector2.one, new Vector2(18f, 18f), new Vector2(-18f, -18f));
                    const float firstCardTop = 262f, cardHeight = 275f, gap = 12f;
                    for (int i = 0; i < calls.Length; i++)
                        Band(calls[i].plate.rectTransform, firstCardTop + i * (cardHeight + gap), cardHeight);
                    return;
                }
            }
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

        private static void LayoutCallDetails(CallCard call, bool wide)
        {
            call.route.gameObject.SetActive(!wide);
            call.dropoff.gameObject.SetActive(!wide);
            call.pickupIcon.enabled = !wide;
            call.dropoffIcon.enabled = !wide;
            call.total.alignment = wide ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;
            var total = call.total.rectTransform;
            total.SetParent(wide ? call.plate.rectTransform : call.distanceBand, false);
            call.distanceBand.gameObject.SetActive(!wide);
            if (wide)
            {
                SetCallBox(call.badgeSlot, new Vector2(0.04f, 0.75f), new Vector2(0.145f, 0.94f));
                SetCallBox(call.food.rectTransform, new Vector2(0.16f, 0.75f), new Vector2(0.67f, 0.94f));
                SetCallBox(call.limitCapsule, new Vector2(0.69f, 0.75f), new Vector2(0.96f, 0.94f));
                SetCallBox(call.rewardCapsule, new Vector2(0.04f, 0.37f), new Vector2(0.475f, 0.69f));
                SetCallBox(total, new Vector2(0.49f, 0.37f), new Vector2(0.945f, 0.69f));
                SetCallBox(call.acceptButton, new Vector2(0.17f, 0.06f), new Vector2(0.83f, 0.31f));
            }
            else
            {
                SetCallBox(call.badgeSlot, new Vector2(0.04f, 0.805f), new Vector2(0.145f, 0.945f));
                SetCallBox(call.food.rectTransform, new Vector2(0.16f, 0.80f), new Vector2(0.67f, 0.96f));
                SetCallBox(call.limitCapsule, new Vector2(0.69f, 0.805f), new Vector2(0.96f, 0.945f));
                SetCallBox(call.rewardCapsule, new Vector2(0.04f, 0.47f), new Vector2(0.475f, 0.775f));
                SetCallBox(total, new Vector2(0.04f, 0f), new Vector2(0.34f, 1f));
                SetCallBox(call.acceptButton, new Vector2(0.17f, 0.062f), new Vector2(0.83f, 0.246f));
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
            if (usePortraitCallCards)
            {
                BuildPortraitCallCard(call, slot);
                return call;
            }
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

        private (TMP_Text Day, TMP_Text Cash, TMP_Text Debt) BuildPhoneWallet(RectTransform parent, float height = 51f, float textSize = 18f)
        {
            // Day, money, debt and stars matter most, so they stand out light on ink in the headline face (user 12/11).
            var wallet = Panel("Wallet", parent, Ink, 12f, applyStyle: false);
            textSize *= 1.16f;
            Band(wallet.rectTransform, 0f, height);
            var day = CallLabel("ShiftDay", wallet.rectTransform, textSize, TextAlignmentOptions.Center,
                new Vector2(0.018f, 0f), new Vector2(0.165f, 1f));
            var cash = CallLabel("WalletCash", wallet.rectTransform, textSize, TextAlignmentOptions.Center,
                new Vector2(0.175f, 0f), new Vector2(0.505f, 1f));
            var debt = CallLabel("WalletDebt", wallet.rectTransform, textSize, TextAlignmentOptions.Center,
                new Vector2(0.513f, 0f), new Vector2(0.82f, 1f));
            var stars = CallLabel("WalletStars", wallet.rectTransform, textSize, TextAlignmentOptions.Center,
                new Vector2(0.828f, 0f), new Vector2(0.98f, 1f));
            walletStars.Add(stars);
            foreach (var cell in new[] { day, cash, debt, stars }) CartoonUiStyle.Display(cell);
            day.color = cash.color = CartoonUiStyle.Paper;
            debt.color = new Color32(255, 171, 152, 255);
            stars.color = CartoonUiStyle.Yellow;
            var dividerColor = new Color32(90, 108, 101, 255);
            CallPanel("Divider", wallet.rectTransform, dividerColor, 1f, new Vector2(0.168f, 0.25f), new Vector2(0.174f, 0.75f));
            CallPanel("Divider", wallet.rectTransform, dividerColor, 1f, new Vector2(0.506f, 0.25f), new Vector2(0.512f, 0.75f));
            CallPanel("Divider", wallet.rectTransform, dividerColor, 1f, new Vector2(0.821f, 0.25f), new Vector2(0.827f, 0.75f));
            return (day, cash, debt);
        }

        private void BuildPortraitCallHeader()
        {
            callPortraitHeader = Rect("CallHeader", callsPanel);
            Band(callPortraitHeader, 0f, 250f);

            (callWalletDay, callWalletCash, callWalletDebt) = BuildPhoneWallet(callPortraitHeader);

            var alert = Panel("Arrival", callPortraitHeader, new Color32(255, 237, 187, 255), 18f, applyStyle: false);
            Band(alert.rectTransform, 63f, 120f);
            CartoonUiStyle.Frame(alert, false, 2f);
            callMegaphoneSprite = MakeNoticeIcon("CallMegaphone", MegaphonePixel);
            callCoinSprite = MakeNoticeIcon("CallRewardCoin", CoinPixel);
            callBadgeGlossSprite = DestinationGuide.MakeGlossGlyph();
            var megaphone = NoteDecoration("Megaphone", alert.rectTransform, callMegaphoneSprite);
            megaphone.preserveAspect = true;
            SetCallBox(megaphone.rectTransform, new Vector2(0.037f, 0.18f), new Vector2(0.23f, 0.82f));
            callsTitle = CallLabel("Title", alert.rectTransform, 33f, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.27f, 0.43f), new Vector2(0.965f, 0.90f));
            var frozen = CallLabel("Frozen", alert.rectTransform, 18f, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.27f, 0.12f), new Vector2(0.97f, 0.43f), false);
            frozen.text = "수락할 배달을 선택하세요!";

            var toolbar = Rect("CallToolbar", callPortraitHeader);
            Band(toolbar, 198f, 50f);
            var brand = CallPanel("Brand", toolbar, ScreenColor, 14f, new Vector2(0f, 0f), new Vector2(0.54f, 1f), true);
            var brandName = CallLabel("AppName", brand.rectTransform, 20f, TextAlignmentOptions.Center,
                new Vector2(0.035f, 0f), new Vector2(0.62f, 1f));
            brandName.text = AppName;
            var duty = CallPanel("Duty", brand.rectTransform, Mint, 12f, new Vector2(0.63f, 0.19f), new Vector2(0.95f, 0.81f));
            var dutyLabel = CallLabel("DutyLabel", duty.rectTransform, 13f, TextAlignmentOptions.Center, Vector2.zero, Vector2.one);
            dutyLabel.text = "운행 중";

            var map = MakeButton("FullMap", toolbar, ScreenColor, 14f, "전체 지도 보기", 18f, Ink);
            SetCallBox((RectTransform)map.transform, new Vector2(0.58f, 0f), Vector2.one);
            map.onClick.AddListener(() => SetCallsWide(true));

            callPortraitFooter = Rect("CallFooter", callsPanel);
            Place(callPortraitFooter, Vector2.zero, Vector2.right, Vector2.zero, new Vector2(0f, 70f));
            var close = MakeButton("Close", callPortraitFooter, ScreenColor, 16f, string.Empty, 18f, Ink);
            Place((RectTransform)close.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-45f, 8f), new Vector2(45f, 61f));
            AddCallCloseIcon(close.transform);
            close.onClick.AddListener(() => session.CloseCall());

            callWideHeader = Rect("WideCallHeader", callsPanel);
            Band(callWideHeader, 0f, 52f);
            wideCallsTitle = CallLabel("Title", callWideHeader, 24f, TextAlignmentOptions.MidlineLeft,
                new Vector2(0f, 0f), new Vector2(0.77f, 1f));
            var wideClose = MakeButton("CloseWide", callWideHeader, ScreenColor, 10f, string.Empty, 17f, Ink);
            SetCallBox((RectTransform)wideClose.transform, new Vector2(0.88f, 0.08f), new Vector2(1f, 0.88f));
            AddCallCloseIcon(wideClose.transform);
            wideClose.onClick.AddListener(() => session.CloseCall());
        }

        private void BuildPortraitCallCard(CallCard call, int slot)
        {
            var rect = call.plate.rectTransform;
            call.badgeSlot = Rect("CallNumberSlot", rect);
            call.order = BuildCallNumberBadge(call.badgeSlot);
            call.dropoff = CallLabel("Dropoff", rect, 18f, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.56f, 0.46f), new Vector2(0.955f, 0.615f));
            call.route = CallLabel("Pickup", rect, 18f, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.56f, 0.615f), new Vector2(0.955f, 0.77f));
            call.food = CallLabel("Food", rect, 20f, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.16f, 0.80f), new Vector2(0.67f, 0.96f));
            CartoonUiStyle.Display(call.food);
            call.food.textWrappingMode = TextWrappingModes.Normal;
            var deadline = CallPanel("LimitCapsule", rect, new Color32(251, 220, 198, 255), 13f,
                new Vector2(0.69f, 0.805f), new Vector2(0.96f, 0.945f));
            call.limitCapsule = deadline.rectTransform;
            var timer = HudGlyph("Timer", deadline.rectTransform, HudIcon.Timer, Ink);
            SetCallBox(timer.rectTransform, new Vector2(0.075f, 0.24f), new Vector2(0.26f, 0.76f));
            call.meta = CallLabel("Meta", deadline.rectTransform, 15f, TextAlignmentOptions.Center,
                new Vector2(0.29f, 0f), new Vector2(0.95f, 1f));
            var rewardPlate = CallPanel("RewardCapsule", rect, new Color32(251, 231, 179, 255), 14f,
                new Vector2(0.04f, 0.47f), new Vector2(0.475f, 0.775f));
            call.rewardCapsule = rewardPlate.rectTransform;
            var coin = NoteDecoration("Coin", rewardPlate.rectTransform, callCoinSprite);
            coin.preserveAspect = true;
            SetCallBox(coin.rectTransform, new Vector2(0.04f, 0.24f), new Vector2(0.24f, 0.76f));
            call.reward = CallLabel("Reward", rewardPlate.rectTransform, 36f, TextAlignmentOptions.Center,
                new Vector2(0.26f, 0f), new Vector2(0.955f, 1f));
            call.pickupIcon = HudGlyph("PickupIcon", rect, HudIcon.Store, new Color32(21, 111, 89, 255));
            SetCallBox(call.pickupIcon.rectTransform, new Vector2(0.494f, 0.637f), new Vector2(0.548f, 0.747f));
            call.dropoffIcon = HudGlyph("DeliveryIcon", rect, HudIcon.Flag, new Color32(167, 74, 54, 255));
            SetCallBox(call.dropoffIcon.rectTransform, new Vector2(0.494f, 0.48f), new Vector2(0.548f, 0.59f));

            var distance = CallPanel("DistanceBand", rect, new Color32(239, 233, 216, 255), 11f,
                new Vector2(0.04f, 0.317f), new Vector2(0.96f, 0.445f));
            call.distanceBand = distance.rectTransform;
            call.total = CallLabel("Total", distance.rectTransform, 18f, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.04f, 0f), new Vector2(0.34f, 1f));
            if (CartoonUiStyle.DisplayFont != null) call.total.font = CartoonUiStyle.DisplayFont;
            call.total.fontStyle = FontStyles.Bold;
            call.legs = CallLabel("Legs", distance.rectTransform, 15f, TextAlignmentOptions.MidlineRight,
                new Vector2(0.36f, 0f), new Vector2(0.96f, 1f), false);
            var accept = MakeButton("Accept", rect, Mint, 12f, "수락하기", 20f, Ink);
            call.acceptButton = (RectTransform)accept.transform;
            var buttonText = accept.GetComponentInChildren<TMP_Text>();
            buttonText.enableAutoSizing = true;
            buttonText.fontSizeMin = 11f;
            buttonText.fontSizeMax = 20f;
            accept.onClick.AddListener(() =>
            {
                var list = session.Candidates;
                if (slot < list.Count) session.TryAcceptOrder(list[slot]);
            });
        }

        private TMP_Text BuildCallNumberBadge(RectTransform slot)
        {
            var badge = CallPanel("CallNumber", slot, Mint, 9f, Vector2.zero, Vector2.one);
            var square = badge.gameObject.AddComponent<AspectRatioFitter>();
            square.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            square.aspectRatio = 1f;
            var shine = NoteDecoration("BadgeGloss", badge.rectTransform, callBadgeGlossSprite);
            shine.preserveAspect = true;
            shine.color = new Color(1f, 1f, 1f, 0.82f);
            SetCallBox(shine.rectTransform, new Vector2(0.035f, 0.32f), new Vector2(0.36f, 0.94f));
            var number = CallLabel("Number", badge.rectTransform, 19f, TextAlignmentOptions.Center,
                new Vector2(0.08f, 0f), new Vector2(0.92f, 1f));
            number.fontStyle = FontStyles.Bold;
            return number;
        }

        private void AddCallCloseIcon(Transform parent)
        {
            var glyph = Rect("CloseIcon", parent);
            glyph.anchorMin = glyph.anchorMax = Vector2.one * 0.5f;
            glyph.sizeDelta = new Vector2(24f, 24f);
            var first = CallPanel("Stroke", glyph, Ink, 2f, new Vector2(0.08f, 0.425f), new Vector2(0.92f, 0.575f));
            var second = CallPanel("Stroke", glyph, Ink, 2f, new Vector2(0.08f, 0.425f), new Vector2(0.92f, 0.575f));
            first.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            second.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -45f);
        }

        private static Color CoinPixel(Vector2 point)
        {
            float radius = point.magnitude;
            float ring = Mathf.Clamp01(21f - radius);
            float face = Mathf.Clamp01(17.5f - radius);
            float rim = Mathf.Clamp01(14f - radius);
            var gold = Color.Lerp(new Color32(224, 159, 55, 255), CartoonUiStyle.Yellow, rim);
            var color = Color.Lerp(Ink, gold, face);
            float shine = (1f - Mathf.Clamp01(Vector2.Distance(point, new Vector2(-5f, 7f)) / 5f)) * 0.7f;
            color = Color.Lerp(color, CartoonUiStyle.Paper, shine);
            color.a = ring;
            return color;
        }

        private Image CallPanel(string name, Transform parent, Color fill, float radius, Vector2 min, Vector2 max, bool frame = false)
        {
            var panel = Panel(name, parent, fill, radius, applyStyle: false);
            SetCallBox(panel.rectTransform, min, max);
            if (frame) CartoonUiStyle.Frame(panel, false, 2f);
            return panel;
        }

        private TMP_Text CallLabel(string name, Transform parent, float size, TextAlignmentOptions alignment,
            Vector2 min, Vector2 max, bool bold = true)
        {
            var label = Label(name, parent, size, bold ? Ink : Muted, bold, alignment);
            SetCallBox(label.rectTransform, min, max);
            label.enableAutoSizing = true;
            label.fontSizeMin = 9f;
            label.fontSizeMax = size;
            return label;
        }

        private static void SetCallBox(RectTransform rect, Vector2 min, Vector2 max)
            => Place(rect, min, max, Vector2.zero, Vector2.zero);

        private static Color MegaphonePixel(Vector2 point)
        {
            float top = 4f + (point.x + 19f) * 0.42f;
            float horn = Mathf.Min(Mathf.Min(point.x + 19f, 9f - point.x), top - Mathf.Abs(point.y));
            float handle = Mathf.Min(Mathf.Min(point.x + 14f, -5f - point.x), Mathf.Min(-point.y - 3f, point.y + 17f));
            float rays = 1.7f - Mathf.Min(SegmentDistance(point, new Vector2(14f, 7f), new Vector2(20f, 13f)),
                Mathf.Min(SegmentDistance(point, new Vector2(16f, 0f), new Vector2(23f, 0f)),
                    SegmentDistance(point, new Vector2(14f, -7f), new Vector2(20f, -13f))));
            var color = Color.Lerp(Ink, Orange, Mathf.Clamp01(horn - 1.2f));
            color.a = Mathf.Clamp01(0.5f + Mathf.Max(horn, Mathf.Max(handle, rays)));
            return color;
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
            CartoonButtonFeedback.Configure(button, CartoonButtonFeedback.Style.Paper);
            return button;
        }

        private void RefreshCalls()
        {
            bool open = session.IsCallOpen;
            bool wasOpen = callsPanel.gameObject.activeSelf;
            if (wasOpen != open) callsPanel.gameObject.SetActive(open);
            bool showPhoneChrome = !open && !session.IsOrderViewOpen;
            if (usePortraitCallCards && title.transform.parent.gameObject.activeSelf != showPhoneChrome)
            {
                statusLeft.transform.parent.gameObject.SetActive(showPhoneChrome);
                title.transform.parent.gameObject.SetActive(showPhoneChrome);
                headerRight.transform.parent.gameObject.SetActive(showPhoneChrome);
            }
            if (!open && callsWide) SetCallsWide(false);
            bool hint = !open && !session.IsOrderViewOpen;
            if (hintPanel.activeSelf != hint) hintPanel.SetActive(hint);
            if (!open) return;
            var list = session.Candidates;
            if (!wasOpen || shownCallCount != list.Count)
            {
                shownCallCount = list.Count;
                callsTitle.text = usePortraitCallCards ? $"새 콜 {list.Count}건 도착!" : $"새 콜 {list.Count}건";
                if (wideCallsTitle != null) wideCallsTitle.text = callsTitle.text;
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
                    call.order.text = call.food != null ? offer.Number.ToString() : $"#{offer.Number:000} · {offer.FoodName}";
                    if (call.food != null) call.food.text = offer.FoodName;
                    call.meta.text = $"제한 {offer.TimeLimitSeconds:0}초";
                    call.reward.text = $"{offer.OnTimeReward:N0}원";
                    call.route.text = call.dropoff != null
                        ? $"{offer.RestaurantName} (수령)" : $"{offer.RestaurantName} → {offer.CustomerName}님";
                    if (call.dropoff != null) call.dropoff.text = $"{offer.CustomerName}님 (전달)";
                    if (call.late != null) call.late.text = $"지각 {offer.LateReward:N0}원";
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
                if (call.inspect != null) call.inspect.color = selected ? SoftGray : ScreenColor;
            }
        }

        private string ZoneLabel(string zone)
            => string.IsNullOrEmpty(zone) ? "" : session.RouteTable != null ? $"{zone} {session.RouteTable.ZoneName(zone)}" : zone;

    }
}
