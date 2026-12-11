using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The title as a long receipt pulled down from above the screen (approved HTML Tools/IncidentViewer/title.html,
    // option 3): the name in plain ink, the debt between two dashed rules and four menu lines, with mint as the only
    // colour. The same layout is saved in the scene and refreshed at runtime for the active save.
    // Places are the mock's reference pixels from the sheet's top left.
    public sealed partial class TitleReceiptView
    {
        private const float SheetWidth = 560f, SheetHeight = 1024f, SheetAbove = 44f, SheetSide = 50f, SheetInner = SheetWidth - 2f * SheetSide;
        private const float MenuTop = 674f, MenuStep = 74f, MenuHeight = 70f, DebtBaseline = 612f, WonWidth = 27f;
        private TitleMenuRow[] menu;
        private TitleMenuRow litRow;
        private RectTransform locationCard;
        private TMP_Text locationName;

        private void ApplyTitleReceiptStyle(bool hasSave, bool endless)
        {
            receipt.anchorMin = receipt.anchorMax = receipt.pivot = Vector2.up;
            receipt.sizeDelta = new Vector2(SheetWidth, SheetHeight);
            var shop = receipt.Find("Shop").GetComponent<TMP_Text>();
            var first = receipt.Find("Today").GetComponent<TMP_Text>();
            var second = receipt.Find("Delivery").GetComponent<TMP_Text>();
            var debtLabel = receipt.Find("DebtLabel").GetComponent<TMP_Text>();
            var arrow = start.transform.Find("Arrow").GetComponent<Image>().sprite;
            var kept = new Transform[] { shop.transform, receiptNumber.transform, first.transform, second.transform, debtLabel.transform, debt.transform,
                start.transform, continueGame.transform, settingsButton.transform, quit.transform };
            foreach (Transform item in receipt) item.gameObject.SetActive(System.Array.IndexOf(kept, item) >= 0);
            BuildPaper();

            Write(shop, 92f, 30f, 20f, CartoonUiStyle.Muted, TextAlignmentOptions.MidlineLeft);
            Write(receiptNumber, 92f, 30f, 20f, CartoonUiStyle.Muted, TextAlignmentOptions.MidlineRight);
            FillLine(first, "오늘도", 158f);
            FillLine(second, "배달!", 316f);

            // A baseline alignment puts the baseline in the middle of the box, so one box height lines all three up.
            const float box = 80f, top = DebtBaseline - box * 0.5f;
            debtLabel.text = endless ? "오늘 갚을 빚" : "남은 빚";
            Write(debtLabel, top, box, 21f, CartoonUiStyle.Ink, TextAlignmentOptions.BaselineLeft);
            var won = receipt.Find("Won")?.GetComponent<TMP_Text>() ?? Instantiate(debtLabel, receipt);
            won.gameObject.SetActive(true);
            Write(won, top, box, 21f, CartoonUiStyle.Ink, TextAlignmentOptions.BaselineRight);
            won.name = "Won";
            won.text = "원";
            won.alignment = TextAlignmentOptions.BaselineRight;
            CartoonUiStyle.Display(debt);
            Write(debt, top, box, 40f, CartoonUiStyle.Ink, TextAlignmentOptions.BaselineRight);
            debt.rectTransform.sizeDelta -= new Vector2(WonWidth, 0f);

            var lines = new[] { start, continueGame, settingsButton, quit };
            menu = new TitleMenuRow[lines.Length];
            for (int i = 0; i < lines.Length; i++)
            {
                PlaceReceiptItem((RectTransform)lines[i].transform, new Vector2(SheetSide, -MenuTop - i * MenuStep), new Vector2(SheetInner, MenuHeight));
                menu[i] = lines[i].GetComponent<TitleMenuRow>() ?? lines[i].gameObject.AddComponent<TitleMenuRow>();
                bool saved = lines[i] == continueGame;
                menu[i].Build(arrow, saved ? continueCaption : null, !saved || hasSave);
            }
            litRow = menu[0];
            litRow.SetLitImmediately();
            if (keyboardHint != null) keyboardHint.gameObject.SetActive(false);
            StyleLocationCard();
        }

        private void BuildPaper()
        {
            var paper = receipt.Find("Receipt Paper")?.GetComponent<TornPaper>();
            if (paper == null) paper = new GameObject("Receipt Paper", typeof(RectTransform)).AddComponent<TornPaper>();
            paper.gameObject.SetActive(true);
            paper.gameObject.layer = receipt.gameObject.layer;
            paper.transform.SetParent(receipt, false);
            paper.transform.SetAsFirstSibling();
            paper.raycastTarget = false;
            paper.color = CartoonUiStyle.Paper;
            paper.Rules = new[] { 549f, 647f };
            paper.RuleSide = SheetSide;
            var sheet = paper.rectTransform;
            sheet.anchorMin = Vector2.zero;
            sheet.anchorMax = Vector2.one;
            sheet.offsetMin = sheet.offsetMax = Vector2.zero;
            var shadow = paper.GetComponent<Shadow>() ?? paper.gameObject.AddComponent<Shadow>();
            var shade = CartoonUiStyle.Ink;
            shade.a = 0.2f;
            shadow.effectColor = shade;
            shadow.effectDistance = new Vector2(9f, -11f);
        }

        // A text across the sheet between its margins.
        private static void Write(TMP_Text text, float top, float height, float size, Color color, TextAlignmentOptions align)
        {
            PlaceReceiptItem(text.rectTransform, new Vector2(SheetSide, -top), new Vector2(SheetInner, height));
            OneLine(text, size, color, align);
        }

        private static void OneLine(TMP_Text text, float size, Color color, TextAlignmentOptions align)
        {
            text.enableAutoSizing = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
        }

        // Sizes a line of the name so that its ink, not its boxes, runs from margin to margin, with its highest point at top.
        private static void FillLine(TMP_Text text, string words, float top)
        {
            CartoonUiStyle.Display(text);
            text.text = words;
            text.characterSpacing = 0f;
            var font = text.font;
            float width = 0f, left = 0f, rise = 0f;
            for (int i = 0; i < words.Length; i++)
            {
                if (!font.characterLookupTable.TryGetValue(words[i], out var character)) continue;
                var shape = character.glyph.metrics;
                if (i == 0) { left = shape.horizontalBearingX; width = -left; }
                width += i == words.Length - 1 ? shape.horizontalBearingX + shape.width : shape.horizontalAdvance;
                rise = Mathf.Max(rise, shape.horizontalBearingY);
            }
            if (width <= 0f) return;
            float scale = SheetInner / width;
            const float box = 300f;
            Write(text, top + rise * scale - box * 0.5f, box, scale * font.faceInfo.pointSize / font.faceInfo.scale, CartoonUiStyle.Ink, TextAlignmentOptions.BaselineLeft);
            text.rectTransform.anchoredPosition -= new Vector2(left * scale, 0f);
        }

        private void RefreshMenu()
        {
            if (menu == null) return;
            var events = UnityEngine.EventSystems.EventSystem.current;
            var selected = events != null ? events.currentSelectedGameObject : null;
            if (selected != null && selected.TryGetComponent<TitleMenuRow>(out var row) && row.Available) litRow = row;
            // Pointer exit and background clicks do not erase the last highlighted menu row.
            else if (litRow == null || (!ModalOpen && !loading && !litRow.Available)) litRow = menu[0];
            foreach (var line in menu) line.Light(line == litRow);
        }

        // Where the camera is, in one line at the bottom right; as wide as its words.
        private void StyleLocationCard()
        {
            if (backgroundLabel == null || backgroundLabel.transform.parent is not RectTransform card
                || card.Find("Location")?.GetComponent<TMP_Text>() is not TMP_Text location) return;
            locationCard = card;
            locationName = location;
            card.anchoredPosition = new Vector2(-64f, 56f);
            if (card.TryGetComponent<Image>(out var plate))
            {
                plate.color = CartoonUiStyle.Paper;
                plate.pixelsPerUnitMultiplier = 4f;
                CartoonUiStyle.Frame(plate, false);
            }
            if (card.Find("PinPlate") is RectTransform pin)
            {
                if (pin.TryGetComponent<Image>(out var pinPlate)) pinPlate.enabled = false;
                // The pin itself stands 11 pixels inside its plate.
                pin.anchoredPosition = new Vector2(5f, -3f);
            }
            CartoonUiStyle.Display(location);
            OneLine(backgroundLabel, 19f, CartoonUiStyle.Ink, TextAlignmentOptions.MidlineLeft);
            OneLine(location, 21f, CartoonUiStyle.Ink, TextAlignmentOptions.MidlineLeft);
            FitLocationCard();
        }

        private void FitLocationCard()
        {
            if (locationCard == null) return;
            const float left = 53f, gap = 12f, height = 54f;
            float shot = Mathf.Ceil(backgroundLabel.GetPreferredValues(backgroundLabel.text).x), place = Mathf.Ceil(locationName.GetPreferredValues(locationName.text).x);
            PlaceReceiptItem(backgroundLabel.rectTransform, new Vector2(left, 0f), new Vector2(shot, height));
            PlaceReceiptItem(locationName.rectTransform, new Vector2(left + shot + gap, 0f), new Vector2(place, height));
            locationCard.sizeDelta = new Vector2(left + shot + gap + place + 22f, height);
        }

        private static void PlaceReceiptItem(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private void ResizeReceipt()
        {
            if (receipt == null || canvasArea == null) return;
            lastCanvasSize = canvasArea.rect.size;
            float left = Mathf.Clamp(lastCanvasSize.x * 0.054f, 24f, 104f);
            float scale = Mathf.Clamp(Mathf.Min((lastCanvasSize.x - left - 24f) / SheetWidth, lastCanvasSize.y / 1080f), 0.35f, 1f);
            receipt.localScale = Vector3.one * scale;
            receipt.anchoredPosition = new Vector2(left, SheetAbove * scale);
        }
    }
}
