using UnityEngine;

namespace DeliveryRider
{
    // Events tab: start today's police crackdown now (like the dinosaur's summon).
    public sealed partial class DevTools
    {
        private PoliceCrackdownEvent policeEvent;

        private void DrawPoliceAction()
        {
            if (policeEvent == null) policeEvent = FindFirstObjectByType<PoliceCrackdownEvent>();
            if (policeEvent == null) return;
            if (GUILayout.Button("경찰 단속 지금 시작"))
                status = policeEvent.SummonForDevelopment() ? "근처에 경찰 2명과 경찰차가 나왔습니다." : policeEvent.Status;
            GUILayout.Label("경찰 단속: " + policeEvent.Status, note);
        }
    }
}
