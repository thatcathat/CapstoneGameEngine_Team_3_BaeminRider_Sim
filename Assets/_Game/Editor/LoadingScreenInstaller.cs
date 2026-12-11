using System;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider.Editor
{
    public static class LoadingScreenInstaller
    {
        private const string Path = "Assets/_Game/Resources/GlobalLoadingScreen.prefab";
        private const string SoundPath = "Assets/_Game/Sound/SoundEffect/loading_";
        private static readonly Color Ivory = new Color32(238, 232, 212, 255);
        private static readonly Color StampInk = new Color32(158, 62, 19, 255);
        private static TMP_FontAsset body, display;
        private static Sprite rounded, barcode;

        [MenuItem("Delivery Rider/Apply Loading Screen")]
        public static void Apply() => Debug.Log(Install());

        public static string Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            body = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Game/Art/Fonts/PrototypeKoreanRegular.asset");
            display = Resources.Load<TMP_FontAsset>("DeliveryCartoonDisplay");
            rounded = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/Art/UI/RoundedCard.png");
            barcode = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/Art/UI/TitleReceipt/Barcode.png");
            var feed = AssetDatabase.LoadAssetAtPath<AudioClip>(SoundPath + "feed.wav");
            var mark = AssetDatabase.LoadAssetAtPath<AudioClip>(SoundPath + "stamp.wav");
            var tear = AssetDatabase.LoadAssetAtPath<AudioClip>(SoundPath + "tear.wav");
            if (body == null || display == null || rounded == null || barcode == null || feed == null || mark == null || tear == null)
                throw new InvalidOperationException("Loading receipt fonts, art or sounds are missing.");

            bool existing = AssetDatabase.LoadAssetAtPath<GameObject>(Path) != null;
            var root = existing ? PrefabUtility.LoadPrefabContents(Path) : new GameObject("GlobalLoadingScreen", typeof(RectTransform));
            try
            {
                var canvas = Get<Canvas>(root);
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 32760;
                var scaler = Get<CanvasScaler>(root);
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
                Get<GraphicRaycaster>(root);
                var group = Get<CanvasGroup>(root);
                group.alpha = 0f;
                group.blocksRaycasts = false;
                var effects = Get<AudioSource>(root);
                effects.playOnAwake = false;
                effects.spatialBlend = 0f;
                effects.ignoreListenerPause = true;

                // Remove only objects retired by the old gauge-and-bag design.
                foreach (string oldPath in new[] { "Accent", "Brand", "Tip", "Paper/Bag", "Paper/LoadingGauge", "Paper/Stage" })
                {
                    var old = root.transform.Find(oldPath);
                    if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
                }
                var cover = Panel("Cover", root.transform, Ivory);
                Fill(cover.rectTransform, 0f, 0f, 1f, 1f);
                cover.raycastTarget = true;
                cover.transform.SetAsFirstSibling();
                var shield = Panel("InputShield", root.transform, Color.clear);
                Fill(shield.rectTransform, 0f, 0f, 1f, 1f);
                shield.raycastTarget = true;
                shield.transform.SetAsFirstSibling();

                var viewport = Rect("PrintViewport", root.transform);
                Fill(viewport, 0f, 0f, 1f, 1f);
                Get<RectMask2D>(viewport.gameObject);
                var card = root.transform.Find("Paper") as RectTransform ?? Rect("Paper", viewport);
                card.SetParent(viewport, false);
                Fill(card, 0.33f, 0.12f, 0.67f, 0.88f);
                var paper = Get<TornPaper>(card.gameObject);
                paper.color = CartoonUiStyle.Paper;
                paper.raycastTarget = false;
                paper.ShowRules = false; // Anchored dividers stay aligned on narrower screens.
                Divider("HeaderRule", card, 0.685f);
                Divider("ShiftRule", card, 0.48f);
                Divider("FooterRule", card, 0.15f);

                Row("Brand", card, "오늘도 배달!  /  배차 센터", 25f, 0.85f, 0.935f);
                var title = Row("Heading", card, "배달 준비표", 62f, 0.745f, 0.85f, true);
                var place = Row("Context", card, SceneController.PlaceName, 30f, 0.695f, 0.75f);
                var gear = Row("Shift", card, "1일차  ·  도보", 37f, 0.569f, 0.65f, true);
                var cash = Row("Balance", card, "보유 현금  0원   /   누적 별  0개", 24f, 0.495f, 0.559f);
                Row("ChecklistTitle", card, "오늘의 업무 준비", 27f, 0.385f, 0.445f, true);
                var checks = Row("Checklist", card, "동네 지도  /  교통\n행인  /  오늘의 거리", 27f, 0.266f, 0.384f);
                var code = Panel("Barcode", card, CartoonUiStyle.Ink);
                code.sprite = barcode;
                code.preserveAspect = true;
                Fill(code.rectTransform, 0.245f, 0.05f, 0.755f, 0.107f);

                var stamp = Rect("Approval", card);
                Fill(stamp, 0.235f, 0.176f, 0.765f, 0.267f);
                stamp.localRotation = Quaternion.Euler(0f, 0f, 10f);
                var frame = Panel("Outline", stamp, StampInk);
                Fill(frame.rectTransform, 0f, 0f, 1f, 1f);
                frame.sprite = rounded;
                frame.type = Image.Type.Sliced;
                var inset = Panel("Inset", stamp, CartoonUiStyle.Paper);
                Fill(inset.rectTransform, 0f, 0f, 1f, 1f);
                inset.rectTransform.offsetMin = Vector2.one * 3f;
                inset.rectTransform.offsetMax = Vector2.one * -3f;
                inset.sprite = rounded;
                inset.type = Image.Type.Sliced;
                var seal = Label("Label", stamp, "출발 승인", 38f, StampInk, true);
                Fill(seal.rectTransform, 0.03f, 0.06f, 0.97f, 0.94f);
                stamp.gameObject.SetActive(false);

                var wait = Label("WaitHint", root.transform, "업무 준비 중…", 22f, CartoonUiStyle.Muted, false);
                Fill(wait.rectTransform, 0.66f, 0.025f, 0.969f, 0.078f);
                wait.alignment = TextAlignmentOptions.MidlineRight;
                wait.gameObject.SetActive(false);

                var actions = root.transform.Find("ErrorActions") as RectTransform ?? card.Find("ErrorActions") as RectTransform ?? Rect("ErrorActions", root.transform);
                actions.SetParent(root.transform, false);
                Fill(actions, 0.285f, 0.30f, 0.715f, 0.70f);
                var errorPaper = Get<TornPaper>(actions.gameObject);
                errorPaper.color = CartoonUiStyle.Paper;
                errorPaper.raycastTarget = false;
                Row("ErrorTitle", actions, "준비를 마치지 못했어요", 43f, 0.60f, 0.85f, true);
                Row("ErrorDescription", actions, "다시 시도하거나 타이틀로 돌아가 주세요.", 25f, 0.42f, 0.60f);
                var retry = Button("Retry", actions, "다시 준비하기", CartoonUiStyle.Mint);
                Fill((RectTransform)retry.transform, 0.10f, 0.16f, 0.48f, 0.33f);
                var back = Button("BackToTitle", actions, "타이틀로", CartoonUiStyle.Yellow);
                Fill((RectTransform)back.transform, 0.52f, 0.16f, 0.90f, 0.33f);
                actions.gameObject.SetActive(false);

                Get<LoadingScreenView>(root).Configure(group, cover.rectTransform, card, stamp, title, place, gear, cash, checks,
                    wait, seal, actions.gameObject, retry, back, effects, feed, mark, tear);
                PrefabUtility.SaveAsPrefabAsset(root, Path, out bool saved);
                if (!saved) throw new InvalidOperationException("Could not save " + Path);
                return "Saved the global loading receipt, print viewport and recovery controls.";
            }
            finally
            {
                if (existing) PrefabUtility.UnloadPrefabContents(root);
                else UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static T Get<T>(GameObject go) where T : Component
        {
            var component = go.GetComponent<T>();
            return component != null ? component : go.AddComponent<T>();
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var old = parent.Find(name);
            if (old != null) return (RectTransform)old;
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static UnityEngine.UI.Image Panel(string name, Transform parent, Color colour)
        {
            var image = Get<UnityEngine.UI.Image>(Rect(name, parent).gameObject);
            image.color = colour;
            image.raycastTarget = false;
            return image;
        }

        private static void Divider(string name, Transform parent, float y)
        {
            Color ink = CartoonUiStyle.Ink;
            ink.a = 0.26f;
            var line = Panel(name, parent, ink).rectTransform;
            Fill(line, 0.10f, y, 0.90f, y);
            line.sizeDelta = new Vector2(0f, 2f);
        }

        private static TMP_Text Row(string name, Transform parent, string text, float size, float bottom, float top, bool headline = false)
        {
            var label = Label(name, parent, text, size, CartoonUiStyle.Ink, headline);
            Fill(label.rectTransform, 0.09f, bottom, 0.91f, top);
            return label;
        }

        private static TMP_Text Label(string name, Transform parent, string text, float size, Color colour, bool headline)
        {
            var label = Get<TextMeshProUGUI>(Rect(name, parent).gameObject);
            label.text = text;
            label.font = headline ? display : body;
            label.color = colour;
            label.alignment = TextAlignmentOptions.Center;
            label.fontSize = label.fontSizeMax = size;
            label.fontSizeMin = 16f;
            label.enableAutoSizing = true;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.raycastTarget = false;
            return label;
        }

        private static UnityEngine.UI.Button Button(string name, Transform parent, string text, Color colour)
        {
            var image = Panel(name, parent, colour);
            image.sprite = rounded;
            image.type = Image.Type.Sliced;
            image.raycastTarget = true;
            var button = Get<UnityEngine.UI.Button>(image.gameObject);
            button.targetGraphic = image;
            CartoonUiStyle.Button(button);
            var label = Label("Label", image.transform, text, 26f, CartoonUiStyle.Ink, true);
            Fill(label.rectTransform, 0.03f, 0.06f, 0.97f, 0.94f);
            return button;
        }

        private static void Fill(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = new Vector2(left, bottom);
            rect.anchorMax = new Vector2(right, top);
            rect.pivot = Vector2.one * 0.5f;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
