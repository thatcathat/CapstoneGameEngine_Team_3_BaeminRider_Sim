using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // 수배 별: only the rider hitting an officer or the police car raises them (+1, up to the maximum). ★1 the officer that
    // was hit runs after the rider, ★2 both, from ★3 the car rams too. An officer within reach or the ramming car throws
    // the rider very far with WASTED (WastedScreen); after it the stars are gone. No police near for a while: 수배 해제.
    public sealed partial class PoliceCrackdownEvent
    {
        private readonly HashSet<PoliceOfficer> chasers = new HashSet<PoliceOfficer>();
        private readonly Dictionary<Object, float> lastHit = new Dictionary<Object, float>();
        private readonly RaycastHit[] throwHits = new RaycastHit[16];
        private float escapeTime;

        public int Stars { get; private set; }
        public bool Caught { get; private set; }
        public int CatchCount { get; private set; }
        public Vector3 LastCatchLaunch { get; private set; }
        public float StarsRaisedAt { get; private set; } = float.NegativeInfinity;
        public float ClearedAt { get; private set; } = float.NegativeInfinity;
        public bool IsChasing(PoliceOfficer officer) => officer != null && officer.Chasing;
        public event System.Action<int> StarsChanged;

        public void OfficerHit(PoliceOfficer officer)
        {
            if (!Counts(officer)) return;
            chasers.Add(officer);
            Raise();
        }

        public void CruiserHit(PoliceCruiser car)
        {
            if (car != cruiser || !Counts(car)) return;
            PoliceOfficer nearest = null;
            float best = float.PositiveInfinity;
            foreach (var officer in officers)
            {
                if (officer == null) continue;
                float distance = (officer.transform.position - rider.transform.position).sqrMagnitude;
                if (distance < best) { best = distance; nearest = officer; }
            }
            if (nearest != null) chasers.Add(nearest);
            Raise();
        }

        private void OnCarStruck(TrafficCar car)
        {
            if (cruiser != null && car != null && car.Police == cruiser) CruiserHit(cruiser);
            else if (car != null && car.Police == null) Misdeed(ReportCarBody);
        }

        private bool Counts(Object target)
        {
            if (phase != Phase.Patrol || Caught || target == null) return false;
            if (lastHit.TryGetValue(target, out float at) && Time.time - at < settings.HitCooldown) return false;
            lastHit[target] = Time.time;
            return true;
        }

        private void Raise()
        {
            // Thrown into them by something else: still a star, but the screen says it was not the rider's fault.
            if (rider.IsRecovering) UnfairAt = Time.time;
            EndInspection(false);
            Stars = Mathf.Min(settings.MaximumStars, Stars + 1);
            StarsRaisedAt = Time.time;
            escapeTime = 0f;
            StarsChanged?.Invoke(Stars);
        }

        private void ResetWanted()
        {
            bool had = Stars > 0;
            Stars = 0;
            Caught = false;
            chasers.Clear();
            lastHit.Clear();
            escapeTime = 0f;
            if (had) StarsChanged?.Invoke(0);
        }

        private void FixedUpdate()
        {
            if (!IsActive || session.IsPaused) return;
            if (phase == Phase.Leaving) { LeaveStep(); return; }
            officers.RemoveAll(officer => officer == null);
            if (Caught)
            {
                if (wasted != null && wasted.IsShowing) return;
                // After the WASTED: the stars are gone, the police go back to their places.
                ResetWanted();
            }
            InspectionStep();
            LaunchedStep();
            var at = rider.transform.position;
            float nearest = float.PositiveInfinity;
            foreach (var officer in officers)
            {
                var offset = at - officer.transform.position;
                nearest = Mathf.Min(nearest, Flat(offset).magnitude);
                bool chase = Stars > 0 && (Stars >= 2 || chasers.Contains(officer));
                if (!chase) { officer.StopChase(); continue; }
                officer.Chase(at, rider.BaseSpeed * settings.OfficerRunShare);
                bool near = !officer.Walker.IsFlying && Mathf.Abs(offset.y) < 2f;
                // In reach: the baton swing starts; where it lands the rider is thrown, if still within a step of it.
                if (near && !officer.IsSwinging && Flat(offset).magnitude <= settings.CatchReach) officer.Swing();
                if (officer.HitNow() && near && Flat(offset).magnitude <= settings.CatchReach + 0.8f && TryCatch(officer.transform.position)) return;
            }
            if (cruiser != null)
            {
                nearest = Mathf.Min(nearest, Flat(at - cruiser.transform.position).magnitude);
                if (Stars >= settings.CarChaseStars && !cruiser.Car.IsWrecked)
                {
                    cruiser.Drive(at, settings.CarChaseSpeed, settings.CarTurnDegrees, false);
                    var front = cruiser.transform.position + cruiser.transform.forward * (cruiser.Car.Length * 0.5f);
                    if (Flat(at - front).magnitude <= settings.CarCatchReach && Mathf.Abs(at.y - front.y) < 2f && CatchByCar(cruiser)) return;
                }
                // A car that already left its lane waits where it is until it leaves.
                else if (cruiser.Chasing) cruiser.Drive(cruiser.transform.position, 0f, settings.CarTurnDegrees, false);
            }
            if (Stars == 0) return;
            escapeTime = nearest > settings.EscapeRadius ? escapeTime + Time.fixedDeltaTime : 0f;
            if (escapeTime < settings.EscapeSeconds) return;
            ResetWanted();
            ClearedAt = Time.time;
        }

        public bool CatchByCar(PoliceCruiser car) => car == cruiser && Stars >= settings.CarChaseStars && TryCatch(car.transform.position);

        // Thrown away from the officer or car, or along the clearest street nearby when a wall is close. ★ skills refuse it.
        private bool TryCatch(Vector3 from)
        {
            if (Caught || phase != Phase.Patrol) return false;
            var origin = rider.transform.position;
            var direction = ClearestDirection(origin, Flat(origin - from));
            var launch = direction * settings.CatchForward + Vector3.up * settings.CatchLift;
            if (!rider.TryHazardCrash(this, launch, settings.CatchRecovery)) return false;
            Caught = true;
            CatchCount++;
            LastCatchLaunch = launch;
            foreach (var officer in officers) officer.StopChase();
            AudioManager.Instance?.PlaySFX("npc_punch");
            if (wasted != null) wasted.Play(settings.WastedSeconds, settings.SlowTimeScale);
            return true;
        }

        // The preferred way if a flight's length is clear of walls there, otherwise the clearest of 16 ways round.
        public Vector3 ClearestDirection(Vector3 origin, Vector3 preferred)
        {
            preferred = preferred.sqrMagnitude > 0.0001f ? preferred.normalized : Flat(rider.transform.forward).normalized;
            float needed = settings.CatchForward * 2f * settings.CatchLift / (-Physics.gravity.y * rider.AccidentGravityScale);
            var best = preferred;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < 16; i++)
            {
                var way = Quaternion.Euler(0f, (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * 22.5f, 0f) * preferred;
                float clear = Clearance(origin, way, needed);
                if (i == 0 && clear >= needed) return preferred;
                float score = clear - i * 0.2f;
                if (score > bestScore) { bestScore = score; best = way; }
            }
            return best;
        }

        // Free of walls along the arc (chest height and the top of the flight) and landing on ground, not a roof.
        private float Clearance(Vector3 origin, Vector3 direction, float length)
        {
            float clear = Mathf.Min(Cast(origin + Vector3.up * 1.2f, direction, length), Cast(origin + Vector3.up * 4.5f, direction, length));
            var landing = origin + direction * Mathf.Min(clear, length);
            if (!Physics.Raycast(landing + Vector3.up * 12f, Vector3.down, out var ground, 30f, ~0, QueryTriggerInteraction.Ignore)
                || ground.rigidbody == null && ground.point.y > origin.y + 1.5f) clear *= 0.5f;
            return clear;
        }

        private float Cast(Vector3 from, Vector3 direction, float length)
        {
            int count = Physics.SphereCastNonAlloc(from, 0.45f, direction, throwHits, length, ~0, QueryTriggerInteraction.Ignore);
            float clear = length;
            for (int i = 0; i < count; i++)
                if (throwHits[i].rigidbody == null && throwHits[i].normal.y < 0.6f) clear = Mathf.Min(clear, throwHits[i].distance);
            return clear;
        }
    }
}
