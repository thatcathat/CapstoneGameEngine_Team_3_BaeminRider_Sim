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
        [Tooltip("The ground ring and its words show only this close to the target, in metres. Farther off, the compass bar at the top of the screen points the way (CompassBar.cs).")]
        [SerializeField, Min(0f)] private float ringDistance = 20f;
        private int previousMeters = -1;
        private DeliveryStage previousStage;
        private bool previousChasing;
        private readonly RaycastHit[] groundHits = new RaycastHit[8];

        private void LateUpdate() => UpdateDelivery();

        private void UpdateDelivery()
        {
            var target = session.Target;
            // The screen marker over the target is off (user decision 2026-12-01): the compass bar shows the way
            // (2026-12-04), and the ring only shows close by, to find the spot. The marker stays in the scene, hidden.
            indicator.gameObject.SetActive(false);
            bool visible = session.HasPhone && target != null && session.TargetDistance <= ringDistance;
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
