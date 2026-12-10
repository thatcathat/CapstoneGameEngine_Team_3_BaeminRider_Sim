using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryRider.Editor
{
    // Play checks of the team's Blender models (구현계획_v2.md Task 5-0), on day 6: tier 0~3 show nothing, the inline
    // skates, the bicycle, the scooter, each with its riding state; the rider sits on the seat; the wheels and crank
    // turn; an accident hides the vehicle; the jetpack only while skill 3 flies and the umbrella only while gliding.
    // The tiers are put on with the call the session makes each morning (EquipVehicle). Captures for the eye:
    // model_bike.png, model_scooter.png, model_jetpack.png, model_umbrella.png.
    public static partial class GrowthCheck
    {
        // README_vehicles.txt: the hips bone stands this far over the Seat empty in each riding clip (model units).
        private const float BikeHipsOverSeat = .10f, ScooterHipsOverSeat = .09f;

        private static readonly FieldInfo CameraYaw = typeof(ThirdPersonCamera).GetField("yaw", BindingFlags.Instance | BindingFlags.NonPublic);

        // The game camera swung 80° to the rider's right for one capture (test staging: the seat, pedals and the hand
        // on the umbrella read from the side, the default view is from straight behind), then back. The caller lets go
        // of the movement keys first so the rider does not steer after the camera.
        private static IEnumerator SideCapture(string fileName)
        {
            var view = Object.FindFirstObjectByType<ThirdPersonCamera>();
            float yaw = view != null ? (float)CameraYaw.GetValue(view) : 0f;
            if (view != null) CameraYaw.SetValue(view, yaw - 80f);
            yield return null;
            yield return Capture(fileName);
            if (view != null) CameraYaw.SetValue(view, yaw);
        }

        private static GameObject Gear(string name) => rider.GetComponentsInChildren<Transform>(true).First(t => t.name == name).gameObject;

        private static bool Playing(Animator animator, string state)
        {
            int hash = Animator.StringToHash("Base Layer." + state);
            return animator.GetCurrentAnimatorStateInfo(0).fullPathHash == hash
                || animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).fullPathHash == hash;
        }

        private static IEnumerator V2ModelChecks()
        {
            var vehicle = rider.GetComponentInChildren<RiderVehicleVisual>(true);
            var props = rider.GetComponentInChildren<RiderSkillPropVisual>(true);
            var bag = rider.GetComponentInChildren<RiderBackpackVisibility>(true);
            var animator = vehicle != null ? vehicle.GetComponent<Animator>() : null;
            Check(vehicle != null && props != null && bag != null && animator != null && animator.GetComponent<RiderModelVisual>() != null,
                "새 모델 부품(탈것·제트팩·우산·가방 숨김)이 라이더 모델에 붙어 있음");
            if (vehicle == null || props == null || bag == null || animator == null) yield break;
            var bicycle = Gear("Vehicle_Bicycle");
            var scooter = Gear("Vehicle_Scooter");
            var skates = animator.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Wheel").ToArray();
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            int today = rider.VehicleTier;
            // No build: 맷집 would refuse the accident below, 안전 착지 would skip getting up.
            GrowthTree.DevApply("");

            for (int tier = 0; tier <= 3; tier++)
            {
                Equip(tier);
                yield return Settle();
                Hold(Key.W);
                yield return 0.45;
                bool skatesOn = skates.Length > 0 && skates.All(r => r.enabled);
                string state = Playing(animator, "Bike_Rider") ? "Bike_Rider" : Playing(animator, "Scooter_Rider") ? "Scooter_Rider" : "그 밖";
                bool bagOn = bag.BagDrawn;
                // The bag is only not drawn: still active (the pigeon aims at it), and a dropped copy is drawn.
                bool bagKept = true;
                if (tier == 3 && session.CarriedFood != null)
                {
                    // Cloned under an inactive holder: no physics or scripts wake up next to the rider.
                    var holder = new GameObject("BagCopyCheck");
                    holder.SetActive(false);
                    var copy = Object.Instantiate(session.CarriedFood.gameObject, holder.transform);
                    bagKept = session.CarriedFood.gameObject.activeInHierarchy && copy.GetComponentsInChildren<Renderer>(true).All(r => !r.forceRenderingOff);
                    Object.Destroy(holder);
                }
                float wheels = vehicle.WheelDegrees, crank = vehicle.CrankDegrees;
                var seat = tier == 2 ? bicycle.transform.Find("Seat") : tier == 3 ? scooter.transform.Find("Seat") : null;
                float hipsOver = seat != null ? (hips.position.y - seat.position.y) / seat.lossyScale.y : 0f;
                yield return 0.2;
                bool turned = vehicle.WheelDegrees - wheels > 20f;
                bool crankTurned = Mathf.Abs(Mathf.DeltaAngle(vehicle.CrankDegrees, crank)) > 5f;
                bool pedalLevel = Vector3.Dot(vehicle.PedalLeft.up, bicycle.transform.up) > .99f;
                ReleaseKeys();
                if (tier == 2) yield return SideCapture("model_bike.png");
                else if (tier == 3) yield return SideCapture("model_scooter.png");
                string seen = $"자전거 {bicycle.activeInHierarchy}, 스쿠터 {scooter.activeInHierarchy}, 인라인 {skatesOn}, 동작 {state}, 가방 {bagOn}";
                if (tier <= 1)
                    Check(!bicycle.activeInHierarchy && !scooter.activeInHierarchy && skatesOn == (tier == 1) && state == "그 밖" && bagOn,
                        $"탈것 {tier}단계 {rider.VehicleName}: {(tier == 0 ? "탈것 모델 없음" : "인라인 바퀴만")} ({seen})");
                else
                {
                    bool bike = tier == 2;
                    float expected = bike ? BikeHipsOverSeat : ScooterHipsOverSeat;
                    Check(bicycle.activeInHierarchy == bike && scooter.activeInHierarchy == !bike && !skatesOn
                        && state == (bike ? "Bike_Rider" : "Scooter_Rider") && bagOn == bike && bagKept && Near(hipsOver, expected, .03f),
                        $"탈것 {tier}단계 {rider.VehicleName}: {(bike ? "자전거" : $"스쿠터(등 가방 안 그림, 가방은 살아 있고 떨군 사본은 보임 {bagKept})")} 모델 + 타는 동작, 엉덩이 뼈가 안장 위 "
                        + $"{hipsOver:0.000}(기대 {expected:0.00}, 모델 단위) ({seen})");
                    Check(turned && (!bike || crankTurned && pedalLevel),
                        $"탈것 {tier}단계: 달리면 바퀴가 돎 ({vehicle.WheelDegrees - wheels:0}°){(bike ? $", 크랭크가 동작 따라 돎 ({crank:0}° → {vehicle.CrankDegrees:0}°), 페달 수평 {pedalLevel}" : "")}");
                    Check(shotSaved, $"캡처 {shotPath}");
                }
            }

            // An accident hides the scooter; on the feet again it shows.
            yield return Settle();
            yield return LaunchUp();
            yield return 0.15;
            // A skeletal accident switches the animator off; it then still reports its last state.
            bool hiddenFlying = !scooter.activeInHierarchy && !bicycle.activeInHierarchy
                && (!animator.isActiveAndEnabled || !Playing(animator, "Scooter_Rider"));
            yield return WaitFor(() => rider.ReactionState == RiderReactionState.GettingUp, 5, "일어나는 중", soft: true);
            bool hiddenGettingUp = !scooter.activeInHierarchy;
            yield return Settle(false);
            yield return null;
            yield return null;
            Check(launched && hiddenFlying && hiddenGettingUp && scooter.activeInHierarchy && vehicle.Shown == RiderVehicleVisual.Scooter,
                $"사고 중 탈것 숨김: 날아가는 동안 {(hiddenFlying ? "숨김" : "보임")}, 일어나는 동안 {(hiddenGettingUp ? "숨김" : "보임")}, 다시 서면 스쿠터 {scooter.activeInHierarchy}{launchNote}");

            // The jetpack only while 3 holds it up; its two flames burn; the bag and the scooter are put away meanwhile.
            GrowthTree.DevApply(JetBuild);
            yield return null;
            rider.DevFillSkills();
            yield return Settle();
            bool idleHidden = !props.JetpackShown && !props.UmbrellaShown;
            Hold(Key.Digit3);
            yield return WaitFor(() => rider.IsJetting, 0.5, "3으로 제트팩");
            yield return 0.35;
            var flames = Gear("Prop_Jetpack").GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name == "Flame").ToArray();
            bool jetShown = props.JetpackShown && Gear("Prop_Jetpack").activeInHierarchy && flames.Length == 2 && flames.All(f => f.enabled && f.gameObject.activeInHierarchy);
            bool bagAway = !bag.BagDrawn, vehicleAway = !scooter.activeInHierarchy;
            yield return Capture("model_jetpack.png");
            ReleaseKeys();
            yield return WaitFor(() => !rider.IsJetting, 1, "제트팩 멈춤");
            yield return null;
            bool jetGone = !props.JetpackShown;
            Check(idleHidden && jetShown && bagAway && vehicleAway && jetGone && shotSaved,
                $"제트팩: 쓰기 전 없음 {idleHidden}, 3을 누르는 동안 등에 메고 불꽃 2개 {jetShown}(가방 끔 {bagAway}, 스쿠터 끔 {vehicleAway}), 떼면 사라짐 {jetGone}; 캡처 {shotPath}");
            yield return Settle();

            // The umbrella only while gliding: jump, keep Space held as the rider falls.
            GrowthTree.DevApply("jump=3,double=1,glide=2");
            yield return Settle();
            bool umbrellaIdle = !props.UmbrellaShown;
            Hold(Key.Space);
            yield return WaitFor(() => rider.IsGliding, 3, "활공 시작");
            yield return 0.12;
            bool umbrellaShown = rider.IsGliding && props.UmbrellaShown && Gear("Prop_GlideUmbrella").activeInHierarchy;
            float upright = Vector3.Dot(props.UmbrellaSocket.up, Vector3.up);
            float aboveHead = Gear("Prop_GlideUmbrella").transform.TransformPoint(Vector3.up * .75f).y - animator.GetBoneTransform(HumanBodyBones.Head).position.y;
            float handHeight = (animator.GetBoneTransform(HumanBodyBones.RightHand).position.y - animator.transform.position.y) / animator.transform.lossyScale.y;
            yield return SideCapture("model_umbrella.png");
            yield return WaitFor(() => OnFloor, 5, "착지");
            ReleaseKeys();
            yield return null;
            bool umbrellaGone = !props.UmbrellaShown;
            Check(umbrellaIdle && umbrellaShown && upright > .99f && handHeight > .6f && umbrellaGone && shotSaved,
                $"활공 우산: 쓰기 전 없음 {umbrellaIdle}, 활공하는 동안 오른손에 펼침 {umbrellaShown}(우산대 위로 {upright:0.00}, 오른손 높이 {handHeight:0.00} 모델 단위, 꼭지가 머리보다 {aboveHead:0.00}m 위), "
                + $"내려서면 사라짐 {umbrellaGone}; 캡처 {shotPath}");

            Equip(today);
            yield return Settle();
        }

        private static void Equip(int tier)
        {
            var v = session.GrowthSettings.VehicleAt(tier);
            rider.EquipVehicle(tier, v.name, v.speed, v.accelerationScale);
        }
    }
}
