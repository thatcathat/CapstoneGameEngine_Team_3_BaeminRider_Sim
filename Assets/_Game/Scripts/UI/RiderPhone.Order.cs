using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace DeliveryRider
{
    // The current order on the phone (Tab during a delivery, 2026-11-29): the two steps with the one in hand marked,
    // the map with the shop, the customer, any other target (dropped food, a thief) and the rider, then the pay, the
    // distance to the target and the time limit. Time keeps running and the rider keeps riding while it is up, so
    // nothing on it is clicked; Tab or Esc puts it down.
    public sealed partial class RiderPhone
    {
        [Header("Order screen (Tab during a delivery)")]
        [Tooltip("Share of the riding motion (camera, stride, jumps) the phone still shows while held up on the order.")]
        [SerializeField, Range(0f, 1f)] private float orderViewMotion = 0.35f;

        private static readonly Color DoneGray = new Color32(218, 231, 206, 255);
        private RectTransform orderPanel, orderMap;
        private TMP_Text orderTitle, orderPay, orderDistance, orderClock;
        private Image clockChip;
        private OrderStep pickupStep, deliverStep;

        private sealed class OrderStep
        {
            public Image dot;
            public TMP_Text number, title, detail;
        }

        private void BuildOrder()
        {
            orderPanel = Rect("Order", screenRoot);
            Place(orderPanel, Vector2.zero, Vector2.one, new Vector2(18f, 18f), new Vector2(-18f, -222f));
            orderTitle = Label("Title", orderPanel, 22f, Ink, true, TextAlignmentOptions.MidlineLeft);
            Place(orderTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(4f, -40f), new Vector2(-136f, 0f));
            var down = Label("PutDown", orderPanel, 14f, Muted, false, TextAlignmentOptions.MidlineRight);
            down.text = "Tab 으로 내리기";
            Place(down.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-136f, -40f), Vector2.zero);

            var steps = Panel("Steps", orderPanel, SoftGray, 20f);
            Place(steps.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -152f), new Vector2(0f, -48f));
            pickupStep = MakeStep(steps.rectTransform, 0, "1");
            deliverStep = MakeStep(steps.rectTransform, 1, "2");

            var mapCard = Panel("MapCard", orderPanel, SoftGray, 20f);
            Place(mapCard.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -162f - MapHeight), new Vector2(0f, -162f));
            orderMap = MapPicture(mapCard.rectTransform);
            // The same map surface handles live order, recovery and rider pins.

            float infoTop = 162f + MapHeight + 10f;
            var info = Panel("Info", orderPanel, SoftGray, 20f);
            Place(info.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -infoTop - 120f), new Vector2(0f, -infoTop));
            orderPay = Label("Pay", info.rectTransform, 26f, Ink, true, TextAlignmentOptions.TopLeft);
            Place(orderPay.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -56f), new Vector2(-16f, -12f));
            orderDistance = Label("Distance", info.rectTransform, 15f, Muted, false, TextAlignmentOptions.MidlineLeft);
            Place(orderDistance.rectTransform, new Vector2(0f, 0f), new Vector2(0.62f, 0f), new Vector2(16f, 14f), new Vector2(0f, 54f));
            clockChip = Panel("ClockChip", info.rectTransform, Mint, 18f);
            Place(clockChip.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-150f, 14f), new Vector2(-16f, 54f));
            orderClock = Label("Clock", clockChip.rectTransform, 18f, Ink, true, TextAlignmentOptions.Center);
            Stretch(orderClock.rectTransform, 2f);
        }

        private OrderStep MakeStep(RectTransform parent, int row, string number)
        {
            float top = 6f + row * 48f;
            var step = new OrderStep { dot = Panel("Dot" + number, parent, Mint, 15f) };
            Place(step.dot.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -top - 36f), new Vector2(46f, -top - 4f));
            step.number = Label("Number", step.dot.rectTransform, 16f, Ink, true, TextAlignmentOptions.Center);
            step.number.text = number;
            Stretch(step.number.rectTransform, 0f);
            step.title = Label("Step" + number, parent, 17f, Ink, true, TextAlignmentOptions.TopLeft);
            Place(step.title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(58f, -top - 28f), new Vector2(-14f, -top));
            step.detail = Label("Detail" + number, parent, 13f, Muted, false, TextAlignmentOptions.TopLeft);
            Place(step.detail.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(58f, -top - 48f), new Vector2(-14f, -top - 24f));
            return step;
        }

        private (DeliveryOrderOffer order, DeliveryStage stage, bool recovering, bool chasing, string pickup, string destination, bool table)? shownOrderDetails;
        private (DeliveryOrderOffer order, DeliveryStage stage, bool fetching, bool chasing, Transform target, int meters)? shownOrderDistance;
        private (int mode, int seconds, float limit)? shownOrderTimer;
        private int orderTimerColor = -1;

        private void RefreshOrder()
        {
            bool open = session.IsOrderViewOpen;
            if (orderPanel.gameObject.activeSelf != open) orderPanel.gameObject.SetActive(open);
            if (!open)
            {
                shownOrderDetails = null; shownOrderDistance = null; shownOrderTimer = null; orderTimerColor = -1;
                return;
            }
            var order = session.ActiveOrder;
            if (order == null) return;
            var stage = session.Stage;
            bool fetching = stage == DeliveryStage.Pickup || session.IsRecoveringFood && !session.IsChasingFood;
            var details = (order, stage, session.IsRecoveringFood, session.IsChasingFood,
                session.RouteTable != null ? session.RouteTable.ZoneName(order.PickupZone) : null,
                session.RouteTable != null ? session.RouteTable.ZoneName(order.DestinationZone) : null, session.RouteTable != null);
            if (shownOrderDetails != details)
            {
                shownOrderDetails = details;
                orderTitle.text = $"배달 중 #{order.Number:000} · {order.FoodName}";

                pickupStep.title.text = session.IsRecoveringFood && !session.IsChasingFood ? $"{order.RestaurantName}에서 다시 받기" : $"{order.RestaurantName}에서 음식 받기";
                pickupStep.detail.text = fetching ? $"{ZoneLabel(order.PickupZone)} · 가게에 가면 자동으로 받아요" : "받았어요";
                deliverStep.title.text = $"{order.CustomerName}님에게 전달";
                deliverStep.detail.text = stage == DeliveryStage.FoodDropped ? "떨어진 음식에 닿으면 다시 주워요"
                    : session.IsChasingFood ? "도둑을 쳐서 음식을 되찾아요"
                    : $"{ZoneLabel(order.DestinationZone)} · 주먹으로 쳐서 전달";
                MarkStep(pickupStep, fetching ? StepState.Current : StepState.Done);
                MarkStep(deliverStep, fetching ? StepState.Next : StepState.Current);

                orderPay.text = $"{order.OnTimeReward:N0}원 <size=60%><color=#6B7278>  지각 {order.LateReward:N0}원</color></size>";
            }
            int meters = Mathf.RoundToInt(session.TargetDistance);
            var distance = (order, stage, fetching, session.IsChasingFood, session.Target, meters);
            if (shownOrderDistance != distance)
            {
                shownOrderDistance = distance;
                string goal = fetching ? "가게" : stage == DeliveryStage.FoodDropped ? "음식" : session.IsChasingFood ? "도둑" : "손님";
                orderDistance.text = $"{goal}까지 {meters}m";
            }
            RefreshTimer(orderClock, clockChip, CartoonUiStyle.Paper, ref shownOrderTimer, ref orderTimerColor);
        }

        private enum StepState { Done, Current, Next }

        private static void MarkStep(OrderStep step, StepState state)
        {
            step.dot.color = state == StepState.Current ? Mint : state == StepState.Done ? DoneGray : Color.white;
            step.number.color = state == StepState.Current ? Ink : Muted;
            step.title.color = state == StepState.Current ? Ink : Muted;
        }
    }
}
