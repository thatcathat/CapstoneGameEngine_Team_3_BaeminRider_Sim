using System;
using System.Text;
using TMPro;
using UnityEngine;

namespace DeliveryRider
{
    public sealed partial class DeliveryDayHud : MonoBehaviour
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private TMP_Text dayClock;
        [Tooltip("Sundial showing the elapsed share of the day. The day length itself is never shown as a number.")]
        [SerializeField] private SundialView sundial;
        [SerializeField] private TMP_Text orderClock;
        [SerializeField] private TMP_Text cashLabel;
        [SerializeField] private GameObject settlementPanel;
        [SerializeField] private TMP_Text summary;
        [SerializeField] private TMP_Text deliveries;
        [SerializeField] private TMP_Text pageLabel;
        [SerializeField] private UnityEngine.UI.Button previousPage;
        [SerializeField] private UnityEngine.UI.Button nextPage;
        [SerializeField] private UnityEngine.UI.Button backToTitle;
        [SerializeField] private UnityEngine.UI.Button replay;
        [Header("Run economy")]
        [SerializeField] private TMP_Text heading;
        [SerializeField] private TMP_Text ledger;
        [SerializeField] private UnityEngine.UI.Button buyInline;
        // The settlement's 「특성 트리 · 탈것」 button, for the new-game guide to point at (FirstRunGuide).
        internal RectTransform GrowthButton => buyInline != null && buyInline.gameObject.activeInHierarchy ? buyInline.transform as RectTransform : null;
        [SerializeField] private UnityEngine.UI.Button repay;
        [Header("Cartoon settlement layout")]
        [SerializeField] private RectTransform cartoonCard;
        [SerializeField] private TMP_Text cartoonIncome;
        [SerializeField] private GameObject cartoonLedgerPanel;
        [SerializeField] private GameObject cartoonResultsPanel;
        [SerializeField] private GameObject cartoonEndingMark;
        [SerializeField] private GameObject[] cartoonRows = Array.Empty<GameObject>();
        [SerializeField] private TMP_Text[] cartoonRoutes = Array.Empty<TMP_Text>();
        [SerializeField] private TMP_Text[] cartoonMetadata = Array.Empty<TMP_Text>();
        [SerializeField] private TMP_Text[] cartoonRewards = Array.Empty<TMP_Text>();
        [SerializeField] private TMP_Text[] cartoonNumbers = Array.Empty<TMP_Text>();
        [Header("Look (the HUD style installer sets these for its light cards)")]
        [SerializeField] private Color phaseColor = Color.white;
        [SerializeField] private Color closingPhaseColor = new Color32(255, 195, 79, 255);
        [SerializeField] private Color orderColor = new Color32(91, 229, 205, 255);
        [SerializeField] private Color lateColor = new Color32(255, 137, 123, 255);
        [Tooltip("Cash on its own line under a small day and debt line, for a wallet card.")]
        [SerializeField] private bool twoLineCash;
        private const int ResultsPerPage = 5;
        private static readonly string[] DayPhaseNames = { "아침", "점심", "오후", "저녁 · 곧 마감", "출발 전", "영업 종료 / 마지막 배달", "오늘 영업 종료" };
        private int page;
        private int lastDayPhase = -1;
        private int lastOrderSeconds = -1;
        private bool lastLate;

        private static void PlayResultClick() => AudioManager.Instance?.PlaySFX("ui_click");
        private static void PlayNextDayClick() => AudioManager.Instance?.PlaySFX("title_start_click");

        private void Awake()
        {
            BuildReceipt();
            foreach (var button in new[] { previousPage, nextPage, backToTitle, buyInline, repay })
                if (button != null) button.onClick.AddListener(PlayResultClick);
            previousPage.onClick.AddListener(() => ChangePage(-1));
            nextPage.onClick.AddListener(() => ChangePage(1));

            // 정산을 마치는 두 버튼 모두 세션이 다음 날을 저장한 뒤 씬을 전환한다.
            backToTitle.onClick.AddListener(session.SaveAndLeaveToTitle);
            replay.onClick.AddListener(PlayNextDayClick);
            replay.onClick.AddListener(session.ContinueToNextDay);
            // The old shop button opens the growth tree window.
            if (buyInline != null) buyInline.onClick.AddListener(OpenGrowthWindow);
            if (repay != null) repay.onClick.AddListener(() => session.TryRepayDebt());
        }
        private void OnEnable() { session.Changed += Refresh; GrowthCallouts.Shown += ShowCallout; Refresh(); }
        private void OnDisable() { session.Changed -= Refresh; GrowthCallouts.Shown -= ShowCallout; ClearCallouts(); ReleaseVehicleTurntable(); ReleaseInlineThumbnail(); }
        private void Update()
        {
            RefreshClocks();
            RefreshSkillHud();
            RefreshVehicleKey();
            RefreshReceipt();
            UpdateVehicleTurntable();
            // The window follows a resized screen while it is open.
            if (IsGrowthWindowOpen) { FitGrowthWindow(); AnimateVehicleNewTag(); }
        }

        private void Refresh()
        {
            lastDayPhase = lastOrderSeconds = -1;
            // Paying the debt off leaves the receipt as it is while it drops away; the card opens when that scene is over.
            if (!session.IsPayoff) settlementPanel.SetActive(session.IsSettled && !session.IsEnding);
            var run = session.Progress;
            long cash = session.IsSettled ? run.Cash : run.Cash + session.Cash;
            string day = $"{run.Day}일차{(!session.IsSettled && session.TodayVehicleTier > 0 ? " · " + session.VehicleName(session.TodayVehicleTier) : "")}";
            if (run.IsEndless) day = $"무한 {run.EndlessDay}일차";
            string debtLabel = run.IsEndless ? $"오늘 갚을 빚 {run.EndlessDue:N0}원" : $"빚 {run.Debt:N0}원";
            cashLabel.text = twoLineCash ? $"<size=72%>{day} · {debtLabel}</size>\n{cash:N0}원"
                : $"{day} · 보유 {cash:N0}원 · {debtLabel}";
            cashLabel.text += $" · 별 {run.Stars:N0}개";
            RefreshClocks();
            if (session.IsSettled && !session.IsPayoff) RefreshSettlement();
            RefreshGrowth();
        }

        private void RefreshClocks()
        {
            float progress = (float)session.DayProgress;
            int phase = session.IsSettled ? 6 : session.DayPhase == WorkDayPhase.Overtime ? 5 : !session.HasDayStarted ? 4 : Mathf.Min(3, (int)(progress * 4f));
            // The sun travels from the left (morning) to the right (evening); after closing the dial turns to dusk.
            if (sundial != null) sundial.Show(progress, phase >= 5, phase == 3);
            if (phase != lastDayPhase)
            {
                dayClock.text = DayPhaseNames[phase];
                dayClock.color = phase == 3 || phase == 5 ? closingPhaseColor : phaseColor;
                lastDayPhase = phase;
            }
            bool late = session.IsOrderLate;
            bool waiting = session.ActiveOrder != null && !session.HasPickedUp;
            int order = session.ActiveOrder == null ? -2 : (int)Math.Ceiling(late ? session.OrderOverdueSeconds : session.OrderRemainingSeconds);
            if (order != lastOrderSeconds || late != lastLate)
            {
                orderClock.text = session.ActiveOrder == null ? "주문 대기" : waiting ? "수령 전 · 제한 " + FormatTime(order) : (late ? "지각 +" : "주문 ") + FormatTime(order);
                orderClock.color = late ? lateColor : orderColor;
                lastOrderSeconds = order; lastLate = late;
            }
        }

        private void ChangePage(int direction)
        {
            page = Mathf.Clamp(page + direction, 0, Mathf.Max(0, (session.Results.Count - 1) / ResultsPerPage));
            RefreshSettlement();
        }
        private void RefreshSettlement()
        {
            var run = session.Progress;
            if (run.IsEnded && !session.IsEnding) { ShowEnding(run); return; }
            if (heading != null) heading.text = run.IsEndless ? $"무한 {run.EndlessDay}일차 정산" : $"{run.Day}일차 배달 정산";
            RefreshLedger(run);
            string active = FormatTime((int)Math.Ceiling(session.SettlementElapsedSeconds));
            summary.text = receiptPaper != null
                ? $"총 {session.CompletedCount}건 · 정시 {session.OnTimeCount}건 · 지각 {session.LateCount}건 · 활동 {active}"
                : $"총 {session.CompletedCount}건  ·  정시 {session.OnTimeCount}건  ·  지각 {session.LateCount}건\n"
                + $"오늘 수익 {session.Cash:N0}원  /  활동 {active}";
            int pages = Mathf.Max(1, (session.Results.Count + ResultsPerPage - 1) / ResultsPerPage);
            page = Mathf.Clamp(page, 0, pages - 1);
            var text = new StringBuilder();
            int start = page * ResultsPerPage;
            int end = Mathf.Min(start + ResultsPerPage, session.Results.Count);
            bool cartoon = cartoonRows.Length == ResultsPerPage;
            if (cartoon)
                for (int i = 0; i < cartoonRows.Length; i++) cartoonRows[i].SetActive(start + i < end);
            for (int i = start; i < end; i++)
            {
                var result = session.Results[i];
                if (cartoon)
                {
                    int row = i - start;
                    if (cartoonNumbers.Length == ResultsPerPage) cartoonNumbers[row].text = (i + 1).ToString("00");
                    cartoonRoutes[row].text = $"{result.Restaurant} → {result.Customer}";
                    cartoonMetadata[row].text = $"#{result.Number:000} · {(result.WasLate ? "지각" : "정시")} · 소요 {FormatTime((int)Math.Ceiling(result.DurationSeconds))}";
                    cartoonRewards[row].text = $"+{result.Reward:N0}원";
                    cartoonMetadata[row].text += $" · 별 +{result.Stars}";
                    cartoonMetadata[row].color = result.WasLate ? LateInk : CartoonUiStyle.Muted;
                }
                text.Append($"#{result.Number:000}  {result.Restaurant} → {result.Customer}\n");
                text.Append($"{(result.WasLate ? "지각" : "정시")}  ·  소요 {FormatTime((int)Math.Ceiling(result.DurationSeconds))}  ·  +{result.Reward:N0}원\n");
                if (i < end - 1) text.Append('\n');
            }
            deliveries.text = session.Results.Count == 0 ? "오늘 완료한 배달이 없습니다.\n다음 도전에서는 주문을 수락해 보세요." : text.ToString();
            deliveries.gameObject.SetActive(!cartoon || session.Results.Count == 0);
            pageLabel.text = $"{page + 1} / {pages}";
            previousPage.interactable = page > 0;
            nextPage.interactable = page + 1 < pages;
        }
        private void RefreshLedger(RunProgress run)
        {
            var economy = session.Economy;
            bool hasEconomy = economy != null;
            if (ledger != null)
            {
                var text = new StringBuilder();
                if (cartoonIncome != null) cartoonIncome.text = $"+{session.Cash:N0}원";
                else text.Append($"오늘 수익  +{session.Cash:N0}원\n");
                if (run.IsEndless) text.Append($"오늘 자동 상환  -{run.EndlessPaid:N0}원\n");
                else text.Append($"생활비  -{run.LivingCostPaid:N0}원\n");
                if (run.DebtAddedToday > 0) text.Append($"<color=#994D40>생활비 부족분 빚으로  +{run.DebtAddedToday:N0}원</color>\n");
                text.Append($"\n별 {run.Stars:N0}개 (오늘 +{session.StarsToday})\n보유 현금  {run.Cash:N0}원\n");
                if (!run.IsEndless) text.Append($"남은 빚  {run.Debt:N0}원");
                else if (run.IsEnded) text.Append($"부족액  {run.EndlessShortfall:N0}원");
                else if (repay == null) text.Append($"내일 갚을 빚  {session.NextEndlessDue:N0}원");
                ledger.text = text.ToString();
                if (ledgerNames != null) RefreshReceiptLedger(run);
            }
            if (buyInline != null)
            {
                buyInline.gameObject.SetActive(hasEconomy);
                if (hasEconomy)
                {
                    buyInline.interactable = true;
                    SetLabel(buyInline, "특성 트리 · 탈것");
                }
            }
            if (repay != null)
            {
                if (run.IsEndless)
                {
                    // In endless mode this slot is a read-only estimate, not a repayment action.
                    repay.transition = UnityEngine.UI.Selectable.Transition.None;
                    repay.interactable = false;
                    if (repay.targetGraphic != null)
                    {
                        repay.targetGraphic.color = CartoonUiStyle.SoftPaper;
                        repay.targetGraphic.raycastTarget = false;
                    }
                    repay.gameObject.SetActive(!run.IsEnded);
                    SetLabel(repay, $"내일 갚을 빚 · {session.NextEndlessDue:N0}원");
                }
                else
                {
                    repay.gameObject.SetActive(hasEconomy && run.Debt > 0);
                    repay.interactable = run.CanRepay;
                    SetLabel(repay, run.CanRepay ? $"빚 {run.Debt:N0}원 한 번에 갚기" : $"빚 갚기  ({run.Debt - run.Cash:N0}원 부족)");
                }
            }
            replay.gameObject.SetActive(true);
            SetLabel(replay, run.IsEndless ? $"다음 날  (무한 {run.EndlessDay + 1}일차)" : $"다음 날  ({run.Day + 1}일차)");
            SetLabel(backToTitle, "저장하고 타이틀로");
        }

        private void ShowEnding(RunProgress run)
        {
            bool failed = run.IsEndless;
            bool existingEndless = !failed && RunProgress.HasEndlessSave;
            if (heading != null) heading.text = failed ? "게임 오버" : "빚을 모두 갚았습니다!";
            summary.text = failed ? "오늘 빚을 다 갚지 못했어요." : $"{run.Day}일 동안 배달해 빚을 청산했습니다.";
            deliveries.text = failed
                ? (cartoonCard != null ? $"무한모드 배달 {run.EndlessDeliveries:N0}건"
                    : $"부족액 {run.EndlessShortfall:N0}원\n버틴 일수 {run.EndlessDay - 1:N0}일\n배달 {run.EndlessDeliveries:N0}건")
                : cartoonCard != null ? (existingEndless ? "무한모드 기록은 타이틀에서 이어 할 수 있어요." : "수고하셨습니다.")
                    : $"누적 배달 {run.TotalDeliveries}건\n남은 현금 {run.Cash:N0}원\n\n수고하셨습니다.";
            if (ledger != null) ledger.text = "";
            if (ledgerNames != null) ledgerNames.text = "";
            if (receiptPaper != null) receiptPaper.ShowRules = false;
            if (buyInline != null) buyInline.gameObject.SetActive(false);
            if (repay != null) repay.gameObject.SetActive(false);
            bool canStartEndless = session.CanStartEndless;
            replay.gameObject.SetActive(canStartEndless);
            if (canStartEndless) SetLabel(replay, "무한모드 시작");
            previousPage.gameObject.SetActive(false);
            nextPage.gameObject.SetActive(false);
            pageLabel.text = "";
            SetLabel(backToTitle, "타이틀로");
            if (cartoonCard != null)
            {
                cartoonLedgerPanel.SetActive(false);
                cartoonResultsPanel.SetActive(false);
                if (cartoonEndingMark != null) cartoonEndingMark.SetActive(false); // The paid stamp takes its place.
                var kicker = cartoonCard.Find("CartoonKicker");
                if (kicker != null) kicker.gameObject.SetActive(false);
                heading.alignment = summary.alignment = deliveries.alignment = TextAlignmentOptions.Center;
                deliveries.transform.SetParent(cartoonCard, false);
                deliveries.gameObject.SetActive(true);
                LayOutEnding(run);
                // Bottom-anchored: the note ends at y=444 from the top, then buttons occupy 468–526 and 546–596.
                // Leave room for the mint button's outline and shadow within the 20px inter-button gap.
                StyleEndingButton(backToTitle, 54f, 50f, 24f, canStartEndless ? CartoonUiStyle.Paper : CartoonUiStyle.Mint);
                if (canStartEndless) StyleEndingButton(replay, 124f, 58f, 28f, CartoonUiStyle.Mint);
            }
        }

        private static void StyleEndingButton(UnityEngine.UI.Button button, float bottom, float height, float fontSize, Color color)
        {
            CartoonUiStyle.Box((RectTransform)button.transform, new Vector2(.5f, 0f), new Vector2(0f, bottom), new Vector2(450f, height));
            if (button.targetGraphic != null) button.targetGraphic.color = color;
            if (button.GetComponentInChildren<TMP_Text>(true) is TMP_Text label)
            {
                label.fontSize = label.fontSizeMax = fontSize;
                label.fontSizeMin = 20f;
            }
        }

        private static void SetLabel(UnityEngine.UI.Button button, string text)
        {
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null && label.text != text) label.text = text;
        }

        private static string FormatTime(int seconds) => $"{Mathf.Max(0, seconds) / 60:00}:{Mathf.Max(0, seconds) % 60:00}";
    }
}
