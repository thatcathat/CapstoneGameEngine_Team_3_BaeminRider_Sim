using UnityEngine;

namespace DeliveryRider
{
    // How the cat's phases look. Reads the phase and moves only the two models; the hazard itself decides everything.
    public sealed partial class BoxerCatHazard
    {
        private const float RiseSeconds = .8f, DizzySeconds = 1.8f, SwipeSpeed = 3.5f;
        private IncidentFx fx;
        private Phase shown;
        private Transform cat, boxer;
        private Vector3 catPlace, catSize;
        private Quaternion catTurn, boxerTurn;
        private readonly Transform[] fists = new Transform[2];
        private readonly Vector3[] fistsWere = new Vector3[2];
        private float shownAt, knockedOutAt = -9f, nextGather;
        private int shownHop;
        private bool transformed, glinted, fistsKnown;

        private void PrepareVisual()
        {
            if (restModel == null || modelVisual == null) return;
            cat = restModel.transform;
            catPlace = cat.localPosition;
            catTurn = cat.localRotation;
            catSize = cat.localScale;
            boxer = modelVisual.Root.transform;
            boxerTurn = boxer.localRotation;
            fists[0] = Footfalls.FindBone(boxer, "LeftHand");
            fists[1] = Footfalls.FindBone(boxer, "RightHand");
            fx = IncidentFx.For(this);
        }

        // The boxer springs out of the cloud instead of growing from two thirds.
        private float BoxerScale(float rise)
        {
            float t = Mathf.Clamp01((rise - .5f) * 2f);
            return fx != null ? IncidentFx.Pop(t) : Mathf.Lerp(.65f, 1f, t);
        }

        private void LateUpdate()
        {
            if (fx == null || session.IsSettled) return;
            float now = Time.time;
            if (shown != phase)
            {
                shown = phase;
                shownAt = now;
                if (phase == Phase.Rise) transformed = false;
                if (phase == Phase.Windup) glinted = false;
            }
            float age = now - shownAt, knockedOut = now - knockedOutAt;
            var feet = transform.position;

            float lift = 0f, spin = 0f, size = 1f, sway = 0f;
            if (phase == Phase.Rise)
            {
                float rise = 1f - Mathf.Clamp01(timer / RiseSeconds);
                if (rise < .5f)
                {
                    float power = rise * 2f;
                    lift = .35f * power * power;
                    spin = power * power * 720f;
                    size = 1f + .35f * power;
                    for (int i = IncidentFx.Due(ref nextGather, now, .033f); i > 0; i--) fx.Gather(feet);
                }
                else if (!transformed)
                {
                    transformed = true;
                    fx.Poof(feet, 1.3f, 1.15f);
                    fx.Ring(feet, 2.4f, .35f);
                    fx.Twinkles(feet);
                }
            }
            else if (phase == Phase.Rest && knockedOut < DizzySeconds)
            {
                sway = Mathf.Sin(now * 8f) * 5.7f * Mathf.Clamp01(DizzySeconds - knockedOut);
                fx.ShowDizzy(feet + Vector3.up * .95f, IncidentFx.Pop((knockedOut - .15f) / .25f) * Mathf.Clamp01((DizzySeconds - knockedOut) / .2f), .4f, .28f);
            }
            cat.localPosition = catPlace + Vector3.up * lift;
            cat.localRotation = Quaternion.Euler(0f, spin, sway) * catTurn;
            cat.localScale = catSize * size;

            int hop = Mathf.FloorToInt(hopTime * hopFrequency);
            if (hop != shownHop)
            {
                shownHop = hop;
                if (boxer.gameObject.activeInHierarchy && phase != Phase.Windup && phase != Phase.Strike && phase != Phase.Rise) fx.Footstep(feet, .5f, 2);
            }
            float lean = 0f;
            if (phase == Phase.Windup)
            {
                fx.ShowAlarm(feet + Vector3.up * 1.85f, age, windup + .04f, .8f);
                lean = -12.6f * IncidentFx.Smooth(0f, .16f, age);
                if (!glinted && age > .06f)
                {
                    glinted = true;
                    var fist = fists[hand] != null ? fists[hand].position : feet + Vector3.up;
                    fx.Glint(fist + transform.forward * .1f);
                }
            }
            else if (phase == Phase.Strike) lean = StrikeLean(strikeDuration, age);
            else if (phase == Phase.Recover) lean = 11.5f * (1f - IncidentFx.Smooth(0f, .5f, age));
            boxer.localRotation = Quaternion.Euler(lean, 0f, 0f) * boxerTurn;
            ShowSwipe(phase == Phase.Strike || phase == Phase.Windup && age > .12f || phase == Phase.Recover && age < .08f);
        }

        // A zero-length strike goes straight to the follow-through, as the attack clip does.
        private static float StrikeLean(float seconds, float age)
            => seconds > 0f ? Mathf.Lerp(-12.6f, 11.5f, IncidentFx.Smooth(0f, seconds, age)) : 11.5f;

        // Where the fist flew past in the last frame.
        private void ShowSwipe(bool striking)
        {
            if (!striking) { fistsKnown = false; return; }
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            for (int i = 0; i < fists.Length; i++)
            {
                if (fists[i] == null) continue;
                var at = fists[i].position;
                if (fistsKnown && (at - fistsWere[i]).magnitude > SwipeSpeed * dt) fx.Swipe(fistsWere[i], at);
                fistsWere[i] = at;
            }
            fistsKnown = true;
        }

        private void ShowHit(Vector3 direction)
        {
            if (fx == null) return;
            var at = rider.transform.position - direction * .25f;
            at.y = transform.position.y + 1.1f;
            fx.Impact(at, 2.5f, transform.position);
        }

        // Called just before the boxer is put back home as an ordinary cat.
        private void ShowReturn()
        {
            if (fx == null || session.IsSettled || phase == Phase.Wander || phase == Phase.Rest) return;
            fx.Poof(transform.position, 1.2f, 1f);
            fx.Poof(home, .7f, .7f);
        }
    }
}
