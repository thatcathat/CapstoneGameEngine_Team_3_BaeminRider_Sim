using UnityEngine;

namespace DeliveryRider
{
    // List 98 "고장 난 음료 자판기" (pickup): a broken drinks machine at the road edge. When the rider comes near it
    // shudders and sprays cans out over the road. Each can the rider runs over is drunk on the spot for a few seconds
    // of extra speed; up to three stack, so weaving to collect them pays.
    public sealed class VendingCans : GroundEvent
    {
        [SerializeField] private Transform machine;
        [Tooltip("Each child is one can.")]
        [SerializeField] private Transform cans;
        [Header("Test values")]
        [SerializeField, Min(0.5f)] private float noticeRadius = 6f;
        [SerializeField, Min(0f)] private float shudderSeconds = 0.5f;
        [SerializeField, Min(0.01f)] private float canInterval = 0.12f;
        [SerializeField] private Vector2 throwDistance = new Vector2(1.5f, 5.5f);
        [SerializeField, Range(0f, 90f)] private float throwSpreadDegrees = 40f;
        [SerializeField, Min(0.1f)] private float flightSeconds = 0.6f;
        [SerializeField, Min(0f)] private float arcHeight = 1.3f;
        [SerializeField, Min(0.1f)] private float pickupRadius = 0.9f;
        [SerializeField, Min(1f)] private float canBoost = 1.15f;
        [SerializeField, Min(0.1f)] private float canBoostSeconds = 3f;
        [SerializeField, Min(1)] private int maximumStack = 3;
        [SerializeField, Min(1f)] private float canLifeSeconds = 14f;
        [SerializeField, Min(1f)] private float rearmSeconds = 25f;
        [SerializeField] private Vector3 slot = new Vector3(0f, 0.45f, 0.45f);

        private enum Phase { Ready, Shuddering, Spraying, Spent }
        private Phase phase;
        private float phaseAt;
        private Vector3[] from = new Vector3[0], to = new Vector3[0];
        private float[] launchedAt = new float[0];
        private int thrown, stack;
        private Vector3 machineRest;

        protected override void Begin()
        {
            if (machine != null) machineRest = machine.localPosition;
            int n = cans == null ? 0 : cans.childCount;
            from = new Vector3[n]; to = new Vector3[n]; launchedAt = new float[n];
            for (int i = 0; i < n; i++) cans.GetChild(i).gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!Ready) return;
            if (machine != null)
                machine.localPosition = machineRest + (phase == Phase.Shuddering || phase == Phase.Spraying
                    ? new Vector3(Mathf.Sin(Time.time * 70f) * 0.04f, 0f, Mathf.Cos(Time.time * 53f) * 0.03f) : Vector3.zero);
            for (int i = 0; i < thrown && i < launchedAt.Length; i++)
            {
                var can = cans.GetChild(i);
                if (!can.gameObject.activeSelf) continue;
                float t = (Time.time - launchedAt[i]) / flightSeconds;
                if (t < 1f)
                {
                    can.position = Vector3.Lerp(from[i], to[i], t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * arcHeight);
                    can.Rotate(720f * Time.deltaTime, 0f, 300f * Time.deltaTime, Space.Self);
                }
                else
                {
                    can.position = to[i];
                    can.rotation = Quaternion.LookRotation(transform.right, Vector3.up) * Quaternion.Euler(0f, 0f, 90f);
                }
            }
        }

        private void FixedUpdate()
        {
            if (!Running || cans == null) return;
            float t = Time.time - phaseAt;
            switch (phase)
            {
                case Phase.Ready:
                    if (CanStrike && RiderNear(transform.position, noticeRadius, 3f)) { Enter(Phase.Shuddering); Sound("cargo_throw", transform.position); }
                    break;
                case Phase.Shuddering:
                    if (t >= shudderSeconds) { thrown = 0; Enter(Phase.Spraying); Note("spraying cans"); }
                    break;
                case Phase.Spraying:
                    while (thrown < cans.childCount && Time.time - phaseAt >= thrown * canInterval) Throw(thrown++);
                    if (thrown >= cans.childCount) Enter(Phase.Spent);
                    break;
            }
            Collect();
            if (phase == Phase.Spent && t >= rearmSeconds && !RiderNear(transform.position, noticeRadius, 3f))
            {
                for (int i = 0; i < cans.childCount; i++) cans.GetChild(i).gameObject.SetActive(false);
                thrown = 0;
                Enter(Phase.Ready);
            }
        }

        private void Throw(int index)
        {
            var can = cans.GetChild(index);
            float yaw = Random.Range(-throwSpreadDegrees, throwSpreadDegrees);
            var direction = Quaternion.Euler(0f, yaw, 0f) * Flat(transform.forward).normalized;
            var landing = transform.position + direction * Random.Range(throwDistance.x, throwDistance.y);
            landing.y = FloorY(landing, transform.position.y) + 0.08f;
            from[index] = transform.TransformPoint(slot);
            to[index] = landing;
            launchedAt[index] = Time.time;
            can.position = from[index];
            can.gameObject.SetActive(true);
        }

        private void Collect()
        {
            for (int i = 0; i < thrown && i < launchedAt.Length; i++)
            {
                var can = cans.GetChild(i);
                if (!can.gameObject.activeSelf) continue;
                float age = Time.time - launchedAt[i];
                if (age >= canLifeSeconds) { can.gameObject.SetActive(false); continue; }
                if (age < flightSeconds * 0.7f || !RiderNear(can.position, pickupRadius, 1.5f) || rider.IsRecovering) continue;
                can.gameObject.SetActive(false);
                // Each stack slot is its own speed source, so up to maximumStack boosts multiply.
                var key = cans.GetChild(stack++ % Mathf.Min(maximumStack, cans.childCount));
                rider.SetVarietySpeed(key, canBoost, canBoostSeconds);
                Sound("food_recover", can.position);
                Note("drank a can");
            }
        }

        private void Enter(Phase value) { phase = value; phaseAt = Time.time; }
    }
}
