using UnityEngine;

namespace DeliveryRider
{
    // Presentation only: the jetpack on the back while skill 3 flies (its nozzles burn), and the umbrella open in the
    // right hand while gliding. The umbrella's shaft stands up whatever the arm does (no umbrella arm clip yet).
    [DisallowMultipleComponent]
    public sealed class RiderSkillPropVisual : MonoBehaviour
    {
        [SerializeField] private RiderMotor motor;
        [SerializeField] private GameObject jetpack;
        [SerializeField] private Transform[] flames;
        [SerializeField] private GameObject umbrella;
        [SerializeField] private Transform umbrellaSocket;

        private Vector3[] flameScales;

        public bool Jetting => motor != null && motor.IsJetting;
        public bool Gliding => motor != null && motor.IsGliding;
        public bool JetpackShown => jetpack != null && jetpack.activeSelf;
        public bool UmbrellaShown => umbrella != null && umbrella.activeSelf;
        public Transform UmbrellaSocket => umbrellaSocket;

        private void Awake()
        {
            if (motor == null) motor = GetComponentInParent<RiderMotor>();
            flameScales = new Vector3[flames != null ? flames.Length : 0];
            for (int i = 0; i < flameScales.Length; i++) if (flames[i] != null) flameScales[i] = flames[i].localScale;
        }

        private void OnEnable()
        {
            if (jetpack != null) jetpack.SetActive(false);
            if (umbrella != null) umbrella.SetActive(false);
        }

        private void LateUpdate()
        {
            bool jet = Jetting;
            if (jetpack != null && jetpack.activeSelf != jet) jetpack.SetActive(jet);
            if (jet)
                for (int i = 0; i < flameScales.Length; i++)
                {
                    if (flames[i] == null) continue;
                    float flicker = 1f + .22f * Mathf.Sin(Time.time * 47f + i * 1.7f) + .1f * Mathf.Sin(Time.time * 113f + i);
                    flames[i].localScale = Vector3.Scale(flameScales[i], new Vector3(1f, 1f, flicker));
                }

            bool glide = Gliding;
            if (umbrella != null && umbrella.activeSelf != glide) umbrella.SetActive(glide);
            if (!glide || umbrellaSocket == null) return;
            // After the animator posed the hand: keep the hand's grip point, stand the shaft up, canopy faces ahead.
            var ahead = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (ahead.sqrMagnitude < .0001f) ahead = Vector3.ProjectOnPlane(transform.up, Vector3.up);
            if (ahead.sqrMagnitude < .0001f) ahead = Vector3.forward;
            umbrellaSocket.rotation = Quaternion.LookRotation(ahead, Vector3.up);
        }
    }
}
