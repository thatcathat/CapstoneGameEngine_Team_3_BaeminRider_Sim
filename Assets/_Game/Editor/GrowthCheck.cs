using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // Growth tree check. Edit mode: points, spending and reset, old saves, preset and command-line hooks, every node's
    // per-rank value, the vehicle ladder, the skill builds and hover texts (GrowthCheck.Phase2.cs) and the tree v2 rules
    // (GrowthCheck.V2Rules.cs). Then Play (GrowthCheck.Play.cs): day 3 → forced settlements → tree window → presets →
    // real values read back, and vehicle speeds at 0/12/35/55 stars; on day 6 the Play checks of the moves and skills
    // (GrowthCheck.Phase2Play.cs, GrowthCheck.FightPlay.cs).
    // Every line starts with [GrowthCheck]. Run: ucheck3.sh method DeliveryRider.Editor.GrowthCheck.Batch (with graphics).
    // The run saves to its own file, never the player's save.json.
    [InitializeOnLoad]
    public static partial class GrowthCheck
    {
        private const string RunningKey = "GrowthCheck.Running", PassKey = "GrowthCheck.Passed", FailKey = "GrowthCheck.Failed";
        private const string PhaseTwoOnlyKey = "GrowthCheck.PhaseTwoOnly";
        private const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private const string SettingsPath = "Assets/_Game/Settings/GrowthSettings.asset";
        // The save folder is shared by every copy of the project (ge-3min, ge-main …): each copy's check has its own file.
        private static readonly string TestSave = "growth_check_save_" + new DirectoryInfo(Application.dataPath).Parent.Name + ".json";
        private const string PlayerSave = "save.json";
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
            Check(GrowthTree.TotalPoints(0, s) == 0 && GrowthTree.TotalPoints(1, s) == 1 && GrowthTree.TotalPoints(55, s) == 55
                && GrowthTree.TotalPoints(87, s) == 87 && GrowthTree.TotalPoints(500, s) == 87,
                "포인트 = min(87, 별): 별 0→0, 1→1, 55→55, 87→87, 500→87");
            Check(GrowthTree.StarsToNextPoint(5, s) == 1 && GrowthTree.StarsToNextPoint(87, s) == 0, "다음 포인트까지 별: 5→1, 87→0(최대)");
            TableChecks(s);
            RuleChecks(s);
            SaveChecks();
            HookChecks(s);
            EffectChecks(s);
            VehicleChecks(s);
            PhaseTwoLogic(s);
            V2Rules(s);
            V2UiLogic();
            VehicleEquipLogic();
        }

        private static void TableChecks(GrowthSettings s)
        {
            var bases = new GrowthBases(0.1f, 0.1f, 0.9f);
            int described = 0;
            for (int i = 0; i < GrowthTree.NodeCount; i++)
                for (int rank = 0; rank <= GrowthTree.Info((GrowthNode)i).MaxRank; rank++)
                    if (GrowthTree.Describe((GrowthNode)i, s, bases, rank).Length > 0) described++;
            Check(described == GrowthTree.NodeCount + 87, $"모든 칸·모든 단계의 설명 문장 생성 ({described}줄)");
            Check(Rank(GrowthNode.PhoneGuard) == s.PhoneDropChance.Count && Rank(GrowthNode.FoodGuard) == s.FoodDropChance.Count
                && Rank(GrowthNode.QuickGetUp) == s.GetUpTimeCut.Count && Rank(GrowthNode.FastFeet) == s.RunSpeedScale.Count
                && Rank(GrowthNode.JumpPower) == s.JumpHeightScale.Count && Rank(GrowthNode.LongArm) == s.PunchRadius.Count
                && Rank(GrowthNode.PowerPunch) == s.PunchPower.Count && Rank(GrowthNode.AirControl) == s.AirSteeringScale.Count
                && Rank(GrowthNode.SafeLanding) == s.SafeLandingStaggerSeconds.Count && Rank(GrowthNode.Redirect) == s.RedirectDegrees.Count
                && Rank(GrowthNode.QuickEscape) == s.MonkeyMashBonusSeconds.Count && Rank(GrowthNode.QuickEscape) == s.ChickenMashBonusSeconds.Count
                && Rank(GrowthNode.AnimalKnock) == s.AnimalKnockWindowScale.Count
                && Rank(GrowthNode.TimeExtension) == s.CallTimeBonusSeconds.Count && Rank(GrowthNode.UnstoppableLonger) == s.UnstoppableLongerSeconds.Count
                && Rank(GrowthNode.CarKnock) == s.CarKnockRadiusScale.Count && Rank(GrowthNode.Toughness) == s.ToughnessSeconds.Count
                && Rank(GrowthNode.LandingBoost) == s.LandingBoostScale.Count && Rank(GrowthNode.BulldozerLonger) == s.BulldozerLongerSeconds.Count
                && Rank(GrowthNode.Giant) == s.GiantBodyScale.Count && Rank(GrowthNode.Glide) == s.GlideSeconds.Count
                && Rank(GrowthNode.AirDelivery) == s.AirDeliveryRadius.Count && Rank(GrowthNode.AngerBoost) == s.AngerBoostScale.Count
                && Rank(GrowthNode.KnockPay) == s.KnockPayPerHit.Count && Rank(GrowthNode.JetFuel) == s.JetFuelSeconds.Count
                && Rank(GrowthNode.HumanCannon) == s.LaunchScale.Count && Rank(GrowthNode.AirPay) == s.AirPayPerSecond.Count
                && Rank(GrowthNode.RiskPay) == s.RiskPayPerAccident.Count, "설정 에셋의 단계별 값 개수 = 칸 최대 단계 (27칸)");
        }

        private static int Rank(GrowthNode node) => GrowthTree.Info(node).MaxRank;

        private static void RuleChecks(GrowthSettings s)
        {
            var run = new RunProgress(3, 80000);
            run.SetStarsForDevelopment(6);
            Check(!GrowthTree.TrySpend(run, s, GrowthNode.PhoneGuard), "하루 중(정산 전)에는 찍을 수 없음");
            run.CloseDay(0, 0, 0);
            int phone = 0;
            while (GrowthTree.TrySpend(run, s, GrowthNode.PhoneGuard)) phone++;
            Check(phone == 3 && run.GrowthRank(GrowthNode.PhoneGuard) == 3, "폰 지킴은 3/3까지만 찍힘");
            while (GrowthTree.TrySpend(run, s, GrowthNode.FoodGuard)) { }
            Check(GrowthTree.RemainingPoints(run, s) == 0 && run.GrowthRank(GrowthNode.FoodGuard) == 3 && !GrowthTree.TrySpend(run, s, GrowthNode.QuickGetUp),
                "별 6 → 6포인트, 다 쓰면 더 못 찍음");
            run.ClearGrowth();
            Check(GrowthTree.SpentPoints(run) == 0 && GrowthTree.RemainingPoints(run, s) == 6, "초기화(무료): 쓴 포인트 0, 남은 포인트 6");
            var forced = Settled(10);
            forced.SetGrowthRank(GrowthNode.Jetpack, 1);
            string problems = GrowthTree.RuleProblems(forced, s);
            Check(problems.Contains("윗줄 40포인트") && problems.Contains("이어진 윗칸"), "강제로 넣은 제트팩은 줄·이어짐 위반으로 알림: " + problems);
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
            const string example = "phone=3,food=2,getup=2,power=3,air=3";
            var run = new RunProgress(3, 0);
            run.SetStarsForDevelopment(13);
            bool ok = GrowthTree.DevApply(run, s, example, out string report);
            Check(ok && GrowthTree.Summary(run) == example && GrowthTree.SpentPoints(run) == 13, "DevApply 예시 프리셋: " + report);
            Check(!GrowthTree.DevApply(run, s, "escape=1", out report) && run.GrowthRank(GrowthNode.QuickEscape) == 1
                && report.Contains("윗줄") && report.Contains("이어진 윗칸"), "줄·이어짐 규칙을 어긴 빌드도 넣되 알림(측정용 강제): " + report);
            Check(!GrowthTree.DevApply(run, s, "fall:phone=3", out report) && GrowthTree.SpentPoints(run) == 0 && report.Contains("모름"),
                "옛 갈래 접두어(fall:)나 모르는 키는 거부: " + report);
            Check(!GrowthTree.DevApply(run, s, "phone=9", out report) && run.GrowthRank(GrowthNode.PhoneGuard) == 3, "최대보다 큰 단계는 최대로 줄이고 알림: " + report);
            Check(GrowthTree.DevApply(run, s, "phone=3;food=3", out report) && run.GrowthRank(GrowthNode.FoodGuard) == 3, "';'로 나눈 프리셋도 받음: " + report);
            var line = new RunProgress(1, 0);
            GrowthTree.ApplyArguments(line, s, new[] { "Unity.exe", GrowthTree.StarsArgument, "30", GrowthTree.PresetArgument, "air=3,redirect=2" });
            Check(line.Stars == 30 && line.GrowthRank(GrowthNode.AirControl) == 3 && line.GrowthRank(GrowthNode.Redirect) == 2,
                $"명령줄 -growthStars 30 -growthPreset air=3,redirect=2 → 별 {line.Stars}, {GrowthTree.Summary(line)}");
            GrowthTree.ApplyArguments(line, s, new[] { GrowthTree.StarsArgument, "3" });
            Check(line.Stars == 30, "명령줄 인자는 한 판에 한 번만 적용");
        }

        private static void EffectChecks(GrowthSettings s)
        {
            var run = new RunProgress(1, 0);
            var fx = new GrowthEffects(s);
            fx.Bind(run);
            bool noSkills = true;
            foreach (var skill in new[] { GrowthNode.Unstoppable, GrowthNode.Bulldozer, GrowthNode.Jetpack })
                noSkills &= fx.SkillRank(skill) == 0 && fx.SkillMaxCharges(skill) == 0;
            Check(Near(fx.PhoneDropChance(0.1f), 0.1f) && Near(fx.FoodDropChance(0.1f), 0.1f) && Near(fx.GetUpTimeScale, 1f) && Near(fx.RunSpeedScale, 1f)
                && Near(fx.JumpScale, 1f) && Near(fx.PunchRadius(0.9f), 0.9f) && Near(fx.PunchPower, 1f) && Near(fx.AirSteeringScale, 1f)
                && fx.SafeLandingRank == 0 && Near(fx.SafeLandingStaggerSeconds, 0f) && Near(fx.RedirectDegrees, 0f) && Near(fx.MonkeyMashBonusSeconds, 0f)
                && Near(fx.ChickenMashBonusSeconds, 0f) && fx.AnimalKnockRank == 0 && Near(fx.AnimalKnockWindowScale, 1f) && Near(fx.CallTimeBonusSeconds, 0f)
                && !fx.DoubleJump && fx.CarKnockRank == 0 && Near(fx.CarKnockRadiusScale, 1f) && Near(fx.ToughnessSeconds, 0f)
                && Near(fx.LandingBoostScale, 1f) && fx.ThiefCatchRank == 0 && fx.HumanBowlingRank == 0 && Near(fx.GlideSeconds, 0f)
                && Near(fx.AirDeliveryRadius, 0f) && Near(fx.AngerBoostScale, 1f) && fx.KnockPayPerHit == 0 && Near(fx.LaunchScale, 1f)
                && fx.AirPayPerSecond == 0 && fx.RiskPayPerAccident == 0 && !fx.SpinPunch && !fx.Rampage && !fx.Domino && noSkills,
                "0단계는 지금 게임 값 그대로(폰·음식 10%, 주먹 0.9m), 새 동작·수당·스킬은 없음");
            Ladder(run, fx, GrowthNode.QuickGetUp, () => fx.GetUpTimeScale, 1f, 0.85f, 0.7f, 0.55f);
            Ladder(run, fx, GrowthNode.FastFeet, () => fx.RunSpeedScale, 1f, 1.03f, 1.06f, 1.09f);
            Ladder(run, fx, GrowthNode.JumpPower, () => fx.JumpScale, 1f, 1.1f, 1.2f, 1.3f);
            Ladder(run, fx, GrowthNode.LongArm, () => fx.PunchRadius(0.9f), 0.9f, 1.1f, 1.3f, 1.5f);
            Ladder(run, fx, GrowthNode.PowerPunch, () => fx.PunchPower, 1f, 1.3f, 1.6f, 2f);
            Ladder(run, fx, GrowthNode.AirControl, () => fx.AirSteeringScale, 1f, 1.5f, 2f, 2.5f);
            // Two values in one number where a node has two: rank (or on/off) × 10 + the other value.
            Ladder(run, fx, GrowthNode.SafeLanding, () => fx.SafeLandingRank * 10 + fx.SafeLandingStaggerSeconds, 0f, 11f, 20f);
            Ladder(run, fx, GrowthNode.Redirect, () => fx.RedirectDegrees, 0f, 20f, 40f, 60f);
            Ladder(run, fx, GrowthNode.QuickEscape, () => fx.MonkeyMashBonusSeconds, 0f, 0.1f, 0.2f, 0.3f);
            Ladder(run, fx, GrowthNode.QuickEscape, () => fx.ChickenMashBonusSeconds, 0f, 0.25f, 0.5f, 0.75f);
            Ladder(run, fx, GrowthNode.AnimalKnock, () => fx.AnimalKnockRank * 10 + fx.AnimalKnockWindowScale, 1f, 11f, 22f);
            Ladder(run, fx, GrowthNode.TimeExtension, () => fx.CallTimeBonusSeconds, 0f, 5f, 10f, 15f);
            Ladder(run, fx, GrowthNode.DoubleJump, () => fx.DoubleJump ? 1f : 0f, 0f, 1f);
            Ladder(run, fx, GrowthNode.CarKnock, () => fx.CarKnockRank * 10 + fx.CarKnockRadiusScale, 1f, 11f, 21.6f);
            Ladder(run, fx, GrowthNode.Toughness, () => fx.ToughnessSeconds, 0f, 1f, 2f, 3f);
            Ladder(run, fx, GrowthNode.LandingBoost, () => fx.LandingBoostScale, 1f, 1.15f, 1.3f, 1.45f);
            Ladder(run, fx, GrowthNode.ThiefCatch, () => fx.ThiefCatchRank, 0f, 1f, 2f);
            Ladder(run, fx, GrowthNode.HumanBowling, () => fx.HumanBowlingRank, 0f, 1f, 2f);
            Ladder(run, fx, GrowthNode.Glide, () => fx.GlideSeconds, 0f, 2f, 4f);
            Ladder(run, fx, GrowthNode.AirDelivery, () => fx.AirDeliveryRadius, 0f, 8f, 15f);
            Ladder(run, fx, GrowthNode.AngerBoost, () => fx.AngerBoostScale, 1f, 1.1f, 1.15f, 1.2f);
            Ladder(run, fx, GrowthNode.KnockPay, () => fx.KnockPayPerHit, 0f, 30f, 60f, 100f);
            Ladder(run, fx, GrowthNode.HumanCannon, () => fx.LaunchScale, 1f, 1.2f, 1.4f);
            Ladder(run, fx, GrowthNode.AirPay, () => fx.AirPayPerSecond, 0f, 10f, 20f, 30f);
            Ladder(run, fx, GrowthNode.RiskPay, () => fx.RiskPayPerAccident, 0f, 100f, 150f, 200f);
            Ladder(run, fx, GrowthNode.SpinPunch, () => fx.SpinPunch ? 1f : 0f, 0f, 1f);
            Ladder(run, fx, GrowthNode.UnstoppableLonger, () => fx.SkillSeconds(GrowthNode.Unstoppable), 3f, 4f, 5f);
            Ladder(run, fx, GrowthNode.BulldozerLonger, () => fx.SkillSeconds(GrowthNode.Bulldozer), 4f, 5f, 6f);
            Ladder(run, fx, GrowthNode.JetFuel, () => fx.SkillSeconds(GrowthNode.Jetpack), 2f, 3f, 4f, 5f);
            Ladder(run, fx, GrowthNode.Giant, () => fx.BulldozerBodyScale, 2.5f, 3f, 3.5f);
            Ladder(run, fx, GrowthNode.Rampage, () => fx.Rampage ? 1f : 0f, 0f, 1f);
            Ladder(run, fx, GrowthNode.Domino, () => fx.Domino ? 1f : 0f, 0f, 1f);
            var charges = new int[6];
            Force(run, (GrowthNode.Unstoppable, 1), (GrowthNode.Bulldozer, 1), (GrowthNode.Jetpack, 1));
            charges[0] = fx.SkillMaxCharges(GrowthNode.Unstoppable); charges[1] = fx.SkillMaxCharges(GrowthNode.Bulldozer); charges[2] = fx.SkillMaxCharges(GrowthNode.Jetpack);
            Force(run, (GrowthNode.UnstoppableDouble, 1), (GrowthNode.JetDouble, 1));
            charges[3] = fx.SkillMaxCharges(GrowthNode.Unstoppable); charges[4] = fx.SkillMaxCharges(GrowthNode.Bulldozer); charges[5] = fx.SkillMaxCharges(GrowthNode.Jetpack);
            Check(string.Join(",", charges) == "1,1,1,2,1,2" && fx.SkillRank(GrowthNode.UnstoppableDouble) == 1 && fx.SkillRank(GrowthNode.PhoneGuard) == 0,
                $"스킬 충전 최대: 찍으면 1번, 무적 2회·제트팩 2회가 있으면 2번 ({string.Join(",", charges)})");
            run.ClearGrowth();
            var forward = new Vector3(0f, 0f, 10f);
            var aimed20 = GroundContactHazard.Aim(forward, Vector3.right, 20f);
            var aimed60 = GroundContactHazard.Aim(forward, Vector3.right, 60f);
            Check(Near(Vector3.Angle(forward, aimed20), 20f, 0.01f) && Near(Vector3.Angle(forward, aimed60), 60f, 0.01f)
                && Near(aimed60.magnitude, 10f, 0.001f) && GroundContactHazard.Aim(forward, Vector3.zero, 60f) == forward
                && Near(Vector3.Angle(forward, GroundContactHazard.Aim(forward, new Vector3(0.2f, 0f, 1f), 60f)), Vector3.Angle(forward, new Vector3(0.2f, 0f, 1f)), 0.01f),
                "방향 꺾기: 방향키가 90° 옆이면 20°/60°까지만 틂, 작은 각도는 그대로, 키 없으면 그대로, 세기 유지");
        }

        // One node's value at ranks 0..max.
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
            Check(Near(s.VehicleAt(1).speed, 15f) && Near(s.VehicleAt(2).speed, 18f) && Near(s.VehicleAt(3).speed, 22f) && Near(s.VehicleAt(0).speed, 9f),
                $"탈것 속도: {s.VehicleAt(0).name} {s.VehicleAt(0).speed}, {s.VehicleAt(1).name} {s.VehicleAt(1).speed}, {s.VehicleAt(2).name} {s.VehicleAt(2).speed}, {s.VehicleAt(3).name} {s.VehicleAt(3).speed} m/s");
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
