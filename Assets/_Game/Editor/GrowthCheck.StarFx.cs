using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryRider.Editor
{
    // 무적 질주 효과 (RiderStarVisual, 팀 메모 12/10 "슈퍼마리오 별먹은거처럼"). Day 6, running with W: 1 turns on the run and
    // the body flashes rainbow with sparkles around it (capture star_effect.png); the flashing slows down in the last
    // second; when the run ends every colour override is gone, so the rider's own materials show again.
    public static partial class GrowthCheck
    {
        private static readonly int StarBaseColor = Shader.PropertyToID("_BaseColor");

        private static IEnumerator StarEffectChecks()
        {
            yield return WaitFor(() => !rider.IsUnstoppable, 8, "앞 단계의 무적 질주 끝", soft: true);
            yield return Settle();
            GrowthTree.DevApply(UnstoppableBuild);
            yield return null;
            rider.DevFillSkills();
            yield return null;
            var star = rider.GetComponent<RiderStarVisual>();
            Check(star != null && !star.IsFlashing && star.SparklesAlive == 0, "라이더에 무적 질주 효과(RiderStarVisual)가 스스로 붙어 있고, 켜기 전엔 꺼져 있음");
            if (star == null) yield break;

            Hold(Key.W);
            yield return 0.4;
            Hold(Key.W, Key.Digit1);
            yield return null;
            Hold(Key.W);
            yield return WaitFor(() => rider.IsUnstoppable, 1, "1로 무적 질주");
            yield return 0.35;
            var part = star.Parts.FirstOrDefault(p => p is SkinnedMeshRenderer && p.gameObject.activeInHierarchy);
            Color own = Color.white, shown = Color.white;
            if (part != null)
            {
                var block = new MaterialPropertyBlock();
                part.GetPropertyBlock(block, 0);
                shown = block.GetColor(StarBaseColor);
                var material = part.sharedMaterials[0];
                own = material != null && material.HasProperty(StarBaseColor) ? material.GetColor(StarBaseColor) : Color.white;
            }
            float early = star.FlashRate;
            int alive = star.SparklesAlive;
            float change = Mathf.Abs(shown.r - own.r) + Mathf.Abs(shown.g - own.g) + Mathf.Abs(shown.b - own.b);
            Check(rider.IsUnstoppable && star.IsFlashing && star.TintedParts > 0 && part != null && part.HasPropertyBlock() && change > 0.2f
                && alive >= 8 && early > 3.5f && early <= 4.01f,
                $"무적 질주 켜짐 → 몸 무지개 번쩍임: 칠한 부분 {star.TintedParts}개, {part?.name} 색 {own} → {shown}, 1초에 {early:0}번, 반짝이 {alive}개");
            yield return Capture("star_effect.png");
            Check(shotSaved, $"무적 질주 효과 캡처(달리는 중, 켠 뒤 0.4초): {shotPath}");

            yield return WaitFor(() => rider.SkillSecondsLeft(GrowthNode.Unstoppable) < 0.25f, 10, "끝나기 0.25초 전");
            float late = star.FlashRate;
            bool stillOn = rider.IsUnstoppable && star.IsFlashing;
            Check(stillOn && late <= early * 0.7f, $"끝나기 1초 전부터 번쩍임이 느려짐: 1초에 {early:0}번 → 끝나기 직전 {late:0.0}번");
            yield return WaitFor(() => !rider.IsUnstoppable, 2, "무적 질주 끝");
            yield return null;
            yield return null;
            var left = star.Parts.Where(p => p != null && p.HasPropertyBlock()).Select(p => p.name).ToList();
            Check(!star.IsFlashing && star.FlashRate == 0f && left.Count == 0,
                $"끝나면 원래 색: 덧칠 {star.Parts.Count}개 부분 모두 걷힘" + (left.Count > 0 ? ": 남은 것 " + string.Join("·", left) : ""));
            ReleaseKeys();
            yield return 0.8;
            Check(star.SparklesAlive == 0, $"끝나고 0.8초 뒤 반짝이도 다 사라짐 (남은 {star.SparklesAlive}개)");
            GrowthTree.DevApply(JetBuild);
            yield return Settle();
        }
    }
}
