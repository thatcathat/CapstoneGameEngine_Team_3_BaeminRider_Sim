using TMPro;
using UnityEngine;

namespace DeliveryRider
{
    public sealed class DestinationGuide : MonoBehaviour
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private Camera view;
        [SerializeField] private RectTransform indicator;
        [SerializeField] private RectTransform arrow;
        [SerializeField] private TMP_Text distanceLabel;
        [SerializeField] private Transform beacon;
        [SerializeField] private LineRenderer ring;
        [SerializeField] private TMP_Text beaconLabel;
        [Tooltip("The moving-truck event; while it runs a second marker in the same style points at the truck, then the bed.")]
        [SerializeField] private MovingTruckEvent truckEvent;
        [Tooltip("The ground ring and its words show only this close to the target, in metres. Farther off, the arrow bubble by the rider points the way (RiderPhone.Arrow.cs).")]
        [SerializeField, Min(0f)] private float ringDistance = 20f;
        private int previousMeters = -1;
        private DeliveryStage previousStage;
        private bool previousChasing;
        private readonly RaycastHit[] groundHits = new RaycastHit[8];
        private static readonly Color TruckColor = new Color32(226, 87, 59, 235);
        private RectTransform truckIndicator, truckArrow;
        private TMP_Text truckLabel;
        private int truckMeters = -1;
        private string truckName;

        private void LateUpdate()
        {
            UpdateDelivery();
            UpdateTruck();
        }

        private void UpdateDelivery()
        {
            var target = session.Target;
            // The screen marker over the target is off (user decision 2026-12-01): the arrow bubble by the rider shows
            // the way, and the ring only shows close by, to find the spot. The marker stays in the scene, hidden, as
            // the truck marker's template.
            indicator.gameObject.SetActive(false);
            bool visible = target != null && session.TargetDistance <= ringDistance;
            beacon.gameObject.SetActive(visible);
            if (!visible) return;
            // The ring and label are not drawn with the curved shader, so the whole beacon follows the bent ground.
            var ground = GroundBelow(target.position) + Vector3.up * 0.08f;
            beacon.SetPositionAndRotation(CurvedWorld.Bend(ground), CurvedWorld.Tilt(ground));
            int meters = Mathf.CeilToInt(session.TargetDistance);
            if (meters != previousMeters || previousStage != session.Stage || previousChasing != session.IsChasingFood)
            {
                bool pickup = session.Stage == DeliveryStage.Pickup || (session.IsRecoveringFood && !session.IsChasingFood);
                var color = session.IsChasingFood ? new Color32(211, 132, 255, 255) : pickup ? new Color32(255, 191, 64, 255) : new Color32(40, 197, 177, 255);
                bool dropped = session.Stage == DeliveryStage.FoodDropped;
                ring.startColor = ring.endColor = color;
                beaconLabel.color = color;
                beaconLabel.text = dropped ? "닿아서 음식 회수" : session.IsChasingFood ? "주먹으로 쳐서 음식 회수" : session.IsRecoveringFood ? "여기서 음식 다시 받기" : pickup ? "여기서 음식 수령" : "주먹으로 쳐서 전달";
                previousMeters = meters; previousStage = session.Stage;
                previousChasing = session.IsChasingFood;
            }
        }

        // The truck has no ground ring: it keeps moving, so only the screen marker follows it.
        private void UpdateTruck()
        {
            if (truckEvent == null) return;
            var target = truckEvent.GuideTarget;
            bool show = target != null && !session.IsMapOpen && !session.IsPaused && !session.IsSettled;
            if (truckIndicator == null)
            {
                if (!show) return;
                BuildTruckIndicator();
            }
            truckIndicator.gameObject.SetActive(show);
            if (!show) return;
            Place(truckIndicator, truckArrow, target.position + Vector3.up * truckEvent.GuideHeight);
            int meters = Mathf.CeilToInt(Vector3.Distance(session.Player.position, target.position));
            string label = truckEvent.GuideLabel;
            if (meters == truckMeters && label == truckName) return;
            truckLabel.text = $"{label} {meters}m";
            truckMeters = meters;
            truckName = label;
        }

        // A copy of the delivery marker, so size, arrow and font match; only the card colour differs.
        private void BuildTruckIndicator()
        {
            truckIndicator = Instantiate(indicator, indicator.parent, false);
            truckIndicator.name = "TruckIndicator";
            truckArrow = (RectTransform)FindCopy(truckIndicator, arrow);
            truckLabel = FindCopy(truckIndicator, distanceLabel.transform).GetComponent<TMP_Text>();
            var card = truckIndicator.GetComponent<UnityEngine.UI.Graphic>();
            if (card != null) card.color = TruckColor;
            truckIndicator.gameObject.SetActive(false);
        }

        private Transform FindCopy(Transform copy, Transform original)
        {
            string path = original.name;
            for (var t = original.parent; t != null && t != indicator; t = t.parent) path = t.name + "/" + path;
            return copy.Find(path);
        }

        // On screen the marker sits over the point; off screen it rides the screen edge and its arrow points the way.
        private void Place(RectTransform marker, RectTransform pointer, Vector3 worldPoint)
        {
            var point = view.WorldToViewportPoint(CurvedWorld.Bend(worldPoint));
            var direction = new Vector2(point.x - 0.5f, point.y - 0.5f);
            if (point.z < 0) direction = -direction;
            bool offscreen = point.z < 0 || point.x < 0.06f || point.x > 0.94f || point.y < 0.2f || point.y > 0.79f;
            if (offscreen)
            {
                if (direction.sqrMagnitude < 0.0001f) direction = Vector2.down;
                float scaleX = Mathf.Abs(direction.x) < 0.0001f ? float.MaxValue : 0.44f / Mathf.Abs(direction.x);
                float scaleY = Mathf.Abs(direction.y) < 0.0001f ? float.MaxValue : (direction.y > 0 ? 0.29f : 0.3f) / Mathf.Abs(direction.y);
                direction *= Mathf.Min(scaleX, scaleY);
                point.x = 0.5f + direction.x; point.y = 0.5f + direction.y;
            }
            marker.anchorMin = marker.anchorMax = new Vector2(point.x, point.y);
            pointer.localRotation = offscreen ? Quaternion.Euler(0, 0, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f) : Quaternion.identity;
        }

        // The map is hilly, so the beacon sits on the static ground under the target (the recipient, a thief or a
        // shop point), skipping moving bodies such as the recipient and the thief themselves.
        private Vector3 GroundBelow(Vector3 point)
        {
            int count = Physics.RaycastNonAlloc(point + Vector3.up * 2f, Vector3.down, groundHits, 30f, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            var ground = point;
            for (int i = 0; i < count; i++)
            {
                var hit = groundHits[i];
                if (hit.rigidbody != null || hit.distance >= nearest || hit.transform.IsChildOf(beacon)) continue;
                nearest = hit.distance;
                ground = hit.point;
            }
            return ground;
        }
    }
}
