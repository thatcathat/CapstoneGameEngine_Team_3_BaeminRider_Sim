using System;
using System.Reflection;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // The growth tree's actions, when the run's build has them (growth measurement, 2026-12-10). The bot calls what the
    // keys call (no OS input; the input map stays blocked):
    //   ★ 무적 질주 · 불도저   Q (RiderMotor.TryUseStar) as soon as the charge is there; the charge comes with each pickup,
    //                         so this is right after picking up the food. A refused press (in the air, carried) retries.
    //   ★ 제트팩              never pressed.
    //   연타 탈출 (every build, team rule 12/10): A/D while carried (RiderMotor.MashGrab) and Space while chickens cling
    //                         (RiderMotor.MashChickens), at a human mash rate. With 빠른 탈출 the A/D presses also break free.
    //   -measureFight 1      punch whatever stands in the fist's reach ahead (walkers, animals, boxer cats, pigeons, thieves;
    //                         not recipients), like a player clearing the way. Off by default so the baseline stays comparable;
    //                         it makes the 싸우기 tree measurable (12/10: without it the bot only punches recipients and thieves).
    //                         With 차 쳐내기 a running car in the fist (×1.6 at rank 2) is a target too; with 동물 쳐내기 a
    //                         barking or charging dog, a leaping monkey or chasing chickens in the fist's column
    //                         (RiderMotor.FistTouches, phases read like the dog variant does).
    // The build itself comes from -growthStars / -growthPreset, which the game applies to each run's first day scene.
    public sealed partial class MeasureBot3
    {
        private const double MashInterval = 0.12;
        private double nextMashAt;
        private static FieldInfo MonkeyPhaseField => Field(typeof(MonkeyHazard), "phase");
        private static FieldInfo FlockPhaseField => Field(typeof(ChaseFlockHazard), "phase");
        private MonkeyHazard[] monkeys = new MonkeyHazard[0];
        private ChaseFlockHazard[] flocks = new ChaseFlockHazard[0];
        private readonly Collider[] aheadHits = new Collider[32];
        private int startBreakFrees;

        private void BeginSkills()
        {
            var run = session.Progress;
            var settings = session.GrowthSettings;
            record.growthPreset = PassedArgument(GrowthTree.PresetArgument) ?? "";
            record.growthBuild = GrowthTree.Summary(run);
            record.growthStars = run.Stars;
            record.growthPointsSpent = GrowthTree.SpentPoints(run);
            record.growthPointsTotal = GrowthTree.TotalPoints(run.Stars, settings);
            record.growthProblems = GrowthTree.RuleProblems(run, settings);
            record.star = rider.Star?.ToString() ?? "";
            if (record.growthProblems.Length > 0) Debug.LogWarning($"[Measure3] growth build breaks the tree rules: {record.growthProblems}");
            startBreakFrees = rider.BreakFrees;
            monkeys = UnityEngine.Object.FindObjectsByType<MonkeyHazard>(FindObjectsSortMode.None);
            flocks = UnityEngine.Object.FindObjectsByType<ChaseFlockHazard>(FindObjectsSortMode.None);
            nextMashAt = 0;
            rider.StarUsed += OnStarUsed;
        }

        private void EndSkills()
        {
            if (rider == null) return;
            rider.StarUsed -= OnStarUsed;
            record.breakFrees = rider.BreakFrees - startBreakFrees;
        }

        private void OnStarUsed(GrowthNode star) { if (driving) record.starUses++; }

        // Every fixed step, before driving (also while carried, when driving waits).
        private void UseSkills()
        {
            var star = rider.Star;
            if ((star == GrowthNode.Unstoppable || star == GrowthNode.Bulldozer) && rider.StarCharged && !rider.IsStarActive)
                rider.TryUseStar();
            bool chickens = rider.IsChickenClinging;
            if ((rider.IsCarried || chickens) && Time.timeAsDouble >= nextMashAt)
            {
                nextMashAt = Time.timeAsDouble + MashInterval;
                if (rider.IsCarried) rider.MashGrab();
                if (chickens) rider.MashChickens();
                record.breakFreePresses++;
            }
            PunchAhead();
        }

        // The same sphere RiderMotor.TryPunch uses (fist reach and height along the view), so a punch here lands.
        private void PunchAhead()
        {
            if (!config.Fight || !session.CanMove || rider.IsCarried || rider.IsRecovering || rider.IsSlipping || Time.time < nextPunchAt) return;
            var forward = Flat(proxy.forward);
            if (forward.sqrMagnitude < 0.01f) return;
            forward.Normalize();
            var center = rider.FistCenter(forward);
            var growth = session.Growth;
            float radius = rider.PunchRadius;
            // The car fist is wider (차 쳐내기 2); everything else still needs the ordinary fist.
            bool cars = growth.CarKnockRank > 0;
            int count = Physics.OverlapSphereNonAlloc(center, cars ? Mathf.Max(radius, rider.CarFistRadius) : radius, aheadHits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = aheadHits[i];
                if (hit.attachedRigidbody == body) continue;
                var car = cars ? hit.GetComponentInParent<TrafficCar>() : null;
                if (car != null) { if (!car.IsWrecked) { PunchNow(); return; } continue; }
                var target = hit.GetComponentInParent<IPunchable>();
                if (target == null || target is DeliveryResident || (hit.ClosestPoint(center) - center).sqrMagnitude > radius * radius) continue;
                PunchNow();
                return;
            }
            if (growth.AnimalKnockRank <= 0) return;
            float floor = rider.FistFloor;
            foreach (var dog in dogs)
                if (Charging(dog, DogPhaseField, "Bark", "Charge") && RiderMotor.FistTouches(dog, center, radius, floor)) { PunchNow(); return; }
            foreach (var monkey in monkeys)
                if (Charging(monkey, MonkeyPhaseField, "Jumping") && RiderMotor.FistTouches(monkey, center, radius, floor)) { PunchNow(); return; }
            foreach (var flock in flocks)
                if (Charging(flock, FlockPhaseField, "Chasing") && RiderMotor.FistTouches(flock, center, radius, floor)) { PunchNow(); return; }
        }

        private void PunchNow()
        {
            Punch();
            record.aheadPunches++;
        }

        // An animal near the rider in one of the phases the fist knocks it out of.
        private bool Charging(MonoBehaviour animal, FieldInfo phase, params string[] phases)
            => animal != null && animal.isActiveAndEnabled && (animal.transform.position - body.position).sqrMagnitude < 64f
                && Array.IndexOf(phases, phase.GetValue(animal).ToString()) >= 0;

        private static string PassedArgument(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
