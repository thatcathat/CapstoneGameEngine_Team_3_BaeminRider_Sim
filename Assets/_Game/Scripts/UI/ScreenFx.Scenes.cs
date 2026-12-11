using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryRider
{
    // The eleven situations. Numbers come from the mock-up (1080-high screen units, seconds).
    public sealed partial class ScreenFx
    {
        private const float Never = -100f, RepeatGap = 0.4f, ClutchSeconds = 3f, LowSeconds = 10f, HotSeconds = 5f;
        private float hitAt = Never, landedAt = Never, bumpAt = Never, heldAt = Never, freeAt = Never, pushAt = Never;
        private float wantedAt = Never, calledAt = Never, lateAt = Never, lostAt = Never, gotAt = Never, deliveredAt = Never, starAt = Never;
        private int chain, completed;
        private float contact, secondsLeft = float.MaxValue, pushSide = 1f;
        private bool held, wanted, late, lost, starred, clutch;
        private Vector3 launch;
        private Vector2 hitSide, bumpSide, lostPoint;

        private float Since(float moment) => now - moment;

        // --- What the rider reports -------------------------------------------------------------------------------
        private void OnLaunch(Vector3 velocity) => launch = velocity;

        // A crash reports its contact first and the accident right after it; a bounce reports only the contact.
        private void OnContact(float strength) => contact = strength;

        private void OnAccident(Object source)
        {
            bool crashed = contact > 0f && motor.ReactionState == RiderReactionState.Airborne;
            contact = 0f;
            // Being caught has its own screen (WASTED), which slows time only when it finds it running normally.
            if (source is PoliceCrackdownEvent) { ReleaseTime(); return; }
            // Thrown by the monkey: the burst of the let-go is drawn instead.
            if (held || Since(hitAt) < RepeatGap) return;
            if (!crashed)
            {
                // Slipping only tilts the picture.
                if (motor.ReactionState == RiderReactionState.Sliding) { bumpAt = now; bumpSide = Vector2.zero; }
                return;
            }
            hitAt = now;
            hitSide = OnScreen(-Vector3.ProjectOnPlane(launch, Vector3.up).normalized);
            chain = Mathf.Min(3, motor.HazardChainCount);
            HoldTime(chain > 1 ? 0.05f + 0.02f * chain : 0.09f);
        }

        private void OnBump(Vector3 point)
        {
            if (motor.IsStarActive || Since(bumpAt) < RepeatGap) return;
            bumpAt = now;
            bumpSide = OnScreen(Vector3.ProjectOnPlane(point - transform.position, Vector3.up).normalized);
        }

        // --- Every frame ------------------------------------------------------------------------------------------
        private void DrawScenes()
        {
            if (contact > 0f) { landedAt = now; contact = 0f; }
            if (!Project(transform.position + Vector3.up, out var rider)) rider = Vector2.zero;
            Order();
            Food();
            Delivered();
            Star();
            Police();
            Grab();
            Bump();
            Hit(rider);
        }

        private void Hit(Vector2 rider)
        {
            float age = Since(hitAt);
            if (age > 4f) return;
            float power = 1f;
            if (chain > 1)
            {
                power = 0.65f + 0.17f * chain;
                float stay = 1f - Fade(1.6f, 2.9f, age);
                Rim(Red, (chain * 34f + 8f * Mathf.Sin(now * 5f)) * stay, 0.62f * stay);
                saturation *= 1f - 0.16f * chain * stay * Strength;
                roll += Mathf.Sin(now * 2.3f) * 0.9f * (chain - 1) * stay;
                zoom += 0.012f * chain * stay;
                art.Dizzy(rider + Vector2.up * 130f, now, stay * Fade(0.5f, 0.8f, age));
            }
            if (age < 0.09f)
            {
                saturation *= 0.12f;
                contrast = 45f * Strength;
                art.Lines(CartoonUiStyle.Ink, 0.85f * Strength, 0.4f, 17f, 1f, rider, 60);
            }
            else
            {
                saturation *= Mathf.Lerp(1f - 0.5f * Strength * power, 1f, Fade(0.1f, 1.3f, age));
                if (landedAt < hitAt && motor.IsAccidentAirborne)
                    art.Lines(CartoonUiStyle.Paper, 0.85f * Strength * (1f - Fade(0.6f, 1f, age)), 0.55f, 19f, now, Vector2.zero);
            }
            float left = 1f - Fade(0.06f, 0.8f, age);
            Rim(Red, 120f * power * (0.35f + 0.65f * left) * left, 0.9f * left, hitSide);
            roll += 3.2f * power * Ease(age, 4.5f) * Mathf.Cos(age * 17f);
            zoom += 0.05f * power * Ease(age, 7f);
            if (landedAt >= hitAt) drop += 16f * Ease(Since(landedAt), 14f);
        }

        private void Bump()
        {
            float age = Since(bumpAt);
            if (age > 1f) return;
            float left = 1f - Fade(0.04f, 0.42f, age);
            if (bumpSide != Vector2.zero) Rim(Amber, 120f * left, 0.85f * left, bumpSide, true);
            roll += 1.1f * Ease(age, 7f) * Mathf.Cos(age * 15f);
        }

        // Held by a monkey: the rim closes in, and each A/D press pushes it back.
        private void Grab()
        {
            bool grabbed = motor.MonkeyEscapeRemaining > 0f;
            if (grabbed && !held) heldAt = now;
            if (!grabbed && held) { freeAt = now; HoldTime(0.06f); }
            held = grabbed;
            if (held)
            {
                var keys = Keyboard.current;
                if (keys != null && (keys.aKey.wasPressedThisFrame || keys.dKey.wasPressedThisFrame))
                {
                    pushAt = now;
                    pushSide = keys.aKey.wasPressedThisFrame ? 1f : -1f;
                }
                float age = Since(heldAt), push = Mathf.Pow(1f - Mathf.Clamp01(Since(pushAt) / 0.24f), 2f);
                Rim(Plum, (80f + 34f * Mathf.Min(age, 4f) - 46f * push) * Fade(0f, 0.25f, age), 0.9f);
                saturation *= 1f - 0.25f * Strength;
                roll += 1.1f * push * pushSide;
                zoom += 0.03f * Fade(0f, 0.4f, age);
                return;
            }
            float free = Since(freeAt);
            if (free > 0.8f) return;
            float left = 1f - Fade(0f, 0.45f, free);
            Rim(Plum, 170f * left * left, 0.9f * left);
            art.Lines(CartoonUiStyle.Paper, 0.85f * Strength * (1f - Fade(0.3f, 0.7f, free)), 0.55f, 13f, now, Vector2.zero);
        }

        // Wanted: red on the left and blue on the right take turns, about once a second.
        private void Police()
        {
            bool chased = police != null && police.IsActive && !police.IsLeaving && police.Stars > 0;
            if (chased && !wanted) wantedAt = now;
            wanted = chased;
            if (!chased) return;
            float age = Since(wantedAt), swing = Mathf.Sin(age * Mathf.PI * 1.9f), start = Fade(0f, 0.2f, age);
            float size = 0.7f + 0.15f * Mathf.Min(police.Stars, 5);
            for (int side = -1; side <= 1; side += 2)
            {
                float lit = Fade(-0.5f, 0.7f, -swing * side);
                Rim(side < 0 ? Red : Blue, (34f + 76f * lit) * size * start, (0.35f + 0.5f * lit) * start, new Vector2(side, 0f), true);
            }
        }

        // The delivery clock: a beat each second for the last ten, then the moment it turns late.
        private void Order()
        {
            bool running = session.ActiveOrder != null && session.HasPickedUp;
            bool isLate = running && session.IsOrderLate;
            float left = running && !isLate ? (float)session.OrderRemainingSeconds : float.MaxValue;
            if (left <= 20f && secondsLeft > 20f && secondsLeft < float.MaxValue) calledAt = now;
            if (isLate && !late) { lateAt = now; HoldTime(0.08f); }
            late = isLate;
            if (late)
            {
                float age = Since(lateAt), settle = Fade(0f, 0.7f, age);
                saturation *= Mathf.Lerp(1f - 0.85f * Strength, 1f, Fade(0.15f, 1.5f, age));
                brightness *= Mathf.Lerp(1f - 0.18f * Strength, 1f, Fade(0.1f, 0.9f, age));
                Rim(Brick, Mathf.Lerp(230f, 30f, settle), Mathf.Lerp(0.9f, 0.6f, settle));
                roll += 1.8f * Ease(age, 6f) * Mathf.Cos(age * 16f);
                ClockBump = 0.4f * Ease(age, 5f);
            }
            else if (left <= LowSeconds)
            {
                float near = 1f - left / LowSeconds, beat01 = Mathf.Ceil(left) - left;
                float beat = Ease(beat01, 5f) + 0.45f * Ease(Mathf.Abs(beat01 - 0.26f), 16f);
                bool hot = left <= HotSeconds;
                Rim(hot ? Red : Amber, Mathf.Lerp(34f, 90f, near) + beat * Mathf.Lerp(40f, 95f, near), Mathf.Lerp(0.5f, 0.82f, near) + 0.1f * beat);
                ClockBump = beat * Mathf.Lerp(0.14f, 0.34f, near);
                if (hot)
                {
                    ClockShake = Mathf.Sin(now * 60f) * 3f * Ease(beat01, 4f);
                    zoom += 0.018f * beat;
                    saturation *= 1f - 0.18f * near * Strength;
                }
            }
            else if (Since(calledAt) < 1.2f) ClockBump = 0.34f * Ease(Since(calledAt), 4f);
            // Kept for Delivered: the order is gone by the time the delivery is seen.
            if (running) secondsLeft = isLate ? float.MaxValue : left;
        }

        // Food on the ground or stolen: a thin cold rim until it is back; a dropped bag also gets a moment of spotlight.
        private void Food()
        {
            bool missing = session.Stage == DeliveryStage.FoodDropped || session.Stage == DeliveryStage.FoodLost;
            if (missing && !lost) lostAt = now;
            if (!missing && lost && session.Stage == DeliveryStage.Carrying) gotAt = now;
            lost = missing;
            if (lost)
            {
                float age = Since(lostAt);
                saturation *= 1f - 0.25f * Strength;
                if (age < 2.1f && session.DroppedFood != null && Project(session.DroppedFood.position + Vector3.up * 0.25f, out lostPoint))
                    art.Spot(Night, lostPoint, Mathf.Lerp(620f, 120f, Fade(0.1f, 0.45f, age)),
                        0.7f * Strength * Fade(0.1f, 0.3f, age) * (1f - Fade(1.5f, 2.1f, age)));
                Rim(Navy, 44f + 7f * Mathf.Sin(now * 3f), 0.75f * Fade(0f, 0.4f, age));
                return;
            }
            float got = 1f - Fade(0f, 0.55f, Since(gotAt));
            Rim(CartoonUiStyle.Mint, 120f * got, 0.9f * got);
        }

        // An on-time delivery; with three seconds or less to spare it turns gold and slows down for a moment.
        private void Delivered()
        {
            if (session.CompletedCount != completed)
            {
                bool more = session.CompletedCount > completed;
                completed = session.CompletedCount;
                if (more && session.LastResult != null && !session.LastResult.WasLate)
                {
                    deliveredAt = now;
                    clutch = secondsLeft <= ClutchSeconds;
                    if (clutch) HoldTime(0.5f, 0.35f);
                    else HoldTime(0.06f);
                }
                secondsLeft = float.MaxValue;
            }
            float age = Since(deliveredAt);
            if (age > 2.7f) return;
            if (clutch)
            {
                float left = 1f - Fade(0.1f, 0.9f, age);
                art.Lines(Gold, 0.95f * Strength * (1f - Fade(0.35f, 0.9f, age)), 0.5f, 20f, now, Vector2.zero);
                Rim(Gold, 130f * left, 0.95f * left);
                saturation *= 1f + 0.35f * Strength * (1f - Fade(0.3f, 1.6f, age));
                zoom += 0.07f * Ease(age, 6f);
                art.Confetti(age, Mathf.RoundToInt(84f * Strength), GoldScraps);
            }
            else
            {
                float left = 1f - Fade(0.05f, 0.7f, age);
                Rim(CartoonUiStyle.Mint, 150f * left, 0.95f * left);
                saturation *= 1f + 0.3f * Strength * (1f - Fade(0.2f, 1.4f, age));
                zoom += 0.035f * Ease(age, 6f);
                art.Confetti(age, Mathf.RoundToInt(46f * Strength), Scraps);
            }
        }

        // 무적 질주: gold rim and speed lines; the rim blinks for the last second.
        private void Star()
        {
            bool running = motor.IsUnstoppable;
            if (running && !starred) starAt = now;
            starred = running;
            if (!running) return;
            float age = Since(starAt), start = Fade(0f, 0.2f, age), left = motor.SkillSecondsLeft(GrowthNode.Unstoppable);
            bool ending = left < 1f, dim = ending && Mathf.Sin((1f - left) * Mathf.PI * 5f) > 0f;
            Rim(Gold, (46f + 100f * Ease(age, 5f) + 8f * Mathf.Sin(now * 8f)) * start * (dim ? 0.25f : 1f), 0.85f * start);
            art.Lines(CartoonUiStyle.Paper, 0.7f * Strength * start * (ending ? 0.5f : 1f), 0.5f, 17f, now, Vector2.zero);
            saturation *= 1f + 0.25f * Strength * start;
        }
    }
}
