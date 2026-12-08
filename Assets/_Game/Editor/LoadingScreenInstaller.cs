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
        private static TMP_FontAsset body, display;
        private static Sprite rounded;
        [MenuItem("Delivery Rider/Apply Loading Screen")]
        public static void Apply() => Debug.Log(Install());

        public static string Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            body = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Game/Art/Fonts/PrototypeKoreanRegular.asset");
            display = Resources.Load<TMP_FontAsset>("DeliveryCartoonDisplay");
            rounded = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/Art/UI/RoundedCard.png");
            if (body == null || display == null || rounded == null) throw new InvalidOperationException("Existing UI resources missing.");
            bool existing = AssetDatabase.LoadAssetAtPath<GameObject>(Path) != null;
            var root = existing ? PrefabUtility.LoadPrefabContents(Path) : new GameObject("GlobalLoadingScreen", typeof(RectTransform));
            try
            {
                var canvas = Get<Canvas>(root); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 32760;
                var scaler = Get<CanvasScaler>(root); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f); scaler.matchWidthOrHeight = 0.5f;
                Get<GraphicRaycaster>(root);
                var group = Get<CanvasGroup>(root); group.alpha = 0f; group.blocksRaycasts = false;
                var cover = Panel("Cover", root.transform, CartoonUiStyle.SoftPaper, false);
                Fill(cover.rectTransform, Vector2.zero, Vector2.one); cover.raycastTarget = true;
                var accent = Panel("Accent", root.transform, CartoonUiStyle.Mint, false);
                Fill(accent.rectTransform, new Vector2(0f, 0.94f), Vector2.one);
                // Keep the layout container and its children, without a central paper panel or its frame.
                var card = Rect("Paper", root.transform);
                foreach (var effect in card.GetComponents<BaseMeshEffect>()) UnityEngine.Object.DestroyImmediate(effect);
                var oldPaper = card.GetComponent<Image>();
                if (oldPaper != null) UnityEngine.Object.DestroyImmediate(oldPaper);
                Fill(card, new Vector2(0.1f, 0.17f), new Vector2(0.9f, 0.90f));
                var brand = Label("Brand", root.transform, "배달 라이더", 22f, CartoonUiStyle.Ink, true);
                At(brand.rectTransform, new Vector2(0.5f, 0.955f), new Vector2(500f, 42f));
                var place = Label("Context", card.transform, "명지대 확장 구역", 26f, CartoonUiStyle.Muted);
                TextRow(place.rectTransform, 0.88f, 48f);
                var bag = Rect("Bag", card.transform);
                At(bag, new Vector2(0.5f, 0.66f), new Vector2(140f, 140f));
                var handle = Panel("Handle", bag, CartoonUiStyle.Ink, false);
                Box(handle.rectTransform, new Vector2(0f, 48f), new Vector2(56f, 38f));
                var hole = Panel("HandleInside", bag, CartoonUiStyle.Paper, false);
                Box(hole.rectTransform, new Vector2(0f, 48f), new Vector2(36f, 22f));
                var pack = Panel("Body", bag, CartoonUiStyle.Mint, true);
                Box(pack.rectTransform, new Vector2(0f, -3f), new Vector2(124f, 100f));
                var zip = Panel("Zipper", bag, CartoonUiStyle.Ink, false);
                Box(zip.rectTransform, new Vector2(0f, 21f), new Vector2(94f, 4f));
                var pocket = Panel("Pocket", bag, CartoonUiStyle.Yellow, true);
                Box(pocket.rectTransform, new Vector2(0f, -18f), new Vector2(76f, 34f));
                var mark = Label("Mark", bag, "GO!", 18f, CartoonUiStyle.Ink, true);
                Box(mark.rectTransform, new Vector2(0f, -18f), new Vector2(64f, 30f));
                var title = Label("Heading", card.transform, "1일차, 배달 준비 중", 46f, CartoonUiStyle.Ink, true);
                TextRow(title.rectTransform, 0.43f, 90f);
                var stage = Label("Stage", card.transform, "동네를 준비하고 있어요", 26f, CartoonUiStyle.Ink);
                TextRow(stage.rectTransform, 0.28f, 64f);
                var oldActivity = card.Find("Activity");
                if (oldActivity != null) UnityEngine.Object.DestroyImmediate(oldActivity.gameObject);
                var gauge = Rect("LoadingGauge", card);
                gauge.anchorMin = new Vector2(0.2f, 0.14f); gauge.anchorMax = new Vector2(0.8f, 0.14f);
                gauge.anchoredPosition = Vector2.zero; gauge.sizeDelta = new Vector2(0f, 24f);
                var track = Panel("Track", gauge, CartoonUiStyle.Paper, true);
                Fill(track.rectTransform, Vector2.zero, Vector2.one);
                var inside = Rect("Inside", gauge);
                Fill(inside, Vector2.zero, Vector2.one);
                inside.offsetMin = new Vector2(4f, 4f); inside.offsetMax = new Vector2(-4f, -4f);
                var fill = Panel("Fill", inside, CartoonUiStyle.Mint, false);
                fill.sprite = rounded; fill.type = Image.Type.Sliced;
                Fill(fill.rectTransform, Vector2.zero, new Vector2(0f, 1f));
                var hint = Label("Tip", root.transform, "음식은 가게에서 받은 순간부터 배달 시간이 흐릅니다.", 22f, CartoonUiStyle.Muted);
                Fill(hint.rectTransform, new Vector2(0.08f, 0.035f), new Vector2(0.92f, 0.13f));
                var actions = Rect("ErrorActions", card.transform);
                Fill(actions, new Vector2(0.12f, 0.07f), new Vector2(0.88f, 0.18f));
                var retry = Button("Retry", actions, "다시 준비하기", CartoonUiStyle.Mint);
                Fill((RectTransform)retry.transform, Vector2.zero, new Vector2(0.47f, 1f));
                var back = Button("BackToTitle", actions, "타이틀로", CartoonUiStyle.Yellow);
                Fill((RectTransform)back.transform, new Vector2(0.53f, 0f), Vector2.one);
                actions.gameObject.SetActive(false);
                Get<LoadingScreenView>(root).Configure(group, title, place, stage, hint, bag, fill.rectTransform, gauge.gameObject, actions.gameObject, retry, back);
                PrefabUtility.SaveAsPrefabAsset(root, Path, out bool saved);
                if (!saved) throw new InvalidOperationException("Could not save " + Path);
                return "Global loading screen saved; uses the existing paper/mint UI, fonts and Input System EventSystem.";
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
            var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }
        private static Image Panel(string name, Transform parent, Color colour, bool frame)
        {
            var rect = Rect(name, parent); var image = Get<Image>(rect.gameObject);
            image.color = colour; image.raycastTarget = false;
            if (frame) { image.sprite = rounded; image.type = Image.Type.Sliced; CartoonUiStyle.Frame(image); }
            return image;
        }
        private static TMP_Text Label(string name, Transform parent, string text, float size, Color colour, bool headline = false)
        {
            var rect = Rect(name, parent); var label = Get<TextMeshProUGUI>(rect.gameObject);
            label.text = text; label.font = headline ? display : body; label.color = colour;
            label.alignment = TextAlignmentOptions.Center; label.fontSize = size;
            label.enableAutoSizing = true; label.fontSizeMin = Mathf.Min(size, headline ? 22f : 16f); label.fontSizeMax = size;
            label.textWrappingMode = TextWrappingModes.Normal; label.overflowMode = TextOverflowModes.Ellipsis;
            label.raycastTarget = false; return label;
        }
        private static UnityEngine.UI.Button Button(string name, Transform parent, string text, Color colour)
        {
            var image = Panel(name, parent, colour, true); image.raycastTarget = true;
            var button = Get<UnityEngine.UI.Button>(image.gameObject); button.targetGraphic = image;
            CartoonUiStyle.Button(button);
            var label = Label("Label", image.transform, text, 22f, CartoonUiStyle.Ink, true);
            Fill(label.rectTransform, new Vector2(0.03f, 0.05f), new Vector2(0.97f, 0.95f));
            return button;
        }
        private static void Fill(RectTransform rect, Vector2 min, Vector2 max)
        { rect.anchorMin = min; rect.anchorMax = max; rect.offsetMin = rect.offsetMax = Vector2.zero; }
        private static void At(RectTransform rect, Vector2 anchor, Vector2 size)
        { rect.anchorMin = rect.anchorMax = anchor; rect.pivot = Vector2.one * 0.5f; rect.anchoredPosition = Vector2.zero; rect.sizeDelta = size; }
        private static void Box(RectTransform rect, Vector2 position, Vector2 size)
        { At(rect, Vector2.one * 0.5f, size); rect.anchoredPosition = position; }
        private static void TextRow(RectTransform rect, float y, float height)
        { rect.anchorMin = new Vector2(0.04f, y); rect.anchorMax = new Vector2(0.96f, y); rect.anchoredPosition = Vector2.zero; rect.sizeDelta = new Vector2(0f, height); }
    }
}
