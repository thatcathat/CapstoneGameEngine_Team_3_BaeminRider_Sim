using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeliveryRider
{
    // Receipt presentation and existing player settings. TitleUI still owns starting and continuing.
    public sealed partial class TitleReceiptView : MonoBehaviour
    {
        [SerializeField] private RectTransform receipt, keyboardHint, canvasArea;
        [SerializeField] private TMP_Text receiptNumber, district, debt, continueCaption, backgroundLabel, dayLabel;
        [SerializeField] private GameObject settingsPanel, quitPanel;
        [SerializeField] private Button settingsButton, settingsClose, settingsDone, quitCancel, quitConfirm, screenButton, motionButton;
        [SerializeField] private TMP_Text screenChoice, motionChoice;
        [SerializeField, UnityEngine.Serialization.FormerlySerializedAs("volume")] private Slider bgmVolume;
        [SerializeField] private Slider sfxVolume, sensitivity, shake;
        [SerializeField, UnityEngine.Serialization.FormerlySerializedAs("volumeValue")] private TMP_Text bgmVolumeValue;
        [SerializeField] private TMP_Text sfxVolumeValue, sensitivityValue, shakeValue;
        [SerializeField] private TitleEnvironmentCamera background;
        private Button start, continueGame, quit;
        private bool initialized, loading;
        private Vector2 lastCanvasSize;
        private GameObject previousSelection;
        public bool ModalOpen => settingsPanel != null && settingsPanel.activeSelf || quitPanel != null && quitPanel.activeSelf;
        private static void PlayUiClick() => AudioManager.Instance?.PlaySFX("ui_click");

        public void Initialize(Button startButton, Button continueButton, Button quitButton, long startingDebt)
        {
            if (initialized) return;
            initialized = true; start = startButton; continueGame = continueButton; quit = quitButton;
            foreach (var button in new[] { continueGame, settingsButton, quit })
                if (button != null && button.GetComponent<TitleStartHoverAudio>() == null)
                    button.gameObject.AddComponent<TitleStartHoverAudio>();
            foreach (var button in new[] { settingsButton, settingsClose, settingsDone, screenButton, motionButton })
                if (button != null) button.onClick.AddListener(PlayUiClick);
            var saved = RunProgress.Load();
            continueGame.interactable = saved != null;
            continueCaption.text = saved == null ? "저장된 기록이 없어요"
                : saved.IsEndless ? $"무한모드 {saved.EndlessDay}일차" : $"{saved.Day}일차";
            debt.text = $"{(saved?.DisplayedDebt ?? startingDebt):N0}";
            settingsButton.onClick.AddListener(ShowSettings);
            settingsClose.onClick.AddListener(CloseModal);
            settingsDone.onClick.AddListener(CloseModal);
            quitCancel.onClick.AddListener(CloseModal);
            quitConfirm.onClick.AddListener(() => SceneController.Instance.Quit());
            screenButton.onClick.AddListener(() => { GameSettings.Fullscreen = !GameSettings.Fullscreen; RefreshSettings(); });
            motionButton.onClick.AddListener(() => { if (background != null) background.SetMotion(!background.MotionEnabled); RefreshSettings(); });
            bgmVolume.onValueChanged.AddListener(value => { GameSettings.BgmVolumePercent = Mathf.RoundToInt(value); bgmVolumeValue.text = GameSettings.BgmVolumePercent + "%"; });
            sfxVolume.onValueChanged.AddListener(value => { GameSettings.SfxVolumePercent = Mathf.RoundToInt(value); sfxVolumeValue.text = GameSettings.SfxVolumePercent + "%"; });
            sensitivity.onValueChanged.AddListener(value => { GameSettings.LookPercent = Mathf.RoundToInt(value); sensitivityValue.text = GameSettings.LookPercent + "%"; });
            shake.onValueChanged.AddListener(value => { GameSettings.ShakePercent = Mathf.RoundToInt(value); shakeValue.text = GameSettings.ShakePercent + "%"; });
            if (background != null) { background.ShotChanged += ShowShot; ShowShot(background.CurrentLabel); }
            settingsPanel.SetActive(false); quitPanel.SetActive(false);
            district.text = SceneController.PlaceName;
            ApplyTitleReceiptStyle(saved != null, saved?.IsEndless == true);
            foreach (var button in new[] { settingsClose, settingsDone, quitCancel, quitConfirm, screenButton, motionButton })
                CartoonButtonFeedback.Configure(button, CartoonButtonFeedback.Style.Paper);
            ConfigureNavigation(); ResizeReceipt();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(start.gameObject);
        }

#if UNITY_EDITOR
        // Bake only presentation. No reading saves, wiring runtime listeners, or touching the active EventSystem.
        public void BakeEditorLayout(Button startButton, Button continueButton, Button quitButton, long startingDebt)
        {
            start = startButton;
            continueGame = continueButton;
            quit = quitButton;
            continueGame.interactable = false;
            continueCaption.text = "저장된 기록이 없어요";
            debt.text = $"{startingDebt:N0}";
            settingsPanel.SetActive(false);
            quitPanel.SetActive(false);
            ShowDay(1);
            ApplyTitleReceiptStyle(false, false);
            // Fixed reference framing for Edit Mode; Play adapts to the real canvas in ResizeReceipt.
            receipt.localScale = Vector3.one;
            receipt.anchoredPosition = new Vector2(104f, 44f);
        }
#endif

        public void ShowDay(int day)
        {
            receiptNumber.text = "NO. " + day.ToString("0000");
            dayLabel.text = "DAY " + day.ToString("00");
        }

        private void ShowShot(string label) { backgroundLabel.text = label; FitLocationCard(); }

        private void ShowSettings()
        {
            if (loading) return;
            StoreSelection(); RefreshSettings(); settingsPanel.SetActive(true); quitPanel.SetActive(false);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(settingsClose.gameObject);
        }

        public void ShowQuitConfirmation()
        {
            if (loading) return;
            StoreSelection(); settingsPanel.SetActive(false); quitPanel.SetActive(true);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(quitCancel.gameObject);
        }

        private void StoreSelection() => previousSelection = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : start.gameObject;
        private void CloseModal()
        {
            settingsPanel.SetActive(false); quitPanel.SetActive(false);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(previousSelection != null ? previousSelection : start.gameObject);
        }

        private void RefreshSettings()
        {
            bgmVolume.SetValueWithoutNotify(GameSettings.BgmVolumePercent); bgmVolumeValue.text = GameSettings.BgmVolumePercent + "%";
            sfxVolume.SetValueWithoutNotify(GameSettings.SfxVolumePercent); sfxVolumeValue.text = GameSettings.SfxVolumePercent + "%";
            sensitivity.SetValueWithoutNotify(GameSettings.LookPercent); sensitivityValue.text = GameSettings.LookPercent + "%";
            shake.SetValueWithoutNotify(GameSettings.ShakePercent); shakeValue.text = GameSettings.ShakePercent + "%";
            screenChoice.text = GameSettings.Fullscreen ? "전체 화면" : "창 모드";
            bool moving = background != null && background.MotionEnabled;
            motionChoice.text = moving ? "켜짐" : "꺼짐";
            motionButton.GetComponent<Image>().color = moving ? CartoonUiStyle.Mint : CartoonUiStyle.Paper;
        }

        private void ConfigureNavigation()
        {
            var buttons = new List<Button> { start };
            if (continueGame.interactable) buttons.Add(continueGame);
            buttons.Add(settingsButton); buttons.Add(quit);
            for (int i = 0; i < buttons.Count; i++)
            {
                var navigation = buttons[i].navigation; navigation.mode = Navigation.Mode.Explicit;
                navigation.selectOnUp = buttons[(i + buttons.Count - 1) % buttons.Count];
                navigation.selectOnDown = buttons[(i + 1) % buttons.Count];
                navigation.selectOnLeft = buttons[(i + buttons.Count - 1) % buttons.Count];
                navigation.selectOnRight = buttons[(i + 1) % buttons.Count]; buttons[i].navigation = navigation;
            }
        }

        public void SetLoading(bool value)
        {
            loading = value; settingsButton.interactable = !value;
        }

        private void Update()
        {
            if (SceneController.IsLoading) return;
            if (!initialized) return;
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && ModalOpen) CloseModal();
            if (canvasArea.rect.size != lastCanvasSize) ResizeReceipt();
            RefreshMenu();
        }

        private void OnDestroy() { if (background != null) background.ShotChanged -= ShowShot; }
    }
}
