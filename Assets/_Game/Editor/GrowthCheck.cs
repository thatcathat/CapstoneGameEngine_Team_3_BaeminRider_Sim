using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // Growth tree check. Edit mode: points, row locks, one star, reset, save round trip, preset and command-line
    // hooks, every node's per-rank value, the vehicle ladder, and the phase 2 ◆/★ values (GrowthCheck.Phase2.cs). Then
    // Play (GrowthCheck.Play.cs): day 3 → forced settlements → tree window → presets → real values read back, and
    // vehicle speeds at 0/10/28/44 stars; on day 6 the phase 2 Play checks (GrowthCheck.Phase2Play.cs).
    // Every line starts with [GrowthCheck]. Run: ucheck3.sh method DeliveryRider.Editor.GrowthCheck.Batch (with graphics).
    // The run saves to its own file, never the player's save.json.
    [InitializeOnLoad]
    public static partial class GrowthCheck
    {
        private const string RunningKey = "GrowthCheck.Running", PassKey = "GrowthCheck.Passed", FailKey = "GrowthCheck.Failed";
        private const string PhaseTwoOnlyKey = "GrowthCheck.PhaseTwoOnly";
        private const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private const string SettingsPath = "Assets/_Game/Settings/GrowthSettings.asset";
        private const string TestSave = "growth_check_save.json", PlayerSave = "save.json";
        private static int passed, failed;

        // Entering Play reloads the domain; the session flag picks the run up again on the other side.
        static GrowthCheck()
        {
            if (SessionState.GetBool(RunningKey, false)) EditorApplication.update += Tick;
        }

        public static void Batch()
        {
            passed = failed = 0;
            try { LogicChecks(); }
            catch (Exception error) { Check(false, "논리 확인 중 예외: " + error); }
            Log($"논리 확인 끝: 통과 {passed}, 실패 {failed}");
            SessionState.SetInt(PassKey, passed);
            SessionState.SetInt(FailKey, failed);
            SessionState.SetBool(PhaseTwoOnlyKey, false);
            SessionState.SetBool(RunningKey, true);
            EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.isPlaying = true;
        }

        // Only the phase 2 Play checks, from day 6 with 44 stars (motorbike), for quicker runs while working on them.
        // The full check is Batch. Run: ucheck3.sh method DeliveryRider.Editor.GrowthCheck.BatchPhaseTwo (with graphics).
        public static void BatchPhaseTwo()
        {
            passed = failed = 0;
            SessionState.SetInt(PassKey, 0);
            SessionState.SetInt(FailKey, 0);
            SessionState.SetBool(PhaseTwoOnlyKey, true);
            SessionState.SetBool(RunningKey, true);
            EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.isPlaying = true;
        }

        private static GrowthSettings LoadSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<GrowthSettings>(SettingsPath);
            if (settings != null) return settings;
            Log("설정 에셋이 없어 코드 기본값으로 확인합니다 (Apply Growth Tree 필요).");
            return ScriptableObject.CreateInstance<GrowthSettings>();
        }

        private static void LogicChecks()
        {
            var s = LoadSettings();
            Check(GrowthTree.TotalPoints(0, s) == 0 && GrowthTree.TotalPoints(2, s) == 0 && GrowthTree.TotalPoints(3, s) == 1
                && GrowthTree.TotalPoints(35, s) == 11 && GrowthTree.TotalPoints(78, s) == 26 && GrowthTree.TotalPoints(500, s) == 26,
                "포인트 = min(26, 별÷3): 별 0→0, 2→0, 3→1, 35→11, 78→26, 500→26");
            Check(GrowthTree.StarsToNextPoint(35, s) == 1 && GrowthTree.StarsToNextPoint(36, s) == 3 && GrowthTree.StarsToNextPoint(78, s) == 0,
                "다음 포인트까지 별: 35→1, 36→3, 78→0(최대)");
            TableChecks(s);
            RuleChecks(s);
            SaveChecks();
            HookChecks(s);
            EffectChecks(s);
            VehicleChecks(s);
            PhaseTwoLogic(s);
        }

        private static void TableChecks(GrowthSettings s)
        {
            var perBranch = new int[3];
            int total = 0;
            for (int i = 0; i < GrowthTree.NodeCount; i++)
            {
                var info = GrowthTree.Info((GrowthNode)i);
                perBranch[(int)info.Branch] += info.MaxRank;
                total += info.MaxRank;
                GrowthTree.Describe((GrowthNode)i, s, new GrowthBases(0.18f, 0.18f, 0.9f), 0);
            }
            Check(perBranch[0] == 13 && perBranch[1] == 13 && perBranch[2] == 13 && total == 39, $"칸 합계 갈래마다 13, 전체 39 (맞기 {perBranch[0]}·싸우기 {perBranch[1]}·이용하기 {perBranch[2]})");
            Check(Rank(GrowthNode.PhoneGrip) == s.PhoneDropChance.Count && Rank(GrowthNode.LidGrip) == s.FoodDropChance.Count
                && Rank(GrowthNode.Breakfall) == s.GetUpTimeCut.Count && Rank(GrowthNode.SteelBag) == s.TheftBlockChance.Count
                && Rank(GrowthNode.ThickSkin) == s.AngerChanceScale.Count && Rank(GrowthNode.PunchPower) == s.PunchPower.Count
                && Rank(GrowthNode.LongArm) == s.PunchRadius.Count && Rank(GrowthNode.FirstStrike) == s.PigeonBlockWindowScale.Count
                && Rank(GrowthNode.CarCounter) == s.CarCounterRadiusScale.Count
                && Rank(GrowthNode.ManholeAim) == s.ManholeAimDegrees.Count && Rank(GrowthNode.AirControl) == s.AirSteeringScale.Count
                && Rank(GrowthNode.LandingBoost) == s.LandingBoostScale.Count, "설정 에셋의 단계별 값 개수 = 칸 최대 단계");
            int notReady = 0;
            for (int i = 0; i < GrowthTree.NodeCount; i++) if (!GrowthTree.Info((GrowthNode)i).Ready) notReady++;
            // Phase 1 expected the 8 ◆/★ nodes locked as 준비 중; phase 2 built them.
            Check(notReady == 0, $"준비 중 칸 {notReady}개(◆5·★3은 2단계에서 만듦), 모든 칸 설명 문장 생성");
        }

        private static int Rank(GrowthNode node) => GrowthTree.Info(node).MaxRank;

        private static void RuleChecks(GrowthSettings s)
        {
            var run = new RunProgress(3, 80000);
            run.SetStarsForDevelopment(30);
            Check(!GrowthTree.TrySpend(run, s, GrowthNode.PhoneGrip), "하루 중(정산 전)에는 찍을 수 없음");
            run.CloseDay(0, 0, 0);
            Check(!GrowthTree.TrySpend(run, s, GrowthNode.Breakfall), "맞기 2줄: 윗줄 3포인트 전에는 잠김");
            int phone = 0;
            while (GrowthTree.TrySpend(run, s, GrowthNode.PhoneGrip)) phone++;
            Check(phone == 3 && run.GrowthRank(GrowthNode.PhoneGrip) == 3, "폰 꽉 쥐기는 3/3까지만 찍힘");
            Check(GrowthTree.RowUnlocked(run, s, GrowthBranch.Fall, 1) && GrowthTree.TrySpend(run, s, GrowthNode.Breakfall), "윗줄 3포인트 → 맞기 2줄 열림");
            Check(!GrowthTree.RowUnlocked(run, s, GrowthBranch.Fall, 2) && !GrowthTree.TrySpend(run, s, GrowthNode.CatLanding), "맞기 3줄: 윗줄 6포인트 전에는 잠김 (지금 4)");
            GrowthTree.TrySpend(run, s, GrowthNode.LidGrip);
            GrowthTree.TrySpend(run, s, GrowthNode.LidGrip);
            Check(GrowthTree.TrySpend(run, s, GrowthNode.CatLanding), "윗줄 6포인트 → 맞기 3줄 열림");
            Check(GrowthTree.RemainingPoints(run, s) == 3 && !GrowthTree.RowUnlocked(run, s, GrowthBranch.Fight, 1), "별 30 → 10포인트, 7 쓰고 3 남음; 다른 갈래 줄은 따로 셈");
            GrowthTree.TrySpend(run, s, GrowthNode.ThickSkin);
            GrowthTree.TrySpend(run, s, GrowthNode.ThickSkin);
            GrowthTree.TrySpend(run, s, GrowthNode.PunchPower);
            Check(GrowthTree.RemainingPoints(run, s) == 0 && !GrowthTree.TrySpend(run, s, GrowthNode.LongArm), "포인트가 0이면 더 못 찍음");
            Check(!GrowthTree.CanSpend(run, s, GrowthNode.BreakFree) && !GrowthTree.CanSpend(run, s, GrowthNode.Unstoppable),
                "◆·★ 칸도 줄 잠금을 따름: 싸우기 1포인트라 뿌리치기 잠김, 맞기 9포인트라 무적 질주 잠김");

            var stars = new RunProgress(5, 80000);
            stars.SetStarsForDevelopment(78);
            stars.CloseDay(0, 0, 0);
            Force(stars, (GrowthNode.PhoneGrip, 3), (GrowthNode.LidGrip, 2), (GrowthNode.Breakfall, 2), (GrowthNode.SteelBag, 2), (GrowthNode.CatLanding, 1));
            Check(GrowthTree.RowUnlocked(stars, s, GrowthBranch.Fall, 3) && GrowthTree.RulesAllow(stars, s, GrowthNode.Unstoppable)
                && GrowthTree.CanSpend(stars, s, GrowthNode.Unstoppable), "맞기 10포인트 → ★ 줄 열림, 무적 질주를 찍을 수 있음");
            stars.SetGrowthRank(GrowthNode.Unstoppable, 1);
            Force(stars, (GrowthNode.PunchPower, 3), (GrowthNode.LongArm, 2), (GrowthNode.FirstStrike, 2), (GrowthNode.CarCounter, 2), (GrowthNode.BreakFree, 1));
            Check(GrowthTree.ChosenStar(stars) == GrowthNode.Unstoppable && GrowthTree.RowUnlocked(stars, s, GrowthBranch.Fight, 3)
                && !GrowthTree.RulesAllow(stars, s, GrowthNode.Bulldozer) && !GrowthTree.RulesAllow(stars, s, GrowthNode.Jetpack),
                "★는 한 판에 하나: 무적 질주를 고르면 싸우기 줄이 열려도 불도저·제트팩은 잠김");
            stars.SetGrowthRank(GrowthNode.Bulldozer, 1);
            Check(GrowthTree.RuleProblems(stars, s).Contains("★ 두 개"), "강제로 ★ 두 개를 넣으면 규칙 위반으로 알림");
            stars.ClearGrowth();
            Check(GrowthTree.SpentPoints(stars) == 0 && GrowthTree.RemainingPoints(stars, s) == 26 && GrowthTree.ChosenStar(stars) == null,
                "초기화(무료): 쓴 포인트 0, 남은 포인트 26, ★ 선택 풀림");
        }

        private static void Force(RunProgress run, params (GrowthNode node, int rank)[] ranks)
        {
            foreach (var (node, rank) in ranks) run.SetGrowthRank(node, rank);
        }

        private static void SaveChecks()
        {
            RunProgress.SaveFileName = TestSave;
            try
            {
                var saved = new RunProgress(5, 70000);
                saved.SetStarsForDevelopment(44);
                Force(saved, (GrowthNode.PhoneGrip, 3), (GrowthNode.LidGrip, 2), (GrowthNode.Breakfall, 2), (GrowthNode.SteelBag, 2),
                    (GrowthNode.CatLanding, 1), (GrowthNode.Unstoppable, 1), (GrowthNode.AirControl, 2));
                saved.Save();
                var loaded = RunProgress.Load();
                bool same = loaded != null && loaded.Day == 5 && loaded.Stars == 44 && loaded.Debt == 70000;
                for (int i = 0; same && i < GrowthTree.NodeCount; i++) same = loaded.GrowthRank((GrowthNode)i) == saved.GrowthRank((GrowthNode)i);
                Check(same && GrowthTree.ChosenStar(loaded) == GrowthNode.Unstoppable,
                    $"저장/불러오기 왕복: 일차·별·칸별 단계·고른 ★ 그대로 ({(loaded != null ? GrowthTree.Summary(loaded) : "불러오기 실패")})");
                File.WriteAllText(Path.Combine(Application.persistentDataPath, TestSave),
                    "{\"version\":1,\"day\":4,\"cash\":1200,\"debt\":70000,\"stars\":17,\"hasInline\":true,\"upgrades\":6,\"totalDeliveries\":9}");
                var old = RunProgress.Load();
                Check(old != null && old.Day == 4 && old.Stars == 17 && GrowthTree.SpentPoints(old) == 0,
                    "옛 저장 파일(특성 없음, 옛 상점 필드 있음)도 읽힘: 별 그대로, 특성 0");
            }
            finally
            {
                RunProgress.DeleteSave();
                RunProgress.SaveFileName = PlayerSave;
            }
        }

        private static void HookChecks(GrowthSettings s)
        {
            const string example = "fall:phone=3,lid=2,roll=2;fight:power=3;use:air=3";
            var run = new RunProgress(3, 0);
            run.SetStarsForDevelopment(39);
            bool ok = GrowthTree.DevApply(run, s, example, out string report);
            Check(ok && GrowthTree.Summary(run) == example && GrowthTree.SpentPoints(run) == 13, "DevApply 예시 프리셋: " + report);
            Check(!GrowthTree.DevApply(run, s, "fight:breakfree=1", out report) && run.GrowthRank(GrowthNode.BreakFree) == 1 && report.Contains("윗줄"),
                "◆ 칸도 프리셋에 들어감(줄 규칙을 어기면 넣되 알림): " + report);
            Check(!GrowthTree.DevApply(run, s, "star=1", out report) && GrowthTree.SpentPoints(run) == 0, "갈래 없는 star는 거부: " + report);
            Check(!GrowthTree.DevApply(run, s, "fall:phone=9", out report) && run.GrowthRank(GrowthNode.PhoneGrip) == 3, "최대보다 큰 단계는 최대로 줄이고 알림: " + report);
            Check(!GrowthTree.DevApply(run, s, "fall:cat=1", out report) && run.GrowthRank(GrowthNode.CatLanding) == 1 && report.Contains("윗줄"),
                "줄 규칙을 어긴 빌드도 넣되 알림(측정용 강제): " + report);
            var line = new RunProgress(1, 0);
            GrowthTree.ApplyArguments(line, s, new[] { "Unity.exe", GrowthTree.StarsArgument, "30", GrowthTree.PresetArgument, "use:manhole=2,air=1" });
            Check(line.Stars == 30 && line.GrowthRank(GrowthNode.ManholeAim) == 2 && line.GrowthRank(GrowthNode.AirControl) == 1,
                $"명령줄 -growthStars 30 -growthPreset use:manhole=2,air=1 → 별 {line.Stars}, {GrowthTree.Summary(line)}");
            GrowthTree.ApplyArguments(line, s, new[] { GrowthTree.StarsArgument, "3" });
            Check(line.Stars == 30, "명령줄 인자는 한 판에 한 번만 적용");
        }

        private static void EffectChecks(GrowthSettings s)
        {
            var run = new RunProgress(1, 0);
            var fx = new GrowthEffects(s);
            fx.Bind(run);
            Check(Near(fx.PhoneDropChance(0.18f), 0.18f) && Near(fx.FoodDropChance(0.18f), 0.18f) && Near(fx.GetUpTimeScale, 1f)
                && Near(fx.TheftBlockChance, 0f) && !fx.CatLanding && Near(fx.AngerChanceScale, 1f) && Near(fx.PunchPower, 1f)
                && Near(fx.PunchRadius(0.9f), 0.9f) && Near(fx.PigeonBlockWindowScale, 1f) && !fx.FistKnock && !fx.CarCounter && Near(fx.CarCounterRadiusScale, 1f)
                && Near(fx.ManholeAimDegrees, 0f) && Near(fx.AirSteeringScale, 1f) && Near(fx.LandingBoostScale, 1f), "0단계는 지금 게임 값 그대로");
            Ladder(run, fx, GrowthNode.PhoneGrip, () => fx.PhoneDropChance(0.18f), 0.18f, 0.15f, 0.12f, 0.09f);
            Ladder(run, fx, GrowthNode.LidGrip, () => fx.FoodDropChance(0.18f), 0.18f, 0.15f, 0.12f);
            Ladder(run, fx, GrowthNode.Breakfall, () => fx.GetUpTimeScale, 1f, 0.8f, 0.65f);
            Ladder(run, fx, GrowthNode.SteelBag, () => fx.TheftBlockChance, 0f, 0.25f, 0.5f);
            Ladder(run, fx, GrowthNode.CatLanding, () => fx.CatLanding ? 1f : 0f, 0f, 1f);
            Ladder(run, fx, GrowthNode.ThickSkin, () => fx.AngerChanceScale, 1f, 0.6f, 0.3f);
            Ladder(run, fx, GrowthNode.PunchPower, () => fx.PunchPower, 1f, 1.3f, 1.6f, 2f);
            Ladder(run, fx, GrowthNode.LongArm, () => fx.PunchRadius(0.9f), 0.9f, 1.15f, 1.4f);
            Ladder(run, fx, GrowthNode.FirstStrike, () => fx.PigeonBlockWindowScale, 1f, 1.5f, 2f);
            Ladder(run, fx, GrowthNode.CarCounter, () => (fx.CarCounter ? 10f : 0f) + fx.CarCounterRadiusScale, 1f, 11f, 11.6f);
            var knock = new bool[3];
            for (int rank = 0; rank < 3; rank++) { run.SetGrowthRank(GrowthNode.FirstStrike, rank); knock[rank] = fx.FistKnock; }
            run.SetGrowthRank(GrowthNode.FirstStrike, 0);
            Check(!knock[0] && knock[1] && knock[2], $"먼저 치기 개·원숭이·닭 쳐내기: 0단계 {knock[0]}, 1단계 {knock[1]}, 2단계 {knock[2]} (1단계부터)");
            Ladder(run, fx, GrowthNode.ManholeAim, () => fx.ManholeAimDegrees, 0f, 30f, 60f);
            Ladder(run, fx, GrowthNode.AirControl, () => fx.AirSteeringScale, 1f, 1.5f, 2f, 2.5f);
            Ladder(run, fx, GrowthNode.LandingBoost, () => fx.LandingBoostScale, 1f, 1.2f, 1.4f);
            Check(Near(fx.LandingBoostSeconds, 2f), "착지 가속 시간 2초");
            var forward = new Vector3(0f, 0f, 10f);
            var aimed30 = GroundContactHazard.Aim(forward, Vector3.right, 30f);
            var aimed60 = GroundContactHazard.Aim(forward, Vector3.right, 60f);
            Check(Near(Vector3.Angle(forward, aimed30), 30f, 0.01f) && Near(Vector3.Angle(forward, aimed60), 60f, 0.01f)
                && Near(aimed60.magnitude, 10f, 0.001f) && GroundContactHazard.Aim(forward, Vector3.zero, 60f) == forward
                && Near(Vector3.Angle(forward, GroundContactHazard.Aim(forward, new Vector3(0.2f, 0f, 1f), 60f)), Vector3.Angle(forward, new Vector3(0.2f, 0f, 1f)), 0.01f),
                "맨홀 조준: 방향키가 90° 옆이면 30°/60°까지만 틂, 작은 각도는 그대로, 키 없으면 그대로, 세기 유지");
        }

        // One node's value at ranks 0..max; 차 받아치기 reads as on×10 + the fist's radius scale against cars.
        private static void Ladder(RunProgress run, GrowthEffects fx, GrowthNode node, Func<float> read, params float[] expected)
        {
            var seen = new float[expected.Length];
            bool ok = true;
            for (int rank = 0; rank < expected.Length; rank++)
            {
                run.SetGrowthRank(node, rank);
                seen[rank] = read();
                ok &= Near(seen[rank], expected[rank], 0.0005f);
            }
            run.SetGrowthRank(node, 0);
            Check(ok, $"{GrowthTree.Info(node).Name} 0~{expected.Length - 1}단계: {string.Join(" → ", Array.ConvertAll(seen, v => v.ToString("0.###")))}");
        }

        private static void VehicleChecks(GrowthSettings s)
        {
            Check(s.VehicleTier(0) == 0 && s.VehicleTier(11) == 0 && s.VehicleTier(12) == 1 && s.VehicleTier(34) == 1 && s.VehicleTier(35) == 2
                && s.VehicleTier(54) == 2 && s.VehicleTier(55) == 3 && s.VehicleTier(999) == 3, "탈것 문턱: 별 12 인라인, 35 자전거, 55 오토바이");
            Check(Near(s.VehicleAt(1).speed, 15f) && Near(s.VehicleAt(2).speed, 18f) && Near(s.VehicleAt(3).speed, 22f) && Near(s.VehicleAt(0).speed, 0f),
                $"탈것 속도: {s.VehicleAt(0).name} 기본, {s.VehicleAt(1).name} {s.VehicleAt(1).speed}, {s.VehicleAt(2).name} {s.VehicleAt(2).speed}, {s.VehicleAt(3).name} {s.VehicleAt(3).speed} m/s");
        }

        private static bool Near(float a, float b, float tolerance = 0.0001f) => Mathf.Abs(a - b) <= tolerance;
        private static void Log(string line) => Debug.Log("[GrowthCheck] " + line);

        private static bool Check(bool ok, string what)
        {
            if (ok) passed++; else failed++;
            Debug.Log($"[GrowthCheck] {(ok ? "통과" : "실패")} · {what}");
            return ok;
        }
    }
}
