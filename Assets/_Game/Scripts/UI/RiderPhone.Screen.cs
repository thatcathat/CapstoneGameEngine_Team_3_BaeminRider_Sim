using UnityEngine;

namespace DeliveryRider
{
    // What the visible top of the phone says. The arrow points at the session's current target (the shop, the
    // customer, dropped food or a thief) relative to where the camera looks, so it turns as the camera turns.
    public sealed partial class RiderPhone
    {
        private void RefreshScreen()
        {
            var run = session.Progress;
            if (run != null)
            {
                long cash = session.IsSettled ? run.Cash : run.Cash + session.Cash;
                statusLeft.text = $"{run.Day}일차 · 보유 {cash:N0}원";
                statusRight.text = $"별 {run.Stars:N0}개 · 빚 {run.Debt:N0}원";
            }
            headerRight.text = $"오늘 {session.Cash:N0}원 · {session.CompletedCount}건";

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
                timerChip.gameObject.SetActive(false);
                return;
            }

            int meters = Mathf.RoundToInt(session.TargetDistance);
            title.text = $"{order.RestaurantName} → {order.CustomerName}님";
            string place = order.DestinationZone != null && session.RouteTable != null
                ? $"{order.DestinationZone} {session.RouteTable.ZoneName(order.DestinationZone)}" : order.CustomerName + "님";
            subtitle.text = session.Stage switch
            {
                DeliveryStage.Pickup => $"가게까지 {meters}m · 음식 받기",
                DeliveryStage.FoodDropped => $"떨어진 음식 {meters}m · 닿으면 회수",
                DeliveryStage.FoodLost => session.IsChasingFood ? $"도둑 {meters}m · 쳐서 되찾기" : $"가게까지 {meters}m · 다시 받기",
                _ => $"{place} · {meters}m",
            };
            if (!session.HasPickedUp) Timer($"제한 {order.TimeLimitSeconds:0}초", SoftGray, Ink);
            else if (session.IsOrderLate) Timer("지각 +" + Clock(session.OrderOverdueSeconds), Red, Ink);
            else
            {
                double left = session.OrderRemainingSeconds;
                Timer(Clock(left), left <= 20d ? Orange : Mint, Ink);
            }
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

        private void Timer(string text, Color fill, Color ink)
        {
            timerChip.gameObject.SetActive(true);
            timerText.text = text;
            timerText.color = ink;
            timerChip.color = fill;
        }

        private static string Clock(double seconds)
        {
            int whole = Mathf.CeilToInt((float)System.Math.Max(0d, seconds));
            return $"{whole / 60}:{whole % 60:00}";
        }
    }
}
