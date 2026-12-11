using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The pause screen as a receipt (user decision 2026-11-30, web mock UiMock PauseReceipt.tsx). Esc dims the game,
    // stops time and slides a receipt up from below the screen: a mid-day tally of today (the last five deliveries, the
    // one still running with its frozen time, today's pay, cash and debt), then "keep delivering", "settings" and "back
    // to title". Its top is torn and its bottom runs off the screen, as if still coming out of a printer. Settings is
    // the same sheet turned over: mouse sensitivity, shake strength, screen mode, music/effects volume (GameSettings) and the
    // keys, the only place they are listed. Back to title asks once more, as the day is not saved. Built at runtime on
    // its own overlay canvas above the HUD and the phone; game time is stopped, so it moves on unscaled time.
    public sealed class PauseReceipt : MonoBehaviour
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private Sprite rounded;
        [Header("Look (test values, 1920 x 1080 reference pixels)")]
        [Tooltip("Default is the user's own tuning (2026-11-30).")]
        [SerializeField, Min(300f)] private float paperWidth = 700f;
        [Tooltip("How far the paper runs on below the screen's bottom edge.")]
        [SerializeField, Min(0f)] private float belowScreen = 180f;
        [SerializeField, Range(0f, 1f)] private float dimAlpha = 0.45f;
        [Tooltip("Spring for the slide up: a little overshoot, like paper pulled from a printer.")]
        [SerializeField, Min(1f)] private float slideStiffness = 90f;
        [SerializeField, Min(0f)] private float slideDamping = 15f;
        [SerializeField, Min(0.05f)] private float turnSeconds = 0.4f;

        private static readonly Color PaperColor = CartoonUiStyle.Paper;
        private static readonly Color Ink = CartoonUiStyle.Ink;
        private static readonly Color Faint = CartoonUiStyle.Muted;
        private static readonly Color Mint = CartoonUiStyle.Mint;
        private static readonly Color Gray = CartoonUiStyle.SoftPaper;
        private static readonly Color Warn = CartoonUiStyle.Coral;
        private static readonly Color WarnInk = new Color32(170, 40, 40, 255);
        // Also the new-game guide's key card (FirstRunGuide): one list for both.
        internal static readonly string[,] Keys =
        {
            { "WASD", "이동" }, { "마우스", "시점" }, { "Space", "점프" }, { "F · 클릭", "주먹 · 전달" },
            { "Tab", "콜 · 주문" }, { "M", "지도" }, { "E", "탈것" }, { "Esc", "일시정지 · 긴급 탈출" },
        };
        private const int Shown = 5;
        private const float Side = 34f, Teeth = 8f, ReceiptBottomPadding = 24f;

        private Canvas canvas;
        private CanvasGroup group;
        private Image dim;
        private RectTransform slot, card, front, back;
        private Sprite teethSprite, dashSprite;
        private float shown, shownVelocity, turn, frontHeight, backHeight;
        private bool wasPaused, confirmingQuit, useExpandedReceipt;
        private int uiLayer;

        private void Awake()
        {
            if (session == null) session = FindFirstObjectByType<DeliverySession>();
            uiLayer = LayerMask.NameToLayer("UI");
            useExpandedReceipt = gameObject.scene.path == DestinationGuide.ExpandedScenePath;
            Build();
        }

        private void OnDestroy()
        {
            if (teethSprite != null) { Destroy(teethSprite.texture); Destroy(teethSprite); }
            if (dashSprite != null) { Destroy(dashSprite.texture); Destroy(dashSprite); }
        }

        private void Build()
        {
            var root = Rect("PauseCanvas", transform);
            canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = root.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            root.gameObject.AddComponent<GraphicRaycaster>();
            group = root.gameObject.AddComponent<CanvasGroup>();

            // The dim also takes the clicks meant for the HUD behind it.
            dim = Rect("Dim", root).gameObject.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0f);
            Stretch(dim.rectTransform);

            teethSprite = PatternSprite(16, 8, (x, y) => y <= 7 - Mathf.Abs(x - 7.5f));
            dashSprite = PatternSprite(12, 2, (x, _) => x < 8);

            slot = Rect("Receipt", root);
            slot.anchorMin = slot.anchorMax = new Vector2(0.5f, 0f);
            slot.pivot = new Vector2(0.5f, 0f);
            card = Rect("Card", slot);
            Stretch(card);
            front = Rect("Front", card);
            Stretch(front);
            back = Rect("Back", card);
            Stretch(back);
            // Read from behind once the card has turned past half way.
            back.localRotation = Quaternion.Euler(0f, 180f, 0f);
            canvas.enabled = false;
        }

        // A small repeating pattern (the torn edge's teeth, a rule's dashes), white where it is drawn.
        private static Sprite PatternSprite(int width, int height, Func<int, int, bool> filled)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "ReceiptPattern", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = filled(x, y) ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        }

        private void Update()
        {
            if (session == null) return;
            bool paused = session.IsStreetPaused && !SceneController.IsLoading && !session.IsSettled;
            if (paused && !wasPaused) { confirmingQuit = false; Rebuild(); }
            wasPaused = paused;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            shownVelocity += (-slideStiffness * (shown - (paused ? 1f : 0f)) - slideDamping * shownVelocity) * dt;
            shown += shownVelocity * dt;
            if (!paused && shown < 0.001f) { shown = 0f; shownVelocity = 0f; }
            bool visible = paused || shown > 0f;
            if (canvas.enabled != visible) canvas.enabled = visible;
            if (!visible) return;
            group.interactable = group.blocksRaycasts = paused;

            // Up from below the screen to where its foot runs off the bottom edge.
            float height = slot.sizeDelta.y;
            slot.anchoredPosition = new Vector2(0f, Mathf.LerpUnclamped(-height - 60f, -belowScreen, shown));
            dim.color = new Color(Ink.r, Ink.g, Ink.b, dimAlpha * Mathf.Clamp01(shown));

            // Turned over for the settings: the front shows up to half way, the back after.
            turn = Mathf.MoveTowards(turn, session.IsPauseSettingsOpen ? 1f : 0f, dt / turnSeconds);
            float angle = Mathf.SmoothStep(0f, 180f, turn);
            card.localRotation = Quaternion.Euler(0f, angle, 0f);
            bool backShows = angle >= 90f;
            if (front.gameObject.activeSelf == backShows) front.gameObject.SetActive(!backShows);
            if (back.gameObject.activeSelf != backShows) back.gameObject.SetActive(backShows);
        }

        // Both sides drawn again from today's state each time the game is paused (and when the quit asks again).
        private void Rebuild()
        {
            Clear(front);
            Clear(back);
            frontHeight = BuildFront(new Column(this, front));
            backHeight = BuildBack(new Column(this, back));
            float height = Mathf.Max(frontHeight, backHeight) + belowScreen + ReceiptBottomPadding;
            slot.sizeDelta = new Vector2(paperWidth, height);
            Paper(front);
            Paper(back);
        }

        // The sheet behind a side's content, with its torn top; drawn first so it sits under the content.
        private void Paper(RectTransform side)
        {
            var paper = Rect("Paper", side).gameObject.AddComponent<Image>();
            paper.color = PaperColor;
            paper.raycastTarget = false;
            CartoonUiStyle.Frame(paper, true, 2.5f);
            Stretch(paper.rectTransform);
            paper.rectTransform.offsetMax = new Vector2(0f, -Teeth);
            paper.rectTransform.SetAsFirstSibling();
            var teeth = Rect("TornTop", side).gameObject.AddComponent<Image>();
            teeth.sprite = teethSprite;
            teeth.type = Image.Type.Tiled;
            teeth.color = PaperColor;
            teeth.raycastTarget = false;
            var rect = teeth.rectTransform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(0f, Teeth);
            rect.anchoredPosition = Vector2.zero;
            rect.SetSiblingIndex(1);
        }

        private float BuildFront(Column c)
        {
            if (useExpandedReceipt && confirmingQuit) return BuildQuitFront(c);
            var run = session.Progress;
            int day = run != null ? run.Day : 1;
            float share = session.HasDayStarted && session.DayLengthSeconds > 0d ? (float)(session.DayElapsedSeconds / session.DayLengthSeconds) : 0f;
            c.Text("라이더콜 중간 정산", 26f, Ink, true, TextAlignmentOptions.Center);
            c.Text($"{day}일차 · {RiderPhone.PhaseName(share, session.HasDayStarted)} · 일시정지 중", 17f, Faint, false, TextAlignmentOptions.Center);
            c.Rule();
            c.Text("오늘 배달", 16f, Faint, false, TextAlignmentOptions.Left);
            var results = session.Results;
            if (results.Count == 0) c.Text("아직 없어요", 16f, Faint, false, TextAlignmentOptions.Left);
            if (results.Count > Shown) c.Text($"외 {results.Count - Shown}건", 16f, Faint, false, TextAlignmentOptions.Left);
            for (int i = Mathf.Max(0, results.Count - Shown); i < results.Count; i++)
            {
                var r = results[i];
                c.Row($"#{r.Number:000} {r.Restaurant} → {r.Customer}님{(r.WasLate ? " (지각)" : "")}", $"{r.Reward:N0}원", 18f, Ink, false);
            }
            var order = session.ActiveOrder;
            if (order != null)
            {
                string state = !session.HasPickedUp ? "받기 전" : session.IsOrderLate ? $"지각 +{Clock(session.OrderOverdueSeconds)} 멈춤" : $"{Clock(session.OrderRemainingSeconds)} 멈춤";
                c.Text($"진행 중 #{order.Number:000} {order.RestaurantName} → {order.CustomerName}님 · {state}", 16f, Faint, false, TextAlignmentOptions.Left);
            }
            c.Rule();
            c.Row($"오늘 수입 {session.CompletedCount}건", $"{session.Cash:N0}원", 21f, Ink, true);
            if (run != null)
            {
                c.Row("보유 현금", $"{run.Cash + session.Cash:N0}원", 17f, Faint, false);
                c.Row(run.IsEndless ? "오늘 갚을 빚" : "남은 빚", $"{run.DisplayedDebt:N0}원", 17f, Faint, false);
                c.Row("별 (특성 포인트)", $"{run.Stars:N0}개 (오늘 +{session.StarsToday})", 17f, Faint, false);
            }
            c.Rule();
            if (useExpandedReceipt)
            {
                BuildControls(c);
                c.Rule();
                c.Space(18f);
            }
            c.Button(useExpandedReceipt ? "Esc를 눌러 계속 배달" : "계속 배달하기  Esc", Mint, Ink, 54f, () => session.TogglePause());
            // 긴급 탈출 (2026-12-11): stuck, or the phone or food fell out of reach. Esc only (the R key was removed).
            var rider = session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            if (rider != null && rider.CanEmergencyEscape)
            {
                if (useExpandedReceipt) c.Space(9f);
                c.Button("긴급 탈출", Gray, Ink, 44f, () => { if (rider.EmergencyEscape()) session.TogglePause(); });
                c.Text("끼었거나 폰·음식을 못 주울 때: 가까운 도로로 옮기고, 폰은 손에 돌아오고 음식은 옆에 놓여요", 15f, Faint, false, TextAlignmentOptions.Center);
            }
            if (useExpandedReceipt) c.Space(9f);
            c.Button("설정", Gray, Ink, 48f, () => session.SetPauseSettingsOpen(true));
            if (useExpandedReceipt) c.Space(9f);
            if (confirmingQuit)
                c.TwoButtons("정말 나가기", Warn, WarnInk, ToTitle, "취소", Gray, Ink, () => { confirmingQuit = false; Rebuild(); });
            else
                c.Button("타이틀로", PaperColor, Ink, 44f, () => { confirmingQuit = true; Rebuild(); });
            if (!useExpandedReceipt)
                c.Text("타이틀로 가면 오늘 하루는 처음부터 다시 해요", 15f, Faint, false, TextAlignmentOptions.Center);
            return c.Height;
        }

        private float BuildQuitFront(Column c)
        {
            float visibleHeight = Mathf.Max(frontHeight, backHeight) + ReceiptBottomPadding;
            int firstBand = front.childCount;
            c.Text("타이틀로 가면 오늘 하루는 처음부터 다시 해요.", 21f, Ink, false, TextAlignmentOptions.Center);
            c.Text("정말 나갈까요?", 28f, Ink, true, TextAlignmentOptions.Center);
            c.Space(16f);
            c.TwoButtons("나가기", Warn, WarnInk, ToTitle, "취소", Gray, Ink,
                () => { confirmingQuit = false; Rebuild(); });
            var first = (RectTransform)front.GetChild(firstBand);
            var last = (RectTransform)front.GetChild(front.childCount - 1);
            float blockCenter = (first.anchoredPosition.y + last.anchoredPosition.y - last.sizeDelta.y) * 0.5f;
            float offset = -visibleHeight * 0.5f - blockCenter;
            for (int i = firstBand; i < front.childCount; i++)
            {
                var band = (RectTransform)front.GetChild(i);
                band.anchoredPosition += Vector2.up * offset;
            }
            return frontHeight;
        }

        private float BuildBack(Column c)
        {
            c.Text("설정", 26f, Ink, true, TextAlignmentOptions.Center);
            c.Rule();
            c.Slider("마우스 감도", null, 25, 200, 5, GameSettings.LookPercent, v => $"{v}%", v => GameSettings.LookPercent = v);
            c.Slider("흔들림 세기", "사고·착지 때 카메라와 핸드폰이 흔들리는 정도", 0, 100, 10, GameSettings.ShakePercent,
                v => v == 0 ? "끔" : $"{v}%", v => GameSettings.ShakePercent = v);
            c.Text("화면 모드", 17f, Ink, true, TextAlignmentOptions.Left);
            bool full = GameSettings.Fullscreen;
            c.TwoButtons("전체 화면", full ? Mint : Gray, Ink, () => { GameSettings.Fullscreen = true; Rebuild(); },
                "창", full ? Gray : Mint, Ink, () => { GameSettings.Fullscreen = false; Rebuild(); });
            c.Slider("배경 음악", null, 0, 100, 1, GameSettings.BgmVolumePercent, v => $"{v}%", v => GameSettings.BgmVolumePercent = v);
            c.Slider("효과음", null, 0, 100, 1, GameSettings.SfxVolumePercent, v => $"{v}%", v => GameSettings.SfxVolumePercent = v);
            c.Rule();
            if (!useExpandedReceipt)
            {
                BuildControls(c);
                c.Rule();
            }
            c.Button(useExpandedReceipt ? "Esc를 눌러 돌아가기" : "돌아가기  Esc", Gray, Ink, 48f, () => session.SetPauseSettingsOpen(false));
            return c.Height;
        }

        private void BuildControls(Column c)
        {
            c.Text("조작 키", 16f, Faint, false, TextAlignmentOptions.Left);
            string faint = ColorUtility.ToHtmlStringRGB(Faint);
            for (int i = 0; i < Keys.GetLength(0); i += 2)
                c.Row(ControlLabel(i), ControlLabel(i + 1), 17f, Ink, false, true);

            string ControlLabel(int index)
            {
                string key = Keys[index, 0];
                string description = useExpandedReceipt && key == "R" ? "라이더/핸드폰 위치 초기화" : Keys[index, 1];
                return $"<b>{key}</b>  <color=#{faint}>{description}</color>";
            }
        }

        private void ToTitle()
        {
            Time.timeScale = 1f;
            SceneController.Instance.NextScene(ESceneType.Title);
        }

        private static string Clock(double seconds)
        {
            int whole = Mathf.CeilToInt((float)Math.Max(0d, seconds));
            return $"{whole / 60}:{whole % 60:00}";
        }

        private static void Clear(RectTransform side)
        {
            for (int i = side.childCount - 1; i >= 0; i--)
            {
                var child = side.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
        }

        private RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = uiLayer };
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        // Lays a side's content out from the top down, inside the paper's side margins.
        private sealed class Column
        {
            private const float Gap = 10f;
            private readonly PauseReceipt owner;
            private readonly RectTransform side;
            public float Height { get; private set; } = Teeth + 22f;

            public Column(PauseReceipt owner, RectTransform side) { this.owner = owner; this.side = side; }

            public void Space(float height) => Height += height;

            private RectTransform Band(string name, float height)
            {
                var rect = owner.Rect(name, side);
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = Vector2.one;
                rect.pivot = new Vector2(0.5f, 1f);
                rect.offsetMin = new Vector2(Side, 0f);
                rect.offsetMax = new Vector2(-Side, 0f);
                rect.sizeDelta = new Vector2(-2f * Side, height);
                rect.anchoredPosition = new Vector2(0f, -Height);
                Height += height + Gap;
                return rect;
            }

            private TMP_Text Label(RectTransform parent, string text, float size, Color color, bool bold, TextAlignmentOptions align)
            {
                var label = owner.Rect("Text", parent).gameObject.AddComponent<TextMeshProUGUI>();
                label.font = owner.font;
                label.fontSize = size;
                label.color = color;
                label.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
                if (bold) CartoonUiStyle.Display(label);
                label.alignment = align;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.raycastTarget = false;
                label.text = text;
                Stretch(label.rectTransform);
                return label;
            }

            // Text boxes are kept about 1.6x the font size tall, or a Korean line that does not fit disappears.
            public void Text(string text, float size, Color color, bool bold, TextAlignmentOptions align)
                => Label(Band("Line", size * 1.6f), text, size, color, bold, align);

            public void Row(string left, string right, float size, Color color, bool bold, bool halves = false)
            {
                var band = Band("Row", size * 1.6f);
                var l = Label(band, left, size, color, bold, TextAlignmentOptions.Left);
                var r = Label(band, right, size, color, bold, halves ? TextAlignmentOptions.Left : TextAlignmentOptions.Right);
                if (!halves) { l.rectTransform.offsetMax = new Vector2(-120f, 0f); return; }
                l.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                r.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            }

            // A dashed tear line.
            public void Rule()
            {
                var band = Band("Rule", 2f);
                var line = band.gameObject.AddComponent<Image>();
                line.sprite = owner.dashSprite;
                line.type = Image.Type.Tiled;
                line.color = new Color(0f, 0f, 0f, 0.22f);
                line.raycastTarget = false;
            }

            private void Pill(RectTransform rect, string label, Color fill, Color ink, Action onClick)
            {
                var image = rect.gameObject.AddComponent<Image>();
                image.sprite = owner.rounded;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 48f / (rect.rect.height > 0f ? rect.rect.height / 2f : 22f);
                image.color = fill;
                var button = rect.gameObject.AddComponent<UnityEngine.UI.Button>();
                button.targetGraphic = image;
                var colors = button.colors;
                colors.highlightedColor = new Color(0.92f, 0.92f, 0.92f);
                colors.pressedColor = new Color(0.78f, 0.78f, 0.78f);
                colors.selectedColor = Color.white;
                button.colors = colors;
                button.onClick.AddListener(() =>
                {
                    AudioManager.Instance?.PlaySFX("ui_click");
                    onClick();
                });
                CartoonUiStyle.Button(button);
                CartoonButtonFeedback.Configure(button, CartoonButtonFeedback.Style.Paper);
                Label(rect, label, 19f, ink, true, TextAlignmentOptions.Center);
            }

            public void Button(string label, Color fill, Color ink, float height, Action onClick)
            {
                var band = Band("Button", height);
                Pill(band, label, fill, ink, onClick);
                band.GetComponent<Image>().pixelsPerUnitMultiplier = 48f / 12f;
            }

            public void TwoButtons(string a, Color fillA, Color inkA, Action onA, string b, Color fillB, Color inkB, Action onB)
            {
                var band = Band("Buttons", 46f);
                var left = owner.Rect("A", band);
                Stretch(left);
                left.anchorMax = new Vector2(0.5f, 1f);
                left.offsetMax = new Vector2(-5f, 0f);
                Pill(left, a, fillA, inkA, onA);
                left.GetComponent<Image>().pixelsPerUnitMultiplier = 48f / 12f;
                var right = owner.Rect("B", band);
                Stretch(right);
                right.anchorMin = new Vector2(0.5f, 0f);
                right.offsetMin = new Vector2(5f, 0f);
                Pill(right, b, fillB, inkB, onB);
                right.GetComponent<Image>().pixelsPerUnitMultiplier = 48f / 12f;
            }

            // Name and value on one line, an optional note under it, then the bar. Values snap to the step.
            public void Slider(string name, string note, int min, int max, int step, int value, Func<int, string> show, Action<int> set)
            {
                var head = Band("Setting", 17f * 1.6f);
                Label(head, name, 17f, Ink, true, TextAlignmentOptions.Left);
                var shownValue = Label(head, show(value), 17f, Ink, owner.useExpandedReceipt, TextAlignmentOptions.Right);
                if (!owner.useExpandedReceipt)
                {
                    var badge = owner.Rect("ValueBadge", head).gameObject.AddComponent<Image>();
                    badge.sprite = owner.rounded;
                    badge.type = Image.Type.Sliced;
                    badge.pixelsPerUnitMultiplier = 48f / 6f;
                    badge.color = CartoonUiStyle.Yellow;
                    badge.raycastTarget = false;
                    badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = badge.rectTransform.pivot = new Vector2(1f, 0.5f);
                    badge.rectTransform.sizeDelta = new Vector2(76f, 30f);
                    badge.rectTransform.anchoredPosition = Vector2.zero;
                    badge.transform.SetAsFirstSibling();
                    shownValue.rectTransform.offsetMax = new Vector2(-8f, 0f);
                    CartoonUiStyle.Frame(badge, false, 1.5f);
                }
                if (note != null) Text(note, 14f, Faint, false, TextAlignmentOptions.Left);
                var band = Band("Slider", 28f);
                var slider = band.gameObject.AddComponent<UnityEngine.UI.Slider>();
                var track = owner.Rect("Track", band).gameObject.AddComponent<Image>();
                track.sprite = owner.rounded;
                track.type = Image.Type.Sliced;
                track.pixelsPerUnitMultiplier = 12f;
                track.color = Gray;
                track.raycastTarget = true;
                Bar(track.rectTransform, 0f);
                var fillArea = owner.Rect("FillArea", band);
                Bar(fillArea, 0f);
                var fill = owner.Rect("Fill", fillArea).gameObject.AddComponent<Image>();
                fill.sprite = owner.rounded;
                fill.type = Image.Type.Sliced;
                fill.pixelsPerUnitMultiplier = 12f;
                fill.color = Mint;
                fill.raycastTarget = false;
                fill.rectTransform.sizeDelta = Vector2.zero;
                var handleArea = owner.Rect("HandleArea", band);
                Stretch(handleArea);
                handleArea.offsetMin = new Vector2(13f, 0f);
                handleArea.offsetMax = new Vector2(-13f, 0f);
                var handle = owner.Rect("Handle", handleArea).gameObject.AddComponent<Image>();
                handle.sprite = owner.rounded;
                handle.type = Image.Type.Sliced;
                handle.pixelsPerUnitMultiplier = 48f / 13f;
                handle.color = Mint;
                CartoonUiStyle.Frame(handle, false, 1.5f);
                handle.rectTransform.sizeDelta = new Vector2(26f, 0f);
                var dot = owner.Rect("Dot", handle.rectTransform).gameObject.AddComponent<Image>();
                dot.sprite = owner.rounded;
                dot.type = Image.Type.Sliced;
                dot.pixelsPerUnitMultiplier = 48f / 6f;
                dot.color = Color.white;
                dot.raycastTarget = false;
                dot.rectTransform.sizeDelta = new Vector2(12f, 12f);
                slider.fillRect = fill.rectTransform;
                slider.handleRect = handle.rectTransform;
                slider.targetGraphic = handle;
                slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
                slider.wholeNumbers = true;
                slider.minValue = min;
                slider.maxValue = max;
                slider.SetValueWithoutNotify(value);
                slider.onValueChanged.AddListener(raw =>
                {
                    int snapped = Mathf.Clamp(Mathf.RoundToInt(raw / step) * step, min, max);
                    if (!Mathf.Approximately(raw, snapped)) slider.SetValueWithoutNotify(snapped);
                    set(snapped);
                    shownValue.text = show(snapped);
                });
            }

            // An 8 px bar across the middle of its band.
            private static void Bar(RectTransform rect, float inset)
            {
                rect.anchorMin = new Vector2(0f, 0.5f);
                rect.anchorMax = new Vector2(1f, 0.5f);
                rect.sizeDelta = new Vector2(-2f * inset, 8f);
                rect.anchoredPosition = Vector2.zero;
            }
        }
    }
}
