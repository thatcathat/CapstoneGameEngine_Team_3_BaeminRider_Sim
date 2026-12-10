using UnityEngine;

namespace DeliveryRider
{
    // 도둑 잡기 1: a yellow ball over the pigeon or thief carrying the stolen food, so it can be found and punched. It
    // removes itself once that thief is no longer the one being chased.
    public sealed class ThiefMarker : MonoBehaviour
    {
        private const float Size = 0.55f, Height = 1.1f;
        private DeliverySession session;
        private Transform thief;

        public static ThiefMarker Attach(DeliverySession owner, Transform target)
        {
            var existing = target.GetComponentInChildren<ThiefMarker>(true);
            if (existing != null) Destroy(existing.gameObject);
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "ThiefMarker";
            Destroy(ball.GetComponent<Collider>());
            ball.layer = target.gameObject.layer;
            ball.transform.SetParent(target, false);
            var scale = target.lossyScale;
            ball.transform.localPosition = new Vector3(0f, Height / Mathf.Max(0.001f, Mathf.Abs(scale.y)), 0f);
            ball.transform.localScale = new Vector3(Size / Mathf.Max(0.001f, Mathf.Abs(scale.x)),
                Size / Mathf.Max(0.001f, Mathf.Abs(scale.y)), Size / Mathf.Max(0.001f, Mathf.Abs(scale.z)));
            var look = ball.GetComponent<Renderer>();
            look.material.color = new Color(1f, 0.82f, 0.1f);
            look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var marker = ball.AddComponent<ThiefMarker>();
            marker.session = owner;
            marker.thief = target;
            // The street is drawn bent (CurvedWorld); keep the ball over the bent thief.
            ball.AddComponent<CurvedWorldFollower>();
            return marker;
        }

        private void LateUpdate()
        {
            if (session == null || thief == null || !session.IsChasingFood || session.Target != thief) Destroy(gameObject);
        }
    }
}
