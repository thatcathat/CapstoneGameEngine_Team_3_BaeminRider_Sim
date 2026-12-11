using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The receipt printer at the bottom edge of the screen and the card that says what is being prepared (user-approved HTML 「로딩 화면 시안」,
    // Tools/IncidentViewer/loading.html). The prefab keeps its texts, stamp, buttons and sounds; only their places and
    // what is around them are made here, at startup.
    // Places are the preview's: 1080 high, x from the middle of the screen, y down from the top.
    public sealed partial class LoadingScreenView
    {
        // From this much of the real preparation on, a line may be printed; then that much of the sheet is out.
        private readonly struct Line
        {
            public readonly float At, End;
            public readonly string Name;
            public Line(float at, float end, string name = null) { At = at; End = end; Name = name; }
        }

        private readonly struct Note
        {
            public readonly float At;
            public readonly string Text;
            public Note(float at, string text) { At = at; Text = text; }
        }

        private const float SheetWidth = 640f, SheetHeight = 820f, Slot = 968f, WindowTop = -400f;
        private const float FeedSeconds = .17f, RestSeconds = .08f, RushSeconds = .075f, ArriveSeconds = .34f, LeaveSeconds = .62f, BadgeWidth = 280f, BadgeMargin = 44f, PrinterHalf = 452f;
        private const int ShiftLine = 3;

        private static readonly Line[] GameLines =
        {
            new Line(0f, 96f), new Line(0f, 168f), new Line(.12f, 222f), new Line(.28f, 302f), new Line(.42f, 360f),
            new Line(.56f, 424f, "동네 지도"), new Line(.7f, 468f, "교통"), new Line(.85f, 512f, "행인"), new Line(.97f, 556f, "오늘의 거리"), new Line(1f, SheetHeight)
        };
        private static readonly Line[] TitleLines =
        {
            new Line(0f, 96f), new Line(0f, 168f), new Line(.12f, 222f), new Line(.3f, 302f), new Line(.5f, 360f),
            new Line(.6f, 424f, "배달 가방 정리"), new Line(.75f, 468f, "메뉴 화면"), new Line(.97f, 556f), new Line(1f, SheetHeight)
        };
        private static readonly Note[] GameNotes =
        {
            new Note(0f, "가게 문 여는 중"), new Note(.3f, "동네 지도 펴는 중"), new Note(.56f, "차들 내보내는 중"),
            new Note(.7f, "행인 부르는 중"), new Note(.85f, "오늘의 거리 살피는 중")
        };
        private static readonly Note[] TitleNotes = { new Note(0f, "가게로 돌아가는 중"), new Note(.5f, "메뉴 화면 펴는 중") };
        private static readonly string[] LoadingWords = { "로딩 중.", "로딩 중..", "로딩 중..." };
        private static readonly Color Done = new Color32(18, 128, 111, 255);

        private readonly List<Texture2D> patterns = new List<Texture2D>();
        private readonly RectTransform[] checkRows = new RectTransform[4];
        private readonly TMP_Text[] checkNames = new TMP_Text[4];
        private readonly RawImage[] checkDots = new RawImage[4];
        private CanvasGroup badgeFade;
        private RectTransform stage, machine, badge;
        private TMP_Text badgeTitle, badgeNote;
        private RawImage lampLit;
        private Image shade;
        private Line[] lines = GameLines;
        private Note[] notes = GameNotes;
        private string doneNote;
        private int line;
        private bool feeding;
        private float length, lineFrom, lineAge, rest, clock, readyAt, stampAt, leftAt;

        private bool Printed => line >= lines.Length;

        // ---- Made once
        private void BuildPrinter()
        {
            stage = Part("Stage", transform);
            stage.SetSiblingIndex(cover.GetSiblingIndex() + 1);
            machine = Part("Printer", stage);
            Picture("PrinterBack", machine, -512f, Slot - 118f, 1024f, 256f);
            // The sheet comes out of the slot: nothing of it shows below.
            var window = Part("Print window", machine);
            Put(window, -SheetWidth * .5f - 20f, WindowTop, SheetWidth + 40f, Slot - WindowTop);
            window.gameObject.AddComponent<RectMask2D>();
            paper.SetParent(window, false);
            LayOutSheet();
            Color ink = CartoonUiStyle.Ink;
            shade = Plain("Slot shadow", window, 0f, 0f, 1f, 1f, new Color(ink.r, ink.g, ink.b, .11f));
            CartoonUiStyle.Box(shade.rectTransform, new Vector2(.5f, 0f), Vector2.zero, new Vector2(SheetWidth - 6f, 16f));
            Picture("PrinterFront", machine, -512f, Slot - 118f, 1024f, 256f);
            lampLit = Picture("LampLit", machine, 240f, Slot + 18f, 64f, 64f);

            badge = Part("Loading", stage);
            badgeFade = badge.gameObject.AddComponent<CanvasGroup>();
            badgeFade.blocksRaycasts = false;
            Picture("Badge", badge, -3f, -2f, BadgeWidth + 12f, 124f);
            badgeTitle = Words(heading, "Title", badge, 30f, 20f, BadgeWidth - 54f, 46f, 36f, TextAlignmentOptions.MidlineLeft, CartoonUiStyle.Ink);
            badgeNote = Words(context, "Note", badge, 30f, 64f, BadgeWidth - 54f, 32f, 21f, TextAlignmentOptions.MidlineLeft, CartoonUiStyle.Muted);
            waitHint.gameObject.SetActive(false); // The badge takes its place.
        }

        private void LayOutSheet()
        {
            CartoonUiStyle.Box(paper, new Vector2(.5f, .5f), Vector2.zero, new Vector2(SheetWidth, SheetHeight));
            paper.anchorMin = paper.anchorMax = new Vector2(.5f, 0f);
            foreach (string retired in new[] { "HeaderRule", "ShiftRule", "FooterRule", "ChecklistTitle" })
            {
                var part = paper.Find(retired);
                if (part != null) part.gameObject.SetActive(false);
            }
            checklist.gameObject.SetActive(false);
            if (paper.TryGetComponent<TornPaper>(out var torn))
            {
                torn.Rules = new[] { 226f, 364f, 562f };
                torn.RuleSide = 54f;
                torn.ShowRules = true;
            }
            if (paper.Find("Brand") is RectTransform brand && brand.TryGetComponent<TMP_Text>(out var shop))
            {
                Set(shop, 62f, 46f, 516f, 32f, 24f, TextAlignmentOptions.Center);
                shop.color = CartoonUiStyle.Muted;
            }
            Set(heading, 40f, 88f, 560f, 78f, 64f, TextAlignmentOptions.Center);
            Set(context, 62f, 174f, 516f, 38f, 29f, TextAlignmentOptions.Center);
            Set(equipment, 50f, 246f, 540f, 50f, 37f, TextAlignmentOptions.Center);
            Set(balance, 50f, 311f, 540f, 34f, 23f, TextAlignmentOptions.Center);
            for (int i = 0; i < checkRows.Length; i++)
            {
                var row = checkRows[i] = Part("Check", paper);
                Put(row, 0f, GameLines[5 + i].End - 54f, 0f, 44f, 0f);
                checkNames[i] = Words(context, "Name", row, 62f, 0f, 300f, 44f, 27f, TextAlignmentOptions.MidlineLeft, CartoonUiStyle.Ink, 0f);
                Words(heading, "Done", row, 458f, 0f, 120f, 44f, 27f, TextAlignmentOptions.MidlineRight, Done, 0f).text = "완료";
                checkDots[i] = Pattern("Dots", row, 0f, 28f, 12f, 3f, new Rect(0f, 0f, 1f, 1f), 4, 1, FilterMode.Point,
                    (x, _) => x == 0 ? new Color32(38, 53, 49, 110) : new Color32(38, 53, 49, 0), 0f);
            }
            if (paper.Find("Barcode") is RectTransform code) Put(code, 160f, 708f, 320f, 64f, 0f);
            CartoonUiStyle.Box(stamp, new Vector2(.5f, 1f), Vector2.zero, new Vector2(320f, 88f));
            stamp.pivot = Vector2.one * .5f;
            stamp.anchoredPosition = new Vector2(0f, -640f);
            stamp.SetAsLastSibling();
        }

        // ---- Every loading
        private void ResetPrinter(bool game)
        {
            lines = game ? GameLines : TitleLines;
            notes = game ? GameNotes : TitleNotes;
            doneNote = game ? "출발 준비 끝!" : "준비 끝!";
            line = 0;
            feeding = false;
            length = lineAge = rest = clock = 0f;
            readyAt = stampAt = leftAt = -1f;
            stage.gameObject.SetActive(true);
            int row = 0;
            foreach (var item in lines)
            {
                if (item.Name == null) continue;
                checkRows[row].gameObject.SetActive(true);
                checkNames[row].text = item.Name;
                float from = 78f + checkNames[row].GetPreferredValues(item.Name).x, wide = Mathf.Max(0f, 508f - from);
                Put(checkDots[row].rectTransform, from, 28f, wide, 3f, 0f);
                checkDots[row].uvRect = new Rect(0f, 0f, wide / 12f, 1f);
                row++;
            }
            for (; row < checkRows.Length; row++) checkRows[row].gameObject.SetActive(false);
        }

        // One line after another, each as soon as what it stands for is done; the rest quickly once all of it is.
        private void Print(float step)
        {
            if (Printed || clock < ArriveSeconds) return;
            if (!feeding)
            {
                rest -= step;
                if (!ready && (rest > 0f || progress < lines[line].At || line >= ShiftLine && !shiftDetailsReady)) return;
                feeding = true;
                lineFrom = length;
                lineAge = 0f;
                if (Time.unscaledTime >= nextFeedAt)
                {
                    nextFeedAt = Time.unscaledTime + FeedInterval;
                    PlayEffect(feedSound, .25f);
                }
            }
            lineAge += step;
            bool last = line == lines.Length - 1;
            float k = Mathf.Clamp01(lineAge / (!ready ? FeedSeconds : last ? RushSeconds * 4f : RushSeconds));
            length = Mathf.Lerp(lineFrom, lines[line].End, k);
            if (k < 1f) return;
            line++;
            feeding = false;
            rest = RestSeconds;
        }

        private void DrawPrinter()
        {
            var area = ((RectTransform)group.transform).rect;
            // A narrow screen shows all of it smaller, and the badge stands above the printer there.
            float scale = Mathf.Max(.01f, Mathf.Min(area.height / 1080f, area.width / 1360f)), half = area.width / scale * .5f;
            CartoonUiStyle.Box(stage, new Vector2(.5f, 0f), Vector2.zero, new Vector2(0f, 1080f));
            stage.localScale = new Vector3(scale, scale, 1f);
            float left = leftAt < 0f ? 0f : Mathf.Clamp01((clock - leftAt) / LeaveSeconds);
            float arrive = Mathf.Clamp01(clock / ArriveSeconds) - 1f, drop = -(2.2f * arrive * arrive * arrive + 1.2f * arrive * arrive) * 210f + Smooth(.1f, .8f, left) * 230f;
            float shakeX = feeding ? Mathf.Sin(clock * 71f) * 1.1f : 0f, shakeY = feeding ? Mathf.Sin(clock * 95f) * 1.8f : 0f;
            if (stampAt >= 0f) shakeY += 7f * Mathf.Exp(-(clock - stampAt) * 16f);
            machine.anchoredPosition = new Vector2(shakeX, -drop - shakeY);
            if (leftAt < 0f) paper.anchoredPosition = new Vector2(feeding ? Mathf.Sin(clock * 83f) * .9f : 0f, length - SheetHeight * .5f);
            bool dark = leftAt < 0f && length > 28f;
            shade.enabled = dark;

            int beat = (int)(clock * 2.5f) % 3;
            bool all = readyAt >= 0f;
            // The red light: flickers while printing, blinks while waiting, stays on once all is printed.
            lampLit.enabled = lampLit.texture != null && (Printed || (feeding ? Mathf.Sin(clock * 26f) > -.3f : Mathf.Sin(clock * 6f) > 0f));

            float badgeLeft = half - BadgeMargin - BadgeWidth;
            Put(badge, badgeLeft, badgeLeft < PrinterHalf + 24f ? 740f : 928f, 0f, 0f);
            badgeFade.alpha = Smooth(.02f, .16f, clock) * (1f - Smooth(.1f, .5f, left));
            Say(badgeTitle, all ? "준비 완료" : LoadingWords[beat]);
            string now = doneNote;
            if (!all) foreach (var item in notes) if (progress >= item.At) now = item.Text;
            Say(badgeNote, now);
        }

        private static void Say(TMP_Text label, string words) { if (label.text != words) label.text = words; }

        // ---- Parts. Across: 0 counts x from the parent's left edge, a half from its middle.
        private static RectTransform Part(string label, Transform parent)
        {
            var part = new GameObject(label, typeof(RectTransform)).GetComponent<RectTransform>();
            part.gameObject.layer = parent.gameObject.layer;
            part.SetParent(parent, false);
            Put(part, 0f, 0f, 0f, 0f);
            return part;
        }

        private static void Put(RectTransform part, float x, float y, float width, float height, float across = .5f)
        {
            part.anchorMin = part.anchorMax = new Vector2(across, 1f);
            part.pivot = new Vector2(0f, 1f);
            part.anchoredPosition = new Vector2(x, -y);
            part.sizeDelta = new Vector2(width, height);
        }

        private static Image Plain(string label, Transform parent, float x, float y, float width, float height, Color colour)
        {
            var part = Part(label, parent);
            Put(part, x, y, width, height);
            var view = part.gameObject.AddComponent<Image>();
            view.color = colour;
            view.raycastTarget = false;
            return view;
        }

        private static RawImage Picture(string name, Transform parent, float x, float y, float width, float height)
        {
            var part = Part(name, parent);
            Put(part, x, y, width, height);
            var view = part.gameObject.AddComponent<RawImage>();
            view.raycastTarget = false;
            view.texture = Resources.Load<Texture2D>("Loading/" + name);
            view.enabled = view.texture != null;
            if (!view.enabled) Debug.LogWarning("Loading screen picture is missing: " + name);
            return view;
        }

        // A tiny drawn picture, repeated or stretched.
        private RawImage Pattern(string label, Transform parent, float x, float y, float width, float height, Rect tiles, int across, int up,
            FilterMode filter, System.Func<int, int, Color32> pixel, float anchor = .5f)
        {
            var picture = new Texture2D(across, up, TextureFormat.RGBA32, false)
                { name = label, filterMode = filter, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int i = 0; i < across; i++)
            for (int j = 0; j < up; j++) picture.SetPixel(i, j, pixel(i, j));
            picture.Apply(false, true);
            patterns.Add(picture);
            var part = Part(label, parent);
            Put(part, x, y, width, height, anchor);
            var view = part.gameObject.AddComponent<RawImage>();
            view.raycastTarget = false;
            view.texture = picture;
            view.uvRect = tiles;
            return view;
        }

        private static TMP_Text Words(TMP_Text like, string label, Transform parent, float x, float y, float width, float height, float size,
            TextAlignmentOptions align, Color colour, float across = .5f)
        {
            var words = Instantiate(like, parent);
            words.name = label;
            words.text = "";
            words.color = colour;
            words.gameObject.SetActive(true);
            Set(words, x, y, width, height, size, align, across);
            return words;
        }

        private static void Set(TMP_Text words, float x, float y, float width, float height, float size, TextAlignmentOptions align, float across = 0f)
        {
            Put(words.rectTransform, x, y, width, height, across);
            words.alignment = align;
            words.enableAutoSizing = true;
            words.fontSize = words.fontSizeMax = size;
            words.fontSizeMin = 14f;
        }

        private void OnDestroy()
        {
            foreach (var picture in patterns) if (picture != null) Destroy(picture);
        }
    }
}
