using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeliveryRider
{
    internal static class DeliveryTutorial
    {
        private const float ShowDelay = 1f;
        private const float RiseSeconds = 0.38f;

        internal static IEnumerator Show(DeliverySession session)
        {
            yield return new WaitForSecondsRealtime(ShowDelay);
            while (session != null && !SceneController.IsLoading && !session.IsSettled && !session.IsEnding
                && (session.IsPaused || session.IsMapOpen || session.IsOrderViewOpen))
                yield return null;
            if (session == null || SceneController.IsLoading || session.IsSettled || session.IsEnding) yield break;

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
            Sprite gloss = null, upgradeIcon = null;
            try
            {
                gloss = DestinationGuide.MakeGlossGlyph();
                upgradeIcon = MakeUpgradeIcon();
                session.SetTutorialOpen(true);
                var dim = Fill("Dim", area, Vector2.zero, Vector2.one, new Color(0.10f, 0.15f, 0.14f, 0.55f));
                dim.raycastTarget = true;
                var sheet = Rect("Paper", area, Vector2.one / 6f, Vector2.one * (5f / 6f));
                var paper = sheet.gameObject.AddComponent<TornPaper>();
                paper.color = CartoonUiStyle.Paper;
                paper.ShowRules = false;
                paper.raycastTarget = false;
                var start = BuildPage(sheet, rounded, art.Food, art.Warning, upgradeIcon, gloss, art.BodyFont);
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
                ReleaseSprite(gloss);
                ReleaseSprite(upgradeIcon);
                if (session != null) session.SetTutorialOpen(false);
            }
        }

        private static Button BuildPage(RectTransform sheet, Sprite rounded, Sprite food, Sprite warning, Sprite upgradeIcon, Sprite gloss, TMP_FontAsset bodyFont)
        {
            Text("Title", sheet, new Vector2(0.08f, 0.82f), new Vector2(0.92f, 0.94f),
                "오늘도 배달 가이드!", 46f, CartoonUiStyle.Ink, FontStyles.Normal, TextAlignmentOptions.Center);
            Fill("HeaderRule", sheet, new Vector2(0.08f, 0.795f), new Vector2(0.92f, 0.8f), CartoonUiStyle.Mint);

            Row(sheet, rounded, gloss, bodyFont, 0.635f, food, "배달은 빠르게!",
                "Tab으로 콜을 받고, 가게에서 음식을 받은 뒤 손님에게 전달하세요.");
            Row(sheet, rounded, gloss, bodyFont, 0.465f, warning, "돌발 상황은 조심!",
                "배달 도중 예측할 수 없는 일이 생겨요. 위험을 피하고 배달을 이어가세요.");
            Row(sheet, rounded, gloss, bodyFont, 0.295f, upgradeIcon, "벌어서 업그레이드!",
                "배달로 번 별점은 장비에, 수익은 빚을 갚는 데 사용하세요.");

            var note = Fill("Reminder", sheet, new Vector2(0.08f, 0.175f), new Vector2(0.92f, 0.275f),
                new Color32(222, 247, 239, 255), rounded);
            Text("ReminderText", note.rectTransform, new Vector2(0.04f, 0.05f), new Vector2(0.96f, 0.95f),
                "하루의 시간은 한정되어 있어요. 배달을 끝내고 빚에서 탈출하세요!",
                22f, CartoonUiStyle.Ink, FontStyles.Normal, TextAlignmentOptions.Center);

            var plate = Fill("StartDelivery", sheet, new Vector2(0.08f, 0.055f), new Vector2(0.92f, 0.147f),
                CartoonUiStyle.Mint, rounded);
            plate.raycastTarget = true;
            var button = plate.gameObject.AddComponent<Button>();
            button.targetGraphic = plate;
            CartoonUiStyle.Button(button);
            CartoonButtonFeedback.Configure(button, CartoonButtonFeedback.Style.Paper);
            Text("StartLabel", plate.rectTransform, new Vector2(0.06f, 0.04f), new Vector2(0.94f, 0.96f),
                "배달 시작!", 28f, CartoonUiStyle.Ink, FontStyles.Bold, TextAlignmentOptions.Center);
            return button;
        }

        private static void Row(RectTransform sheet, Sprite rounded, Sprite gloss, TMP_FontAsset bodyFont, float bottom, Sprite icon, string title, string body)
        {
            var row = Rect("GuideRow", sheet, new Vector2(0.08f, bottom), new Vector2(0.92f, bottom + 0.146f));
            var badgeSlot = Rect("BadgeSlot", row, new Vector2(0f, 0.12f), new Vector2(0.14f, 0.88f));
            var badge = Fill("Badge", badgeSlot, Vector2.zero, Vector2.one, CartoonUiStyle.Mint, rounded);
            var square = badge.gameObject.AddComponent<AspectRatioFitter>();
            square.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            square.aspectRatio = 1f;
            CartoonUiStyle.Frame(badge, false, 2f);

            var shine = Rect("BadgeGloss", badge.rectTransform, new Vector2(0.09f, 0.52f), new Vector2(0.49f, 0.92f))
                .gameObject.AddComponent<Image>();
            shine.sprite = gloss;
            shine.color = new Color(1f, 1f, 1f, 0.8f);
            shine.raycastTarget = false;

            if (icon != null)
            {
                var glyph = Rect("Icon", badge.rectTransform, Vector2.one * 0.23f, Vector2.one * 0.77f);
                var image = glyph.gameObject.AddComponent<Image>();
                image.sprite = icon;
                image.preserveAspect = true;
                image.color = CartoonUiStyle.Ink;
                image.raycastTarget = false;
            }
            Text("Heading", row, new Vector2(0.175f, 0.51f), new Vector2(1f, 0.98f),
                title, 28f, CartoonUiStyle.Ink, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
            var description = Text("Description", row, new Vector2(0.175f, 0.01f), new Vector2(1f, 0.49f),
                body, 22f, CartoonUiStyle.Ink, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
            if (bodyFont != null) description.font = bodyFont;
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

        private static TMP_Text Text(string name, RectTransform parent, Vector2 min, Vector2 max, string value,
            float size, Color color, FontStyles style, TextAlignmentOptions alignment)
        {
            var label = Rect(name, parent, min, max).gameObject.AddComponent<TextMeshProUGUI>();
            if (CartoonUiStyle.DisplayFont != null) label.font = CartoonUiStyle.DisplayFont;
            label.fontStyle = style;
            label.color = color;
            label.fontSize = label.fontSizeMax = size;
            label.fontSizeMin = 9f;
            label.enableAutoSizing = true;
            label.alignment = alignment;
            label.textWrappingMode = TextWrappingModes.Normal;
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
