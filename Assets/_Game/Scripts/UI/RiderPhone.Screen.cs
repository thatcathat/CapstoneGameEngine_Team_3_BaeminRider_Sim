using UnityEngine;

namespace DeliveryRider
{
    // What the visible top of the phone says. The arrow points at the session's current target (the shop, the
    // customer, dropped food or a thief) relative to where the camera looks, so it turns as the camera turns.
    public sealed partial class RiderPhone
    {
        // Nullable snapshots distinguish first display from valid zero values.
        private (int day, long cash)? shownWallet;
        private (bool endless, long amount, bool highlighted)? shownDebt;
        private bool endlessDebtHintPending;
        private float endlessDebtHintUntil;
        internal void HighlightEndlessDebtOnce() => endlessDebtHintPending = true;
        private long? shownStars;
        private (long cash, int count)? shownToday;
        private DeliveryOrderOffer screenOrder;
        private (DeliveryOrderOffer order, DeliveryStage stage, bool chasing, Transform target, int meters, string zone, bool table)? shownNavigation;
        private (int mode, int seconds, float limit)? shownScreenTimer;
        private int screenTimerColor = -1;

        private void InvalidatePhoneText()
        {
            shownWallet = null; shownDebt = null; shownStars = null; shownToday = null;
            screenOrder = null; shownNavigation = null;
            shownScreenTimer = null; screenTimerColor = -1;
            shownOrderDetails = null; shownOrderDistance = null; shownOrderTimer = null; orderTimerColor = -1;
            shownMapDetails = null; shownMapDistance = null; shownMapTimer = null; zonesDay = -1;
            shownCallCount = -1;
            foreach (var call in calls) if (call != null) call.shownOffer = null;
        }

        private void RefreshScreen()
        {
            var run = session.Progress;
            if (run != null)
            {
                long cash = session.IsSettled ? run.Cash : run.Cash + session.Cash;
                if (shownWallet != (run.Day, cash))
                {
                    shownWallet = (run.Day, cash);
                    if (callWalletDay != null)
                    {
                        callWalletDay.text = $"{run.Day}일차";
                        callWalletCash.text = $"<size=81%><color=#C9D6CD>보유</color></size> {cash:N0}원";
                    }
                    if (orderWalletDay != null)
                    {
                        orderWalletDay.text = $"{run.Day}일차";
                        orderWalletCash.text = $"<size=81%><color=#C9D6CD>보유</color></size> {cash:N0}원";
                    }
                    if (mapWalletDay != null)
                    {
                        mapWalletDay.text = $"{run.Day}일차";
                        mapWalletCash.text = $"<size=81%><color=#C9D6CD>보유</color></size> {cash:N0}원";
                    }
                    statusLeft.text = $"{run.Day}일차 · 보유 {cash:N0}원";
                }
                // The stars (growth points) share the line with the debt (Tab phone top row, growth-tree 86e4118).
                if (endlessDebtHintPending && (session.IsCallOpen || session.IsOrderViewOpen || session.IsMapOpen))
                {
                    endlessDebtHintPending = false;
                    endlessDebtHintUntil = Time.unscaledTime + 2.5f;
                }
                bool highlighted = run.IsEndless && Time.unscaledTime < endlessDebtHintUntil;
                var debt = (run.IsEndless, run.DisplayedDebt, highlighted);
                if (shownDebt != debt || shownStars != run.Stars)
                {
                    shownDebt = debt;
                    shownStars = run.Stars;
                    string label = run.IsEndless ? "오늘 빚" : "빚";
                    string wallet = $"<size=81%>{label}</size> {run.DisplayedDebt:N0}원";
                    if (highlighted) wallet = "<color=#FFE083>" + wallet + "</color>";
                    if (callWalletDebt != null) callWalletDebt.text = wallet;
                    if (orderWalletDebt != null) orderWalletDebt.text = wallet;
                    if (mapWalletDebt != null) mapWalletDebt.text = wallet;
                    foreach (var stars in walletStars) stars.text = $"★ {run.Stars:N0}";
                    statusRight.text = $"별 {run.Stars:N0}개 · {label} {run.DisplayedDebt:N0}원";
                }
            }
            if (shownToday != (session.Cash, session.CompletedCount))
            {
                shownToday = (session.Cash, session.CompletedCount);
                headerRight.text = $"오늘 {session.Cash:N0}원 · {session.CompletedCount}건";

            }
            var order = session.ActiveOrder;
            var target = session.Target;
            bool pointing = order != null && target != null;
            arrowBox.color = pointing ? Mint : SoftGray;
            arrowText.text = pointing ? "▲" : "!";
            arrowGlyph.localRotation = pointing ? Quaternion.Euler(0f, 0f, -TargetBearing(target.position)) : Quaternion.identity;

            if (order == null)
            {
                title.text = session.IsSettled ? "오늘 영업 끝"
                    : session.DayPhase == WorkDayPhase.Overtime ? "영업 종료"
                    : session.CanOpenCall ? "새 콜 대기 중" : "콜 없음";
                subtitle.text = session.CanOpenCall ? "Tab 을 눌러 콜 확인" : "";
                // No order, no chip: the time left in the day is the sundial's, and only abstractly.
                screenOrder = null; shownNavigation = null; shownScreenTimer = null; screenTimerColor = -1;
                if (timerChip.gameObject.activeSelf) timerChip.gameObject.SetActive(false);
                return;
            }

            int meters = Mathf.RoundToInt(session.TargetDistance);
            if (screenOrder != order)
            {
                screenOrder = order;
                title.text = $"{order.RestaurantName} → {order.CustomerName}님";
            }
            // Offers are immutable, but route-table zone names can be edited.
            string zoneName = session.RouteTable != null ? session.RouteTable.ZoneName(order.DestinationZone) : null;
            var navigation = (order, session.Stage, session.IsChasingFood, target, meters, zoneName, session.RouteTable != null);
            if (shownNavigation != navigation)
            {
                shownNavigation = navigation;
                string place = order.DestinationZone != null && session.RouteTable != null
                    ? $"{order.DestinationZone} {zoneName}" : order.CustomerName + "님";
                subtitle.text = session.Stage switch
                {
                    DeliveryStage.Pickup => $"가게까지 {meters}m · 음식 받기",
                    DeliveryStage.FoodDropped => $"떨어진 음식 {meters}m · 닿으면 회수",
                    DeliveryStage.FoodLost => session.IsChasingFood ? $"도둑 {meters}m · 쳐서 되찾기" : $"가게까지 {meters}m · 다시 받기",
                    _ => $"{place} · {meters}m",
                };
            }
            RefreshTimer(timerText, timerChip, SoftGray, ref shownScreenTimer, ref screenTimerColor);
        }

        // Compare displayed seconds before formatting; colour uses the original unrounded threshold.
        private void RefreshTimer(TMPro.TMP_Text label, UnityEngine.UI.Image chip, Color beforePickup,
            ref (int mode, int seconds, float limit)? shown, ref int shownColor)
        {
            var order = session.ActiveOrder;
            int mode = !session.HasPickedUp ? 0 : session.IsOrderLate ? 2 : 1;
            double seconds = mode == 2 ? session.OrderOverdueSeconds : session.OrderRemainingSeconds;
            int whole = mode == 0 ? 0 : Mathf.CeilToInt((float)System.Math.Max(0d, seconds));
            var value = (mode, whole, mode == 0 ? order.TimeLimitSeconds : 0f);
            if (shown != value)
            {
                shown = value;
                label.text = mode == 0 ? $"제한 {order.TimeLimitSeconds:0}초"
                    : mode == 2 ? "지각 +" + Clock(whole) : Clock(whole);
            }
            int color = mode == 0 ? 0 : mode == 2 ? 3 : seconds <= 20d ? 2 : 1;
            if (shownColor != color)
            {
                shownColor = color;
                label.color = Ink;
                chip.color = color == 0 ? beforePickup : color == 3 ? Red : color == 2 ? Orange : Mint;
            }
            if (!chip.gameObject.activeSelf) chip.gameObject.SetActive(true);
        }

        // The pause receipt's name for the time of day, from the share of the working day gone.
        internal static string PhaseName(float share, bool started)
            => !started ? "출발 전" : share < 0.25f ? "아침" : share < 0.5f ? "점심" : share < 0.75f ? "오후" : share < 1f ? "저녁" : "영업 종료";

        // Degrees from the camera's flat forward to the target, positive to the right.
        private float TargetBearing(Vector3 target)
        {
            var view = worldCamera != null ? worldCamera.transform : session.Player;
            if (view == null || session.Player == null) return 0f;
            var forward = Vector3.ProjectOnPlane(view.forward, Vector3.up);
            var toTarget = Vector3.ProjectOnPlane(target - session.Player.position, Vector3.up);
            if (forward.sqrMagnitude < 1e-6f || toTarget.sqrMagnitude < 1e-6f) return 0f;
            return Vector3.SignedAngle(forward, toTarget, Vector3.up);
        }

        private static string Clock(double seconds)
        {
            int whole = Mathf.CeilToInt((float)System.Math.Max(0d, seconds));
            return $"{whole / 60}:{whole % 60:00}";
        }
    }
}
