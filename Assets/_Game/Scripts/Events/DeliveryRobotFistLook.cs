using UnityEngine;

namespace DeliveryRider
{
    // The grab robot's look (GrabRobot_v3, the team's own model): while aiming the right arm winds back; on the shot the
    // right fist flies along the hazard's claw tip, with the hazard's arm as the chain between fist and body, and comes
    // back with it. Only moves transforms inside Visual; hits never read it. Empty fields (a model swap) mean the plain
    // claw shows and nothing here runs. Runs after the hazard so the fist sits on this frame's claw tip.
    [DefaultExecutionOrder(10)]
    public sealed class DeliveryRobotFistLook : MonoBehaviour
    {
        [SerializeField] private DeliveryRobotHazard hazard;
        [Tooltip("The fist that flies (with its fingers), inside Visual.")]
        [SerializeField] private Transform fist;
        [Tooltip("The shoulder pivot wound back while aiming, inside Visual. Optional.")]
        [SerializeField] private Transform aimArm;
        [SerializeField, Range(0f, 150f)] private float windUpDegrees = 95f;
        [SerializeField, Min(0.01f)] private float windUpSeconds = 0.25f;

        private Vector3 fistHomePosition;
        private Quaternion fistHomeRotation, armHome, fistTurn;
        private Vector3 windAxis;
        private float aimingFor;

        public Transform Fist => fist;
        public bool FistOut { get; private set; }

        private void Awake()
        {
            if (hazard == null || fist == null) { enabled = false; return; }
            fistHomePosition = fist.localPosition;
            fistHomeRotation = fist.localRotation;
            // The fist's turn relative to the arm's line (shoulder to fist), so in flight it leads with its knuckles.
            var line = aimArm != null ? fist.position - aimArm.position : transform.forward;
            fistTurn = Quaternion.Inverse(Quaternion.LookRotation(line, transform.up)) * fist.rotation;
            if (aimArm != null)
            {
                armHome = aimArm.localRotation;
                windAxis = aimArm.parent.InverseTransformDirection(transform.right);
            }
            foreach (var part in hazard.Claw.GetComponentsInChildren<Renderer>(true)) part.enabled = false;
        }

        private void LateUpdate()
        {
            var state = hazard.Current;
            aimingFor = state == DeliveryRobotHazard.State.Aim ? aimingFor + Time.deltaTime : 0f;
            if (aimArm != null)
            {
                float wound = Mathf.SmoothStep(0f, 1f, aimingFor / windUpSeconds);
                aimArm.localRotation = Quaternion.AngleAxis(windUpDegrees * wound, windAxis) * armHome;
            }
            FistOut = state != DeliveryRobotHazard.State.Patrol && state != DeliveryRobotHazard.State.Aim;
            if (!FistOut)
            {
                fist.localPosition = fistHomePosition;
                fist.localRotation = fistHomeRotation;
                return;
            }
            var span = hazard.ClawTip - hazard.ClawOrigin.position;
            var heading = span.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(span, Vector3.up) : Quaternion.LookRotation(transform.forward);
            fist.SetPositionAndRotation(hazard.ClawTip, heading * fistTurn);
        }
    }
}
