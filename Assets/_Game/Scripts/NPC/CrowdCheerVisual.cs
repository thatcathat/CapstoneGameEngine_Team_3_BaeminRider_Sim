using UnityEngine;

namespace DeliveryRider
{
    // Cheering laid over the animation of one person at a celebrity gathering: fans bounce and wave glow sticks, the
    // celebrity waves back. Bones and the model only; the body, its route and its reactions are untouched.
    // Runs after the animator and the pedestrian's own pose, before the ragdoll's get-up blend and IncidentFx.
    [DefaultExecutionOrder(200)]
    [DisallowMultipleComponent]
    public sealed class CrowdCheerVisual : MonoBehaviour
    {
        private const float WavesPerSecond = 1.1f, EaseSeconds = .33f;
        private TrafficPedestrian person;
        private CharacterModelVisual model;
        private IncidentFx fx;
        private DeliverySession session;
        private DistanceAnimation simulation;
        private Transform root, rightArm, rightFore, rightHand, leftArm, leftFore, leftHand, stick;
        private Vector3 rootRest, stickPosition;
        private Quaternion stickRotation;
        private float phase, hop, raised, hopShare, nextStepDust;
        private bool bothArms, released;
        private float lastPoseAt;

        public static void Attach(TrafficPedestrian person, Transform glowStick, int index, DeliverySession session)
        {
            var model = person.ModelVisual;
            var animator = model != null ? model.GetComponentInChildren<Animator>() : null;
            if (animator == null || !animator.isHuman) return;
            var cheer = model.gameObject.AddComponent<CrowdCheerVisual>();
            cheer.person = person;
            cheer.model = model;
            cheer.session = session;
            cheer.simulation = person.GetComponent<DistanceAnimation>();
            cheer.simulation?.RefreshRenderers();
            cheer.lastPoseAt = Time.time;
            cheer.fx = IncidentFx.For(person);
            cheer.root = model.Root.transform;
            cheer.rootRest = cheer.root.localPosition;
            cheer.rightArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            cheer.rightFore = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            cheer.rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            cheer.leftArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            cheer.leftFore = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            cheer.leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            cheer.stick = glowStick;
            if (glowStick != null) { cheer.stickPosition = glowStick.localPosition; cheer.stickRotation = glowStick.localRotation; }
            // Spread people over the beat without touching the gameplay random numbers.
            cheer.phase = Mathf.Repeat(index * .618f, 1f);
            cheer.hop = .07f + .13f * Mathf.Repeat(index * .379f, 1f);
            cheer.bothArms = index % 10 < 3;
        }

        // The gathering is over: lower the arms while the model walks off.
        public void Release() => released = true;

        private void LateUpdate()
        {
            if (session == null || session.IsPaused || session.IsSettled) return;
            if (simulation != null && simulation.VisualsSuspended) return;
            float dt = Mathf.Min(EaseSeconds, Time.time - lastPoseAt);
            lastPoseAt = Time.time;
            bool gone = released || person == null;
            bool star = !gone && person.IsCelebrity;
            bool free = !model.IsRagdollActive && !model.IsReacting;
            bool cheering = free && !gone && (person.Anger == null || !person.Anger.IsAngry);
            // A knocked-down model belongs to its ragdoll at once; everything else eases.
            raised = free ? Mathf.MoveTowards(raised, cheering ? 1f : 0f, dt / EaseSeconds) : 0f;
            bool arriving = !gone && person.IsCrowdArriving;
            hopShare = free ? Mathf.MoveTowards(hopShare, cheering && !star && !arriving && person.IsCelebrityHere ? 1f : 0f, dt / EaseSeconds) : 0f;
            if (!star)
                root.localPosition = rootRest + Vector3.up * (hop * hopShare * Mathf.Abs(Mathf.Sin(Time.time * Mathf.PI * 2.2f + phase * 2f)));
            if (arriving && fx != null && Time.time >= nextStepDust)
            {
                nextStepDust = Time.time + .28f + phase * .12f;
                fx.StepDust(root.position);
            }

            if (raised > 0f)
            {
                var forward = root.forward;
                var right = root.right;
                float sway = star ? Mathf.Sin(Time.time * 9f) * .4f + .75f : .12f + .5f * Mathf.Sin(Time.time * Mathf.PI * 2f * WavesPerSecond + phase * .5f);
                Raise(rightArm, rightFore, rightHand, Vector3.up + right * sway + forward * .18f);
                if (bothArms && !star) Raise(leftArm, leftFore, leftHand, Vector3.up + right * (sway - .32f) + forward * .18f);
            }
            if (stick != null) HoldStick();
        }

        private void Raise(Transform upper, Transform fore, Transform hand, Vector3 direction)
        {
            if (upper == null || fore == null || hand == null) return;
            float share = IncidentFx.Smooth(0f, 1f, raised);
            Aim(upper, fore, direction + Vector3.down * .25f, share);
            Aim(fore, hand, direction, share);
        }

        private static void Aim(Transform bone, Transform child, Vector3 direction, float share)
            => bone.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(child.position - bone.position, direction), share) * bone.rotation;

        // The stick carries on along the raised forearm instead of lying across the palm.
        private void HoldStick()
        {
            stick.localPosition = stickPosition;
            stick.localRotation = stickRotation;
            if (raised > 0f && rightFore != null && rightHand != null)
            {
                float share = IncidentFx.Smooth(0f, 1f, raised);
                var along = (rightHand.position - rightFore.position).normalized;
                stick.SetPositionAndRotation(Vector3.Lerp(stick.position, rightHand.position + along * .24f, share),
                    Quaternion.Slerp(stick.rotation, Quaternion.FromToRotation(Vector3.up, along), share));
            }
            if (fx != null && stick.gameObject.activeInHierarchy) fx.ShowGlowStick(stick.position, stick.up);
        }

        private void OnDisable()
        {
            if (root != null) root.localPosition = rootRest;
        }
    }
}
