using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // 무적 질주·불도저 (★) while they run: no hazard, event, car or person can throw, grab, trip, cling to or slow the
    // rider, because every accident entry asks StarShield first. The bulldozer also throws what it touches, with the
    // hit responses those things already have: walkers and the recipient go flying like a body knock (same anger roll),
    // cars are thrown tumbling, the boxer cat and the truck bed take a punch, moving-truck cargo and rolling melons are
    // pushed away.
    // A delivery and food recovery still need a punch, as with any body contact.
    public sealed partial class RiderMotor
    {
        private readonly HashSet<Object> bulldozed = new HashSet<Object>();
        private readonly Collider[] bulldozerHits = new Collider[32];

        // True when the running star refuses this accident; the bulldozer throws its source as well.
        private bool StarShield(Object source)
        {
            if (!IsStarActive) return false;
            if (IsBulldozing && source is Component hit) Bulldoze(hit);
            return true;
        }

        // Every physics step of the bulldozer: whatever is within reach of the body.
        private void TickBulldozer()
        {
            if (!IsBulldozing || session.IsPaused || session.IsSettled) return;
            var bounds = capsule.bounds;
            float reach = Tuning.BulldozerReach;
            float radius = Mathf.Min(bounds.extents.x, bounds.extents.z) + reach;
            var offset = Vector3.up * Mathf.Max(0f, bounds.extents.y + reach - radius);
            int count = Physics.OverlapCapsuleNonAlloc(bounds.center + offset, bounds.center - offset, radius, bulldozerHits,
                punchMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var other = bulldozerHits[i].attachedRigidbody;
                if (other != null && other != body) Bulldoze(other);
            }
        }

        // Each thing once per use of Q.
        private void Bulldoze(Component hit)
        {
            if (hit == null) return;
            var s = Tuning;
            var away = Vector3.ProjectOnPlane(hit.transform.position - body.position, Vector3.up);
            var ahead = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            var push = (ahead.normalized * 0.7f + away.normalized * 0.5f);
            push = push.sqrMagnitude > 0.0001f ? push.normalized : Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            var personLaunch = push * s.BulldozerPersonSpeed + Vector3.up * s.BulldozerPersonLift;
            var owner = hit.TryGetComponent<RagdollBody>(out var proxy) && proxy.Owner != null ? proxy.Owner : hit;
            var car = owner.GetComponentInParent<TrafficCar>();
            if (car != null)
            {
                if (!car.IsWrecked && bulldozed.Add(car)
                    && car.TryThrow(push * s.BulldozerCarSpeed + Vector3.up * s.BulldozerCarLift, Random.onUnitSphere * 4f))
                    AudioManager.Instance?.PlaySFX3D("vehicle_hit", car.transform.position);
                return;
            }
            var person = owner.GetComponentInParent<TrafficPedestrian>();
            if (person != null) { if (bulldozed.Add(person)) person.TryBulldozerKnock(personLaunch); return; }
            var recipient = owner.GetComponentInParent<DeliveryResident>();
            if (recipient != null) { if (bulldozed.Add(recipient)) recipient.TryBulldozerKnock(personLaunch); return; }
            var punchable = owner.GetComponentInParent<IPunchable>();
            if (punchable != null)
            {
                if (!(punchable is FoodThief) && bulldozed.Add((Object)punchable)) punchable.ReceivePunch(push);
                return;
            }
            Component loose = owner.GetComponentInParent<MovingTruckCargo>();
            if (loose == null) loose = owner.GetComponentInParent<RollingMelon>();
            var prop = loose != null ? loose.GetComponent<Rigidbody>() : null;
            if (prop != null && !prop.isKinematic && bulldozed.Add(prop)) prop.linearVelocity = personLaunch;
        }
    }
}
