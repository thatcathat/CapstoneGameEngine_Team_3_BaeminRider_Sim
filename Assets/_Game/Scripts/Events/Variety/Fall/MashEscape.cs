// Usage: MashEscape.On(rider).Hold(this, 3f, 0.3f, 0f) holds the rider up to 3 s at speed x0; every Space/F/click takes 0.3 s off.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Fall: shared mash-to-escape on the rider. Any event can hold the rider for a few seconds
    // (stuck in a box, a snowman, a can, a newspaper on the face); each press shortens every hold at once.
    // A new crash knocks holds loose unless the hold opted out, so a following hazard can free the rider.
    // Also lets chickens on the head be shaken off faster (list #29). One per rider; added by the Fall pack installer.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RiderMotor))]
    public sealed class MashEscape : MonoBehaviour
    {
        private sealed class HoldState
        {
            public UnityEngine.Object source;
            public float until, secondsPerPress, speedScale, startedAt;
            public bool breakOnCrash;
            public int presses;
        }

        [Tooltip("Seconds each press takes off chickens clinging to the rider's head (list #29).")]
        [SerializeField, Min(0f)] private float chickenSecondsPerPress = 0.3f;
        [Tooltip("A crash this soon after a hold starts does not knock it loose (the same hazard may crash and hold).")]
        [SerializeField, Min(0f)] private float crashGraceSeconds = 0.2f;
        private readonly List<HoldState> holds = new List<HoldState>(4);
        private readonly List<HoldState> ending = new List<HoldState>(4);
        private RiderMotor rider;
        private RiderReactionState lastState;

        // Every press while held, with the hold's source; a source listens for its own.
        public event Action<UnityEngine.Object> Pressed;
        // A hold ended (time ran out, mashed free, knocked loose by a crash, released or rider reset).
        public event Action<UnityEngine.Object> Released;
        public bool IsHeld(UnityEngine.Object source) => Find(source) != null;
        public bool AnyHeld => holds.Count > 0;
        public float Remaining(UnityEngine.Object source) { var h = Find(source); return h == null ? 0f : Mathf.Max(0f, h.until - Time.time); }
        public int Presses(UnityEngine.Object source) => Find(source)?.presses ?? 0;

        public static MashEscape On(RiderMotor rider)
            => rider == null ? null : rider.TryGetComponent(out MashEscape mash) ? mash : rider.gameObject.AddComponent<MashEscape>();

        // Holds the rider for up to seconds at speedScale (0 = rooted, 1 = free to move); each press takes
        // secondsPerPress off. Calling again from the same source restarts its hold. False if the rider is unavailable.
        public bool Hold(UnityEngine.Object source, float seconds, float secondsPerPress, float speedScale = 0f, bool breakOnCrash = true)
        {
            if (source == null || rider == null || !rider.isActiveAndEnabled) return false;
            var hold = Find(source);
            if (hold == null) holds.Add(hold = new HoldState { source = source });
            hold.until = Time.time + Mathf.Max(0.1f, seconds);
            hold.secondsPerPress = Mathf.Max(0f, secondsPerPress);
            hold.speedScale = Mathf.Max(0f, speedScale);
            hold.breakOnCrash = breakOnCrash;
            hold.startedAt = Time.time;
            hold.presses = 0;
            ApplySpeed(hold);
            return true;
        }

        public void Release(UnityEngine.Object source)
        {
            var hold = Find(source);
            if (hold != null) End(hold);
        }

        private void Awake()
        {
            rider = GetComponent<RiderMotor>();
            lastState = rider.ReactionState;
        }

        private void OnEnable()
        {
            rider.ReactionChanged += OnReaction;
            rider.SafePositionRestored += ReleaseAll;
        }

        private void OnDisable()
        {
            rider.ReactionChanged -= OnReaction;
            rider.SafePositionRestored -= ReleaseAll;
            ReleaseAll();
        }

        private void Update()
        {
            if (rider.MashPressedThisFrame) Press();
            float now = Time.time;
            ending.Clear();
            foreach (var hold in holds) if (hold.source == null || now >= hold.until) ending.Add(hold);
            foreach (var hold in ending) End(hold);
        }

        private void Press()
        {
            if (rider.HasAnyChickenAttached && chickenSecondsPerPress > 0f) rider.ShortenChickenAttachment(chickenSecondsPerPress);
            for (int i = holds.Count - 1; i >= 0; i--)
            {
                var hold = holds[i];
                hold.presses++;
                hold.until -= hold.secondsPerPress;
                ApplySpeed(hold);
                if (hold.source != null) Pressed?.Invoke(hold.source);
            }
        }

        // Entering an accident (a new crash from riding or sliding) shakes loose every hold that allows it.
        private void OnReaction(RiderReactionState state)
        {
            bool crash = state == RiderReactionState.Airborne
                && (lastState == RiderReactionState.Normal || lastState == RiderReactionState.Sliding);
            lastState = state;
            if (!crash) return;
            ending.Clear();
            foreach (var hold in holds) if (hold.breakOnCrash && Time.time - hold.startedAt > crashGraceSeconds) ending.Add(hold);
            foreach (var hold in ending) End(hold);
        }

        private void ReleaseAll()
        {
            ending.Clear();
            ending.AddRange(holds);
            foreach (var hold in ending) End(hold);
        }

        private void ApplySpeed(HoldState hold)
        {
            if (hold.source == null) return;
            float left = hold.until - Time.time;
            if (left > 0f) rider.SetVarietySpeed(hold.source, hold.speedScale, left);
        }

        private void End(HoldState hold)
        {
            if (!holds.Remove(hold)) return;
            if (hold.source == null) return;
            rider.ClearVarietySpeed(hold.source);
            Released?.Invoke(hold.source);
        }

        private HoldState Find(UnityEngine.Object source)
        {
            if (source == null) return null;
            foreach (var hold in holds) if (hold.source == source) return hold;
            return null;
        }
    }
}
