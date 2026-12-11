using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Every accident entry asks StarShield first. While 무적 질주 or 불도저 runs, no hazard, event, car or person can
    // throw, grab, trip, cling to or slow the rider; for a while after an accident 맷집 does the same (「안 맞음!」),
    // except for manholes and hydrants, whose launch is a boost.
    // 불도저 (spec section 4, 12/10 "불도저가 무적보다 구림"): the moment it starts it stomps (everything within the
    // stomp radius is thrown), the body grows (RiderMotor.Giant.cs) and its reach grows with it, it runs 1.5× and
    // ignores mud. What it touches is thrown with the hit responses those things already have: walkers and the
    // recipient fly like a car hit and are not angered, cars are thrown tumbling, the boxer cat and the truck bed take a
    // punch, moving-truck cargo is pushed away. 폭주 adds seconds for each thing thrown, 도미노 lets thrown walkers and
    // cars set off what they hit.
    // A delivery and food recovery still need a punch, as with any body contact.
    public sealed partial class RiderMotor
    {
        private readonly HashSet<Object> bulldozed = new HashSet<Object>();
        private readonly Collider[] bulldozerHits = new Collider[64];
        // Things the current bulldozer use has thrown, and the seconds 폭주 has added to it.
        public int BulldozedThisUse => bulldozed.Count;
        public float RampageSeconds { get; private set; }

        // 폭주: seconds added for this many things thrown, capped.
        public static float RampageBonus(int knocks, GrowthSettings s) => Mathf.Min(s.RampageMaxSeconds, Mathf.Max(0, knocks) * s.RampageSecondsPerKnock);

        // True when the running skill (or 맷집) refuses this accident; the bulldozer throws its source as well.
        private bool StarShield(Object source)
        {
            if (IsStarActive)
            {
                if (IsBulldozing && source is Component hit) Bulldoze(hit);
                return true;
            }
            // 맷집 lets a manhole or hydrant launch through (12/11 user rule): the launch is a free boost and keeps the
            // carried phone and food. The skills above still ignore them.
            if (source is GroundContactHazard { IsManholeOrHydrant: true }) return false;
            return ToughShield();
        }

        // The moment 2 starts the bulldozer: a fresh list, then the stomp.
        private void BeginBulldozer()
        {
            bulldozed.Clear();
            RampageSeconds = 0f;
            BeginGiant();
            Stomp();
        }

        // 쿵: everything within the stomp radius of the feet (the animals have no colliders and are tested by what is drawn).
        private void Stomp()
        {
            float radius = Tuning.BulldozerStompRadius;
            if (radius <= 0f) return;
            var feet = new Vector3(body.position.x, capsule.bounds.min.y, body.position.z);
            int count = Physics.OverlapSphereNonAlloc(feet + Vector3.up * 1f, radius, bulldozerHits, punchMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var other = bulldozerHits[i].attachedRigidbody;
                if (other != null && other != body) Bulldoze(other);
            }
            float floor = capsule.bounds.min.y, seconds = Tuning.FistKnockSeconds;
            var center = feet + Vector3.up * 1f;
            foreach (var dog in FindObjectsByType<DogHazard>(FindObjectsSortMode.None))
                if (dog.isActiveAndEnabled && FistTouches(dog, center, radius, floor) && dog.TryFistKnock()) Bulldozed(dog);
            foreach (var monkey in FindObjectsByType<MonkeyHazard>(FindObjectsSortMode.None))
                if (monkey.isActiveAndEnabled && FistTouches(monkey, center, radius, floor) && monkey.TryFistKnock(seconds)) Bulldozed(monkey);
            foreach (var flock in FindObjectsByType<ChaseFlockHazard>(FindObjectsSortMode.None))
                if (flock.isActiveAndEnabled && FistTouches(flock, center, radius, floor) && flock.TryFistKnock(seconds)) Bulldozed(flock);
            AudioManager.Instance?.PlaySFX("vehicle_hit");
            var follow = view != null ? view.GetComponent<ThirdPersonCamera>() : null;
            if (follow != null) follow.Shake(20f, 0.3f);
        }

        // Every physics step of the bulldozer: whatever is within reach of the (giant) body, from the feet up.
        private void TickBulldozer()
        {
            if (!IsBulldozing || session.IsPaused || session.IsSettled) return;
            var bounds = capsule.bounds;
            float scale = BodyScale, reach = Tuning.BulldozerReach;
            float radius = Mathf.Min(bounds.extents.x, bounds.extents.z) * scale + reach;
            float top = bounds.size.y * scale + reach;
            var feet = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            var low = feet + Vector3.up * (radius - reach);
            var high = feet + Vector3.up * Mathf.Max(radius - reach, top - radius);
            int count = Physics.OverlapCapsuleNonAlloc(low, high, radius, bulldozerHits, punchMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var other = bulldozerHits[i].attachedRigidbody;
                if (other != null && other != body) Bulldoze(other);
            }
        }

        // Each thing once per use of 2.
        private void Bulldoze(Component hit)
        {
            if (hit == null || session == null) return;
            var s = Tuning;
            var away = Vector3.ProjectOnPlane(hit.transform.position - body.position, Vector3.up);
            var ahead = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            var push = ahead.normalized * 0.7f + away.normalized * 0.5f;
            push = push.sqrMagnitude > 0.0001f ? push.normalized : Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            var personLaunch = push * s.BulldozerPersonSpeed + Vector3.up * s.BulldozerPersonLift;
            bool domino = session.Growth.Domino;
            var owner = hit.TryGetComponent<RagdollBody>(out var proxy) && proxy.Owner != null ? proxy.Owner : hit;
            var car = owner.GetComponentInParent<TrafficCar>();
            if (car != null)
            {
                var launch = push * s.BulldozerCarSpeed + Vector3.up * s.BulldozerCarLift;
                if (!car.IsWrecked && !bulldozed.Contains(car) && car.TryThrow(launch, Random.onUnitSphere * 4f))
                {
                    car.ReportRiderStrike();
                    if (domino) car.ContinueChain(launch, 1, null);
                    Bulldozed(car);
                    AudioManager.Instance?.PlaySFX3D("vehicle_hit", car.transform.position);
                }
                return;
            }
            var person = owner.GetComponentInParent<TrafficPedestrian>();
            if (person != null) { if (!bulldozed.Contains(person) && person.TryBulldozerKnock(personLaunch, domino)) Bulldozed(person); return; }
            var recipient = owner.GetComponentInParent<DeliveryResident>();
            if (recipient != null) { if (!bulldozed.Contains(recipient) && recipient.TryBulldozerKnock(personLaunch)) Bulldozed(recipient); return; }
            var punchable = owner.GetComponentInParent<IPunchable>();
            if (punchable != null)
            {
                if (!(punchable is FoodThief) && !bulldozed.Contains((Object)punchable) && punchable.ReceivePunch(push)) Bulldozed((Object)punchable);
                return;
            }
            Component loose = owner.GetComponentInParent<MovingTruckCargo>();
            var prop = loose != null ? loose.GetComponent<Rigidbody>() : null;
            if (prop != null && !prop.isKinematic && !bulldozed.Contains(prop))
            {
                prop.linearVelocity = personLaunch;
                Bulldozed(prop);
            }
        }

        // One thing thrown by this use: 폭주 adds its seconds, 퇴치 수당 pays for what is not a person.
        private void Bulldozed(Object thing)
        {
            if (!bulldozed.Add(thing)) return;
            if (session == null) return;
            if (session.Growth.Rampage && IsBulldozing)
            {
                float added = RampageBonus(bulldozed.Count, Tuning);
                skillUntil[BulldozerSlot] += added - RampageSeconds;
                RampageSeconds = added;
            }
            session.TryPayKnock(thing);
        }
    }
}
