using UnityEngine;

namespace DeliveryRider
{
    // Events tab: the police now, as if a misdeed had been reported (★1, chasing), or the old checkpoint.
    public sealed partial class DevTools
    {
        private PoliceCrackdownEvent policeEvent;

        private void DrawPoliceAction()
        {
            if (policeEvent == null) policeEvent = FindFirstObjectByType<PoliceCrackdownEvent>();
            if (policeEvent == null) return;
            if (GUILayout.Button("신고 출동 지금 (★1, 바로 쫓아옴)"))
                status = policeEvent.ReportForDevelopment() ? "근처에 경찰차가 서고 경찰 2명이 쫓아옵니다." : policeEvent.Status;
            if (GUILayout.Button("검문소 단속 지금 시작"))
                status = policeEvent.SummonForDevelopment() ? "근처에 경찰 2명과 경찰차가 나왔습니다." : policeEvent.Status;
            GUILayout.Label("경찰 단속: " + policeEvent.Status, note);
        }
    }
}
