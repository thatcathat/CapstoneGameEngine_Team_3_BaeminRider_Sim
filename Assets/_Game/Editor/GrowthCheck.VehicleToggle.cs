using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace DeliveryRider.Editor
{
    // The vehicle on and off (E) and equipping (12/10 팀 메모 「탈것 인게임에서 키로 On/Off · 탈것 선택은 업그레이드 창에서
    // 장착 · 현재는 업그레이드 시 장착 및 On 고정」). Logic: the first unlock puts a vehicle on by itself once, the
    // player's choice stays, both survive a save, an older save catches up to its best vehicle. Play on day 6: E gets off
    // the scooter (hidden, skates hidden, on foot at the 뚜벅이 speed with the walk/run clips), E gets back on, E does
    // nothing while thrown, on the jetpack or gliding, the morning call puts the rider back on, inline off hides the
    // skates; no punch while gliding (user decision 12/10). At the settlement the vehicle window's 「장착」 changes the
    // vehicle at once and is saved. Captures:
    // walk_off.png (walking with the vehicle off), vehicle_equip.png (the window after 「장착」).
    public static partial class GrowthCheck
    {
        private static void VehicleEquipLogic()
        {
            var run = new RunProgress(3, 0);
            bool none = !run.CatchUpVehicle(0) && run.VehicleEquipped == 0 && run.TakeVehicleAnnouncement() == -1;
            bool first = run.CatchUpVehicle(1) && run.VehicleEquipped == 1 && run.VehicleSeen == 1;
            run.CatchUpVehicle(2);
            run.EquipVehicle(1);
            bool kept = !run.CatchUpVehicle(2) && run.VehicleEquipped == 1 && run.TakeVehicleAnnouncement() == -1;
            bool next = run.CatchUpVehicle(3) && run.VehicleEquipped == 3 && run.TakeVehicleAnnouncement() == 3 && run.TakeVehicleAnnouncement() == -1;
            Check(none && first && kept && next,
                "장착 규칙: 처음 열린 탈것은 한 번 저절로 장착·알림, 그 뒤 플레이어가 고른 것(인라인) 유지, 다음 탈것이 열리면 다시 저절로 장착");

            RunProgress.SaveFileName = TestSave;
            try
            {
                var saved = new RunProgress(7, 50000);
                saved.SetStarsForDevelopment(60);
                saved.CatchUpVehicle(3);
                saved.EquipVehicle(2);
                saved.Save();
                string json = File.ReadAllText(Path.Combine(Application.persistentDataPath, TestSave));
                var loaded = RunProgress.Load();
                Check(loaded != null && loaded.VehicleEquipped == 2 && loaded.VehicleSeen == 3 && json.Contains("\"vehicleEquipped\":2")
                    && json.Contains("\"growthVersion\":2") && !loaded.CatchUpVehicle(3) && loaded.VehicleEquipped == 2,
                    $"저장 왕복: 장착 자전거(2)·본 탈것 3 그대로, 다시 불러도 오토바이로 안 바뀜 ({loaded?.VehicleEquipped}/{loaded?.VehicleSeen})");
                File.WriteAllText(Path.Combine(Application.persistentDataPath, TestSave),
                    "{\"version\":1,\"day\":8,\"cash\":100,\"debt\":90000,\"stars\":40,\"totalDeliveries\":20,\"growthVersion\":2,\"growth\":[]}");
                var old = RunProgress.Load();
                Check(old != null && old.Day == 8 && old.VehicleEquipped == 0 && old.CatchUpVehicle(2) && old.VehicleEquipped == 2,
                    "장착 전 저장 파일(탈것 칸 없음): 읽히고, 다음 아침에 가장 좋은 탈것(별 40 → 자전거)을 저절로 장착 — 예전처럼 탐");
            }
            finally
            {
                RunProgress.DeleteSave();
                RunProgress.SaveFileName = PlayerSave;
            }
        }

        // ── Play, day 6 ──
        private static IEnumerator VehicleToggleChecks()
        {
            var vehicle = rider.GetComponentInChildren<RiderVehicleVisual>(true);
            var animator = vehicle != null ? vehicle.GetComponent<Animator>() : null;
            if (vehicle == null || animator == null) { Check(false, "라이더 모델에 탈것 부품이 없음"); yield break; }
            var scooter = Gear("Vehicle_Scooter");
            var bicycle = Gear("Vehicle_Bicycle");
            var skates = animator.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Wheel").ToArray();
            int today = rider.EquippedTier;
            GrowthTree.DevApply("");
            yield return null;
            float walk = session.VehicleSpeed(0), scooterSpeed = session.VehicleSpeed(3);

            Equip(3);
            yield return Settle();
            int toggles = rider.VehicleToggles;
            bool keyOn = dayHud.IsVehicleKeyShown && dayHud.VehicleKeyText.Contains("내리기");
            string keyText = dayHud.VehicleKeyText;
            Tap(Key.E);
            yield return null;
            yield return null;
            bool off = !rider.VehicleOn && rider.VehicleTier == 0 && rider.EquippedTier == 3 && rider.VehicleToggles == toggles + 1;
            float offSpeed = rider.Speed;
            bool keyOff = dayHud.VehicleKeyText.Contains("타기");
            Hold(Key.W);
            yield return 1.2;
            bool onFoot = Playing(animator, "Walk") || Playing(animator, "Run");
            string clip = Playing(animator, "Run") ? "Run" : Playing(animator, "Walk") ? "Walk" : "그 밖";
            float moving = rider.HorizontalSpeed;
            bool hidden = !scooter.activeInHierarchy && !bicycle.activeInHierarchy && vehicle.Shown == RiderVehicleVisual.None
                && skates.All(r => !r.enabled);
            // From the side while still walking (the turn toward the swung camera in these two frames is small).
            yield return SideCapture("walk_off.png");
            ReleaseKeys();
            Check(off && Near(offSpeed, walk, 0.01f) && moving <= walk + 0.5f && moving > walk * 0.6f && onFoot && hidden && shotSaved,
                $"E로 끄면: 스쿠터·자전거·스케이트 숨김 {hidden}, 걷는 속도 {offSpeed:0.#}m/s(뚜벅이 {walk:0.#}, 실제 {moving:0.#}), 동작 {clip}; 캡처 {shotPath}");
            Check(keyOn && keyOff, $"HUD E 안내: 타는 중 「{keyText}」 → 끈 뒤 「{dayHud.VehicleKeyText}」");

            Tap(Key.E);
            yield return null;
            Hold(Key.W);
            yield return 0.6;
            bool back = rider.VehicleOn && rider.VehicleTier == 3 && Near(rider.Speed, scooterSpeed, 0.01f) && scooter.activeInHierarchy
                && Playing(animator, "Scooter_Rider") && rider.VehicleToggles == toggles + 2;
            ReleaseKeys();
            Check(back, $"다시 E: 장착한 스쿠터로 바로 돌아옴 ({rider.VehicleName} {rider.Speed:0.#}m/s, 스쿠터 보임 {scooter.activeInHierarchy})");

            // Thrown: E does nothing until the rider is back on the feet.
            yield return Settle();
            int before = rider.VehicleToggles;
            yield return LaunchUp();
            yield return 0.15;
            bool thrown = rider.ReactionState != RiderReactionState.Normal;
            Tap(Key.E);
            yield return null;
            yield return null;
            bool ignoredThrown = launched && thrown && rider.VehicleOn && rider.VehicleToggles == before;
            yield return Settle();

            // On the jetpack (3 held) and gliding (Space held): E does nothing.
            GrowthTree.DevApply(JetBuild);
            yield return null;
            rider.DevFillSkills();
            yield return Settle();
            Hold(Key.Digit3);
            yield return WaitFor(() => rider.IsJetting, 0.5, "3으로 제트팩");
            yield return 0.2;
            Hold(Key.Digit3, Key.E);
            yield return null;
            Hold(Key.Digit3);
            yield return null;
            bool ignoredJet = rider.IsJetting && rider.VehicleOn && rider.VehicleToggles == before;
            ReleaseKeys();
            yield return WaitFor(() => !rider.IsJetting, 1, "제트팩 멈춤");
            GrowthTree.DevApply("jump=3,double=1,glide=2");
            yield return Settle();
            int punches = 0;
            System.Action counted = () => punches++;
            rider.Punched += counted;
            Hold(Key.Space);
            yield return WaitFor(() => rider.IsGliding, 3, "활공 시작");
            Hold(Key.Space, Key.E);
            yield return null;
            Hold(Key.Space);
            yield return null;
            bool ignoredGlide = rider.IsGliding && rider.VehicleOn && rider.VehicleToggles == before;
            // 사용자 결정 12/10: no punch while gliding (the umbrella hand), F works again once down.
            Hold(Key.Space, Key.F);
            yield return null;
            Hold(Key.Space);
            yield return null;
            bool noGlidePunch = rider.IsGliding && punches == 0;
            ReleaseKeys();
            yield return WaitFor(() => OnFloor, 5, "착지");
            yield return 0.4;
            Tap(Key.F);
            yield return null;
            yield return null;
            bool punchAgain = punches == 1;
            rider.Punched -= counted;
            Check(ignoredThrown && ignoredJet && ignoredGlide,
                $"E 무시: 날아가는 중 {ignoredThrown}{launchNote}, 제트팩 중 {ignoredJet}, 활공 중 {ignoredGlide}");
            Check(noGlidePunch && punchAgain, $"활공 중 F → 펀치 안 나감 {noGlidePunch}, 내려온 뒤 F → 펀치 나감 {punchAgain} (펀치 {punches}번)");

            // The morning call puts the rider back on; inline off hides the skates.
            yield return Settle();
            Tap(Key.E);
            yield return null;
            bool wasOff = !rider.VehicleOn;
            Equip(3);
            bool morningOn = rider.VehicleOn && rider.VehicleTier == 3;
            Equip(1);
            yield return Settle();
            bool skatesOn = skates.Length > 0 && skates.All(r => r.enabled);
            Tap(Key.E);
            yield return null;
            yield return null;
            bool skatesOff = !rider.VehicleOn && skates.All(r => !r.enabled) && !rider.HasInline;
            Tap(Key.E);
            yield return null;
            yield return null;
            bool skatesBack = rider.VehicleOn && skates.All(r => r.enabled);
            Check(wasOff && morningOn && skatesOn && skatesOff && skatesBack,
                $"새 날(아침 장착)은 켜진 상태 {morningOn}; 인라인: 켜면 스케이트 {skatesOn}, E로 끄면 숨김 {skatesOff}, 다시 E 보임 {skatesBack}");
            Equip(today);
            yield return Settle();
        }

        // ── Play, day 6's settlement (after the vehicle window opened and closed) ──
        private static IEnumerator VehicleEquipWindowChecks()
        {
            long stars = session.Progress.Stars;
            int was = session.EquippedVehicleTier;
            GrowthTree.DevSetStars(60);
            yield return null;
            if (!dayHud.IsVehicleWindowOpen) Click("GrowthVehicleButton");
            yield return null;
            var panel = GameObject.Find("GrowthVehicleWindow");
            int beforePreview = session.EquippedVehicleTier;
            bool selected = ClickOn(GameObject.Find("Vehicle1"), PointerEventData.InputButton.Left);
            Check(selected && session.EquippedVehicleTier == beforePreview, "탈것 카드를 클릭해도 장착은 바뀌지 않음");
            bool clicked = ClickOn(GameObject.Find("EquipSelectedVehicle"), PointerEventData.InputButton.Left);
            yield return null;
            yield return null;
            float feet = session.Growth.RunSpeedScale;
            string text = AllText(panel).Replace("\n", " / ");
            bool inline = session.EquippedVehicleTier == 1 && session.Progress.VehicleEquipped == 1 && session.TodayVehicleTier == 1
                && rider.EquippedTier == 1 && rider.VehicleOn && rider.HasInline && Near(rider.Speed, session.VehicleSpeed(1) * feet, 0.01f);
            yield return Capture("vehicle_equip.png");
            Check(clicked && inline && text.Contains("내일은 인라인으로 출발해요") && text.Contains("장착 중") && shotSaved,
                $"탈것 창 「장착」(인라인): 바로 장착·적용, 라이더 {rider.VehicleName} {rider.Speed:0.#}m/s; 캡처 {shotPath}; 창: {text}");

            // Never the player's save: the check's own file, put back as it was.
            string saveWas = RunProgress.SaveFileName;
            RunProgress loaded;
            RunProgress.SaveFileName = TestSave;
            try { session.Progress.Save(); loaded = RunProgress.Load(); }
            finally { RunProgress.SaveFileName = saveWas; }
            Check(loaded != null && loaded.VehicleEquipped == 1, $"장착은 저장됨: 불러온 장착 {loaded?.VehicleEquipped}");

            GrowthTree.DevSetStars(20);
            yield return null;
            yield return null;
            ClickOn(GameObject.Find("Vehicle2"), PointerEventData.InputButton.Left);
            var locked = GameObject.Find("EquipSelectedVehicle")?.GetComponent<UnityEngine.UI.Button>();
            text = AllText(panel).Replace("\n", " / ");
            Check(locked != null && !locked.interactable && text.Contains("별 15개 더 필요") && session.EquippedVehicleTier == 1 && !session.TryEquipVehicle(3),
                $"별 20개: 자전거·오토바이는 잠김(장착 단추 없음, 장착 거절): {text}");

            GrowthTree.DevSetStars(60);
            yield return null;
            ClickOn(GameObject.Find("Vehicle3"), PointerEventData.InputButton.Left);
            clicked = ClickOn(GameObject.Find("EquipSelectedVehicle"), PointerEventData.InputButton.Left);
            yield return null;
            Check(clicked && session.EquippedVehicleTier == 3 && rider.EquippedTier == 3 && Near(rider.Speed, session.VehicleSpeed(3) * feet, 0.01f),
                $"다시 「장착」(오토바이): {rider.VehicleName} {rider.Speed:0.#}m/s");
            GrowthTree.DevSetStars(stars);
            if (was > 0) session.TryEquipVehicle(was);
            yield return null;
            Click("GrowthTraitTab");
        }
    }
}
