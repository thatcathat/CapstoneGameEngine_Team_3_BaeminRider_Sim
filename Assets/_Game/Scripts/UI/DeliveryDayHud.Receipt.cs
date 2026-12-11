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
        // The ending card (user-approved HTML 「빚을 다 갚은 엔딩」): its size, and how it floats up after the film.
        private static readonly Vector2 EndingCard = new Vector2(640f, 650f);
        private const float EndingWait = 1.25f, EndingRise = .8f, EndingVeil = .28f, DroppedReceipt = 1300f;
        private bool endingWaits;
        private float endingAge = -1f, endingVeilFrom;
        private CanvasGroup endingFade;
        private RawImage endingStamp;
        private TMP_Text[] endingRows, endingLabels;

        public Canvas SettlementCanvas { get; private set; }
        internal TMP_FontAsset BodyFont => summary.font;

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
            CartoonButtonFeedback.Configure(button, CartoonButtonFeedback.Style.Paper);
            receiptButtons.Add(rect);
        }

        private void FitReceipt()
        {
            if (receiptPaper == null) return;
            var area = ((RectTransform)settlementPanel.transform).rect;
            float fit = Mathf.Max(0.1f, ReceiptFit(area.width, area.height));
            cartoonCard.localScale = Vector3.one * fit;
            if (session.Progress == null || !session.Progress.IsEnded || session.IsPayoff || session.IsEnding) return;
            // The ending card hangs a little lower, for the stamp on its top edge, and floats up once the view has opened again after the film.
            cartoonCard.anchoredPosition = Vector2.down * (30f * fit);
            if (endingAge < 0f) return;
            float k = Mathf.Clamp01((endingAge - EndingWait) / EndingRise), left = (1f - k) * (1f - k) * (1f - k);
            cartoonCard.anchoredPosition += Vector2.down * (90f * left * fit);
            cartoonCard.localScale = Vector3.one * (fit * (1f - .05f * left));
            endingFade.alpha = Mathf.SmoothStep(0f, 1f, k / .6f);
            endingFade.blocksRaycasts = k > .6f;
            SetVeil(EndingVeil * Mathf.SmoothStep(0f, 1f, k));
        }

        private void SetVeil(float alpha)
        {
            if (!settlementPanel.TryGetComponent<Image>(out var background)) return;
            var color = background.color;
            color.a = alpha;
            background.color = color;
        }

        // The debt is paid: the receipt falls away, 0 to 1, and the panel stays closed until the ending card.
        internal void DropReceipt(float share)
        {
            if (!settlementPanel.activeSelf) return;
            if (!endingWaits)
            {
                endingWaits = true;
                endingVeilFrom = settlementPanel.TryGetComponent<Image>(out var background) ? background.color.a : 0f;
                SetReceiptButtons(false);
            }
            var area = ((RectTransform)settlementPanel.transform).rect;
            cartoonCard.anchoredPosition = Vector2.down * (share * share * DroppedReceipt * ReceiptFit(area.width, area.height));
            cartoonCard.localRotation = Quaternion.Euler(0f, 0f, -7f * share);
            SetVeil(endingVeilFrom * (1f - share));
            if (share < 1f) return;
            settlementPanel.SetActive(false);
            cartoonCard.anchoredPosition = Vector2.zero;
            cartoonCard.localRotation = Quaternion.identity;
            SetReceiptButtons(true);
        }

        private void SetReceiptButtons(bool on)
        {
            if (SettlementCanvas != null && SettlementCanvas.TryGetComponent<GraphicRaycaster>(out var pointer)) pointer.enabled = on;
        }

        // A rounded card with the paid stamp, paired ledger rows and a separate action area.
        private void LayOutEnding(RunProgress run)
        {
            if (endingWaits)
            {
                endingWaits = false;
                endingAge = 0f;
                if (!cartoonCard.TryGetComponent(out endingFade)) endingFade = cartoonCard.gameObject.AddComponent<CanvasGroup>();
            }
            cartoonCard.sizeDelta = EndingCard;
            if (receiptPaper != null) receiptPaper.gameObject.SetActive(false);
            if (cartoonCard.TryGetComponent<Image>(out var paper)) paper.enabled = true;
            Place(heading, 35f, 140f, 570f, 74f, 56f, TextAlignmentOptions.Center);
            Place(summary, 35f, 221f, 570f, 36f, 25f, TextAlignmentOptions.Center);
            Place(deliveries, 35f, 410f, 570f, 34f, run.IsEndless ? 28f : 23f, TextAlignmentOptions.Center);
            CartoonUiStyle.Display(deliveries);
            if (endingRows == null)
            {
                endingRows = new TMP_Text[2];
                endingLabels = new TMP_Text[2];
                for (int i = 0; i < endingRows.Length; i++)
                {
                    float top = 272f + i * 64f;
                    var label = endingLabels[i] = Instantiate(summary, cartoonCard);
                    label.name = "EndingLabel";
                    label.text = i == 0 ? "누적 배달" : "남은 현금";
                    Place(label, 60f, top, 200f, 56f, 24f, TextAlignmentOptions.MidlineLeft);
                    var amount = endingRows[i] = Instantiate(heading, cartoonCard);
                    amount.name = "EndingAmount";
                    Place(amount, 250f, top, 330f, 56f, 34f, TextAlignmentOptions.MidlineRight);
                    for (int dash = 0; dash < 37; dash++)
                    {
                        var line = new GameObject("Dash", typeof(RectTransform)).AddComponent<Image>();
                        line.transform.SetParent(cartoonCard, false);
                        line.raycastTarget = false;
                        line.color = new Color(CartoonUiStyle.Ink.r, CartoonUiStyle.Ink.g, CartoonUiStyle.Ink.b, .33f);
                        TopLeft(line.rectTransform, 60f + dash * 14f, top + 57f, 9f, 3f);
                    }
                }
                endingStamp = new GameObject("PaidStamp", typeof(RectTransform)).AddComponent<RawImage>();
                endingStamp.transform.SetParent(cartoonCard, false);
                endingStamp.raycastTarget = false;
                endingStamp.texture = Resources.Load<Texture2D>("Prologue/Paid");
                endingStamp.enabled = endingStamp.texture != null;
                CartoonUiStyle.Box(endingStamp.rectTransform, new Vector2(.5f, 1f), Vector2.zero, Vector2.one * 190f);
                endingStamp.rectTransform.pivot = Vector2.one * .5f;
                endingStamp.rectTransform.anchoredPosition = new Vector2(0f, -25f);
                endingStamp.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 11f);
            }
            endingStamp.enabled = !run.IsEndless && endingStamp.texture != null;
            endingLabels[0].text = run.IsEndless ? "부족액" : "누적 배달";
            endingLabels[1].text = run.IsEndless ? "버틴 일수" : "남은 현금";
            endingRows[0].text = run.IsEndless ? $"{run.EndlessShortfall:N0}원" : $"{run.TotalDeliveries:N0}건";
            endingRows[1].text = run.IsEndless ? $"{run.EndlessDay - 1:N0}일" : $"{run.Cash:N0}원";
            FitReceipt();
        }

        // Size of the receipt on a screen (or canvas) of this size, as a share of its 1080-high layout.
        public static float ReceiptFit(float width, float height) => Mathf.Min(height / 1080f, width / 840f);

        // Every frame of the settlement: the card follows the window size, and its buttons bounce in one after another.
        private void RefreshReceipt()
        {
            if (receiptPaper == null || !settlementPanel.activeSelf) return;
            // As the film's own clock: a slow frame must not skip part of the way.
            if (endingAge >= 0f) endingAge += Mathf.Min(Time.unscaledDeltaTime, .05f);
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
            if (run.IsEndless)
            {
                ledgerNames.text = "<line-height=33>오늘 자동 상환\n별\n보유 현금";
                ledger.text = $"<line-height=33>-{run.EndlessPaid:N0}원\n{run.Stars:N0}개 (오늘 +{session.StarsToday})\n{run.Cash:N0}원";
                if (run.IsEnded)
                {
                    ledgerNames.text += "\n부족액";
                    ledger.text += $"\n{run.EndlessShortfall:N0}원";
                }
                else if (repay == null)
                {
                    ledgerNames.text += "\n내일 갚을 빚";
                    ledger.text += $"\n{session.NextEndlessDue:N0}원";
                }
                return;
            }
            bool borrowed = run.DebtAddedToday > 0;
            string gap = borrowed ? "<line-height=27>" : "<line-height=33>";
            string red = $"<color=#{ColorUtility.ToHtmlStringRGB(LateInk)}>";
            ledgerNames.text = gap + "생활비\n" + (borrowed ? red + "생활비 부족분 빚으로</color>\n" : "") + "별\n보유 현금\n남은 빚";
            ledger.text = gap + $"-{run.LivingCostPaid:N0}원\n" + (borrowed ? red + $"+{run.DebtAddedToday:N0}원</color>\n" : "")
                + $"{run.Stars:N0}개 (오늘 +{session.StarsToday})\n{run.Cash:N0}원\n{run.Debt:N0}원";
        }
    }
}
