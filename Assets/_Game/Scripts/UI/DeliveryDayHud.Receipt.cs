using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The settlement as a receipt (user-approved HTML 「하루가 끝나는 연출」). The scene's settlement objects keep their
    // texts, buttons and handlers; only their places and look change here, at startup. The panel gets its own overlay
    // canvas, so the ending cinematic can hide the rest of the HUD and its paper can land exactly on the card.
    public sealed partial class DeliveryDayHud
    {
        // The receipt on a screen 1080 pixels high.
        public const float ReceiptWidth = TornPaper.DesignWidth, ReceiptHeight = 990f;
        private const float ReceiptSide = 46f, ReceiptInner = ReceiptWidth - 2f * ReceiptSide;
        private static readonly Color32 LateInk = new Color32(170, 40, 40, 255);
        private TornPaper receiptPaper;
        private TMP_Text ledgerNames;
        private readonly List<RectTransform> receiptButtons = new List<RectTransform>();
        private float receiptPoppedAt = -1f;

        public Canvas SettlementCanvas { get; private set; }

        private void BuildReceipt()
        {
            if (cartoonCard == null || cartoonLedgerPanel == null || cartoonResultsPanel == null || cartoonIncome == null) return;
            var root = new GameObject("SettlementCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.layer = settlementPanel.layer;
            SettlementCanvas = root.GetComponent<Canvas>();
            SettlementCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            SettlementCanvas.sortingOrder = 95;
            SettlementCanvas.additionalShaderChannels = TextChannels;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            // The HUD canvas's own numbers: the growth tree window in this panel is laid out on them.
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;
            settlementPanel.transform.SetParent(root.transform, false);

            var card = cartoonCard;
            CartoonUiStyle.Box(card, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(ReceiptWidth, ReceiptHeight));
            // The torn sheet takes the place of the rounded card, which the growth tree window still copies its look from.
            if (card.TryGetComponent<Image>(out var cardImage)) cardImage.enabled = false;
            receiptPaper = new GameObject("ReceiptPaper", typeof(RectTransform)).AddComponent<TornPaper>();
            receiptPaper.gameObject.layer = card.gameObject.layer;
            receiptPaper.transform.SetParent(card, false);
            receiptPaper.transform.SetAsFirstSibling();
            receiptPaper.raycastTarget = false;
            receiptPaper.color = CartoonUiStyle.Paper;
            receiptPaper.Rules = new[] { 150f, 476f, 732f };
            receiptPaper.RuleSide = ReceiptSide;
            var sheet = receiptPaper.rectTransform;
            sheet.anchorMin = Vector2.zero;
            sheet.anchorMax = Vector2.one;
            sheet.offsetMin = sheet.offsetMax = Vector2.zero;

            var kicker = card.Find("CartoonKicker");
            if (kicker != null && kicker.TryGetComponent<TMP_Text>(out var thanks))
            {
                Place(thanks, ReceiptSide, 29f, ReceiptInner, 30f, 19f, TextAlignmentOptions.Center);
                thanks.transform.localRotation = Quaternion.identity;
                thanks.color = CartoonUiStyle.Muted;
            }
            if (heading != null) Place(heading, ReceiptSide, 55f, ReceiptInner, 58f, 42f, TextAlignmentOptions.Center);
            Place(summary, ReceiptSide, 108f, ReceiptInner, 32f, 18f, TextAlignmentOptions.Center);
            summary.color = CartoonUiStyle.Muted;

            TopLeft((RectTransform)cartoonResultsPanel.transform, ReceiptSide, 153f, ReceiptInner, 262f);
            for (int i = 0; i < cartoonRows.Length; i++)
            {
                TopLeft((RectTransform)cartoonRows[i].transform, 0f, i * 50f, ReceiptInner, 50f);
                if (i < cartoonNumbers.Length) Place(cartoonNumbers[i], 0f, 5f, 42f, 40f, 19f, TextAlignmentOptions.MidlineLeft);
                Place(cartoonRoutes[i], 46f, 1f, 440f, 29f, 19f, TextAlignmentOptions.MidlineLeft);
                Place(cartoonMetadata[i], 46f, 27f, 440f, 22f, 14f, TextAlignmentOptions.MidlineLeft);
                Place(cartoonRewards[i], ReceiptInner - 180f, 5f, 180f, 40f, 24f, TextAlignmentOptions.MidlineRight);
            }
            Place(deliveries, 0f, 80f, ReceiptInner, 90f, 19f, TextAlignmentOptions.Center);
            pageLabel.transform.SetParent(card, false);
            Place(pageLabel, 330f, 424f, 100f, 34f, 17f, TextAlignmentOptions.Center);

            var money = (RectTransform)cartoonLedgerPanel.transform;
            TopLeft(money, ReceiptSide, 494f, ReceiptInner, 82f);
            var incomeLabel = money.Find("CartoonIncomeLabel");
            if (incomeLabel != null && incomeLabel.TryGetComponent<TMP_Text>(out var earned)) Place(earned, 22f, 16f, 200f, 50f, 22f, TextAlignmentOptions.MidlineLeft);
            Place(cartoonIncome, 226f, 8f, 420f, 66f, 46f, TextAlignmentOptions.MidlineRight);
            if (ledger != null)
            {
                // Two columns of the same lines: names on the left, amounts on the right.
                ledger.transform.SetParent(card, false);
                Place(ledger, ReceiptSide + 4f, 587f, ReceiptInner - 8f, 138f, 20f, TextAlignmentOptions.TopRight);
                ledgerNames = Instantiate(ledger, card);
                ledgerNames.name = "LedgerNames";
                ledgerNames.alignment = TextAlignmentOptions.TopLeft;
                ledgerNames.color = CartoonUiStyle.Muted;
            }

            PlaceButton(previousPage, 250f, 424f, 72f, 34f, 16f, CartoonUiStyle.Paper);
            PlaceButton(nextPage, 438f, 424f, 72f, 34f, 16f, CartoonUiStyle.Paper);
            PlaceButton(buyInline, ReceiptSide, 756f, 326f, 54f, 20f, CartoonUiStyle.Paper);
            PlaceButton(repay, 388f, 756f, 326f, 54f, 20f, CartoonUiStyle.Paper);
            PlaceButton(replay, ReceiptSide, 826f, ReceiptInner, 66f, 28f, CartoonUiStyle.Mint);
            PlaceButton(backToTitle, 220f, 910f, 320f, 40f, 18f, CartoonUiStyle.Paper);
            FitReceipt();
        }

        private static AdditionalCanvasShaderChannels TextChannels => AdditionalCanvasShaderChannels.TexCoord1
            | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;

        private static void Place(TMP_Text text, float left, float top, float width, float height, float size, TextAlignmentOptions align)
        {
            TopLeft(text.rectTransform, left, top, width, height);
            text.enableAutoSizing = false;
            text.fontSize = size;
            text.alignment = align;
        }

        private void PlaceButton(Button button, float left, float top, float width, float height, float size, Color color)
        {
            if (button == null) return;
            var rect = (RectTransform)button.transform;
            rect.SetParent(cartoonCard, false);
            TopLeft(rect, left, top, width, height);
            // Pops around its own middle.
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition += new Vector2(width, -height) * 0.5f;
            if (button.TryGetComponent<Image>(out var image)) image.color = color;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                CartoonUiStyle.Display(label);
                label.enableAutoSizing = true;
                label.fontSizeMin = 12f;
                label.fontSizeMax = label.fontSize = size;
            }
            receiptButtons.Add(rect);
        }

        private void FitReceipt()
        {
            if (receiptPaper == null) return;
            var area = ((RectTransform)settlementPanel.transform).rect;
            cartoonCard.localScale = Vector3.one * Mathf.Max(0.1f, ReceiptFit(area.width, area.height))
                // The debt-free ending is a smaller card, shown nearer.
                * (session.Progress != null && session.Progress.IsEnded ? 1.4f : 1f);
        }

        // Size of the receipt on a screen (or canvas) of this size, as a share of its 1080-high layout.
        public static float ReceiptFit(float width, float height) => Mathf.Min(height / 1080f, width / 840f);

        // Every frame of the settlement: the card follows the window size, and its buttons bounce in one after another.
        private void RefreshReceipt()
        {
            if (receiptPaper == null || !settlementPanel.activeSelf) return;
            FitReceipt();
            if (receiptPoppedAt < 0f) return;
            bool done = true;
            for (int i = 0; i < receiptButtons.Count; i++)
            {
                float age = Time.unscaledTime - receiptPoppedAt - Mathf.Max(0, i - 1) * 0.07f;
                bool rest = age > 0.8f;
                done &= rest;
                receiptButtons[i].localScale = Vector3.one * (age <= 0f || rest ? 1f : 1f + 0.09f * Mathf.Exp(-age * 9f) * Mathf.Sin(age * 20f));
            }
            if (done) receiptPoppedAt = -1f;
        }

        // Today's receipt for the flying paper: a copy of the card, so the paper carries exactly what it turns into.
        public bool CopyReceipt(Transform parent)
        {
            if (receiptPaper == null) return false;
            var copy = Instantiate(cartoonCard, parent, false);
            CartoonUiStyle.Box(copy, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(ReceiptWidth, ReceiptHeight));
            copy.localScale = Vector3.one;
            return true;
        }

        // The paper has landed: the real card takes its place over the sky, which stays in view.
        public void ShowLandedReceipt(Color veil)
        {
            if (settlementPanel.TryGetComponent<Image>(out var background)) background.color = veil;
            receiptPoppedAt = Time.unscaledTime;
            FitReceipt();
        }

        private void RefreshReceiptLedger(RunProgress run)
        {
            bool borrowed = run.DebtAddedToday > 0;
            string gap = borrowed ? "<line-height=27>" : "<line-height=33>";
            string red = $"<color=#{ColorUtility.ToHtmlStringRGB(LateInk)}>";
            ledgerNames.text = gap + "생활비\n" + (borrowed ? red + "생활비 부족분 빚으로</color>\n" : "") + "별\n보유 현금\n남은 빚";
            ledger.text = gap + $"-{run.LivingCostPaid:N0}원\n" + (borrowed ? red + $"+{run.DebtAddedToday:N0}원</color>\n" : "")
                + $"{run.Stars:N0}개 (오늘 +{session.StarsToday})\n{run.Cash:N0}원\n{run.Debt:N0}원";
        }
    }
}
