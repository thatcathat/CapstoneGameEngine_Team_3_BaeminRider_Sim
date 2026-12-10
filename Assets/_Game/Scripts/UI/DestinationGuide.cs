using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // Presentation only: pickup still happens automatically and delivery still requires a real punch hit.
    public sealed class DestinationGuide : MonoBehaviour
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private Camera view;
        // Preserve the old scene links so existing scenes and installers remain compatible.
        [SerializeField, HideInInspector] private RectTransform indicator;
        [SerializeField, HideInInspector] private RectTransform arrow;
        [SerializeField, HideInInspector] private TMP_Text distanceLabel;
        [SerializeField] private Transform beacon;
        [SerializeField] private LineRenderer ring;
        [SerializeField, HideInInspector] private TMP_Text beaconLabel;
        [SerializeField, HideInInspector] private TMP_Text legacyRecipientLabel;
        [Header("Cartoon target card")]
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private Sprite rounded;
        [SerializeField] private Sprite storeIcon, foodIcon, recoveryIcon, checkIcon;
        [Tooltip("Beyond this distance, show only the small icon, target type and distance.")]
        [SerializeField, Min(1f)] private float compactDistance = 9f;
        [SerializeField, Min(0f)] private float ringDistance = 9f;
        [SerializeField, Min(0.1f)] private float deliveryPromptDistance = 2.2f;
        [SerializeField, Min(0.1f)] private float recoveryPromptDistance = 1.6f;
        [SerializeField, Min(0f)] private float pickupCardHeight = 1.6f;
        [SerializeField, Min(0f)] private float edgePadding = 24f;
        [SerializeField, Min(0f)] private float topClearance = 108f;
        [SerializeField, Min(0f)] private float feedbackSeconds = 1.1f;

        internal const string ExpandedScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private enum CardRange { Compact, Named, Action, Feedback }
        private RectTransform canvasRect, marker, tail, iconRect;
        private Canvas canvas;
        private CanvasGroup visibility;
        private Image card, badge, icon, footer;
        private TMP_Text title, detail, metres, action, keys;
        private RectTransform keyBadge;
        private Sprite personGlyph, tailGlyph, joinedTailSprite, glossSprite;
        private Image joinedTail, paperGloss, badgeGloss, badgeShade, distanceCapsule, keyGloss;
        private Outline paperOutline;
        private Shadow paperShadow;
        private Material keyMaterial, boldKeyMaterial;
        private Transform previousTarget;
        private Collider targetCollider;
        private DeliveryStage previousStage, contentStage;
        private int previousCompleted, contentOrder = -1, previousMetres = -1;
        private bool contentChasing;
        private CardRange layout = (CardRange)(-1);
        private Vector3 lastAnchor, feedbackAnchor;
        private float feedbackUntil;
        private string feedbackTitle, feedbackDetail;
        private Color feedbackColor;
        private bool hasAnchor;
        private readonly RaycastHit[] groundHits = new RaycastHit[8];
        private static readonly Color RecoveryColor = new Color32(202, 171, 241, 255);

        private void Awake()
        {
            if (view == null) view = Camera.main;
            if (font == null) font = distanceLabel != null ? distanceLabel.font : beaconLabel != null ? beaconLabel.font : null;
            HideLegacy();
            Build();
        }

        private void OnEnable()
        {
            if (session == null) return;
            previousStage = session.Stage;
            previousCompleted = session.CompletedCount;
            session.Changed += OnSessionChanged;
        }

        private void OnDisable()
        {
            if (session != null) session.Changed -= OnSessionChanged;
            if (visibility != null) visibility.alpha = 0f;
            if (beacon != null) beacon.gameObject.SetActive(false);
        }

        private void HideLegacy()
        {
            if (indicator != null) indicator.gameObject.SetActive(false);
            if (beaconLabel != null) beaconLabel.gameObject.SetActive(false);
            if (legacyRecipientLabel != null) legacyRecipientLabel.gameObject.SetActive(false);
        }

        private void OnSessionChanged()
        {
            if (hasAnchor && session.CompletedCount > previousCompleted)
                Feedback("배달 완료!", "잘 받았어요, 고마워요!", CartoonUiStyle.Mint);
            else if (hasAnchor && session.Stage == DeliveryStage.Carrying && previousStage != DeliveryStage.Carrying)
                Feedback(previousStage == DeliveryStage.Pickup ? "수령 완료!" : "음식 회수!", "이제 손님에게 출발해요", CartoonUiStyle.Yellow);
            else if (session.Stage == DeliveryStage.Pickup || session.IsSettled)
            {
                feedbackUntil = 0f;
                hasAnchor = false;
                previousTarget = null;
            }
            previousStage = session.Stage;
            previousCompleted = session.CompletedCount;
            contentOrder = -1;
        }

        private void Feedback(string heading, string subtitle, Color color)
        {
            feedbackTitle = heading;
            feedbackDetail = subtitle;
            feedbackColor = color;
            feedbackAnchor = lastAnchor;
            feedbackUntil = Time.time + feedbackSeconds;
            layout = (CardRange)(-1);
        }

        private void LateUpdate()
        {
            if (visibility == null) return;
            HideLegacy();
            visibility.alpha = 0f;
            bool allowed = session != null && view != null && session.HasPhone && !session.IsPaused
                && !session.IsMapOpen && !session.IsSettled;
            bool feedback = feedbackUntil > Time.time;
            var target = session != null ? session.Target : null;
            bool visible = allowed && (feedback || target != null);
            if (beacon != null) beacon.gameObject.SetActive(allowed && !feedback && target != null && session.TargetDistance <= ringDistance);
            if (!visible) return;

            if (feedback)
            {
                if (layout != CardRange.Feedback)
                {
                    Arrange(CardRange.Feedback);
                    badge.color = feedbackColor;
                    icon.sprite = checkIcon;
                    title.text = feedbackTitle;
                    detail.text = feedbackDetail;
                }
                Project(feedbackAnchor);
                return;
            }

            bool pickup = session.Stage == DeliveryStage.Pickup || session.IsRecoveringFood && !session.IsChasingFood;
            bool dropped = session.Stage == DeliveryStage.FoodDropped;
            float distance = session.TargetDistance;
            float actionDistance = pickup ? session.PickupRange : dropped ? recoveryPromptDistance : deliveryPromptDistance;
            var range = distance > compactDistance ? CardRange.Compact : distance <= actionDistance && session.CanMove ? CardRange.Action : CardRange.Named;
            bool changed = target != previousTarget;
            if (changed)
            {
                previousTarget = target;
                targetCollider = target.GetComponent<Collider>();
                hasAnchor = false;
            }
            var ground = GroundBelow(target.position);
            if (beacon != null && beacon.gameObject.activeSelf)
            {
                var raised = ground + Vector3.up * 0.055f;
                beacon.SetPositionAndRotation(CurvedWorld.Bend(raised), CurvedWorld.Tilt(raised));
                if (ring != null)
                {
                    var color = Accent(pickup, dropped);
                    color.a = range == CardRange.Action ? 0.95f : 0.6f;
                    ring.startColor = ring.endColor = color;
                }
            }
            var anchor = target.position;
            if (pickup) anchor = ground + Vector3.up * pickupCardHeight;
            else if (dropped) anchor.y = ground.y + 0.65f;
            else anchor.y = targetCollider != null && targetCollider.enabled ? targetCollider.bounds.max.y + 0.16f : anchor.y + 1.2f;
            lastAnchor = anchor;
            hasAnchor = true;
            int order = session.ActiveOrder.Number;
            if (layout != range || contentOrder != order || contentStage != session.Stage || contentChasing != session.IsChasingFood || changed)
            {
                Arrange(range);
                Content(pickup, dropped, range);
                contentOrder = order;
                contentStage = session.Stage;
                contentChasing = session.IsChasingFood;
                previousMetres = -1;
            }
            int distanceMetres = Mathf.CeilToInt(distance);
            if (distanceMetres != previousMetres)
            {
                metres.SetText(metres.richText ? CartoonUiStyle.DistanceTextFormat : "{0}m", distanceMetres);
                previousMetres = distanceMetres;
            }
            Project(anchor);
        }

        private Color Accent(bool pickup, bool dropped)
            => session.IsChasingFood ? RecoveryColor : dropped ? CartoonUiStyle.Coral : pickup ? CartoonUiStyle.Yellow : CartoonUiStyle.Mint;

        private void Content(bool pickup, bool dropped, CardRange range)
        {
            badge.color = footer.color = Accent(pickup, dropped);
            icon.sprite = session.IsChasingFood ? recoveryIcon : dropped ? foodIcon : pickup ? storeIcon : personGlyph;
            bool compact = range == CardRange.Compact;
            title.text = dropped ? "떨어진 음식" : session.IsChasingFood ? "음식 되찾기" : pickup
                ? compact ? "수령지" : session.ActiveOrder.RestaurantName
                : compact ? "전달할 손님" : session.ActiveOrder.CustomerName;
            detail.text = dropped ? "분실한 음식 회수" : session.IsChasingFood ? "음식을 가져간 대상" : session.IsRecoveringFood ? "음식 다시 받기" : pickup ? "음식 수령" : "전달할 손님";
            bool automatic = pickup || dropped;
            keyBadge.gameObject.SetActive(range == CardRange.Action && !automatic);
            action.text = dropped ? "닿으면 자동으로 회수해요" : pickup ? "가까이 가면 자동 수령" : session.IsChasingFood ? "음식 되찾기" : "건네주기";
            At(action.rectTransform, automatic ? 12f : 153f, 5f, automatic ? 306f : 155f, 38f);
        }

        private void Arrange(CardRange range)
        {
            layout = range;
            bool compact = range == CardRange.Compact, near = range == CardRange.Action, done = range == CardRange.Feedback;
            marker.sizeDelta = new Vector2(compact ? 238f : 330f, compact ? 58f : near ? 132f : 84f);
            badge.pixelsPerUnitMultiplier = 48f / (compact ? 17f : 13f);
            At(iconRect, compact ? 9f : 16f, compact ? 10f : 17f, compact ? 38f : 50f, compact ? 38f : 50f);
            At(title.rectTransform, compact ? 57f : 80f, compact ? 8f : 8f, compact ? 116f : 235f, compact ? 41f : 42f);
            title.fontSize = title.fontSizeMax = compact ? 19f : 26f;
            title.fontSizeMin = distanceCapsule != null ? (compact ? 13f : 14f) : (compact ? 15f : 19f);
            At(detail.rectTransform, 80f, 45f, 230f, 30f);
            detail.gameObject.SetActive(!compact);
            At(metres.rectTransform, compact ? 171f : 247f, compact ? 10f : 45f, compact ? 58f : 67f, compact ? 38f : 30f);
            metres.fontSize = compact ? 18f : 17f;
            metres.gameObject.SetActive(!done);
            // Keep the role and the distance in separate boxes; long customer names use an ellipsis.
            if (!compact && !done) detail.rectTransform.sizeDelta = new Vector2(164f, 30f);
            ApplyCartoonFinish(range, compact);
            footer.gameObject.SetActive(near);
            if (near) At(footer.rectTransform, 2f, 83f, 326f, 47f);
        }

        private void Project(Vector3 world)
        {
            var screen = view.WorldToScreenPoint(CurvedWorld.Bend(world));
            if (screen.z <= view.nearClipPlane || screen.z >= view.farClipPlane) return;
            var safe = Screen.safeArea;
            var pixelRect = view.pixelRect;
            safe = UnityEngine.Rect.MinMaxRect(Mathf.Max(safe.xMin, pixelRect.xMin), Mathf.Max(safe.yMin, pixelRect.yMin),
                Mathf.Min(safe.xMax, pixelRect.xMax), Mathf.Min(safe.yMax, pixelRect.yMax));
            if (safe.width < 1f || safe.height < 1f) return;
            float k = canvas.scaleFactor;
            float scale = Mathf.Min(1f, Mathf.Max(0.1f, (safe.width / k - edgePadding * 2f) / marker.sizeDelta.x));
            marker.localScale = Vector3.one * scale;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, safe.min, null, out var low);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, safe.max, null, out var high);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out var projected);
            var size = marker.sizeDelta * scale;
            float minX = low.x + size.x * 0.5f + edgePadding, maxX = high.x - size.x * 0.5f - edgePadding;
            float minY = low.y + edgePadding + 18f, maxY = Mathf.Max(minY, high.y - size.y - topClearance);
            marker.anchoredPosition = new Vector2(Mathf.Clamp(projected.x, minX, Mathf.Max(minX, maxX)), Mathf.Clamp(projected.y + 12f, minY, maxY));
            float tip = (projected.x - marker.anchoredPosition.x) / scale;
            tail.anchoredPosition = new Vector2(Mathf.Clamp(tip, -marker.sizeDelta.x * 0.5f + 24f, marker.sizeDelta.x * 0.5f - 24f), 1f);
            if (joinedTail != null) joinedTail.rectTransform.anchoredPosition = tail.anchoredPosition + Vector2.up * 3f;
            visibility.alpha = 1f;
        }

        private void Build()
        {
            canvasRect = Rect("DeliveryTargetCanvas", transform);
            // A root canvas keeps this marker's scale and draw order independent of the legacy UI canvas.
            canvasRect.SetParent(null, false);
            canvas = canvasRect.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 4;
            var scaler = canvasRect.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            visibility = canvasRect.gameObject.AddComponent<CanvasGroup>();
            visibility.alpha = 0f;
            visibility.interactable = visibility.blocksRaycasts = false;
            marker = Rect("TargetCard", canvasRect);
            marker.pivot = new Vector2(0.5f, 0f);
            tailGlyph = MakeGlyph(false);
            personGlyph = MakeGlyph(true);
            tail = Rect("Tail", marker);
            tail.anchorMin = tail.anchorMax = new Vector2(0.5f, 0f);
            tail.pivot = new Vector2(0.5f, 1f);
            tail.sizeDelta = new Vector2(24f, 17f);
            var pointer = tail.gameObject.AddComponent<Image>();
            pointer.sprite = tailGlyph; pointer.color = CartoonUiStyle.Paper; pointer.raycastTarget = false;
            CartoonUiStyle.Frame(pointer, false, 2f);
            card = Panel("Paper", marker, CartoonUiStyle.Paper, 14f);
            card.rectTransform.anchorMin = Vector2.zero; card.rectTransform.anchorMax = Vector2.one;
            card.rectTransform.offsetMin = card.rectTransform.offsetMax = Vector2.zero;
            CartoonUiStyle.Frame(card);
            bool useCartoonFinish = gameObject.scene.path == ExpandedScenePath;
            if (useCartoonFinish)
            {
                joinedTailSprite = MakeJoinedTailGlyph();
                glossSprite = MakeGlossGlyph();
                paperOutline = card.GetComponent<Outline>();
                foreach (var effect in card.GetComponents<Shadow>())
                    if (effect.GetType() == typeof(Shadow)) paperShadow = effect;
                joinedTail = Decoration("JoinedTail", marker, joinedTailSprite);
                var rect = joinedTail.rectTransform;
                rect.anchorMin = rect.anchorMax = tail.anchorMin;
                rect.pivot = tail.pivot;
                rect.sizeDelta = new Vector2(34f, 24f);
                paperGloss = Gloss("PaperGloss", card.transform, 10f, 4f, 24f, 0.72f);
            }
            badge = Panel("IconBadge", marker, CartoonUiStyle.Mint, 13f);
            iconRect = badge.rectTransform;
            CartoonUiStyle.Frame(badge, false, 2f);
            if (useCartoonFinish)
            {
                badgeGloss = Gloss("BadgeGloss", iconRect, 4f, 3f, 19f, 0.85f);
                badgeShade = BottomShade(iconRect, 9f, 4f, 5f, 0.12f);
            }
            var iconAt = Rect("Icon", iconRect);
            iconAt.anchorMin = Vector2.zero; iconAt.anchorMax = Vector2.one;
            iconAt.offsetMin = new Vector2(10f, 10f); iconAt.offsetMax = new Vector2(-10f, -10f);
            icon = iconAt.gameObject.AddComponent<Image>();
            icon.color = CartoonUiStyle.Ink; icon.preserveAspect = true; icon.raycastTarget = false;
            title = Label("Target", marker, 26f, CartoonUiStyle.Ink, true);
            title.enableAutoSizing = true;
            detail = Label("Role", marker, 17f, CartoonUiStyle.Muted, false);
            if (useCartoonFinish) CartoonUiStyle.UseBubbleFont(detail, 10f);
            if (useCartoonFinish)
            {
                distanceCapsule = Panel("DistanceCapsule", marker, new Color32(248, 230, 188, 255), 15f);
                Gloss("DistanceGloss", distanceCapsule.transform, 3f, 2f, 15f, 0.8f);
                BottomShade(distanceCapsule.transform, 8f, 3f, 4f, 0.1f);
            }
            metres = Label("Distance", marker, 17f, CartoonUiStyle.Ink, false);
            if (useCartoonFinish) CartoonUiStyle.UseBubbleFont(metres, 10f);
            metres.alignment = TextAlignmentOptions.MidlineRight;
            footer = Panel("Action", marker, CartoonUiStyle.Mint, 12f);
            var rule = Panel("Divider", footer.transform, CartoonUiStyle.Ink, 1f);
            At(rule.rectTransform, 0f, 0f, 326f, 2f);
            var keyPanel = Panel("InputKey", footer.transform, CartoonUiStyle.Paper, 5f);
            keyBadge = keyPanel.rectTransform;
            At(keyBadge, 31f, 10f, 111f, 28f);
            CartoonUiStyle.Frame(keyPanel, false, 1.2f);
            if (useCartoonFinish) keyGloss = Gloss("KeyGloss", keyBadge, 3f, 2f, 16f, 0.8f);
            keys = Label("Keys", keyBadge, 16f, CartoonUiStyle.Ink, false);
            if (useCartoonFinish)
            {
                CartoonUiStyle.UseBubbleFont(keys, 11f);
                keyMaterial = keys.fontSharedMaterial;
                if (keyMaterial != null && keyMaterial.HasProperty("_FaceDilate"))
                {
                    boldKeyMaterial = new Material(keyMaterial) { hideFlags = HideFlags.DontSave };
                    boldKeyMaterial.SetFloat("_FaceDilate", 0.14f);
                }
            }
            keys.text = "좌클릭 / F";
            keys.alignment = TextAlignmentOptions.Midline;
            At(keys.rectTransform, 3f, 0f, 105f, 28f);
            action = Label("ActionLabel", footer.transform, 21f, CartoonUiStyle.Ink, true);
            action.alignment = TextAlignmentOptions.Midline;
            if (useCartoonFinish) CartoonUiStyle.UseBubbleFont(action, 12f);
            Arrange(CardRange.Named);
        }

        private void ApplyCartoonFinish(CardRange range, bool compact)
        {
            if (distanceCapsule == null) return;
            bool show = range != CardRange.Feedback && session != null
                && session.Stage is DeliveryStage.Pickup or DeliveryStage.Carrying or DeliveryStage.FoodDropped or DeliveryStage.FoodLost;
            tail.gameObject.SetActive(!show);
            joinedTail.enabled = paperGloss.enabled = badgeGloss.enabled = badgeShade.enabled = show;
            distanceCapsule.gameObject.SetActive(show);
            paperOutline.effectDistance = Vector2.one * (show ? 3.5f : 2.5f);
            if (paperShadow != null) paperShadow.enabled = !show;
            metres.alignment = show ? TextAlignmentOptions.Midline : TextAlignmentOptions.MidlineRight;
            metres.fontStyle = show ? FontStyles.Bold : FontStyles.Normal;
            metres.color = show ? new Color32(22, 18, 14, 255) : CartoonUiStyle.Ink;
            metres.richText = show;
            bool handoff = show && range == CardRange.Action && session.Stage == DeliveryStage.Carrying;
            keyGloss.enabled = handoff;
            keys.fontStyle = handoff ? FontStyles.Bold : FontStyles.Normal;
            keys.color = handoff ? new Color32(22, 18, 14, 255) : CartoonUiStyle.Ink;
            if (boldKeyMaterial != null)
                keys.fontSharedMaterial = handoff ? boldKeyMaterial : keyMaterial;

            metres.enableAutoSizing = show;
            metres.overflowMode = show ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            if (!show) return;

            float x = compact ? 165f : 247f, y = compact ? 14f : 46f, width = compact ? 65f : 67f;
            const float height = 30f;
            At(distanceCapsule.rectTransform, x, y, width, height);
            if (compact) title.rectTransform.sizeDelta = new Vector2(103f, 41f);
            metres.fontSizeMin = 10f;
            metres.fontSize = metres.fontSizeMax = compact ? 19f : 18f;
            At(metres.rectTransform, x + 2f, y, width - 4f, height);
        }

        private static Image Decoration(string name, Transform parent, Sprite sprite)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        private Image Gloss(string name, Transform parent, float x, float y, float size, float opacity)
        {
            var image = Decoration(name, parent, glossSprite);
            At(image.rectTransform, x, y, size, size);
            image.color = new Color(1f, 1f, 1f, opacity);
            return image;
        }

        private Image BottomShade(Transform parent, float inset, float bottom, float height, float opacity)
        {
            var image = Panel("BottomShade", parent, new Color(0.44f, 0.32f, 0.16f, opacity), height * 0.5f);
            var rect = image.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.right;
            rect.offsetMin = new Vector2(inset, bottom);
            rect.offsetMax = new Vector2(-inset, bottom + height);
            return image;
        }

        internal static Sprite MakeJoinedTailGlyph(Color? fillColor = null)
        {
            Color paper = fillColor ?? CartoonUiStyle.Paper;
            const int scale = 3, width = 34 * scale, height = 24 * scale;
            const float stroke = 3.5f, join = 4f, tip = 16f, halfWidth = 12f;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "JoinedCardTail", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[width * height];
            var start = new Vector2(halfWidth, 0f);
            var side = new Vector2(-halfWidth, tip);
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var point = new Vector2(Mathf.Abs((x + 0.5f) / scale - 17f), (height - y - 0.5f) / scale - join);
                if (point.y < 0f)
                {
                    // Let the paper continue into the card without closing the border across the join.
                    var cap = paper;
                    cap.a = Mathf.Clamp01(0.5f + (halfWidth - point.x) * scale);
                    pixels[y * width + x] = cap;
                    continue;
                }
                float along = Mathf.Clamp01(Vector2.Dot(point - start, side) / side.sqrMagnitude);
                float edgeDistance = Vector2.Distance(point, start + side * along);
                bool inside = point.x <= halfWidth * (1f - point.y / tip);
                float fill = Mathf.Clamp01(0.5f + (inside ? edgeDistance : -edgeDistance) * scale);
                var color = Color.Lerp(CartoonUiStyle.Ink, paper, fill);
                color.a = inside ? 1f : Mathf.Clamp01((stroke - edgeDistance) * scale + 0.5f);
                pixels[y * width + x] = color;
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 1f), scale);
        }

        internal static Sprite MakeGlossGlyph()
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "CardGloss", hideFlags = HideFlags.DontSave
            };
            var pixels = new Color32[size * size];
            var center = new Vector2(16f, 15f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var point = new Vector2(x + 0.5f, y + 0.5f) - center;
                float angle = Mathf.Repeat(Mathf.Atan2(point.y, point.x) * Mathf.Rad2Deg, 360f);
                angle = Mathf.Clamp(angle, 107f, 158f) * Mathf.Deg2Rad;
                var arc = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 11f;
                float alpha = Mathf.Clamp01(2.35f - Vector2.Distance(point, arc));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), Vector2.one * 0.5f, size);
        }

        private Image Panel(string name, Transform parent, Color color, float radius)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.sprite = rounded; image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 48f / radius;
            image.color = color; image.raycastTarget = false;
            return image;
        }

        private TMP_Text Label(string name, Transform parent, float size, Color color, bool display)
        {
            var text = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font; text.fontSize = size; text.color = color;
            if (display) CartoonUiStyle.Display(text);
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.richText = false; text.raycastTarget = false;
            return text;
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.gameObject.layer = parent.gameObject.layer;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * 0.5f;
            return rect;
        }

        private static void At(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        // Tiny antialiased white glyphs, tinted with the shared UI ink. Generated once and released with this guide.
        private static Sprite MakeGlyph(bool person)
        {
            const int pixels = 96;
            var texture = new Texture2D(pixels, pixels, TextureFormat.RGBA32, false) { name = person ? "TargetPerson" : "TargetTail", hideFlags = HideFlags.DontSave };
            var colors = new Color32[pixels * pixels];
            float Segment(Vector2 p, Vector2 a, Vector2 b) => Vector2.Distance(p, a + (b - a) * Mathf.Clamp01(Vector2.Dot(p - a, b - a) / (b - a).sqrMagnitude));
            for (int y = 0; y < pixels; y++) for (int x = 0; x < pixels; x++)
            {
                var p = new Vector2((x + 0.5f) / 4f, 24f - (y + 0.5f) / 4f);
                float alpha;
                if (person)
                {
                    float head = Mathf.Abs(Vector2.Distance(p, new Vector2(12f, 6.5f)) - 3.4f);
                    float torso = p.y <= 18f ? Mathf.Abs(Vector2.Distance(p, new Vector2(12f, 18f)) - 7f) : Mathf.Min(Segment(p, new Vector2(5f, 18f), new Vector2(5f, 22f)), Segment(p, new Vector2(19f, 18f), new Vector2(19f, 22f)));
                    if (p.y < 11f) torso = 99f;
                    float arms = Mathf.Min(Segment(p, new Vector2(8.5f, 18f), new Vector2(8.5f, 22f)), Segment(p, new Vector2(15.5f, 18f), new Vector2(15.5f, 22f)));
                    alpha = Mathf.Clamp01((1f - Mathf.Min(head, Mathf.Min(torso, arms))) * 4f + 0.5f);
                }
                else alpha = Mathf.Clamp01((11f * (1f - p.y / 24f) - Mathf.Abs(p.x - 12f)) * 4f + 0.5f);
                colors[y * pixels + x] = new Color(1f, 1f, 1f, alpha);
            }
            texture.SetPixels32(colors); texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, pixels, pixels), Vector2.one * 0.5f, pixels);
        }

        private Vector3 GroundBelow(Vector3 point)
        {
            int count = Physics.RaycastNonAlloc(point + Vector3.up * 2f, Vector3.down, groundHits, 30f, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            var ground = point;
            for (int i = 0; i < count; i++)
            {
                var hit = groundHits[i];
                if (hit.rigidbody != null || hit.distance >= nearest || beacon != null && hit.transform.IsChildOf(beacon)) continue;
                nearest = hit.distance;
                ground = hit.point;
            }
            return ground;
        }

        private void OnDestroy()
        {
            if (canvasRect != null) Destroy(canvasRect.gameObject);
            if (personGlyph != null) { Destroy(personGlyph.texture); Destroy(personGlyph); }
            if (tailGlyph != null) { Destroy(tailGlyph.texture); Destroy(tailGlyph); }
            if (joinedTailSprite != null) { Destroy(joinedTailSprite.texture); Destroy(joinedTailSprite); }
            if (glossSprite != null) { Destroy(glossSprite.texture); Destroy(glossSprite); }
            if (boldKeyMaterial != null) Destroy(boldKeyMaterial);
        }
    }
}
