using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The 「오늘도 배달 가이드!」 paper before the first day: a tall receipt like the title's (approved HTML
    // Tools/IncidentViewer/guide.html). Places are the mock's, in reference pixels from the sheet's top left.
    internal static class DeliveryTutorial
    {
        private const float SheetWidth = 630f, SheetHeight = 684f, SheetSide = 58f, SheetInner = SheetWidth - 2f * SheetSide;
        private const float FirstRow = 149f, RowStep = 126f;
        private const float ShowDelay = 1f;
        private const float RiseSeconds = 0.38f;

        internal static IEnumerator Show(DeliverySession session, bool endless = false)
        {
            if (!endless)
            {
                yield return new WaitForSecondsRealtime(ShowDelay);
                while (session != null && !SceneController.IsLoading && !session.IsSettled && !session.IsEnding
                    && (session.IsPaused || session.IsMapOpen || session.IsOrderViewOpen))
                    yield return null;
            }
            if (session == null || SceneController.IsLoading || session.IsSettled || session.IsEnding)
            {
                if (endless && session != null) session.SetTutorialOpen(false);
                yield break;
            }

            var area = Rect("DeliveryTutorial", null, Vector2.zero, Vector2.one);
            SceneManager.MoveGameObjectToScene(area.gameObject, session.gameObject.scene);
            int uiLayer = LayerMask.NameToLayer("UI");
            if (uiLayer >= 0) area.gameObject.layer = uiLayer;
            var canvas = area.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;
            var scaler = area.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            area.gameObject.AddComponent<GraphicRaycaster>();

            var phone = session.GetComponentInChildren<RiderPhone>() ?? Object.FindFirstObjectByType<RiderPhone>();
            if (phone != null && phone.gameObject.scene != session.gameObject.scene) phone = null;
            Sprite rounded = phone != null ? phone.RoundedUiSprite : null;
            var art = phone != null ? phone.TutorialArt : default;
            var events = EventSystem.current;
            var previousSelection = events != null ? events.currentSelectedGameObject : null;
            Sprite upgradeIcon = null;
            try
            {
                upgradeIcon = MakeUpgradeIcon();
                session.SetTutorialOpen(true);
                var dim = Fill("Dim", area, Vector2.zero, Vector2.one, new Color(0.10f, 0.15f, 0.14f, 0.55f));
                dim.raycastTarget = true;
                var sheet = Rect("Paper", area, Vector2.one * 0.5f, Vector2.one * 0.5f);
                sheet.sizeDelta = new Vector2(SheetWidth, SheetHeight);
                var paper = sheet.gameObject.AddComponent<TornPaper>();
                paper.color = CartoonUiStyle.Paper;
                paper.Rules = new[] { FirstRow - 1f, FirstRow + RowStep - 1f, FirstRow + 2f * RowStep - 1f, FirstRow + 3f * RowStep - 1f };
                paper.RuleSide = SheetSide;
                paper.raycastTarget = false;
                var start = BuildPage(sheet, rounded, art.Food, art.Warning, upgradeIcon, art.BodyFont, endless ? session : null);
                start.interactable = false;
                bool accepted = false;
                start.onClick.AddListener(() => { if (start.interactable) accepted = true; });

                Canvas.ForceUpdateCanvases();
                float from = -(area.rect.height + sheet.rect.height) * 0.5f;
                sheet.anchoredPosition = Vector2.up * from;
                for (float elapsed = 0f; elapsed < RiseSeconds; elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f))
                {
                    float travel = 1f - Mathf.Pow(1f - elapsed / RiseSeconds, 3f);
                    sheet.anchoredPosition = Vector2.up * Mathf.Lerp(from, 0f, travel);
                    yield return null;
                }
                sheet.anchoredPosition = Vector2.zero;
                start.interactable = true;
                if (events != null) events.SetSelectedGameObject(start.gameObject);
                while (!accepted) yield return null;
                if (endless) session.Progress.ConfirmEndlessGuide();

                if (events != null && events.currentSelectedGameObject == start.gameObject)
                    events.SetSelectedGameObject(null);
                // Leave the button visually enabled in the printed copy, while blocking real clicks during flight.
                sheet.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                yield return LoadingScreenView.FlyReceipt(sheet, area, alpha =>
                {
                    var color = dim.color;
                    color.a = 0.55f * alpha;
                    dim.color = color;
                });
                if (endless && phone != null) phone.HighlightEndlessDebtOnce();
            }
            finally
            {
                if (events != null && area != null && events.currentSelectedGameObject != null
                    && events.currentSelectedGameObject.transform.IsChildOf(area))
                    events.SetSelectedGameObject(null);
                if (previousSelection != null && previousSelection.activeInHierarchy && events != null
                    && events.currentSelectedGameObject == null)
                    events.SetSelectedGameObject(previousSelection);
                if (area != null) Object.Destroy(area.gameObject);
                ReleaseSprite(upgradeIcon);
                if (session != null) session.SetTutorialOpen(false);
            }
        }

        private static Button BuildPage(RectTransform sheet, Sprite rounded, Sprite food, Sprite warning,
            Sprite upgradeIcon, TMP_FontAsset bodyFont, DeliverySession endless)
        {
            Text("Title", sheet, SheetSide, 50f, SheetInner, 72f,
                endless != null ? "무한모드 · 오늘의 청구서" : "오늘도 배달 가이드!", 53f, CartoonUiStyle.Ink, TextAlignmentOptions.Center);
            if (endless != null)
            {
                float rate = endless.Economy.EndlessDailyIncreasePercent;
                Row(sheet, bodyFont, 0, upgradeIcon, $"오늘 갚을 빚 {endless.Progress.EndlessDue:N0}원",
                    $"내일 {endless.NextEndlessDue:N0}원 · 매일 {rate:0.##}% 증가");
                Row(sheet, bodyFont, 1, food, "하루 끝에 자동 상환", "수입과 이월금에서 갚고, 남은 돈은 내일로.");
                Row(sheet, bodyFont, 2, warning, "1원이라도 부족하면 종료", "딱 맞게 갚아도 다음 날로 갈 수 있어요.");
            }
            else
            {
                Row(sheet, bodyFont, 0, food, "배달은 빠르게!", "콜을 받고 가게 음식을 손님에게 전달하세요.");
                Row(sheet, bodyFont, 1, warning, "돌발 상황은 조심!", "배달 도중 예측할 수 없는 일이 생겨요.");
                Row(sheet, bodyFont, 2, upgradeIcon, "벌어서 업그레이드!", "별점은 장비에, 수익은 빚 갚는 데 쓰세요.");
            }

            var plate = Fill("StartDelivery", sheet, Vector2.up, Vector2.up, CartoonUiStyle.Mint, rounded);
            Place(plate.rectTransform, SheetSide, 558f, SheetInner, 74f);
            plate.pixelsPerUnitMultiplier = 4f;
            plate.raycastTarget = true;
            var button = plate.gameObject.AddComponent<Button>();
            button.targetGraphic = plate;
            CartoonUiStyle.Button(button);
            // Flat like the title's menu: the ink line alone, without the hard shadow.
            foreach (var effect in plate.GetComponents<Shadow>())
                if (effect.GetType() == typeof(Shadow)) effect.enabled = false;
            CartoonButtonFeedback.Configure(button, CartoonButtonFeedback.Style.Paper);
            Text("StartLabel", plate.rectTransform, 26f, 0f, SheetInner - 100f, 74f, "배달 시작!", 29f, CartoonUiStyle.Ink, TextAlignmentOptions.MidlineLeft);
            // The upgrade arrow, turned to point onwards.
            var arrow = Glyph("StartArrow", plate.rectTransform, upgradeIcon, SheetInner - 26f - 30f, 22f, 30f);
            arrow.pivot = Vector2.one * 0.5f;
            arrow.anchoredPosition += new Vector2(15f, -15f);
            arrow.localRotation = Quaternion.Euler(0f, 0f, -90f);
            return button;
        }

        private static void Row(RectTransform sheet, TMP_FontAsset bodyFont, int index, Sprite icon, string title, string body)
        {
            const float words = SheetSide + 68f;
            float top = FirstRow + index * RowStep;
            Glyph("Icon", sheet, icon, SheetSide, top + 40f, 44f);
            Text("Heading", sheet, words, top + 23f, SheetInner - 68f, 40f, title, 29f, CartoonUiStyle.Ink, TextAlignmentOptions.MidlineLeft);
            var description = Text("Description", sheet, words, top + 67f, SheetInner - 68f, 32f, body, 21f, BodyInk, TextAlignmentOptions.MidlineLeft);
            if (bodyFont != null) description.font = bodyFont;
        }

        private static readonly Color BodyInk = new Color32(66, 81, 75, 255);

        private static RectTransform Glyph(string name, RectTransform parent, Sprite sprite, float left, float top, float size)
        {
            var image = Fill(name, parent, Vector2.up, Vector2.up, CartoonUiStyle.Ink);
            image.sprite = sprite;
            image.preserveAspect = true;
            image.enabled = sprite != null;
            Place(image.rectTransform, left, top, size, size);
            return image.rectTransform;
        }

        private static void Place(RectTransform rect, float left, float top, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(left, -top);
            rect.sizeDelta = new Vector2(width, height);
        }

        private static Sprite MakeUpgradeIcon()
        {
            const int size = 48;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "TutorialUpgrade", hideFlags = HideFlags.DontSave
            };
            var pixels = new Color32[size * size];
            var tip = new Vector2(24f, 39f);
            var bottom = new Vector2(24f, 7f);
            var left = new Vector2(10f, 25f);
            var right = new Vector2(38f, 25f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var point = new Vector2(x + 0.5f, y + 0.5f);
                float distance = Mathf.Min(DistanceToStroke(point, bottom, tip),
                    Mathf.Min(DistanceToStroke(point, left, tip), DistanceToStroke(point, right, tip)));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(3.4f - distance)));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), Vector2.one * 0.5f, size);
        }

        private static float DistanceToStroke(Vector2 point, Vector2 start, Vector2 end)
        {
            Vector2 stroke = end - start;
            float along = Mathf.Clamp01(Vector2.Dot(point - start, stroke) / stroke.sqrMagnitude);
            return Vector2.Distance(point, start + stroke * along);
        }

        private static void ReleaseSprite(Sprite sprite)
        {
            if (sprite == null) return;
            Object.Destroy(sprite.texture);
            Object.Destroy(sprite);
        }

        private static TMP_Text Text(string name, RectTransform parent, float left, float top, float width, float height, string value,
            float size, Color color, TextAlignmentOptions alignment)
        {
            var label = Rect(name, parent, Vector2.up, Vector2.up).gameObject.AddComponent<TextMeshProUGUI>();
            Place(label.rectTransform, left, top, width, height);
            if (CartoonUiStyle.DisplayFont != null) label.font = CartoonUiStyle.DisplayFont;
            label.color = color;
            label.fontSize = label.fontSizeMax = size;
            label.fontSizeMin = 9f;
            label.enableAutoSizing = true;
            label.alignment = alignment;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.raycastTarget = false;
            label.text = value;
            return label;
        }

        private static Image Fill(string name, RectTransform parent, Vector2 min, Vector2 max, Color color, Sprite rounded = null)
        {
            var image = Rect(name, parent, min, max).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            if (rounded != null)
            {
                image.sprite = rounded;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 3f;
            }
            return image;
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            if (parent != null) rect.gameObject.layer = parent.gameObject.layer;
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }
    }
}
