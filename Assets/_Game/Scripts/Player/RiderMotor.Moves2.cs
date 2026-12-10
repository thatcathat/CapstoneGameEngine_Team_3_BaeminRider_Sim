using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // The new moves of growth tree v2 (spec section 2):
    //   2단 점프  Space once more in the air: one more jump, once each time the rider is up in the air (an own jump, a
    //            fall or an accident flight).
    //   활공      Space held in the air: the fall speed is held at GlideFallSpeed, for GlideSeconds each time up.
    //   회전 주먹 F held for SpinPunchHoldSeconds, then let go: everything within SpinPunchRadius is punched away.
    //   맷집      after an accident ends, ToughnessSeconds during which no accident takes the rider (「안 맞음!」); the
    //            model blinks meanwhile.
    //   분노 가속 every accident (re)starts AngerBoostSeconds of running speed × AngerBoostScale; they do not add up.
    // An accident here is being thrown or knocked down from the feet (Airborne · Rolling · GettingUp from Normal or
    // Sliding), not a zone hop, as the measurement bot counts them. Time in the air feeds 체공 수당 (DeliverySession.Pay).
    public sealed partial class RiderMotor
    {
        private const float BlinkSeconds = 0.08f;
        private bool airJumpUsed, accidentAirJumpQueued, spaceHeld, inAccident;
        private float glideLeft, toughUntil, angerUntil, punchHeldSince = float.PositiveInfinity, airSeconds;
        private int airSecondsPaid;
        private readonly Collider[] spinHits = new Collider[64];
        private readonly List<Renderer> blinkParts = new List<Renderer>(32);
        private bool blinkHidden;

        public int AirJumps { get; private set; }
        public float LastAirJumpSpeed { get; private set; }
        public bool IsGliding { get; private set; }
        public float GlideSecondsLeft => glideLeft;
        public int SpinPunches { get; private set; }
        public bool IsTough => Time.time < toughUntil;
        public float ToughnessSecondsLeft => Mathf.Max(0f, toughUntil - Time.time);
        public int ToughBlocks { get; private set; }
        public float AngerBoostSecondsLeft => Mathf.Max(0f, angerUntil - Time.time);
        private float AngerSpeedScale => Time.time < angerUntil && session != null ? session.Growth.AngerBoostScale : 1f;
        // Up in the air on the rider's own (a jump, a fall, an accident flight); not carried or hopping out of a zone.
        public bool IsInAir => !IsCarried && !zoneHopping && !groundedForHazards
            && (ReactionState == RiderReactionState.Airborne || ReactionState == RiderReactionState.Normal);

        // Every frame: Space for the air moves, F held and let go for the spin.
        private void UpdateMoves2()
        {
            spaceHeld = CanLook && !IsCarried && jump.IsPressed();
            if (CanLook && ReactionState == RiderReactionState.Airborne && jump.WasPressedThisFrame()) accidentAirJumpQueued = true;
            if (!CanLook) { punchHeldSince = float.PositiveInfinity; accidentAirJumpQueued = false; }
            else if (punch.WasPressedThisFrame()) punchHeldSince = Time.time;
            else if (punch.WasReleasedThisFrame())
            {
                bool held = Time.time - punchHeldSince >= Tuning.SpinPunchHoldSeconds;
                punchHeldSince = float.PositiveInfinity;
                if (held && session.Growth.SpinPunch && session.CanMove && !IsCarried) TrySpinPunch();
            }
            UpdateBlink();
        }

        // Each physics step, after the movement set the velocity: the second jump and the glide. A rider on the floor
        // gets both back for the next time up, and so does each new accident flight (BeginFlight).
        private void TickAirMoves(bool accident, bool spacePressed)
        {
            IsGliding = false;
            if (session == null) return;
            if (!accident && groundedForHazards) { ResetAirMoves(); return; }
            if (accident)
            {
                spacePressed = accidentAirJumpQueued;
                accidentAirJumpQueued = false;
                if (ReactionState != RiderReactionState.Airborne || IsReactionGrounded) return;
            }
            if (spacePressed && !airJumpUsed && session.Growth.DoubleJump && !IsCarried && !zoneHopping && !IsUfoPulling) AirJump(accident);
            float limit = Tuning.GlideFallSpeed;
            var velocity = body.linearVelocity;
            if (!spaceHeld || glideLeft <= 0f || velocity.y > -limit || IsCarried || zoneHopping || IsJetting) return;
            IsGliding = true;
            glideLeft = Mathf.Max(0f, glideLeft - Time.fixedDeltaTime);
            body.linearVelocity = new Vector3(velocity.x, -limit, velocity.z);
            // Cancel this step's gravity (and the accident flight's extra pull) so the held speed is what it falls at.
            body.AddForce(-Physics.gravity * (accident ? airGravityScale : 1f), ForceMode.Acceleration);
            collisionVelocity = body.linearVelocity;
        }

        private void ResetAirMoves()
        {
            airJumpUsed = false;
            accidentAirJumpQueued = false;
            glideLeft = session != null ? session.Growth.GlideSeconds : 0f;
        }

        private void AirJump(bool accident)
        {
            airJumpUsed = true;
            // The same height as a jump from the floor, under the gravity the rider is falling with.
            float lift = JumpLift * Mathf.Sqrt(Tuning.DoubleJumpHeightScale * (accident ? airGravityScale : 1f));
            var velocity = body.linearVelocity;
            body.linearVelocity = new Vector3(velocity.x, lift, velocity.z);
            collisionVelocity = body.linearVelocity;
            if (!accident) { normalJumpActive = true; playerJump = true; }
            groundedForHazards = false;
            LastAirJumpSpeed = lift;
            AirJumps++;
            Jumped?.Invoke(lift);
            AudioManager.Instance?.PlaySFX("jump");
        }

        // 회전 주먹: walkers, animals, cars and whatever else takes a punch, all around the rider at once.
        private void TrySpinPunch()
        {
            // Not while gliding, like the plain punch (the umbrella is in that hand).
            if (IsSlipping || IsGliding || session == null) return;
            var s = Tuning;
            float radius = s.SpinPunchRadius;
            var center = body.position;
            int count = Physics.OverlapSphereNonAlloc(center, radius, spinHits, punchMask, QueryTriggerInteraction.Ignore);
            punched.Clear();
            var cars = new HashSet<TrafficCar>();
            float power = session.Growth.PunchPower;
            for (int i = 0; i < count; i++)
            {
                var hit = spinHits[i];
                if (hit == null || hit.attachedRigidbody == body) continue;
                var away = Vector3.ProjectOnPlane(hit.transform.position - center, Vector3.up);
                away = away.sqrMagnitude > 0.0001f ? away.normalized : transform.forward;
                var car = hit.GetComponentInParent<TrafficCar>();
                if (car != null)
                {
                    if (cars.Add(car) && car.TryThrow((away * s.CarKnockSpeed + Vector3.up * s.CarKnockLift) * power, Random.onUnitSphere * 4f))
                    {
                        carCounterUntil = Time.time + s.CarKnockGuardSeconds;
                        CarsCountered++;
                        session.TryPayKnock(car);
                    }
                    continue;
                }
                var target = hit.GetComponentInParent<IPunchable>();
                if (target == null || punched.Contains(target)) continue;
                punched.Add(target);
                if (target.ReceivePunch(away)) session.TryPayKnock((Object)target);
            }
            float floor = FistFloor, seconds = s.FistKnockSeconds;
            foreach (var dog in FindObjectsByType<DogHazard>(FindObjectsSortMode.None))
                if (dog.isActiveAndEnabled && FistTouches(dog, center, radius, floor) && dog.TryFistKnock()) { AnimalsKnocked++; session.TryPayKnock(dog); }
            foreach (var monkey in FindObjectsByType<MonkeyHazard>(FindObjectsSortMode.None))
                if (monkey.isActiveAndEnabled && FistTouches(monkey, center, radius, floor) && monkey.TryFistKnock(seconds)) { AnimalsKnocked++; session.TryPayKnock(monkey); }
            foreach (var flock in FindObjectsByType<ChaseFlockHazard>(FindObjectsSortMode.None))
                if (flock.isActiveAndEnabled && FistTouches(flock, center, radius, floor) && flock.TryFistKnock(seconds)) { AnimalsKnocked++; session.TryPayKnock(flock); }
            SpinPunches++;
            AudioManager.Instance?.PlaySFX("punch_swing");
            Punched?.Invoke();
        }

        // 맷집, asked by StarShield: refused while it lasts, with its words.
        private bool ToughShield()
        {
            if (!IsTough) return false;
            ToughBlocks++;
            GrowthCallouts.Show("안 맞음!");
            return true;
        }

        // From SetReactionState: the rider has just been thrown or knocked down from the feet.
        private void OnAccidentStarted()
        {
            if (zoneHopping) return;
            inAccident = true;
            EndBulldozer(true);
            if (session == null) return;
            float scale = session.Growth.AngerBoostScale;
            if (scale > 1f) angerUntil = Time.time + Tuning.AngerBoostSeconds;
            session.CountRiskAccident();
        }

        // From SetReactionState: back on the feet after an accident (getting up, a safe landing, a recovery).
        private void OnAccidentEnded()
        {
            if (!inAccident) return;
            inAccident = false;
            float seconds = session != null ? session.Growth.ToughnessSeconds : 0f;
            if (seconds > 0f) toughUntil = Time.time + seconds;
        }

        // The model blinks while 맷집 holds; nothing else switches forceRenderingOff on the rider.
        private void UpdateBlink()
        {
            bool hide = IsTough && Mathf.Repeat(toughUntil - Time.time, BlinkSeconds * 2f) < BlinkSeconds;
            if (hide == blinkHidden) return;
            blinkHidden = hide;
            GetComponentsInChildren(true, blinkParts);
            foreach (var part in blinkParts) if (part != null) part.forceRenderingOff = hide;
        }

        // Each physics step: whole seconds of one time up in the air are reported for 체공 수당; landing drops the rest.
        private void TickAirTime()
        {
            if (!IsInAir || session == null) { airSeconds = 0f; airSecondsPaid = 0; return; }
            airSeconds += Time.fixedDeltaTime;
            while (airSecondsPaid < Mathf.FloorToInt(airSeconds))
            {
                airSecondsPaid++;
                session.PayAirSecond();
            }
        }
    }
}
