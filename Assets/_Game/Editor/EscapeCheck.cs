using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // Esc 「긴급 탈출」 check (2026-12-11): the rider far off the map with the phone dropped off the map too. After
    // EmergencyEscape the rider must stand on ground near the map's middle and the phone must be back in hand.
    //   -executeMethod DeliveryRider.Editor.EscapeCheck.Run
    [InitializeOnLoad]
    public static class EscapeCheck
    {
        private const string Key = "DeliveryRider.EscapeCheck", StartKey = "DeliveryRider.EscapeCheck.Start", StepKey = "DeliveryRider.EscapeCheck.Step";
        private const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private static readonly BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        static EscapeCheck() { if (SessionState.GetBool(Key, false)) EditorApplication.update += Tick; }

        public static void Run()
        {
            SessionState.SetBool(Key, true);
            SessionState.SetFloat(StartKey, (float)EditorApplication.timeSinceStartup);
            SessionState.SetInt(StepKey, 0);
            RunProgress.SaveFileName = "escape_check_save.json";
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup - SessionState.GetFloat(StartKey, 0f) > 400) { Finish(3, "시간 초과"); return; }
            if (!EditorApplication.isPlaying || SceneController.IsLoading) return;
            var session = Object.FindFirstObjectByType<DeliverySession>();
            if (session == null || session.IsOpening || session.Player == null) return;
            var rider = session.Player.GetComponent<RiderMotor>();
            var body = rider.GetComponent<Rigidbody>();
            var phone = rider.GetComponent<RiderPhoneRecovery>();
            int step = SessionState.GetInt(StepKey, 0);
            if (step == 0)
            {
                // A phone that fell off the map (the drop itself is random, so set it up directly).
                var far = new Vector3(900f, 0f, 900f);
                typeof(RiderPhoneRecovery).GetField("launchPoint", Any).SetValue(phone, far);
                typeof(RiderPhoneRecovery).GetField("dropPoint", Any).SetValue(phone, far);
                typeof(RiderPhoneRecovery).GetField("launchRotation", Any).SetValue(phone, Quaternion.identity);
                typeof(RiderPhoneRecovery).GetProperty("IsAvailable", Any).SetValue(phone, false);
                typeof(RiderPhoneRecovery).GetMethod("SpawnDroppedPhone", Any).Invoke(phone, null);
                Debug.Log($"[EscapeCheck] 폰 떨굼 준비: 있음 {phone.IsAvailable}");
                body.position = new Vector3(900f, 40f, 900f);
                body.linearVelocity = Vector3.zero;
                Physics.SyncTransforms();
                bool ok = rider.EmergencyEscape();
                Debug.Log($"[EscapeCheck] 탈출 호출 {ok}, 폰 있음 {phone.IsAvailable}");
                SessionState.SetFloat("DeliveryRider.EscapeCheck.At", (float)EditorApplication.timeSinceStartup);
                SessionState.SetInt(StepKey, 1);
                return;
            }
            if (EditorApplication.timeSinceStartup - SessionState.GetFloat("DeliveryRider.EscapeCheck.At", 0f) < 1.5) return;
            var at = body.position;
            bool grounded = Physics.Raycast(at + Vector3.up * 1f, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore);
            var dropped = (Transform)typeof(RiderPhoneRecovery).GetField("dropped", Any).GetValue(phone);
            float phoneGap = dropped != null ? Vector3.Distance(dropped.position, at) : -1f;
            bool inside = new Vector2(at.x, at.z).magnitude < 400f;
            int fails = (inside ? 0 : 1) + (grounded ? 0 : 1) + (phone.IsAvailable && dropped == null ? 0 : 1);
            Debug.Log($"[EscapeCheck] 라이더 ({at.x:0.0},{at.y:0.0},{at.z:0.0}) 맵 안 {inside} 땅 위 {grounded}({(grounded ? hit.collider.name : "-")}) 폰 거리 {phoneGap:0.0}m 폰 주움 {phone.IsAvailable}");
            Finish(fails == 0 ? 0 : 1, fails == 0 ? "통과" : $"실패 {fails}");
        }

        private static void Finish(int code, string result)
        {
            Debug.Log("[EscapeCheck] " + result);
            SessionState.SetBool(Key, false);
            EditorApplication.update -= Tick;
            EditorApplication.Exit(code);
        }
    }
}
