using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // List 3 "빨려드는 맨홀" (use): an open manhole whirls the rider in and spits them up out of a paired lid on another
    // manhole spot 25~60 m away. A shortcut with no control: they land wherever the geyser throws them.
    public sealed class SwallowManhole : GroundEvent
    {
        [SerializeField] private HazardCandidates candidates;
        [SerializeField] private Transform swirl;
        [SerializeField] private Transform exitLid;
        [SerializeField] private Transform geyser;
        [Header("Test values")]
        [SerializeField] private Vector3 mouthCenter = new Vector3(0f, 0.5f, 0f);
        [SerializeField] private Vector3 mouthSize = new Vector3(1.5f, 1f, 1.5f);
        [SerializeField] private Vector2 exitDistance = new Vector2(25f, 60f);
        [SerializeField, Min(0f)] private float swallowSeconds = 0.4f;
        [SerializeField, Min(0f)] private float swallowTurnDegrees = 900f;
        [SerializeField, Min(0f)] private float upwardSpeed = 22f;
        [SerializeField, Min(0f)] private float forwardSpeed = 6f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.6f;
        [SerializeField, Min(0.1f)] private float geyserSeconds = 0.8f;
        [SerializeField, Min(0f)] private float idleSwirlDegrees = 200f;

        private enum Phase { Ready, Swallowing, Spent }
        private Phase phase;
        private float phaseAt, geyserUntil;
        private Vector3 exitPosition, exitForward, entryHeading;
        private bool hasExit;

        protected override void Begin()
        {
            PickExit();
            if (exitLid != null)
            {
                exitLid.gameObject.SetActive(hasExit);
                if (hasExit) exitLid.SetPositionAndRotation(exitPosition, Quaternion.LookRotation(exitForward, Vector3.up));
            }
            if (geyser != null) geyser.gameObject.SetActive(false);
        }

        private void PickExit()
        {
            hasExit = false;
            if (candidates == null) return;
            var open = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
            var choices = new List<HazardCandidate>();
            foreach (var c in candidates.Candidates)
            {
                if (c.type != "manhole") continue;
                float d = Flat(c.position - transform.position).magnitude;
                if (d >= exitDistance.x && d <= exitDistance.y && open.PointOpen(c.position)) choices.Add(c);
            }
            if (choices.Count == 0) return;
            var pick = choices[Random.Range(0, choices.Count)];
            exitPosition = pick.position;
            exitForward = Flat(pick.rotation * Vector3.forward);
            if (exitForward.sqrMagnitude < 0.01f) exitForward = Vector3.forward;
            exitForward.Normalize();
            hasExit = true;
        }

        private void Update()
        {
            if (!Ready) return;
            float spin = phase == Phase.Swallowing ? idleSwirlDegrees * 4f : idleSwirlDegrees;
            if (swirl != null) swirl.Rotate(0f, spin * Time.deltaTime, 0f, Space.Self);
            if (geyser != null && geyser.gameObject.activeSelf)
            {
                float left = geyserUntil - Time.time;
                if (left <= 0f) geyser.gameObject.SetActive(false);
                else geyser.localScale = new Vector3(1f, Mathf.Clamp01(left / geyserSeconds) * 1.2f + 0.2f, 1f);
            }
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            switch (phase)
            {
                case Phase.Ready:
                    if (!CanStrike || !RiderIn(mouthCenter, mouthSize)) break;
                    entryHeading = RiderHeading;
                    if (RiderOnFeet && swallowSeconds > 0f)
                    {
                        phase = Phase.Swallowing;
                        phaseAt = Time.time;
                        rider.SetVarietySpeed(this, 0f, swallowSeconds + 0.1f);
                        rider.GroundHalt();
                        Sound("manhole_burst", transform.position);
                    }
                    else SpitOut();
                    break;
                case Phase.Swallowing:
                    // Whirl toward the middle, then out the other lid.
                    var pull = Flat(transform.position - RiderFeet);
                    rider.GroundCarry(pull * Mathf.Min(1f, 8f * Time.fixedDeltaTime));
                    rider.GroundTurn(swallowTurnDegrees * Time.fixedDeltaTime);
                    if (Time.time - phaseAt >= swallowSeconds) SpitOut();
                    break;
                case Phase.Spent:
                    if (!RiderIn(mouthCenter, mouthSize * 1.3f)) phase = Phase.Ready;
                    break;
            }
        }

        private void SpitOut()
        {
            phase = Phase.Spent;
            rider.ClearVarietySpeed(this);
            var from = hasExit ? exitPosition : transform.position;
            var forward = hasExit ? exitForward * Mathf.Sign(Vector3.Dot(entryHeading, exitForward) + 0.001f) : entryHeading;
            var velocity = Vector3.up * upwardSpeed + forward * forwardSpeed;
            float lift = riderShape.bounds.center.y - riderShape.bounds.min.y + 0.1f;
            bool thrown = hasExit
                ? rider.TryGroundWarp(this, from + Vector3.up * lift + (rider.transform.position - riderShape.bounds.center), velocity, recoverySeconds)
                : rider.TryGroundBoost(this, velocity, recoverySeconds);
            if (!thrown) return;
            if (geyser != null)
            {
                geyser.SetParent(hasExit && exitLid != null ? exitLid : transform, false);
                geyser.localPosition = Vector3.zero;
                geyser.gameObject.SetActive(true);
                geyserUntil = Time.time + geyserSeconds;
            }
            Sound("hydrant_spray", from);
            Note(hasExit ? $"swallowed, out {Flat(from - transform.position).magnitude:0} m away" : "swallowed, no exit, out the same hole");
        }

        private void OnDisable()
        {
            if (rider != null) rider.ClearVarietySpeed(this);
            phase = Phase.Ready;
        }
    }
}
