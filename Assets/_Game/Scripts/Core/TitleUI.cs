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
        private static readonly string[] GameScenes =
        {
            "FourDistrictPrototype",
            "FourDistrictPrototype_Myeongji",
            "FourDistrictPrototype_MyeongjiExpanded"
        };

        [SerializeField] private Button startButton;
        [SerializeField] private Button continueButton;
        [SerializeField] private Button quitButton;
        [Tooltip("Shows the test start day; keys 1-6 change it (system plan v0.6: start day is selectable during testing).")]
        [SerializeField] private TMP_Text startDayLabel;
        [SerializeField] private DeliveryEconomySettings economy;
        [SerializeField] private TitleReceiptView receiptView;
        private int startDay = 1;
        private Button mapButton;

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
            if (receiptView != null) receiptView.Initialize(this, startButton, continueButton, quitButton, economy != null ? economy.StartingDebt : 0);
            RefreshStartDay();
        }

        private void Start()
        {
            if (receiptView != null) { ConfigureStartAudio(); return; }
            mapButton = Instantiate(startButton, startButton.transform.parent, false);
            mapButton.name = "MapSelectButton";
            mapButton.onClick = new Button.ButtonClickedEvent();

            var rect = (RectTransform)mapButton.transform;
            CartoonUiStyle.Box(rect, new Vector2(0f, 1f), new Vector2(36f, -500f), new Vector2(528f, 76f));
            mapButton.GetComponent<Image>().color = CartoonUiStyle.SoftPaper;
            CartoonUiStyle.Button(mapButton);

            var label = mapButton.GetComponentInChildren<TMP_Text>();
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = 10f;
            label.fontSizeMax = 23f;
            if (startDayLabel != null) label.font = startDayLabel.font;

            var controller = SceneController.Instance;
            int index = System.Array.IndexOf(GameScenes, controller.GameSceneName);
            string[] names = { "연습 골목", "명지대 앞", "명지대 확장 구역" };
            void RefreshMapLabel() => label.text = "출발 동네 · " + (index >= 0 && index < names.Length ? names[index] : "우리 동네");

            mapButton.onClick.AddListener(() =>
            {
                index = (index + 1) % GameScenes.Length;
                controller.GameSceneName = GameScenes[index];
                RefreshMapLabel();
            });
            RefreshMapLabel();
            ConfigureStartAudio();
        }

        private void ConfigureStartAudio()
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

        public string NeighborhoodName
        {
            get
            {
                int index = System.Array.IndexOf(GameScenes, SceneController.Instance != null ? SceneController.Instance.GameSceneName : "");
                return index == 0 ? "연습 골목" : index == 1 ? "명지대 앞" : index == 2 ? "명지대 확장 구역" : "우리 동네";
            }
        }

        public void CycleNeighborhood()
        {
            var controller = SceneController.Instance;
            if (controller == null) return;
            int index = System.Array.IndexOf(GameScenes, controller.GameSceneName);
            controller.GameSceneName = GameScenes[(index + 1) % GameScenes.Length];
        }

        private void SetButtonsInteractable(bool value)
        {
            if (receiptView != null) receiptView.SetLoading(!value);
            if (mapButton != null) mapButton.interactable = value;
            if (startButton != null) startButton.interactable = value;
            if (continueButton != null) continueButton.interactable = value && RunProgress.HasSave;
        }
    }
}
