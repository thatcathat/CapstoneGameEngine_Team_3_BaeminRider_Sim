using UnityEngine;

namespace DeliveryRider
{
    // On the police walker prefab (a TrafficPedestrian with the police model and no anger). The crackdown event owns
    // it: posts it in the checkpoint line, tells it when to step aside or run at the rider; the walker reports when the
    // rider knocked it over (TrafficPedestrian.Police.cs). The baton swing is drawn over the animation (LateUpdate) until
    // the team's Attack_Police clip is in the controller.
    [RequireComponent(typeof(TrafficPedestrian))]
    public sealed class PoliceOfficer : MonoBehaviour
    {
        public TrafficPedestrian Walker { get; private set; }
        public PoliceCrackdownEvent Owner { get; private set; }
        public bool Chasing { get; private set; }
        public Vector3 Goal { get; private set; }
        public float RunSpeed { get; private set; }
        public bool Posted { get; private set; }
        public Vector3 Post { get; private set; }
        public Vector3 Facing { get; private set; }
        // Where it stands now: its post, or a step behind it after letting the rider through.
        public Vector3 Stand => Time.time < asideUntil ? Post + aside : Post;
        public bool IsSwinging => Time.time < swingStart + swingSeconds;
        public float HitSeconds => hitSeconds;
        [Tooltip("The baton clip's length and the moment it lands, set by the installer from the clip in the Punch state.")]
        [SerializeField, Min(0.1f)] private float swingSeconds = 0.8f;
        [SerializeField, Min(0f)] private float hitSeconds = 0.4f;
        private Vector3 aside;
        private float asideUntil, swingStart = float.NegativeInfinity;
        private bool hitDue;
        private Animator animator;

        private void Awake()
        {
            Walker = GetComponent<TrafficPedestrian>();
            Walker.BecomePolice(this);
        }

        public void Join(PoliceCrackdownEvent owner) => Owner = owner;

        public void Chase(Vector3 goal, float speed)
        {
            Chasing = true;
            Goal = goal;
            RunSpeed = speed;
        }

        public void StopChase() => Chasing = false;

        public void PostAt(Vector3 feet, Vector3 facing)
        {
            Posted = true;
            Post = feet;
            Facing = facing;
        }

        public void Unpost() => Posted = false;

        // Punch, body knock, bulldozer, or a flight the rider started reaching this officer.
        public void ReportHit()
        {
            if (Owner != null) Owner.OfficerHit(this);
        }

        // Inspection done: one step back off the line for a while, so the rider can pass.
        public void StepAside(Vector3 offset, float seconds)
        {
            aside = offset;
            asideUntil = Time.time + seconds;
        }

        // The baton comes down: HitNow is true once, at the clip's landing moment.
        public void Swing()
        {
            swingStart = Time.time;
            hitDue = true;
        }

        public bool HitNow()
        {
            if (!hitDue || Time.time < swingStart + hitSeconds) return false;
            hitDue = false;
            return true;
        }

        public void ConfigureSwing(float seconds, float hit)
        {
            swingSeconds = seconds;
            hitSeconds = hit;
        }

        // The walker sets its walk or run every frame; during the swing the Punch clip is sampled here, after that, and
        // evaluated at once so this frame shows it.
        private void LateUpdate()
        {
            if (!IsSwinging || Walker.ModelVisual == null) return;
            if (animator == null) animator = Walker.ModelVisual.GetComponentInChildren<Animator>();
            Walker.ModelVisual.SetAttackProgress((Time.time - swingStart) / swingSeconds);
            if (animator != null && animator.isActiveAndEnabled) animator.Update(0f);
        }
    }
}
