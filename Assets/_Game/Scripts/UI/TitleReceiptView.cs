using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeliveryRider
{
    // Receipt presentation and existing player settings. TitleUI still owns starting, continuing and scene selection.
    public sealed class TitleReceiptView : MonoBehaviour
    {
        [SerializeField] private RectTransform receipt, keyboardHint, canvasArea;
        [SerializeField] private TMP_Text receiptNumber, district, debt, continueCaption, backgroundLabel, dayLabel;
        [SerializeField] private GameObject settingsPanel, quitPanel;
        [SerializeField] private Button settingsButton, settingsClose, settingsDone, quitCancel, quitConfirm, districtButton, screenButton, motionButton;
        [SerializeField] private TMP_Text districtChoice, screenChoice, motionChoice;
        [SerializeField, UnityEngine.Serialization.FormerlySerializedAs("volume")] private Slider bgmVolume;
        [SerializeField] private Slider sfxVolume, sensitivity, shake;
        [SerializeField, UnityEngine.Serialization.FormerlySerializedAs("volumeValue")] private TMP_Text bgmVolumeValue;
        [SerializeField] private TMP_Text sfxVolumeValue, sensitivityValue, shakeValue;
        [SerializeField] private TitleEnvironmentCamera background;
        private TitleUI owner;
        private Button start, continueGame, quit;
        private bool initialized, loading;
        private Vector2 lastCanvasSize;
        private GameObject previousSelection;
        public bool ModalOpen => settingsPanel != null && settingsPanel.activeSelf || quitPanel != null && quitPanel.activeSelf;
        private static void PlayUiClick() => AudioManager.Instance?.PlaySFX("ui_click");

        public void Initialize(TitleUI title, Button startButton, Button continueButton, Button quitButton, long startingDebt)
        {
            if (initialized) return;
            initialized = true; owner = title; start = startButton; continueGame = continueButton; quit = quitButton;
            foreach (var button in new[] { continueGame, settingsButton, quit })
                if (button != null && button.GetComponent<TitleStartHoverAudio>() == null)
                    button.gameObject.AddComponent<TitleStartHoverAudio>();
            foreach (var button in new[] { settingsButton, settingsClose, settingsDone, districtButton, screenButton, motionButton })
                if (button != null) button.onClick.AddListener(PlayUiClick);
            var saved = RunProgress.Load();
            continueGame.interactable = saved != null;
            continueCaption.text = saved != null ? $"마지막 기록 · {saved.Day}일차" : "저장된 배달 기록이 없어요";
            debt.text = $"{(saved != null ? saved.Debt : startingDebt):N0}<size=45%> 원</size>";
            settingsButton.onClick.AddListener(ShowSettings);
            settingsClose.onClick.AddListener(CloseModal);
            settingsDone.onClick.AddListener(CloseModal);
            quitCancel.onClick.AddListener(CloseModal);
            quitConfirm.onClick.AddListener(() => SceneController.Instance.Quit());
            districtButton.onClick.AddListener(() => { owner.CycleNeighborhood(); RefreshDistrict(); });
            screenButton.onClick.AddListener(() => { GameSettings.Fullscreen = !GameSettings.Fullscreen; RefreshSettings(); });
            motionButton.onClick.AddListener(() => { if (background != null) background.SetMotion(!background.MotionEnabled); RefreshSettings(); });
            bgmVolume.onValueChanged.AddListener(value => { GameSettings.BgmVolumePercent = Mathf.RoundToInt(value); bgmVolumeValue.text = GameSettings.BgmVolumePercent + "%"; });
            sfxVolume.onValueChanged.AddListener(value => { GameSettings.SfxVolumePercent = Mathf.RoundToInt(value); sfxVolumeValue.text = GameSettings.SfxVolumePercent + "%"; });
            sensitivity.onValueChanged.AddListener(value => { GameSettings.LookPercent = Mathf.RoundToInt(value); sensitivityValue.text = GameSettings.LookPercent + "%"; });
            shake.onValueChanged.AddListener(value => { GameSettings.ShakePercent = Mathf.RoundToInt(value); shakeValue.text = GameSettings.ShakePercent + "%"; });
            if (background != null) { background.ShotChanged += ShowShot; ShowShot(background.CurrentLabel); }
            settingsPanel.SetActive(false); quitPanel.SetActive(false);
            ApplyTitleReceiptStyle();
            foreach (var button in new[] { start, continueGame, settingsButton, quit, settingsClose, settingsDone,
                quitCancel, quitConfirm, districtButton, screenButton, motionButton })
                CartoonButtonFeedback.Configure(button, CartoonButtonFeedback.Style.Paper);
            RefreshDistrict(); ConfigureNavigation(); ResizeReceipt();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(start.gameObject);
        }

        private void ApplyTitleReceiptStyle()
        {
            if (gameObject.scene.name != "TitleScene") return;

            var stripe = new GameObject("Mint Header", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            var stripeRect = stripe.rectTransform;
            stripe.gameObject.layer = receipt.gameObject.layer;
            stripeRect.SetParent(receipt, false);
            stripeRect.anchorMin = Vector2.up;
            stripeRect.anchorMax = Vector2.one;
            stripeRect.offsetMin = new Vector2(0f, -68f);
            stripeRect.offsetMax = new Vector2(0f, -34f);
            stripe.color = CartoonUiStyle.Mint;
            stripe.raycastTarget = false;
            var paper = receipt.Find("Paper");
            if (paper != null) stripeRect.SetSiblingIndex(paper.GetSiblingIndex() + 1);

            if (receipt.Find("Store") is RectTransform store)
                PlaceReceiptItem(store, new Vector2(44f, -39f), new Vector2(24f, 24f));
            if (receipt.Find("Shop") is RectTransform shop)
            {
                PlaceReceiptItem(shop, new Vector2(76f, -35f), new Vector2(278f, 32f));
                shop.GetComponent<TMP_Text>().alignment = TextAlignmentOptions.MidlineLeft;
            }
            if (receipt.Find("Open") is RectTransform open)
            {
                PlaceReceiptItem(open, new Vector2(498f, -35f), new Vector2(78f, 32f));
                var label = open.GetComponent<TMP_Text>();
                label.text = "영업 중";
                label.color = CartoonUiStyle.Ink;
                label.alignment = TextAlignmentOptions.MidlineLeft;
                var dot = new GameObject("Open Indicator", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                dot.gameObject.layer = receipt.gameObject.layer;
                dot.transform.SetParent(receipt, false);
                dot.sprite = (settingsButton.targetGraphic as Image)?.sprite;
                dot.type = Image.Type.Sliced;
                dot.pixelsPerUnitMultiplier = 8f;
                dot.color = CartoonUiStyle.Ink;
                dot.raycastTarget = false;
                PlaceReceiptItem(dot.rectTransform, new Vector2(480f, -45f), new Vector2(12f, 12f));
            }

            const float footerButtonHeight = 44f;
            var continueRect = (RectTransform)continueGame.transform;
            float continueBottom = continueRect.anchoredPosition.y - continueRect.rect.height;
            float footerTop = (continueBottom - receipt.rect.height + footerButtonHeight) * 0.5f;
            var buttonSprite = (settingsButton.targetGraphic as Image)?.sprite;
            StyleReceiptButton(settingsButton, "Gear", new Vector2(97f, footerTop), footerButtonHeight,
                CartoonUiStyle.SoftPaper, CartoonUiStyle.Ink, buttonSprite);
            StyleReceiptButton(quit, "Exit", new Vector2(321f, footerTop), footerButtonHeight,
                CartoonUiStyle.Coral, new Color32(170, 40, 40, 255), buttonSprite);
            var barcode = receipt.Find("Barcode");
            if (barcode != null) barcode.gameObject.SetActive(false);
            foreach (RectTransform item in receipt)
                if (item.name == "Dash" && item.anchoredPosition.y < continueBottom)
                    item.gameObject.SetActive(false);
            var thanks = receipt.Find("Thanks");
            if (thanks != null) thanks.gameObject.SetActive(false);
            if (dayLabel != null) dayLabel.gameObject.SetActive(false);
            if (keyboardHint != null) keyboardHint.gameObject.SetActive(false);
            AlignLocationCard();
        }

        private void AlignLocationCard()
        {
            if (backgroundLabel == null || backgroundLabel.transform.parent is not RectTransform locationCard
                || locationCard.Find("PinPlate") is not RectTransform pin
                || locationCard.Find("Location")?.GetComponent<TMP_Text>() is not TMP_Text location) return;

            const float textLeft = 68f, textWidth = 172f;
            pin.anchoredPosition = new Vector2(pin.anchoredPosition.x, -16f);
            PlaceReceiptItem(backgroundLabel.rectTransform, new Vector2(textLeft, -13f), new Vector2(textWidth, 23f));
            PlaceReceiptItem(location.rectTransform, new Vector2(textLeft, -36f), new Vector2(textWidth, 31f));
            backgroundLabel.alignment = location.alignment = TextAlignmentOptions.Center;
        }

        private static void StyleReceiptButton(Button button, string iconName, Vector2 position, float height,
            Color fill, Color ink, Sprite sprite)
        {
            PlaceReceiptItem((RectTransform)button.transform, position, new Vector2(202f, height));
            if (button.targetGraphic is Image plate)
            {
                plate.sprite = sprite;
                plate.type = Image.Type.Sliced;
                plate.pixelsPerUnitMultiplier = 4f;
                plate.color = fill;
                CartoonUiStyle.Button(button);
            }
            var label = button.transform.Find("Label")?.GetComponent<TMP_Text>();
            var icon = button.transform.Find(iconName)?.GetComponent<Image>();
            if (label == null || icon == null) return;

            CartoonUiStyle.Display(label);
            label.color = ink;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            icon.color = ink;
            const float iconSize = 18f, gap = 9f;
            float labelWidth = Mathf.Ceil(label.GetPreferredValues().x) + 4f;
            float left = -(iconSize + gap + labelWidth) * 0.5f;
            var center = Vector2.one * 0.5f;
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = center;
            icon.rectTransform.pivot = new Vector2(0f, 0.5f);
            icon.rectTransform.sizeDelta = Vector2.one * iconSize;
            icon.rectTransform.anchoredPosition = new Vector2(left, 0f);
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = center;
            label.rectTransform.pivot = new Vector2(0f, 0.5f);
            label.rectTransform.sizeDelta = new Vector2(labelWidth, 32f);
            label.rectTransform.anchoredPosition = new Vector2(left + iconSize + gap, 0f);
        }

        private static void PlaceReceiptItem(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        public void ShowDay(int day)
        {
            receiptNumber.text = "NO. " + day.ToString("0000");
            dayLabel.text = "DAY " + day.ToString("00");
        }

        private void ShowShot(string label) => backgroundLabel.text = label;

        private void RefreshDistrict()
        {
            string name = owner.NeighborhoodName;
            district.text = name; districtChoice.text = name;
        }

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
        }

        private void ResizeReceipt()
        {
            if (receipt == null || canvasArea == null) return;
            lastCanvasSize = canvasArea.rect.size;
            float scale = Mathf.Min(1f, (lastCanvasSize.x - 48f) / 640f, (lastCanvasSize.y - 118f) / 964f);
            scale = Mathf.Max(0.35f, scale);
            receipt.localScale = Vector3.one * scale;
            float left = Mathf.Clamp(lastCanvasSize.x * 0.032f, 26f, 64f);
            receipt.anchoredPosition = new Vector2(left + receipt.sizeDelta.x * scale * 0.5f, 14f);
        }

        private void OnDestroy() { if (background != null) background.ShotChanged -= ShowShot; }
    }
}
