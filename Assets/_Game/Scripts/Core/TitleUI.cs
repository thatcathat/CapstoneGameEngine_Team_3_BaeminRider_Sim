using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeliveryRider
{
    public class TitleUI : MonoBehaviour
    {
        // 하루 3분(180초)으로 일차가 약 13일까지 늘어 개발용 시작 일차도 13까지(2026-12-10). 숫자 1~9는 바로, +/-로 한 칸씩.
        private const int MaxStartDay = 13;

        [SerializeField] private Button startButton;
        [SerializeField] private Button continueButton;
        [SerializeField] private Button quitButton;
        [Tooltip("Shows the test start day; keys 1-6 change it (system plan v0.6: start day is selectable during testing).")]
        [SerializeField] private TMP_Text startDayLabel;
        [SerializeField] private DeliveryEconomySettings economy;
        [SerializeField] private TitleReceiptView receiptView;
        private int startDay = 1;

        private void Awake()
        {
            // 초기 설정 (타이틀 화면용)
            Time.timeScale = SceneController.IsLoading ? 0f : 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            // 버튼을 누르면 살아있는 매니저(SceneController.Instance)의 함수를 호출!
            if (startButton != null)
            {
                startButton.onClick.AddListener(() =>
                {
                    AudioManager.Instance?.PlaySFX("title_start_click");
                    SetButtonsInteractable(false); // 연타 방지
                    SceneController.Instance.StartNewGame(startDay, economy != null ? economy.StartingDebt : 0);
                });
            }

            if (continueButton != null)
            {
                continueButton.interactable = RunProgress.HasSave;
                continueButton.onClick.AddListener(() =>
                {
                    AudioManager.Instance?.PlaySFX("title_start_click");
                    SetButtonsInteractable(false);
                    if (!SceneController.Instance.ContinueGame()) SetButtonsInteractable(true);
                });
            }

            if (quitButton != null)
            {
                quitButton.onClick.AddListener(() =>
                {
                    if (receiptView != null) receiptView.ShowQuitConfirmation();
                    else SceneController.Instance.Quit();
                });
            }
            if (receiptView != null) receiptView.Initialize(startButton, continueButton, quitButton, economy != null ? economy.StartingDebt : 0);
            RefreshStartDay();
        }

        private void Start()
        {
            if (startButton != null && startButton.GetComponent<TitleStartHoverAudio>() == null)
                startButton.gameObject.AddComponent<TitleStartHoverAudio>();
        }

        private void Update()
        {
            if (SceneController.IsLoading) return;
            if (receiptView != null && (receiptView.ModalOpen || !startButton.interactable)) return;
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            for (int day = 1; day <= Mathf.Min(9, MaxStartDay); day++)
            {
                if (!keyboard[Key.Digit1 + (day - 1)].wasPressedThisFrame) continue;
                startDay = day;
                RefreshStartDay();
            }
            int step = keyboard.equalsKey.wasPressedThisFrame || keyboard.numpadPlusKey.wasPressedThisFrame ? 1
                : keyboard.minusKey.wasPressedThisFrame || keyboard.numpadMinusKey.wasPressedThisFrame ? -1 : 0;
            if (step != 0)
            {
                startDay = Mathf.Clamp(startDay + step, 1, MaxStartDay);
                RefreshStartDay();
            }
        }

        private void RefreshStartDay()
        {
            if (receiptView != null)
            {
                receiptView.ShowDay(startDay);
                return;
            }
            if (startDayLabel != null) startDayLabel.text = $"새 게임 시작 일차: {startDay}일차   (숫자 1~9, +/-로 {MaxStartDay}일차까지)";
        }

        private void SetButtonsInteractable(bool value)
        {
            if (receiptView != null) receiptView.SetLoading(!value);
            if (startButton != null) startButton.interactable = value;
            if (continueButton != null) continueButton.interactable = value && RunProgress.HasSave;
        }
    }
}
