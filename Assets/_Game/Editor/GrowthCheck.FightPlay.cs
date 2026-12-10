using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryRider.Editor
{
    // Phase 3 Play (user decision 12/10 "차 받아치기 + 동물 쳐내기"), on day 6 after the phase 2 sections: a real running car
    // punched with the F key (차 받아치기), and a real dog, monkey and chicken flock punched as they come at the rider
    // (먼저 치기), each against a rank 0 control. The punch is aimed by turning the camera; where a frame of key latency
    // would let a 15 m/s animal through the fist, the punch the F key runs (RiderMotor.TryPunch) is called at the moment
    // the animal is in the fist. A try the street spoils (the car turns away, an animal grabs first) is staged again,
    // up to three times.
    public static partial class GrowthCheck
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly MethodInfo PunchMethod = typeof(RiderMotor).GetMethod("TryPunch", Private);
        private static readonly FieldInfo ViewField = typeof(RiderMotor).GetField("view", Private);
        private static readonly FieldInfo CameraYawField = typeof(ThirdPersonCamera).GetField("yaw", Private);
        private static readonly FieldInfo BirdsField = typeof(ChaseFlockHazard).GetField("birds", Private);
        private static readonly Collider[] fistHits = new Collider[32];
        private static TrafficCar stagedCar;
        private static bool fistLanded;

        private static string PhaseOf(Component hazard) => hazard.GetType().GetField("phase", Private).GetValue(hazard).ToString();
        private static Vector3 AimForward => Flat(((Transform)ViewField.GetValue(rider)).forward).normalized;
        private static void PunchNow() => PunchMethod.Invoke(rider, null);

        // The punch goes where the camera looks: turn the camera (and the view the rider reads) toward direction.
        private static void Aim(Vector3 direction)
        {
            var flat = Flat(direction).normalized;
            var follow = UnityEngine.Object.FindFirstObjectByType<ThirdPersonCamera>();
            if (follow != null) CameraYawField.SetValue(follow, Quaternion.LookRotation(flat).eulerAngles.y);
            ((Transform)ViewField.GetValue(rider)).rotation = Quaternion.LookRotation(flat);
        }

        private static bool FistHolds(TrafficCar car, float radius)
        {
            int count = Physics.OverlapSphereNonAlloc(rider.FistCenter(AimForward), radius, fistHits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) if (fistHits[i].GetComponentInParent<TrafficCar>() == car) return true;
            return false;
        }

        // A moving car with a straight lane ahead; the rider stands in that lane facing it, 7 m in front of its bonnet.
        private static IEnumerator StageCar()
        {
            stagedCar = null;
            var traffic = UnityEngine.Object.FindFirstObjectByType<TrafficNetwork>();
            foreach (var car in LiveCars())
            {
                if (traffic == null || car.PathIndex < 0 || traffic.Path(car.PathIndex).IsConnector || !traffic.IsPathOpen(car.PathIndex) || !OpenZone(car.transform.position)
                    || car.Distance + car.Length + 12f > traffic.Path(car.PathIndex).length || car.Speed < 6f) continue;
                traffic.Sample(car.PathIndex, car.Distance + car.Length * 0.5f + 7f, out var at, out var ahead);
                if (!Ground(at, out var feet) || !OpenZone(feet)) continue;
                Teleport(feet, -ahead);
                Aim(-ahead);
                stagedCar = car;
                yield return null;
                yield break;
            }
            throw new Exception("앞이 곧은 차선을 달리는 차가 없음");
        }

        // Punch once the car is in the fist (radius) but not yet in a smaller one (outside, 0 for none): with the F key,
        // or by the call it makes when a frame of key latency would carry the car past the gap. Then 0.6 s to see how
        // the car and the rider came out of it.
        private static IEnumerator PunchCar(float radius, float outside, bool key)
        {
            fistLanded = false;
            var car = stagedCar;
            yield return WaitFor(() =>
            {
                if (car == null || car.IsWrecked || rider.ReactionState != RiderReactionState.Normal) return true;
                if (!FistHolds(car, radius) || outside > 0f && FistHolds(car, outside)) return false;
                if (key) Tap(Key.F); else PunchNow();
                fistLanded = true;
                return true;
            }, 2.5, "차가 주먹에 들어옴", soft: true);
            yield return 0.6;
        }

        private static IEnumerator CarCounterChecks()
        {
            GrowthTree.DevApply("");
            yield return Settle();
            yield return StageCar();
            yield return PunchCar(rider.PunchRadius, 0f, true);
            Check(fistLanded && stagedCar != null && !stagedCar.IsWrecked, "차 받아치기 없음(대조): 달려오는 차가 주먹에 들어올 때 F → 차는 그대로 (실제 차)");

            GrowthTree.DevApply("fight:counter=1");
            int thrown = rider.CarsCountered, mark = 0;
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                yield return Settle();
                yield return StageCar();
                thrown = rider.CarsCountered;
                mark = riderStates.Count;
                yield return PunchCar(rider.PunchRadius, 0f, true);
                if (stagedCar != null && stagedCar.IsWrecked && fistLanded) break;
                Log($"차 받아치기 1 다시 놓음 ({attempt}번째: 주먹 {fistLanded}, 차 날아감 {stagedCar != null && stagedCar.IsWrecked}, 라이더 {rider.ReactionState})");
            }
            var flight = stagedCar != null ? stagedCar.GetComponent<Rigidbody>().linearVelocity : Vector3.zero;
            Check(stagedCar != null && stagedCar.IsWrecked && rider.CarsCountered == thrown + 1 && !ThrownSince(mark),
                $"차 받아치기 1: 달려오는 차가 주먹에 들어올 때 F → 차가 날아감(0.6초 뒤 {flight.magnitude:0.0} m/s), 라이더는 안 날아감 (실제 차)");

            GrowthTree.DevApply("fight:counter=2");
            yield return null;
            Check(Near(rider.CarFistRadius, rider.PunchRadius * 1.6f, 0.001f), $"차 받아치기 2: 차에 닿는 주먹 반경 {rider.PunchRadius:0.##} → {rider.CarFistRadius:0.##}m");
            bool far = false;
            for (int attempt = 1; attempt <= 3 && !far; attempt++)
            {
                yield return Settle();
                yield return StageCar();
                thrown = rider.CarsCountered;
                yield return PunchCar(rider.CarFistRadius, rider.PunchRadius, false);
                far = fistLanded && stagedCar != null && stagedCar.IsWrecked && rider.CarsCountered == thrown + 1;
                if (!far) Log($"차 받아치기 2 다시 놓음 ({attempt}번째: 주먹 {fistLanded}, 차 날아감 {stagedCar != null && stagedCar.IsWrecked})");
            }
            Check(far, $"차 받아치기 2: 1단계 주먹({rider.PunchRadius:0.##}m)에는 아직 안 닿은 차를 {rider.CarFistRadius:0.##}m 주먹으로 날림 (실제 차)");
            yield return Settle();
        }

        // An animal put in front of the rider; punched (the call F makes) the moment it is in the fist while coming on.
        private static IEnumerator PunchAnimal(MonoBehaviour animal, Func<bool> coming)
        {
            fistLanded = false;
            Aim(spotForward);
            yield return WaitFor(() =>
            {
                if (rider.IsCarried || rider.IsChickenClinging) return true;
                if (!coming() || !RiderMotor.FistTouches(animal, rider.FistCenter(AimForward), rider.PunchRadius, rider.FistFloor)) return false;
                PunchNow();
                fistLanded = true;
                return true;
            }, 6, animal.name + "이 주먹에 들어옴", soft: true);
        }

        private static IEnumerator FistKnockChecks()
        {
            for (int rank = 0; rank <= 1; rank++)
            {
                GrowthTree.DevApply(rank == 0 ? "" : "fight:first=1");
                // A dog: barks, charges at 15 m/s.
                bool done = false;
                for (int attempt = 1; attempt <= 3 && !done; attempt++)
                {
                    ClearStaged();
                    yield return Settle();
                    int knocked = rider.AnimalsKnocked, mark = riderStates.Count;
                    var dog = Spawn<DogHazard>("Dog.prefab", GroundAhead(7f), Quaternion.LookRotation(-spotForward));
                    yield return PunchAnimal(dog, () => PhaseOf(dog) == "Charge");
                    string after = PhaseOf(dog);
                    yield return WaitFor(() => rider.IsMonkeyCarried, 1.5, "개에게 잡힘", soft: true);
                    if (rank == 0) done = fistLanded && rider.IsMonkeyCarried;
                    else done = fistLanded && after == "Dizzy" && rider.AnimalsKnocked == knocked + 1 && !rider.IsCarried && !ThrownSince(mark);
                    if (!done) Log($"개 다시 놓음 ({attempt}번째: 주먹 {fistLanded}, 개 {after}, 잡힘 {rider.IsMonkeyCarried})");
                }
                Check(done, rank == 0 ? "먼저 치기 없음(대조): 돌진하는 개가 주먹에 들어올 때 쳐도 그대로 잡힘 (실제 개)"
                    : "먼저 치기 1: 돌진하는 개를 주먹으로 → 개가 어지러움, 라이더는 안 잡힘 (실제 개)");

                // A monkey: leaps 10 m at the rider in 0.7 s.
                done = false;
                for (int attempt = 1; attempt <= 3 && !done; attempt++)
                {
                    ClearStaged();
                    yield return Settle();
                    int knocked = rider.AnimalsKnocked;
                    var monkey = Spawn<MonkeyHazard>("Monkey.prefab", GroundAhead(4f), Quaternion.LookRotation(-spotForward));
                    yield return PunchAnimal(monkey, () => PhaseOf(monkey) == "Jumping");
                    string after = PhaseOf(monkey);
                    yield return WaitFor(() => rider.IsMonkeyCarried, rank == 0 ? 1.5 : 2.5, "원숭이에게 잡힘", soft: true);
                    if (rank == 0) done = fistLanded && rider.IsMonkeyCarried;
                    else done = fistLanded && after == "Returning" && rider.AnimalsKnocked == knocked + 1 && !rider.IsCarried;
                    if (!done) Log($"원숭이 다시 놓음 ({attempt}번째: 주먹 {fistLanded}, 원숭이 {after}, 잡힘 {rider.IsMonkeyCarried})");
                }
                Check(done, rank == 0 ? "먼저 치기 없음(대조): 뛰어드는 원숭이가 주먹에 들어올 때 쳐도 그대로 잡힘 (실제 원숭이)"
                    : "먼저 치기 1: 뛰어드는 원숭이를 주먹으로 → 잡지 못하고 돌아감, 2.5초 동안 다시 안 덤빔 (실제 원숭이)");

                // Chickens: a chasing bird is put in the fist and punched, then onto the rider's feet (where it lands).
                ClearStaged();
                yield return Settle();
                var flock = Spawn<ChaseFlockHazard>("Chickens.prefab", GroundAhead(5f), Quaternion.LookRotation(-spotForward));
                yield return WaitFor(() => PhaseOf(flock) == "Chasing", 2, "닭이 쫓아옴");
                var bird = ((Transform[])BirdsField.GetValue(flock))[0];
                int before = rider.AnimalsKnocked;
                Aim(spotForward);
                Ground(rider.FistCenter(AimForward), out var inFist);
                bird.position = inFist;
                Physics.SyncTransforms();
                fistLanded = RiderMotor.FistTouches(flock, rider.FistCenter(AimForward), rider.PunchRadius, rider.FistFloor);
                PunchNow();
                bool knockedFlock = rider.AnimalsKnocked == before + 1;
                float knockedAt = Time.time;
                double until = Now + 1.0;
                while (Now < until && !rider.IsChickenClinging) { bird.position = RiderFeet; yield return null; }
                bool clung = rider.IsChickenClinging;
                if (rank == 0) Check(fistLanded && !knockedFlock && clung, "먼저 치기 없음(대조): 주먹에 든 닭을 쳐도 그대로 라이더에게 붙음 (실제 닭)");
                else
                {
                    Check(fistLanded && knockedFlock && !clung, $"먼저 치기 1: 주먹에 든 닭을 치면 1초 동안 발밑에 와도 안 붙음 (실제 닭, 쳐낸 뒤 {session.GrowthSettings.FistKnockSeconds:0.#}초)");
                    yield return WaitFor(() => Time.time - knockedAt > session.GrowthSettings.FistKnockSeconds + 0.1f, 5, "쳐낸 시간 지남");
                    until = Now + 1.0;
                    while (Now < until && !rider.IsChickenClinging && bird.gameObject.activeSelf) { bird.position = RiderFeet; yield return null; }
                    Check(rider.IsChickenClinging, $"먼저 치기 1: {session.GrowthSettings.FistKnockSeconds:0.#}초가 지나면 다시 붙을 수 있음 (Space 연타 규칙 그대로)");
                }
                ClearStaged();
            }
            yield return Settle();
        }
    }
}
