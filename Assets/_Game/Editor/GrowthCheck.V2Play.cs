using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryRider.Editor
{
    // Play checks of growth v2 part 2 (기록/작업물/2026-12-10_성장동선/구현계획_v2.md, Task 3), on day 6 with the other
    // move checks: the three skills on 1·2·3 and their charges, the bulldozer's stomp and giant body, the new moves
    // (2단 점프, 활공, 회전 주먹, 맷집, 분노 가속), the three pay nodes and 도둑 잡기. Keys go through the virtual
    // keyboard. What the street cannot stage on demand (a launch that gets past the skill shield, fifteen knocks or
    // twenty-five seconds of air in one call) is called at the method the game itself calls, with the reason in the line.
    public static partial class GrowthCheck
    {
        private static readonly List<string> callouts = new List<string>();
        private static bool watchingCallouts;
        // The launch every throw ends in; the shield refuses all the public entries while the bulldozer runs.
        private static readonly MethodInfo CrashMethod = typeof(RiderMotor).GetMethod("ApplyContactCrash", Private);
        private static readonly FieldInfo DeadlineField = typeof(DeliverySession).GetField("orderDeadline", Private);

        private static void WatchCallouts()
        {
            if (watchingCallouts) return;
            watchingCallouts = true;
            GrowthCallouts.Shown += OnCallout;
        }

        private static void StopCallouts()
        {
            GrowthCallouts.Shown -= OnCallout;
            watchingCallouts = false;
        }

        private static void OnCallout(string text) => callouts.Add(text);

        private static bool SawCallout(int from, string text)
        {
            for (int i = Mathf.Max(0, from); i < callouts.Count; i++) if (callouts[i] == text) return true;
            return false;
        }

        private static string CalloutsSince(int from) => string.Join(" · ", callouts.GetRange(from, Mathf.Max(0, callouts.Count - from)));

        // Ends the open call (delivered with the punch the recipient takes) and takes a new one up to the pickup:
        // the first pickup of each call charges the skills.
        private static IEnumerator FreshCall()
        {
            yield return Settle(false);
            // 맷집 lets manholes and hydrants launch the rider (12/11): wait it out so one by the pickup cannot.
            yield return WaitFor(() => !rider.IsTough, 4, "맷집 끝", soft: true);
            if (session.ActiveOrder != null)
            {
                if (session.Stage != DeliveryStage.Carrying) yield return TakeOrder();
                session.ActiveOrder.Recipient.ReceivePunch(Vector3.forward);
                yield return null;
            }
            yield return TakeOrder();
            yield return null;
        }

        private static bool OnFloor => rider.IsGroundedForHazards && rider.ReactionState == RiderReactionState.Normal;
        private static string Charges => $"무적 {rider.SkillCharges(GrowthNode.Unstoppable)}/{rider.SkillMaxCharges(GrowthNode.Unstoppable)}, "
            + $"불도저 {rider.SkillCharges(GrowthNode.Bulldozer)}/{rider.SkillMaxCharges(GrowthNode.Bulldozer)}, "
            + $"제트팩 {rider.SkillCharges(GrowthNode.Jetpack)}/{rider.SkillMaxCharges(GrowthNode.Jetpack)}";

        // Edit mode: the values these checks rely on, and 폭주's cap on its own.
        private static void V2PlayLogic(GrowthSettings s)
        {
            Check(Near(s.JetSeconds, 2f) && Near(s.SpinPunchHoldSeconds, 0.4f) && Near(s.GlideFallSpeed, 2f) && Near(s.DoubleJumpHeightScale, 1f)
                && s.KnockPayMaxPerCall == 1000 && s.AirPayMaxPerCall == 600 && s.RiskPayMaxAccidents == 3 && s.GiantCameraPullBack > 0f,
                $"스킬·동작 값: 제트팩 1번 {s.JetSeconds}초, 회전 주먹 {s.SpinPunchHoldSeconds}초 눌렀다 떼기, 활공 {s.GlideFallSpeed} m/s, "
                + $"2단 점프 ×{s.DoubleJumpHeightScale}, 거대화 카메라 몸 1배당 +{s.GiantCameraPullBack:0.##}배");
            Check(Near(RiderMotor.RampageBonus(1, s), 0.3f) && Near(RiderMotor.RampageBonus(4, s), 1.2f) && Near(RiderMotor.RampageBonus(10, s), 3f)
                && Near(RiderMotor.RampageBonus(15, s), 3f) && Near(RiderMotor.RampageBonus(0, s), 0f),
                "폭주: 하나 날릴 때마다 +0.3초, 15개를 날려도 최대 +3초");
        }

        // SkillChargesCapAndRefuseWhenCarried + ThreeSkillsIndependent
        private static IEnumerator SkillChargeChecks()
        {
            WatchCallouts();
            GrowthTree.DevApply("");
            yield return null;
            GrowthTree.DevApply(UnstoppableBuild);
            yield return null;
            int start = rider.SkillCharges(GrowthNode.Unstoppable);
            yield return FreshCall();
            int first = rider.SkillCharges(GrowthNode.Unstoppable);
            yield return FreshCall();
            int second = rider.SkillCharges(GrowthNode.Unstoppable);
            Check(start == 0 && first == 1 && second == 1 && rider.SkillMaxCharges(GrowthNode.Unstoppable) == 1,
                $"무적 질주: 콜 받기 2번(음식 받기) → 충전 {start} → {first} → {second} (최대 1)");
            GrowthTree.DevApply(UnstoppableBuild + ",unstoppable-2=1");
            yield return FreshCall();
            int third = rider.SkillCharges(GrowthNode.Unstoppable);
            yield return FreshCall();
            int fourth = rider.SkillCharges(GrowthNode.Unstoppable);
            Check(third == 2 && fourth == 2 && rider.SkillMaxCharges(GrowthNode.Unstoppable) == 2,
                $"무적 2회: 콜 2번 더 → 충전 {third} → {fourth} (최대 2)");

            yield return Settle();
            var ufo = StandIn("CheckSkillUfo", rider.transform.position + Vector3.up * 6f);
            bool lifted = rider.TryBeginUfoCarry(ufo, 3f);
            yield return 0.1;
            Tap(Key.Digit1);
            yield return 0.2;
            Check(lifted && rider.IsCarried && !rider.IsUnstoppable && rider.SkillCharges(GrowthNode.Unstoppable) == 2,
                $"잡힌 중(UFO, TryBeginUfoCarry에 대역)에 1을 누르면 안 켜지고 충전도 그대로 ({Charges})");
            rider.EndUfoCarry(ufo, true);
            yield return Settle();
            yield return LaunchUp();
            yield return null;
            bool flying = rider.ReactionState == RiderReactionState.Airborne;
            Tap(Key.Digit1);
            yield return 0.15;
            Check(launched && flying && !rider.IsUnstoppable && rider.SkillCharges(GrowthNode.Unstoppable) == 2,
                $"날아가는 중에 1을 누르면 안 켜지고 충전도 그대로 ({Charges})");
            yield return Settle();
            int used = 0;
            Action<GrowthNode> onUsed = skill => used++;
            rider.SkillUsed += onUsed;
            try
            {
                Tap(Key.Digit1);
                yield return WaitFor(() => rider.IsUnstoppable, 1, "1로 무적 질주 켜기");
            }
            finally { rider.SkillUsed -= onUsed; }
            Check(rider.SkillCharges(GrowthNode.Unstoppable) == 1 && used == 1 && rider.IsSkillActive(GrowthNode.Unstoppable)
                && Near(rider.SkillSecondsLeft(GrowthNode.Unstoppable), 3f, 0.3f),
                $"서서 1을 누르면 무적 질주 {rider.SkillSecondsLeft(GrowthNode.Unstoppable):0.0}초, 충전 2 → 1, SkillUsed {used}번");
            yield return WaitFor(() => !rider.IsUnstoppable, 4, "무적 질주 끝");

            // The jetpack: no fuel at the start of the day and none for being thrown; only the pickup charges it.
            GrowthTree.DevApply(JetBuild);
            yield return Settle();
            int jetBefore = rider.SkillCharges(GrowthNode.Jetpack);
            Spawn<GroundContactHazard>("Manhole.prefab", RiderFeet, Quaternion.LookRotation(spotForward));
            yield return WaitFor(() => rider.ReactionState == RiderReactionState.Airborne, 1.5, "맨홀에 날아감");
            yield return 0.3;
            Check(jetBefore == 0 && rider.SkillCharges(GrowthNode.Jetpack) == 0 && Near(rider.JetChargeFuel01, 0f),
                $"제트팩: 찍은 직후 충전 {jetBefore}, 맨홀에 날려져도 충전 {rider.SkillCharges(GrowthNode.Jetpack)} (날려질 때 충전은 없앰, 실제 맨홀)");
            ClearStaged();
            yield return FreshCall();
            int unstoppable = rider.SkillCharges(GrowthNode.Unstoppable), bulldozer = rider.SkillCharges(GrowthNode.Bulldozer);
            Check(rider.SkillCharges(GrowthNode.Jetpack) == 1 && bulldozer == 1 && unstoppable >= 1,
                $"새 콜의 음식을 받으면 세 스킬이 각자 1번씩 충전 ({Charges})");

            // ThreeSkillsIndependent: 1 and 2 in the same frame both start; 3 is left alone.
            yield return Settle();
            used = 0;
            rider.SkillUsed += onUsed;
            try
            {
                Hold(Key.Digit1, Key.Digit2);
                yield return null;
                ReleaseKeys();
                yield return WaitFor(() => rider.IsUnstoppable && rider.IsBulldozing, 1, "1·2 함께 켜기");
            }
            finally { rider.SkillUsed -= onUsed; }
            Check(rider.IsUnstoppable && rider.IsBulldozing && used == 2 && rider.SkillCharges(GrowthNode.Unstoppable) == unstoppable - 1
                && rider.SkillCharges(GrowthNode.Bulldozer) == 0 && rider.SkillCharges(GrowthNode.Jetpack) == 1 && !rider.IsJetting,
                $"같은 프레임에 1과 2 → 둘 다 켜짐(무적 {rider.SkillSecondsLeft(GrowthNode.Unstoppable):0.0}초, 불도저 {rider.SkillSecondsLeft(GrowthNode.Bulldozer):0.0}초), 제트팩은 그대로 ({Charges})");
            yield return WaitFor(() => !rider.IsUnstoppable && !rider.IsBulldozing, 7, "무적·불도저 끝");
            yield return Settle();
            Hold(Key.Digit3);
            yield return WaitFor(() => rider.IsJetting, 0.5, "3으로 제트팩");
            bool jetting = rider.IsJetting;
            yield return 0.3;
            ReleaseKeys();
            Check(jetting && rider.SkillCharges(GrowthNode.Jetpack) == 0 && rider.JetChargeFuel01 < 1f && rider.JetChargeFuel01 > 0f
                && !rider.IsUnstoppable && !rider.IsBulldozing,
                $"3을 누르는 동안 제트팩, 충전 1 → 0, 연료 {rider.JetChargeFuel01:P0} 남음, 1·2는 그대로 꺼짐");
            // Burn the rest of the open charge so the jetpack section starts from an empty tank.
            Hold(Key.Digit3);
            yield return WaitFor(() => rider.SkillSecondsLeft(GrowthNode.Jetpack) <= 0f, 3, "남은 연료 다 씀");
            ReleaseKeys();
            yield return Settle();
        }

        // BulldozerStompGiantNoAnger (+ 폭주 · 도미노 on the second use)
        private static IEnumerator BulldozerStompChecks()
        {
            WatchCallouts();
            var s = session.GrowthSettings;
            var capsule = rider.GetComponent<CapsuleCollider>();
            float height = capsule.height, radius = capsule.radius;
            var center = capsule.center;
            for (int use = 0; use < 2; use++)
            {
                GrowthTree.DevApply(use == 0 ? BulldozerBuild : BulldozerBuild + ",rampage=1,domino=1");
                yield return FreshCall();
                yield return Settle();
                var model = rider.GiantModel;
                var restScale = model != null ? model.localScale : Vector3.zero;
                var person = NearestWalker(rider.transform.position);
                if (person == null) throw new Exception("걷는 행인이 없음");
                // 3.5 m beside the walker on open ground (a closed zone would hop the rider back and end the run).
                var side = Vector3.Cross(Vector3.up, Flat(person.transform.forward)).normalized;
                var beside = rider.transform.position;
                foreach (float sign in new[] { 1f, -1f })
                    if (Ground(person.transform.position + side * (3.5f * sign), out var floor) && OpenZone(floor)) { beside = floor; side *= sign; break; }
                Teleport(beside, -side);
                yield return 0.2;
                float feet = capsule.bounds.min.y;
                Tap(Key.Digit2);
                yield return WaitFor(() => rider.IsBulldozing, 1, "2로 불도저 켜기");
                float startedAt = Time.time;
                yield return WaitFor(() => person.IsFlying, 0.5, "쿵에 행인 날아감", soft: true);
                bool flew = person.IsFlying;
                int links = person.ChainLinksLeft;
                float distance = Flat(person.transform.position - rider.transform.position).magnitude;
                yield return 0.4;
                bool calm = person.Anger == null || !person.Anger.IsAngry;
                float scale = rider.BodyScale;
                bool modelGrown = model != null && Near((model.localScale - restScale * scale).magnitude, 0f, 0.01f) && scale > 2.4f;
                bool capsuleSame = Near(capsule.height, height) && Near(capsule.radius, radius) && (capsule.center - center).sqrMagnitude < 1e-6f
                    && Mathf.Abs(capsule.bounds.min.y - feet) < 0.1f;
                if (use == 0)
                {
                    Check(flew && calm && links == 0 && rider.BulldozedThisUse >= 1,
                        $"불도저를 켜는 순간 쿵: {distance:0.0}m 떨어진 행인이 날아감, 화내지 않음, 도미노 없으면 연결 0 (실제 행인, 날린 것 {rider.BulldozedThisUse})");
                    Check(modelGrown && Near(scale, 2.5f, 0.01f) && capsuleSame && rider.CameraDistanceScale > 1.2f
                        && Near(rider.Speed, 22f * 1.5f, 0.01f) && Near(rider.SkillSecondsLeft(GrowthNode.Bulldozer) + (Time.time - startedAt), 4f, 0.15f),
                        $"불도저: 모델 {scale:0.##}배(물리 캡슐 그대로, 발 높이 차 {Mathf.Abs(capsule.bounds.min.y - feet):0.00}m), 카메라 거리 ×{rider.CameraDistanceScale:0.##}, "
                        + $"속도 22 → {rider.Speed:0.#} m/s, 시간 4초");
                    // The recipient: thrown, not angered.
                    var recipient = session.ActiveOrder != null ? session.ActiveOrder.Recipient : session.Recipient;
                    var near = Flat(recipient.transform.position - rider.transform.position);
                    Ground(recipient.transform.position - near.normalized * 1.2f, out var at);
                    Teleport(at, near);
                    // The thrown recipient is carried by its ragdoll, so how far it went is read, not its root's speed.
                    var from = recipient.transform.position;
                    int before = rider.BulldozedThisUse;
                    yield return WaitFor(() => rider.BulldozedThisUse > before, 0.6, "받는 사람 날림", soft: true);
                    yield return 0.4;
                    float moved = Vector3.Distance(recipient.transform.position, from);
                    Check(rider.BulldozedThisUse > before && moved > 1f && (recipient.Anger == null || !recipient.Anger.IsAngry),
                        $"불도저에 날린 받는 사람도 화내지 않음 ({moved:0.0}m 날아감)");
                    yield return WaitFor(() => !rider.IsBulldozing, 5, "불도저 끝");
                    float lasted = Time.time - startedAt;
                    yield return 0.5;
                    Check(Near(lasted, 4f, 0.2f) && Near(rider.BodyScale, 1f) && model != null && Near((model.localScale - restScale).magnitude, 0f, 0.001f)
                        && Near(rider.CameraDistanceScale, 1f) && Near(rider.Speed, 22f, 0.01f),
                        $"불도저 {lasted:0.00}초 뒤 끝: 몸 1배, 카메라 그대로, 속도 22로 돌아옴");
                }
                else
                {
                    yield return 0.6;
                    int knocks = rider.BulldozedThisUse;
                    float expected = RiderMotor.RampageBonus(knocks, s);
                    float total = rider.SkillSecondsLeft(GrowthNode.Bulldozer) + (Time.time - startedAt);
                    Check(knocks >= 1 && Near(rider.RampageSeconds, expected, 0.001f) && Near(total, 4f + expected, 0.15f),
                        $"폭주: 날린 것 {knocks}개 → +{rider.RampageSeconds:0.0}초 (기대 +{expected:0.0}초, 이번 불도저 {total:0.0}초, 라이더 {rider.ReactionState}, 잡힘 {rider.IsCarried})");
                    Check(flew && calm && links == 1, $"도미노: 쿵에 날린 행인이 연결 {links}개를 가짐(닿는 차·맨홀을 날림), 화내지 않음");
                    yield return WaitFor(() => !rider.IsBulldozing, 8, "불도저 끝");
                }
                ClearStaged();
            }
            yield return Settle();
        }

        // GiantRestoresOnDayEndGrabAndLaunch: the grab and the launch here, the day's end in GiantAtDayEnd.
        private static IEnumerator GiantRestoreChecks()
        {
            GrowthTree.DevApply(BulldozerBuild + ",giant=2");
            yield return Settle();
            var capsule = rider.GetComponent<CapsuleCollider>();
            float height = capsule.height;
            var model = rider.GiantModel;
            var restScale = model != null ? model.localScale : Vector3.zero;
            for (int way = 0; way < 2; way++)
            {
                rider.DevFillSkills();
                Tap(Key.Digit2);
                yield return WaitFor(() => rider.IsBulldozing && rider.BodyScale > 3.45f, 1.5, "거대화 3.5배");
                yield return 0.2;
                bool grown = model != null && Near((model.localScale - restScale * 3.5f).magnitude, 0f, 0.01f);
                GameObject ufo = null;
                bool hit;
                if (way == 0)
                {
                    ufo = StandIn("CheckGiantUfo", rider.transform.position + Vector3.up * 6f);
                    hit = rider.TryBeginUfoCarry(ufo, 3f);
                }
                else
                {
                    CrashMethod.Invoke(rider, new object[] { Vector3.up * 8f, 0.6f, null });
                    hit = rider.ReactionState == RiderReactionState.Airborne;
                }
                yield return null;
                yield return null;
                bool restored = !rider.IsBulldozing && Near(rider.BodyScale, 1f) && model != null && Near((model.localScale - restScale).magnitude, 0f, 0.001f)
                    && Near(rider.CameraDistanceScale, 1f) && Near(capsule.height, height);
                Check(grown && hit && restored, way == 0
                    ? "거대화 3.5배로 UFO에 잡히면(TryBeginUfoCarry에 대역) 불도저가 끝나고 몸·카메라가 바로 돌아옴"
                    : "거대화 3.5배로 날려지면(방패를 지나는 발사: ApplyContactCrash 직접) 불도저가 끝나고 몸·카메라가 바로 돌아옴");
                if (ufo != null) rider.EndUfoCarry(ufo, true);
                yield return WaitFor(() => rider.ReactionState == RiderReactionState.Normal && !rider.IsRecovering, 6, "일어남");
                yield return 0.3;
                float gap = FloorGap();
                Check(gap > -0.1f && gap < 0.3f, $"돌아온 뒤 땅에 박히지 않음 (발과 땅 {gap:0.00}m)");
                yield return Settle();
            }
        }

        // Height of the capsule's bottom over the floor under it (the rider's own body and moving things are skipped).
        private static float FloorGap()
        {
            var bounds = rider.GetComponent<CapsuleCollider>().bounds;
            var origin = new Vector3(bounds.center.x, bounds.min.y + 0.5f, bounds.center.z);
            float nearest = float.PositiveInfinity;
            foreach (var hit in Physics.RaycastAll(origin, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.rigidbody == null && hit.normal.y > 0.7f) nearest = Mathf.Min(nearest, hit.distance);
            return nearest - 0.5f;
        }

        // The day's end with the giant body on (called by the tree window section just before it closes the day).
        private static Vector3 dayEndRestScale;
        private static IEnumerator GiantAtDayEnd()
        {
            GrowthTree.DevApply(BulldozerBuild);
            yield return null;
            dayEndRestScale = rider.GiantModel != null ? rider.GiantModel.localScale : Vector3.zero;
            yield return WaitFor(() => rider.ReactionState == RiderReactionState.Normal && !rider.IsRecovering && !rider.IsCarried, 6, "서 있기", soft: true);
            // Pressed again each frame until it runs: a press while something knocks the rider is refused (and kept).
            yield return WaitFor(() =>
            {
                if (!rider.IsBulldozing)
                {
                    if (rider.SkillCharges(GrowthNode.Bulldozer) == 0) rider.DevFillSkills();
                    Tap(Key.Digit2);
                }
                return rider.IsBulldozing && rider.BodyScale > 2.45f;
            }, 3, "하루 끝 전 거대화", soft: true);
            Check(rider.IsBulldozing && rider.BodyScale > 2.45f,
                $"하루 끝 전 불도저 거대화 {rider.BodyScale:0.##}배 (라이더 {rider.ReactionState}, 잡힘 {rider.IsCarried})");
        }

        private static void CheckGiantAfterDayEnd()
        {
            var model = rider.GiantModel;
            Check(session.IsSettled && !rider.IsBulldozing && Near(rider.BodyScale, 1f) && model != null
                && Near((model.localScale - dayEndRestScale).magnitude, 0f, 0.001f) && Near(rider.CameraDistanceScale, 1f),
                "거대화한 채 하루가 끝나면 정산에서 불도저가 끝나고 몸·카메라가 돌아옴");
        }

        // JetChargePerCallSeconds: one charge is a tank of 2 → 3 → 4 → 5 seconds (제트팩 연료 0~3).
        private static IEnumerator JetChargeChecks()
        {
            var seen = new float[4];
            var run = new RunProgress(6, 0);
            var fx = new GrowthEffects(session.GrowthSettings);
            fx.Bind(run);
            run.SetGrowthRank(GrowthNode.Jetpack, 1);
            for (int rank = 0; rank <= 3; rank++) { run.SetGrowthRank(GrowthNode.JetFuel, rank); seen[rank] = fx.JetSecondsPerCharge; }
            Check(Near(seen[0], 2f) && Near(seen[1], 3f) && Near(seen[2], 4f) && Near(seen[3], 5f),
                $"제트팩 연료 0~3: 1번 충전에 {string.Join(" → ", Array.ConvertAll(seen, v => v.ToString("0")))}초");

            GrowthTree.DevApply(JetBuild + ",jet-2=1");
            yield return Settle();
            rider.DevFillSkills();
            yield return null;
            int full = rider.SkillCharges(GrowthNode.Jetpack);
            float y0 = rider.transform.position.y, t0 = Time.time;
            Hold(Key.Digit3);
            yield return null;
            float opened = rider.SkillSecondsLeft(GrowthNode.Jetpack);
            bool jetted = false;
            double until = Now + 0.6;
            while (Now < until) { jetted |= rider.IsJetting; yield return null; }
            float held = Time.time - t0, rise = rider.transform.position.y - y0, left = rider.SkillSecondsLeft(GrowthNode.Jetpack);
            Check(full == 2 && rider.SkillCharges(GrowthNode.Jetpack) == 1 && Near(opened, 2f, 0.05f) && jetted && rise > 1f && Near(2f - left, held, 0.12f),
                $"제트팩 2회: 충전 {full}, 3을 누르면 1번을 열어 {opened:0.00}초, 누른 {held:0.00}초 동안 {rise:0.0}m 오르고 {left:0.00}초 남음");
            yield return WaitFor(() => rider.SkillSecondsLeft(GrowthNode.Jetpack) <= 0f, 3, "1번 연료 다 씀");
            float climbAtEmpty = rider.Velocity.y;
            yield return 0.3;
            Check(!rider.IsJetting && rider.Velocity.y < climbAtEmpty - 1.5f && rider.SkillCharges(GrowthNode.Jetpack) == 1,
                $"한 번 충전의 연료가 떨어지면 3을 누르고 있어도 멈춤 (오르는 속도 {climbAtEmpty:0.0} → {rider.Velocity.y:0.0} m/s), 남은 충전 1은 그대로");
            ReleaseKeys();
            yield return null;
            Tap(Key.Digit3);
            yield return null;
            Check(rider.SkillCharges(GrowthNode.Jetpack) == 0 && Near(rider.SkillSecondsLeft(GrowthNode.Jetpack), 2f, 0.05f) && Near(rider.JetChargeFuel01, 1f, 0.03f),
                $"다시 3을 누르면 다음 충전을 열어 {rider.SkillSecondsLeft(GrowthNode.Jetpack):0.00}초 (연료 {rider.JetChargeFuel01:P0})");
            Hold(Key.Digit3);
            yield return WaitFor(() => rider.SkillSecondsLeft(GrowthNode.Jetpack) <= 0f, 3, "2번째 연료 다 씀");
            ReleaseKeys();
            yield return Settle();

            GrowthTree.DevApply(JetBuild + ",fuel=3");
            yield return null;
            rider.DevFillSkills();
            Tap(Key.Digit3);
            yield return null;
            Check(Near(rider.SkillSecondsLeft(GrowthNode.Jetpack), 5f, 0.05f), $"제트팩 연료 3: 한 번 충전을 열면 {rider.SkillSecondsLeft(GrowthNode.Jetpack):0.00}초");
            yield return Settle();
        }

        // DoubleJumpOncePerAir + GlideCapsFallSpeed
        private static IEnumerator AirMoveChecks()
        {
            for (int rank = 0; rank <= 1; rank++)
            {
                GrowthTree.DevApply(rank == 0 ? "" : "double=1");
                yield return Settle();
                int before = rider.AirJumps;
                Tap(Key.Space);
                yield return 0.3;
                bool aloft = !rider.IsGroundedForHazards;
                Tap(Key.Space);
                yield return 0.1;
                int afterFirst = rider.AirJumps;
                float lift = rider.LastAirJumpSpeed;
                Tap(Key.Space);
                yield return 0.1;
                int afterSecond = rider.AirJumps;
                yield return WaitFor(() => OnFloor, 4, "착지");
                if (rank == 0)
                {
                    Check(aloft && afterSecond == before, "2단 점프 없음(대조): 뛰어오른 공중에서 Space를 또 눌러도 그대로");
                    continue;
                }
                float expected = rider.JumpLift * Mathf.Sqrt(session.GrowthSettings.DoubleJumpHeightScale);
                Check(aloft && afterFirst == before + 1 && afterSecond == before + 1 && Near(lift, expected, 0.01f),
                    $"2단 점프: 공중에서 Space → 한 번 더 뜀({lift:0.0} m/s), 같은 공중에서 또 누르면 그대로 (공중 점프 {afterFirst - before}번)");
                yield return 0.4;
                Tap(Key.Space);
                yield return 0.3;
                Tap(Key.Space);
                yield return 0.1;
                Check(rider.AirJumps == before + 2, "땅에 닿았다 다시 뛰면 2단 점프가 다시 됨 (날아갈 때마다 1번)");
                yield return WaitFor(() => OnFloor, 4, "착지");
                yield return Settle();
                int beforeFlight = rider.AirJumps;
                yield return LaunchUp();
                yield return 0.2;
                Tap(Key.Space);
                yield return 0.1;
                Tap(Key.Space);
                yield return 0.1;
                Check(launched && rider.AirJumps == beforeFlight + 1, "사고로 날아가는 중에도 Space로 한 번 더 뜀, 그 비행에서 한 번만");
            }

            GrowthTree.DevApply("glide=1");
            yield return Settle();
            float budget = session.Growth.GlideSeconds;
            yield return LaunchUp();
            Hold(Key.Space);
            float worst = 0f, glided = 0f, after = 0f;
            double until = Now + 8;
            while (Now < until && rider.ReactionState == RiderReactionState.Airborne)
            {
                if (rider.IsGliding) { worst = Mathf.Min(worst, rider.Velocity.y); glided = Mathf.Max(glided, budget - rider.GlideSecondsLeft); }
                else if (glided > 0f) after = Mathf.Min(after, rider.Velocity.y);
                yield return null;
            }
            ReleaseKeys();
            Check(launched && budget > 0f && worst >= -session.GrowthSettings.GlideFallSpeed - 0.1f && worst < -1f && Near(glided, budget, 0.15f)
                && Near(rider.GlideSecondsLeft, 0f, 0.05f) && after < -3f,
                $"활공 1: 사고로 떠서 Space를 꾹 누르면 떨어지는 속도 최대 {-worst:0.0} m/s, {glided:0.0}초(기대 {budget:0}초) 뒤 다시 {-after:0.0} m/s로 떨어짐");
            yield return Settle();
        }

        // SpinPunchHits3m: F held 0.5 s and let go throws a walker 2.5 m behind the rider (the ordinary punch reaches
        // 2.1 m ahead only).
        private static IEnumerator SpinPunchChecks()
        {
            for (int rank = 0; rank <= 1; rank++)
            {
                GrowthTree.DevApply(rank == 0 ? "" : "spin=1");
                yield return Settle();
                var person = NearestWalker(rider.transform.position);
                if (person == null) throw new Exception("걷는 행인이 없음");
                int spins = rider.SpinPunches;
                // The press itself is an ordinary punch: aimed away from the walker.
                Aim(Flat(rider.transform.position - person.transform.position));
                Hold(Key.F);
                yield return 0.5;
                var side = Vector3.Cross(Vector3.up, Flat(person.transform.forward)).normalized;
                Ground(person.transform.position + side * 2.5f, out var at);
                Teleport(at, side);
                Aim(side);
                Physics.SyncTransforms();
                float distance = Flat(person.transform.position - rider.transform.position).magnitude;
                ReleaseKeys();
                yield return null;
                yield return null;
                if (rank == 0) Check(!person.IsFlying && rider.SpinPunches == spins, $"회전 주먹 없음(대조): F를 0.5초 눌렀다 떼도 {distance:0.0}m 뒤 행인은 그대로");
                else Check(person.IsFlying && rider.SpinPunches == spins + 1,
                    $"회전 주먹: F를 0.5초 눌렀다 떼면 둘레 {session.GrowthSettings.SpinPunchRadius:0}m — {distance:0.0}m 뒤에 있던 행인이 날아감 (실제 행인)");
            }
            yield return Settle();
        }

        // ToughnessBlocksRelaunch + AngerBoostFiveSeconds
        private static IEnumerator ToughAndAngerChecks()
        {
            WatchCallouts();
            var source = StandIn("CheckToughPuncher", rider.transform.position);
            GrowthTree.DevApply("");
            yield return Settle();
            yield return LaunchUp();
            yield return WaitFor(() => rider.ReactionState == RiderReactionState.Normal && !rider.IsRecovering, 6, "일어남");
            Check(rider.TryAngryPunch(source, Vector3.up * 4f, 0.6f), "맷집 없음(대조): 일어나자마자 화난 주먹에 다시 날아감");

            // The build changes once the control flight is over, so 맷집 does not cover the next launch.
            yield return Settle();
            GrowthTree.DevApply("tough=3");
            yield return LaunchUp();
            yield return WaitFor(() => rider.ReactionState == RiderReactionState.Normal && !rider.IsRecovering, 6, "일어남");
            float upAt = Time.time;
            int mark = callouts.Count;
            bool refused = !rider.TryAngryPunch(source, Vector3.up * 4f, 0.6f);
            bool hidden = false, shown = false;
            double until = Now + 0.5;
            while (Now < until) { if (ModelHidden()) hidden = true; else shown = true; yield return null; }
            Check(refused && rider.IsTough && SawCallout(mark, "안 맞음!") && hidden && shown && rider.ReactionState == RiderReactionState.Normal,
                $"맷집 3: 일어난 뒤 화난 주먹이 와도 안 날아감, 「안 맞음!」, 몸이 깜빡임 ({rider.ToughnessSecondsLeft:0.0}초 남음, 글자 {CalloutsSince(mark)})");
            yield return WaitFor(() => !rider.IsTough, 4, "맷집 끝");
            float lasted = Time.time - upAt;
            yield return null;
            bool visible = !ModelHidden();
            Check(Near(lasted, 3f, 0.25f) && visible && rider.TryAngryPunch(source, Vector3.up * 4f, 0.6f),
                $"맷집 3은 {lasted:0.00}초 뒤 끝: 몸이 다시 보이고 화난 주먹에 날아감");

            // 맷집 lets a manhole launch through (12/11 user rule: the launch is a boost); 무적 질주·불도저 still ignore it.
            yield return Settle();
            yield return LaunchUp();
            yield return WaitFor(() => rider.ReactionState == RiderReactionState.Normal && !rider.IsRecovering, 6, "일어남");
            // Past the second after getting up in which nothing takes the rider (every build), with 맷집 3 still on.
            yield return 1.1;
            bool toughNow = rider.IsTough;
            int manholeMark = riderStates.Count;
            var hole = Spawn<GroundContactHazard>("Manhole.prefab", RiderFeet, Quaternion.LookRotation(spotForward));
            yield return WaitFor(() => hole.IsBursting, 1, "맨홀 터짐", soft: true);
            bool burst = hole.IsBursting;
            yield return 0.3;
            Check(toughNow && ThrownSince(manholeMark), "맷집 중에도 맨홀은 밟힘: 터지면서 날아오름 (실제 맨홀)"
                + $" (맷집 {toughNow}, 맨홀 터짐 {burst}, 지금 {rider.ReactionState}, 안 맞음 {rider.ToughBlocks})");
            yield return WaitFor(() => rider.ReactionState == RiderReactionState.Normal && !rider.IsRecovering, 8, "일어남", soft: true);
            // That landing starts 맷집 again: let it end so the next launch is not refused.
            yield return WaitFor(() => !rider.IsTough, 4, "맷집 끝", soft: true);
            ClearStaged();

            GrowthTree.DevApply("anger=1");
            yield return Settle();
            float plain = rider.Speed;
            yield return LaunchUp();
            float hitAt = Time.time, left = rider.AngerBoostSecondsLeft;
            yield return WaitFor(() => rider.ReactionState == RiderReactionState.Normal && !rider.IsRecovering, 6, "일어남");
            float boosted = rider.Speed, upAfter = Time.time - hitAt;
            Check(launched && Near(left, 5f, 0.1f) && upAfter < 5f && Near(boosted, plain * 1.1f, 0.01f),
                $"분노 가속 1: 사고가 나면 5초({left:0.0}초) 동안 속도 ×1.1 — 일어난 {upAfter:0.0}초 뒤 {plain:0.#} → {boosted:0.#} m/s");
            yield return 0.4;
            yield return LaunchUp();
            float secondAt = Time.time, left2 = rider.AngerBoostSecondsLeft;
            yield return WaitFor(() => rider.ReactionState == RiderReactionState.Normal && !rider.IsRecovering, 6, "일어남");
            float boosted2 = rider.Speed;
            Check(launched && Near(left2, 5f, 0.1f) && Near(boosted2, plain * 1.1f, 0.01f),
                $"분노 가속: 다음 사고에서 5초가 새로 시작({left2:0.0}초), 겹치지 않음 ({boosted2:0.#} m/s)");
            yield return WaitFor(() => Time.time - secondAt > 5.1f, 6, "5초 지남");
            Check(Near(rider.Speed, plain, 0.01f) && Near(rider.AngerBoostSecondsLeft, 0f), $"5초가 지나면 속도 {rider.Speed:0.#} m/s로 돌아옴");
            yield return Settle();
        }

        private static bool ModelHidden()
        {
            // The bag on the back is left out: on the scooter or the jetpack it is not drawn at all (RiderBackpackVisibility).
            foreach (var part in rider.GetComponentsInChildren<Renderer>()) if (part.forceRenderingOff && !UnderBackpack(part.transform)) return true;
            return false;
        }

        private static bool UnderBackpack(Transform part)
        {
            for (var t = part; t != null && t != rider.transform; t = t.parent) if (t.name == "BackpackAnchor") return true;
            return false;
        }

        // PayCapsPerCallAndOnlyWhileCarrying
        private static IEnumerator PayChecks()
        {
            WatchCallouts();
            GrowthTree.DevApply("car=1,knockpay=3,airpay=3,riskpay=3");
            yield return Settle(false);
            if (session.ActiveOrder != null)
            {
                if (session.Stage != DeliveryStage.Carrying) yield return TakeOrder();
                session.ActiveOrder.Recipient.ReceivePunch(Vector3.forward);
                yield return null;
            }
            var cars = LiveCars();
            var someCar = cars.Count > 0 ? cars[0] : null;
            int bonus = session.BonusMoney;
            bool paid = session.TryPayKnock(someCar) | session.PayAirSecond();
            session.CountRiskAccident();
            Check(someCar != null && !paid && session.BonusMoney == bonus && session.CallRiskAccidents == 0,
                $"음식이 없을 때(단계 {session.Stage})는 퇴치·체공 수당 0원, 사고도 안 셈");

            yield return TakeOrder();
            yield return Settle();
            long cashAtPickup = session.Cash;
            int bonusAtPickup = session.BonusMoney, rewardsAtPickup = RewardsSoFar(), airAtPickup = session.AirPayToday;
            int knock0 = session.KnockPayToday;
            var person = NearestWalker(rider.transform.position);
            if (person == null) throw new Exception("걷는 행인이 없음");
            var toward = Flat(person.transform.position - rider.transform.position).normalized;
            Ground(person.transform.position - toward * 1.3f, out var at);
            Teleport(at, toward);
            Aim(toward);
            Physics.SyncTransforms();
            PunchNow();
            yield return null;
            Check(person.IsFlying && session.KnockPayToday == knock0, "음식을 들고 행인을 쳐도 퇴치 수당 0원 (실제 행인, F가 부르는 주먹)");
            Check(!session.TryPayKnock(person) && !session.TryPayKnock(session.ActiveOrder.Recipient) && session.KnockPayToday == knock0,
                "퇴치 수당은 행인·받는 사람을 빼고 셈");

            int mark = callouts.Count;
            bool carKnocked = false;
            for (int attempt = 1; attempt <= 3 && !carKnocked; attempt++)
            {
                yield return Settle();
                yield return StageCar();
                yield return PunchCar(rider.PunchRadius, 0f, true);
                carKnocked = fistLanded && stagedCar != null && stagedCar.IsWrecked;
                if (!carKnocked) Log($"퇴치 수당 차 다시 놓음 ({attempt}번째)");
            }
            int fromCar = session.KnockPayToday - knock0;
            Check(carKnocked && fromCar == 100 && SawCallout(mark, "+100 퇴치 수당"),
                $"퇴치 수당 3: 음식을 들고 달려오는 차를 F로 날리면 +{fromCar}원, 「{CalloutsSince(mark)}」 (실제 차)");
            for (int i = 0; i < 15; i++) session.TryPayKnock(someCar);
            Check(session.KnockPayToday - knock0 == 1000 && session.CallKnockPay == 1000,
                $"퇴치 수당: 100원짜리를 15번 더 쳐도 그 콜은 {session.CallKnockPay:N0}원에서 멈춤 (쳐낼 때 부르는 TryPayKnock을 15번)");

            yield return Settle();
            int air0 = session.AirPayToday;
            yield return LaunchUp();
            yield return WaitFor(() => rider.ReactionState != RiderReactionState.Airborne, 4, "떨어짐");
            int fromFlight = session.AirPayToday - air0;
            Check(launched && fromFlight >= 30 && fromFlight % 30 == 0, $"체공 수당 3: 음식을 들고 한 번 날아가 {fromFlight}원 (1초에 30원)");
            for (int i = 0; i < 25; i++) session.PayAirSecond();
            Check(session.AirPayToday - air0 == 600 && session.CallAirPay == 600,
                $"체공 수당: 오래 떠 있어도 그 콜은 {session.CallAirPay}원에서 멈춤 (1초마다 부르는 PayAirSecond를 25번 더)");

            int counted = session.CallRiskAccidents;
            for (int i = 0; i < 5; i++) session.CountRiskAccident();
            yield return Settle(false);
            // The car staging can take a while: keep this call on time (test staging), the late case follows.
            DeadlineField.SetValue(session, Time.timeAsDouble + 60d);
            int risk0 = session.RiskPayToday;
            long cash0 = session.Cash;
            mark = callouts.Count;
            session.ActiveOrder.Recipient.ReceivePunch(Vector3.forward);
            yield return null;
            var done = session.LastResult;
            Check(counted >= 1 && !done.WasLate && session.RiskPayToday - risk0 == 600 && session.Cash == cash0 + done.Reward + 600 && SawCallout(mark, "+600 위험 수당"),
                $"위험 수당 3: 이 콜의 사고 {counted}번(실제 날아감) + 5번 → 제시간 배달에 3번만 × 200 = {session.RiskPayToday - risk0}원, 그날 돈에 더함");

            yield return TakeOrder();
            for (int i = 0; i < 2; i++) session.CountRiskAccident();
            DeadlineField.SetValue(session, Time.timeAsDouble - 1d);
            yield return Settle(false);
            session.ActiveOrder.Recipient.ReceivePunch(Vector3.forward);
            yield return null;
            Check(session.LastResult.WasLate && session.RiskPayToday - risk0 == 600, "늦게 배달하면 위험 수당 없음 (마감 시각을 지난 것으로 바꿈)");
            int rewards = RewardsSoFar() - rewardsAtPickup, bonuses = session.BonusMoney - bonusAtPickup;
            Check(session.Cash - cashAtPickup == rewards + bonuses && bonuses == session.KnockPayToday - knock0 + session.AirPayToday - airAtPickup + 600,
                $"그날 돈 = 배달비 {rewards:N0} + 수당 {bonuses:N0}원 (정산 합계에 들어감)");
            yield return Settle();
        }

        private static int RewardsSoFar()
        {
            int sum = 0;
            foreach (var result in session.Results) sum += result.Reward;
            return sum;
        }

        // ThiefCatchRanks: rank 1 marks the pigeon that stole and one punch takes the food back; rank 2 cannot be robbed.
        private static IEnumerator ThiefCatchChecks()
        {
            WatchCallouts();
            int blocked = 0;
            Action onBlocked = () => blocked++;
            session.FoodTheftBlocked += onBlocked;
            try
            {
                GrowthTree.DevApply("thief=1");
                yield return Settle(false);
                if (session.ActiveOrder == null || session.Stage != DeliveryStage.Carrying) yield return TakeOrder();
                FoodThief thief = null;
                for (int attempt = 1; attempt <= 3 && session.Stage != DeliveryStage.FoodLost; attempt++)
                {
                    ClearStaged();
                    yield return Settle();
                    var hazard = Spawn<PigeonSnatchHazard>("PigeonSnatch.prefab", GroundAhead(3f), Quaternion.LookRotation(spotForward));
                    thief = hazard.GetComponentInChildren<FoodThief>(true);
                    yield return WaitFor(() => session.Stage == DeliveryStage.FoodLost, 5, "비둘기가 음식을 뺏음", soft: true);
                }
                yield return null;
                bool marked = thief != null && thief.GetComponentInChildren<ThiefMarker>() != null;
                int mark = callouts.Count;
                bool stolen = session.Stage == DeliveryStage.FoodLost;
                yield return WaitFor(() =>
                {
                    if (!session.IsChasingFood || thief == null || !thief.isActiveAndEnabled) return true;
                    var along = Flat(thief.GetComponent<Rigidbody>().linearVelocity);
                    along = along.sqrMagnitude > 0.01f ? along.normalized : Flat(thief.transform.forward).normalized;
                    Ground(thief.transform.position - along * 1.0f, out var behind);
                    Teleport(behind, along);
                    Aim(along);
                    Physics.SyncTransforms();
                    PunchNow();
                    return session.Stage == DeliveryStage.Carrying;
                }, 3, "비둘기를 쳐서 되찾음", soft: true);
                Check(stolen && marked && session.Stage == DeliveryStage.Carrying && SawCallout(mark, "되찾음!"),
                    $"도둑 잡기 1: 비둘기가 음식을 뺏으면 표시가 붙고(표시 {marked}), 주먹 한 방에 되찾음, 「{CalloutsSince(mark)}」 (실제 비둘기)");

                GrowthTree.DevApply("thief=2");
                int before = blocked;
                bool lost = false;
                for (int attempt = 1; attempt <= 3 && blocked == before; attempt++)
                {
                    ClearStaged();
                    yield return Settle();
                    Spawn<PigeonSnatchHazard>("PigeonSnatch.prefab", GroundAhead(3f), Quaternion.LookRotation(spotForward));
                    yield return WaitFor(() => blocked > before || session.Stage == DeliveryStage.FoodLost, 5, "비둘기가 덮침", soft: true);
                    lost |= session.Stage == DeliveryStage.FoodLost;
                }
                Check(blocked > before && !lost && session.Stage == DeliveryStage.Carrying, "도둑 잡기 2: 비둘기가 덮쳐도 음식을 못 뺏음 (실제 비둘기)");
            }
            finally { session.FoodTheftBlocked -= onBlocked; }
            ClearStaged();
            yield return Settle();
        }
    }
}
