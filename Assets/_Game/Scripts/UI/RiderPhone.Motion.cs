using UnityEngine;

namespace DeliveryRider
{
    // Springs for the hand-held phone (values from the web mock, UiMock/src/game/Phone3DScreen.tsx). Each axis is
    // pulled back to rest and overshoots a little; camera turns, speed and airtime move the rest point, and jumps,
    // landings, crashes and hard contacts kick the velocity. Unity UI has y up and turns the other way round from the
    // mock's CSS, so signs are flipped here, not the values.
    public sealed partial class RiderPhone
    {
        [Header("Motion (test values)")]
        // Smaller and calmer than the web mock (user feedback 2026-11-29: too much turning and movement).
        [SerializeField, Min(1f)] private float stiffness = 120f;
        [SerializeField, Min(0f)] private float damping = 16f;
        [Tooltip("Sideways lag in pixels per degree a second of camera turn.")]
        [SerializeField, Min(0f)] private float turnShift = 0.3f;
        [Tooltip("Extra yaw (degrees) and roll per degree a second of camera turn.")]
        [SerializeField, Min(0f)] private float turnYaw = 0.025f;
        [SerializeField, Min(0f)] private float turnRoll = 0.01f;
        [SerializeField, Min(1f)] private float maxTurnRate = 240f;
        [Tooltip("Camera looking up or down (2026-11-29): pixels the phone lags per degree a second (looking down quickly lifts it, looking up drops it), and the tip that goes with it in degrees.")]
        [SerializeField, Min(0f)] private float pitchShift = 0.25f;
        [SerializeField, Min(0f)] private float pitchTip = 0.02f;
        [Tooltip("Pixels it rises per degree the camera looks further down than Rest Pitch (as if lifted to be read), and sinks when looking up; at most Pitch Hold Limit.")]
        [SerializeField, Min(0f)] private float pitchHold = 1f;
        [SerializeField] private float restPitch = 26f;
        [SerializeField, Min(0f)] private float pitchHoldLimit = 40f;
        [Tooltip("Bob at running speed (pixels, degrees) and the stride it follows (metres per step).")]
        [SerializeField, Min(0f)] private float bobHeight = 4f;
        [SerializeField, Min(0f)] private float bobRoll = 0.5f;
        [SerializeField, Min(0.1f)] private float stepLength = 1.7f;
        [Tooltip("Pixels the phone sags per m/s of rising speed (and floats per m/s of falling), and degrees it tips.")]
        [SerializeField, Min(0f)] private float airLag = 2.5f;
        [SerializeField, Min(0f)] private float airTilt = 0.3f;
        [SerializeField, Min(0f)] private float jumpKick = 160f;
        [SerializeField, Min(0f)] private float jumpTilt = 15f;
        [SerializeField, Min(0f)] private float landKick = 500f;
        [SerializeField, Min(0f)] private float landTilt = 35f;
        [Tooltip("Falling speed (m/s) at which a landing thumps at full strength.")]
        [SerializeField, Min(0.1f)] private float fullLandingSpeed = 8f;
        [SerializeField, Min(0f)] private float crashKick = 500f;
        [SerializeField, Min(0f)] private float crashSpin = 120f;
        [SerializeField, Min(0f)] private float crashShakeSeconds = 0.5f;
        [Tooltip("Largest shake offset during a crash, in pixels and degrees.")]
        [SerializeField, Min(0f)] private float crashShake = 8f;
        [Header("Call screen (test values)")]
        [Tooltip("How fast it rises for the call screen and settles back. Damping near 2 x sqrt(stiffness) rises without a bounce.")]
        [SerializeField, Min(1f)] private float raiseStiffness = 40f;
        [SerializeField, Min(0f)] private float raiseDamping = 13f;
        [Tooltip("While the call screen is open the phone only breathes: one slow rise and fall every this many seconds.")]
        [SerializeField, Min(0.5f)] private float breathSeconds = 4.5f;
        [Tooltip("Breathing height in pixels and tilt in degrees.")]
        [SerializeField, Min(0f)] private float breathLift = 5f;
        [SerializeField, Min(0f)] private float breathTilt = 0.6f;
        [Header("Notification card motion (test values)")]
        [Tooltip("Spring for each card's pop-up, its slide when the stack moves, and the stack's lag behind the phone's tilt.")]
        [SerializeField, Min(1f)] private float noteStiffness = 90f;
        [SerializeField, Min(0f)] private float noteDamping = 10f;

        // Phone: 0 x, 1 y, 2 rx, 3 ry, 4 rz (offsets from rest). Notification stack: 1 rx, 2 ry, 3 rz (0 and 4 unused).
        private readonly float[] pose = new float[5], poseVelocity = new float[5];
        private readonly float[] card = new float[5], cardVelocity = new float[5];
        private readonly float[] target = new float[5], cardTarget = new float[5];
        private float lastYaw, yawRate, lastPitch, pitchRate, stepPhase, airTime, fallSpeed, shakeUntil;
        // 0 resting at the bottom right, 1 raised for the call screen (a damped spring, so it eases in without a bounce).
        private float openAmount, openVelocity, breathPhase;

        private void ResetMotion()
        {
            System.Array.Clear(pose, 0, 5);
            System.Array.Clear(poseVelocity, 0, 5);
            System.Array.Clear(card, 0, 5);
            System.Array.Clear(cardVelocity, 0, 5);
            System.Array.Clear(watchPose, 0, 5);
            System.Array.Clear(watchVelocity, 0, 5);
            chainAngle = chainVelocity = 0f;
            lastYaw = worldCamera != null ? worldCamera.transform.eulerAngles.y : 0f;
            lastPitch = worldCamera != null ? Mathf.DeltaAngle(0f, worldCamera.transform.eulerAngles.x) : restPitch;
        }

        // How much of the riding motion shows: none on the call screen or the map (IsMapOpen covers both), a share while
        // held up on the order.
        private float KickShare => session == null ? 1f : session.IsMapOpen ? 0f : session.IsOrderViewOpen ? orderViewMotion : 1f;
        // Jolts (jumps, landings, crashes, bumps) also follow the player's shake setting; the hand's own sway does not.
        private float KickScale => KickShare * GameSettings.ShakeScale;

        private void OnJumped(float _)
        {
            poseVelocity[1] -= jumpKick * KickScale;
            poseVelocity[2] += jumpTilt * KickScale;
            KickWatch(1, -jumpKick * KickScale);
            KickWatch(2, jumpTilt * KickScale);
        }

        private void OnReactionChanged(RiderReactionState state)
        {
            // Back on their feet, the next hit is a new accident even if it has the same cause.
            if (state == RiderReactionState.Normal) accidentCauses.Clear();
            if (state != RiderReactionState.Airborne) return;
            float side = Random.value < 0.5f ? -1f : 1f;
            float share = KickScale;
            poseVelocity[0] += side * crashKick * share;
            poseVelocity[1] -= crashKick * 0.72f * share;
            poseVelocity[2] += crashSpin * 0.6f * share;
            poseVelocity[3] += side * crashSpin * 0.55f * share;
            poseVelocity[4] -= side * crashSpin * share;
            // The other hand is thrown the other way.
            KickWatch(0, -side * crashKick * share);
            KickWatch(1, -crashKick * 0.72f * share);
            KickWatch(2, crashSpin * 0.6f * share);
            KickWatch(3, -side * crashSpin * 0.55f * share);
            KickWatch(4, side * crashSpin * share);
            shakeUntil = Time.unscaledTime + crashShakeSeconds;
        }

        // A bump that does not throw the rider still jolts the phone a little.
        private void OnContactImpact(float strength)
        {
            float share = Mathf.Clamp01(strength / 12f) * KickScale;
            poseVelocity[0] += (Random.value - 0.5f) * crashKick * 0.4f * share;
            poseVelocity[4] += (Random.value - 0.5f) * crashSpin * 0.4f * share;
            KickWatch(0, (Random.value - 0.5f) * crashKick * 0.4f * share);
            KickWatch(4, (Random.value - 0.5f) * crashSpin * 0.4f * share);
        }

        private void Move(float dt)
        {
            if (worldCamera == null) worldCamera = Camera.main;
            float yaw = worldCamera != null ? worldCamera.transform.eulerAngles.y : lastYaw;
            float rate = dt > 0f ? Mathf.DeltaAngle(lastYaw, yaw) / dt : 0f;
            lastYaw = yaw;
            yawRate += (rate - yawRate) * (1f - Mathf.Exp(-dt * 10f));
            float sway = Mathf.Clamp(yawRate, -maxTurnRate, maxTurnRate);
            // Camera pitch: positive looks down.
            float pitch = worldCamera != null ? Mathf.DeltaAngle(0f, worldCamera.transform.eulerAngles.x) : lastPitch;
            float pitchStep = dt > 0f ? Mathf.DeltaAngle(lastPitch, pitch) / dt : 0f;
            lastPitch = pitch;
            pitchRate += (pitchStep - pitchRate) * (1f - Mathf.Exp(-dt * 10f));
            float nod = Mathf.Clamp(pitchRate, -maxTurnRate, maxTurnRate);
            float hold = Mathf.Clamp((pitch - restPitch) * pitchHold, -pitchHoldLimit, pitchHoldLimit);

            float speed = rider != null ? rider.HorizontalSpeed : 0f;
            bool grounded = rider == null || rider.IsGroundedForHazards;
            float rising = rider != null && !grounded ? rider.Velocity.y : 0f;
            if (grounded && speed > 0.3f) stepPhase += speed * dt / stepLength * Mathf.PI;
            float stride = grounded ? Mathf.Clamp01(speed / 7f) : 0f;
            if (session.IsCallOpen) { airTime = 0f; fallSpeed = 0f; }
            else if (!grounded) { airTime += dt; fallSpeed = Mathf.Min(fallSpeed, rising); }
            else
            {
                if (airTime > 0.15f)
                {
                    float strength = Mathf.Clamp01(-fallSpeed / fullLandingSpeed) * KickScale;
                    poseVelocity[1] -= landKick * strength;
                    poseVelocity[2] -= landTilt * strength;
                    poseVelocity[4] += (Random.value - 0.5f) * landTilt * 0.4f * strength;
                    KickWatch(1, -landKick * strength);
                    KickWatch(2, -landTilt * strength);
                    KickWatch(4, (Random.value - 0.5f) * landTilt * 0.4f * strength);
                }
                airTime = 0f;
                fallSpeed = 0f;
            }

            // The call screen and the order screen raise it; the big map (M) turns it on its side in the middle
            // (RiderPhone.Map.cs). With the map left as a card in the middle, the phone steps aside for it instead.
            bool raised = session.IsCallOpen || session.IsOrderViewOpen;
            bool hidden = session.IsPaused || session.IsSettled || session.IsMapOpen && !raised && !mapOnPhone;
            openVelocity += (-raiseStiffness * (openAmount - (raised ? 1f : 0f)) - raiseDamping * openVelocity) * dt;
            openAmount += openVelocity * dt;
            float turned = TurnForMap(dt);
            // The call screen stops game time, but the rider's last speed and the camera would still read as moving:
            // held up in front of the rider, the phone ignores them and only breathes (user feedback 2026-11-29).
            // Held up on the order the rider is still riding, so a share of the motion stays.
            float held = Mathf.Clamp01(openAmount);
            // Held up or turned for the map, it only breathes.
            float calm = Mathf.Max(held, turned);
            float keep = KickShare;
            sway *= keep;
            nod *= keep;
            hold *= keep;
            stride *= keep;
            rising *= keep;
            breathPhase += dt * Mathf.PI * 2f / breathSeconds;
            // In the hand it is the right hand's spot on screen, tiny; brought out, the Tab or the map pose. Tab and map
            // add up, so going from one straight to the other never passes back through the hand (RiderPhone.Hands.cs).
            outAmount = Mathf.Clamp01(held + turned);
            mapShare = held + turned > 0.001f ? turned / (held + turned) : 0f;
            var basePosition = Vector2.LerpUnclamped(PhoneHandPosition, Vector2.LerpUnclamped(openPosition, MapPosition, mapShare), outAmount);
            var baseTilt = Vector3.LerpUnclamped(PhoneHandTilt, Vector3.LerpUnclamped(openTilt, mapTilt, mapShare), outAmount);
            float scale = Mathf.LerpUnclamped(handScale, Mathf.LerpUnclamped(1f, mapScale, mapShare), outAmount);
            phone.localScale = Vector3.one * scale;
            target[0] = -sway * turnShift;
            target[1] = (hidden ? -hiddenDrop : 0f) - Mathf.Clamp(rising, -8f, 8f) * airLag + Mathf.Abs(Mathf.Sin(stepPhase)) * -bobHeight * stride
                + Mathf.Sin(breathPhase) * breathLift * calm + nod * pitchShift + hold;
            target[2] = Mathf.Clamp(rising, -8f, 8f) * airTilt + Mathf.Sin(breathPhase - 0.8f) * breathTilt * calm - nod * pitchTip;
            target[3] = sway * turnYaw;
            target[4] = -sway * turnRoll - Mathf.Sin(stepPhase * 0.5f) * bobRoll * stride + Mathf.Sin(breathPhase * 0.5f + 1.3f) * breathTilt * 0.5f * calm;
            Step(pose, poseVelocity, target, stiffness, damping, dt);

            float shake = Mathf.Clamp01((shakeUntil - Time.unscaledTime) / Mathf.Max(0.01f, crashShakeSeconds)) * GameSettings.ShakeScale;
            Vector3 jitter = shake > 0f ? new Vector3(Random.Range(-1f, 1f), Random.Range(-0.7f, 0.7f), 0f) * crashShake * shake : Vector3.zero;
            // In the hand the rider's body already carries it: the hand-held springs only show once it is out.
            float o = outAmount;
            phone.anchoredPosition3D = new Vector3(basePosition.x + pose[0] * o, basePosition.y + pose[1] * o, 0f) + jitter * o;
            phone.localRotation = Quaternion.Euler(baseTilt.x + pose[2] * o, baseTilt.y + pose[3] * o,
                baseTilt.z + (pose[4] + Random.Range(-0.15f, 0.15f) * crashShake * shake) * o);

            // The stack follows the phone's tilt a beat late, so it reads as its own sheets above the phone.
            cardTarget[1] = pose[2];
            cardTarget[2] = pose[3];
            cardTarget[3] = pose[4];
            Step(card, cardVelocity, cardTarget, noteStiffness, noteDamping, dt);
            // Out, the stack rides on the phone: above its top edge, or beside its left edge when raised, in its plane and
            // a beat behind its tilt. In the hand, the layer is the rider's head on screen, flat to the screen, where the
            // bubbles gather (RiderPhone.Bubbles.cs).
            float sideX = -(PhoneWidth + NoteWidth) / 2f - noteSideGap, sideY = -noteSideTop - NoteHeight;
            var onPhone = new Vector3(sideX * held, PhoneHeight / 2f + Mathf.Lerp(noteGap, sideY, held), -24f);
            var lag = Quaternion.Euler(card[1] - pose[2] + 3f, card[2] - pose[3], card[3] - pose[4]);
            var head = HeadOnCanvas();
            noteLayer.position = Vector3.LerpUnclamped(canvasArea.TransformPoint(head), phone.TransformPoint(onPhone), outAmount);
            noteLayer.rotation = Quaternion.SlerpUnclamped(canvasArea.rotation, phone.rotation * lag, outAmount);
            noteLayer.localScale = Vector3.one * Mathf.LerpUnclamped(1f, scale, outAmount);
            LayoutNotes(held, dt, head, PhoneHandFromCentre());
            RefreshWatch(held);
            MoveWatch(dt, sway, nod, hold, stride, Mathf.Clamp(rising, -8f, 8f), hidden, shake, held);
            ShowHeld(dt);
        }

        private static void Step(float[] value, float[] velocity, float[] goal, float k, float c, float dt)
        {
            for (int i = 0; i < value.Length; i++)
            {
                velocity[i] += (-k * (value[i] - goal[i]) - c * velocity[i]) * dt;
                value[i] += velocity[i] * dt;
            }
        }
    }
}
