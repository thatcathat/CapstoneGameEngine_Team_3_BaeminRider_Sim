using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace DeliveryRider.Editor
{
    public static class CartoonUiInstaller
    {
        private const string GamePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private const string TitlePath = "Assets/_Game/Scenes/TitleScene.unity";
        private const string FontFolder = "Assets/_Game/Art/Fonts/DeliveryCartoon/";
        private const string DisplayPath = FontFolder + "Resources/DeliveryCartoonDisplay.asset";
        private const string MapPath = "Assets/_Game/Art/UI/DeliveryMapToon.png";
        private static TMP_FontAsset body, display;
        private static Sprite rounded;

        [MenuItem("Delivery Rider/Apply Cartoon UI")]
        public static void Apply() => Debug.Log(Install());

        public static string Install()
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Use edit mode after compilation.");
            var game = SceneManager.GetActiveScene();
            if (game.path != GamePath || game.isDirty) throw new InvalidOperationException("Open the saved expanded Myeongji scene first.");
            body = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Game/Art/Fonts/PrototypeKoreanRegular.asset");
            rounded = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/Art/UI/RoundedCard.png");
            if (body == null || rounded == null) throw new InvalidOperationException("Missing base UI resources.");
            display = CreateDisplayFont();
            var phone = Find<RiderPhone>(game);
            StyleMap(game, phone);
            StyleSettlement(Find<DeliveryDayHud>(game));
            var receipt = new SerializedObject(Find<PauseReceipt>(game));
            receipt.FindProperty("paperWidth").floatValue = 640f;
            receipt.FindProperty("dimAlpha").floatValue = 0.78f;
            receipt.ApplyModifiedPropertiesWithoutUndo();
            DeliveryComicUiInstaller.RemoveCompass(game);
            EditorSceneManager.MarkSceneDirty(game);
            if (!EditorSceneManager.SaveScene(game)) throw new InvalidOperationException("Could not save game UI.");

            var titleScene = SceneManager.GetSceneByPath(TitlePath);
            bool opened = !titleScene.IsValid() || !titleScene.isLoaded;
            if (opened) titleScene = EditorSceneManager.OpenScene(TitlePath, OpenSceneMode.Additive);
            if (titleScene.isDirty) throw new InvalidOperationException("The open title scene has unsaved edits.");
            StyleTitle(titleScene);
            EditorSceneManager.MarkSceneDirty(titleScene);
            if (!EditorSceneManager.SaveScene(titleScene)) throw new InvalidOperationException("Could not save title UI.");
            if (opened) EditorSceneManager.CloseScene(titleScene, true);
            SceneManager.SetActiveScene(game);
            AssetDatabase.SaveAssets();
            return $"Cartoon UI applied and saved: phone/call/order/map/HUD/receipt/settings, settlement/ending, and title. Display font {display.characterTable.Count} baked glyphs, {display.atlasTextures.Length} atlas texture(s). No Play mode entered.";
        }

        private static T Find<T>(Scene scene) where T : Component => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).Single();

        [MenuItem("Delivery Rider/Refresh Cartoon Display Font")]
        public static void RefreshDisplayFont()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("Refresh the display font in Edit mode after compilation.");
            var font = CreateDisplayFont();
            Debug.Log($"Cartoon display font: {font.characterTable.Count} baked characters, {font.atlasTextures.Length} atlas texture(s).");
        }

        private static TMP_FontAsset CreateDisplayFont()
        {
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(DisplayPath);
            var source = AssetDatabase.LoadAssetAtPath<Font>(FontFolder + "BlackHanSans-Regular.ttf")
                ?? throw new InvalidOperationException("Missing licensed cartoon font.");
            var fallback = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Game/Art/Fonts/PrototypeKoreanRegular.asset")
                ?? throw new InvalidOperationException("Missing Korean body font.");

            var characters = DisplayCharacters();
            var pending = new string(characters
                .Where(c => (existing == null || !existing.HasCharacter((int)c)) && source.HasCharacter(c))
                .OrderBy(c => c).ToArray());
            if (existing != null && pending.Length == 0 && existing.fallbackFontAssetTable?.Contains(fallback) == true)
                return existing;

            var font = existing ?? TMP_FontAsset.CreateFontAsset(source, 64, 8, GlyphRenderMode.SDFAA,
                2048, 2048, AtlasPopulationMode.Dynamic, true);
            if (font == null) throw new InvalidOperationException("Could not create the cartoon display font.");
            var sourceReference = font.sourceFontFile;
            try
            {
                if (pending.Length > 0)
                {
                    SetSourceFont(font, source);
                    font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                    if (!font.TryAddCharacters(pending, out string missing))
                        Debug.LogWarning($"Could not bake {missing.Length} supported cartoon characters: {missing}");
                }
            }
            finally
            {
                font.atlasPopulationMode = AtlasPopulationMode.Static;
                SetSourceFont(font, existing != null ? sourceReference : null);
            }

            font.fallbackFontAssetTable ??= new List<TMP_FontAsset>();
            if (!font.fallbackFontAssetTable.Contains(fallback)) font.fallbackFontAssetTable.Add(fallback);
            if (existing == null)
            {
                font.name = "DeliveryCartoonDisplay";
                if (!AssetDatabase.IsValidFolder(FontFolder + "Resources"))
                    AssetDatabase.CreateFolder(FontFolder.TrimEnd('/'), "Resources");
                AssetDatabase.CreateAsset(font, DisplayPath);
                font.material.name = "DeliveryCartoonDisplay Material";
                AssetDatabase.AddObjectToAsset(font.material, font);
            }
            for (int i = 0; i < font.atlasTextures.Length; i++)
            {
                var texture = font.atlasTextures[i];
                if (!AssetDatabase.Contains(texture))
                {
                    texture.name = $"DeliveryCartoonDisplay Atlas {i}";
                    AssetDatabase.AddObjectToAsset(texture, font);
                }
                if (pending.Length > 0) EditorUtility.SetDirty(texture);
            }
            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssetIfDirty(font);
            return font;
        }

        private static void SetSourceFont(TMP_FontAsset font, Font source)
        {
            var data = new SerializedObject(font);
            data.FindProperty("m_SourceFontFile").objectReferenceValue = source;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static HashSet<char> DisplayCharacters()
        {
            var chars = new HashSet<char>(Enumerable.Range(32, 95).Select(i => (char)i));
            void Collect(string value)
            {
                foreach (char c in value)
                    if (!char.IsControl(c) && !char.IsSurrogate(c)) chars.Add(c);
            }
            Collect(File.ReadAllText(FontFolder + "FontCharacters.txt"));
            // Runtime headings also use strings from core, economy, and gameplay scripts, not just the UI folder.
            void CollectHangul(string value)
            {
                foreach (char c in value)
                    if (c >= '\uac00' && c <= '\ud7a3') chars.Add(c);
                foreach (System.Text.RegularExpressions.Match match in
                    System.Text.RegularExpressions.Regex.Matches(value, @"\\u([a-fA-F0-9]{4})"))
                {
                    int code = Convert.ToInt32(match.Groups[1].Value, 16);
                    if (code >= 0xac00 && code <= 0xd7a3) chars.Add((char)code);
                }
            }
            foreach (string file in Directory.EnumerateFiles("Assets/_Game/Scripts", "*.cs", SearchOption.AllDirectories))
                CollectHangul(File.ReadAllText(file));
            foreach (string file in Directory.EnumerateFiles("Assets/_Game/Settings", "*.asset", SearchOption.AllDirectories))
                CollectHangul(File.ReadAllText(file));
            foreach (string file in Directory.EnumerateFiles("Assets/_Game/Prefabs", "*.prefab", SearchOption.AllDirectories))
                foreach (string line in File.ReadLines(file))
                    if (line.TrimStart().StartsWith("m_text:", StringComparison.Ordinal)) CollectHangul(line);
            foreach (string path in Directory.EnumerateFiles("Assets/_Game/Scenes", "*.unity", SearchOption.AllDirectories)
                .Select(p => p.Replace('\\', '/')))
            {
                // Read saved labels even when another scene is open. Never save a scene here.
                var scene = EditorSceneManager.OpenPreviewScene(path);
                try
                {
                    foreach (var root in scene.GetRootGameObjects())
                        foreach (var label in root.GetComponentsInChildren<TMP_Text>(true))
                            Collect(label.text);
                }
                finally { EditorSceneManager.ClosePreviewScene(scene); }
            }
            return chars;
        }

        private static void StyleMap(Scene scene, RiderPhone phone)
        {
            AssetDatabase.ImportAsset(MapPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(MapPath);
            importer.textureType = TextureImporterType.Default;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 4096;
            importer.SaveAndReimport();
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(MapPath);
            var map = Find<DeliveryMapView>(scene);
            var data = new SerializedObject(map);
            var area = (RectTransform)data.FindProperty("mapArea").objectReferenceValue;
            area.Find("MapGeometryBackground").GetComponent<RawImage>().texture = texture;
            var p = new SerializedObject(phone);
            p.FindProperty("mapPicture").objectReferenceValue = texture;
            p.ApplyModifiedPropertiesWithoutUndo();
            var player = (RectTransform)data.FindProperty("playerMarker").objectReferenceValue;
            player.GetComponent<Image>().color = new Color32(118, 179, 238, 255);
            foreach (var image in area.GetComponentsInChildren<Image>(true))
            {
                string name = image.name;
                if (name == "HtmlIcon" || name.Contains("Connection") || name.Contains("Tether")) continue;
                if (name.StartsWith("Shop_")) image.color = CartoonUiStyle.Yellow;
                if (name == "ActiveCustomer" || name.StartsWith("Candidate_")) image.color = CartoonUiStyle.Mint;
                if (name == "HtmlRoleTag" || name == "HtmlNorth") image.color = CartoonUiStyle.Paper;
                if (image.transform != area) CartoonUiStyle.Frame(image, name == "HtmlRoleTag", 1.8f);
            }
            foreach (var text in area.GetComponentsInChildren<TMP_Text>(true)) text.color = CartoonUiStyle.Ink;
            EditorUtility.SetDirty(map);
        }

        private static void StyleSettlement(DeliveryDayHud hud)
        {
            var data = new SerializedObject(hud);
            var overlay = (GameObject)data.FindProperty("settlementPanel").objectReferenceValue;
            overlay.GetComponent<Image>().color = new Color(0.15f, 0.21f, 0.17f, 0.88f);
            var card = (RectTransform)overlay.transform.Find("Card");
            CartoonUiStyle.Box(card, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1120f, 850f));
            Card(card, CartoonUiStyle.Paper, 22f);
            TMP_Text Field(string name) => (TMP_Text)data.FindProperty(name).objectReferenceValue;
            var heading = Field("heading");
            Text(heading, 42f, true);
            CartoonUiStyle.Box(heading.rectTransform, new Vector2(0f, 1f), new Vector2(38f, -78f), new Vector2(1044f, 64f));
            var summary = Field("summary");
            Text(summary, 20f);
            summary.textWrappingMode = TextWrappingModes.Normal;
            CartoonUiStyle.Box(summary.rectTransform, new Vector2(0f, 1f), new Vector2(38f, -150f), new Vector2(1044f, 60f));
            var kicker = Label(card, "CartoonKicker", "오늘도 수고했어!", 20f, true);
            CartoonUiStyle.Box(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(46f, -30f), new Vector2(220f, 34f));
            kicker.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 3f);
            var money = (RectTransform)Field("ledger").transform.parent;
            CartoonUiStyle.Box(money, new Vector2(0f, 1f), new Vector2(38f, -222f), new Vector2(400f, 340f));
            Card(money, CartoonUiStyle.Yellow, 14f);
            var incomeLabel = Label(money, "CartoonIncomeLabel", "오늘 번 돈", 19f, false);
            CartoonUiStyle.Box(incomeLabel.rectTransform, new Vector2(0f, 1f), new Vector2(22f, -20f), new Vector2(356f, 34f));
            var income = Label(money, "CartoonIncome", "+0원", 50f, true);
            CartoonUiStyle.Box(income.rectTransform, new Vector2(0f, 1f), new Vector2(22f, -56f), new Vector2(356f, 88f));
            var ledger = Field("ledger");
            Text(ledger, 22f);
            ledger.enableAutoSizing = true;
            ledger.fontSizeMin = 16f;
            ledger.fontSizeMax = 22f;
            ledger.textWrappingMode = TextWrappingModes.Normal;
            CartoonUiStyle.Box(ledger.rectTransform, new Vector2(0f, 1f), new Vector2(22f, -166f), new Vector2(356f, 154f));
            var results = (RectTransform)Field("deliveries").transform.parent;
            CartoonUiStyle.Box(results, new Vector2(0f, 1f), new Vector2(466f, -218f), new Vector2(616f, 348f));
            var resultImage = results.GetComponent<Image>();
            if (resultImage != null) resultImage.enabled = false;
            var routes = data.FindProperty("cartoonRoutes");var metadata = data.FindProperty("cartoonMetadata");var rewards = data.FindProperty("cartoonRewards");var rows = data.FindProperty("cartoonRows");var numbers = data.FindProperty("cartoonNumbers");
            routes.arraySize = metadata.arraySize = rewards.arraySize = rows.arraySize = numbers.arraySize = 5;
            for (int i = 0; i < 5; i++)
            {
                var row = Child(results, "CartoonRow" + i);
                CartoonUiStyle.Box(row, new Vector2(0f, 1f), new Vector2(0f, -i * 70f), new Vector2(616f, 64f));
                var number = Label(row, "Number", (i + 1).ToString("00"), 18f, true);
                numbers.GetArrayElementAtIndex(i).objectReferenceValue = number;
                CartoonUiStyle.Box(number.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(36f, 40f));
                var route = Label(row, "Route", "배달 내역", 19f, false);
                CartoonUiStyle.Box(route.rectTransform, new Vector2(0f, 1f), new Vector2(48f, -2f), new Vector2(370f, 32f));
                var meta = Label(row, "Metadata", "정시", 15f, false);
                meta.color = CartoonUiStyle.Muted;
                CartoonUiStyle.Box(meta.rectTransform, new Vector2(0f, 0f), new Vector2(48f, 1f), new Vector2(370f, 28f));
                var reward = Label(row, "Reward", "+0원", 24f, true);
                reward.alignment = TextAlignmentOptions.MidlineRight;
                CartoonUiStyle.Box(reward.rectTransform, new Vector2(1f, 0.5f), Vector2.zero, new Vector2(180f, 46f));
                routes.GetArrayElementAtIndex(i).objectReferenceValue = route;metadata.GetArrayElementAtIndex(i).objectReferenceValue = meta;rewards.GetArrayElementAtIndex(i).objectReferenceValue = reward;rows.GetArrayElementAtIndex(i).objectReferenceValue = row.gameObject;
                row.gameObject.SetActive(false);
            }
            var original = Field("deliveries");
            Text(original, 20f);
            original.textWrappingMode = TextWrappingModes.Normal;
            CartoonUiStyle.Box(original.rectTransform, new Vector2(0f, 1f), new Vector2(48f, -10f), new Vector2(540f, 280f));
            original.gameObject.SetActive(false);
            UnityEngine.UI.Button Btn(string name) => (Button)data.FindProperty(name).objectReferenceValue;
            ReparentButton(Btn("previousPage"), card, new Vector2(650f, 238f), new Vector2(90f, 38f), 18f, CartoonUiStyle.Paper);
            ReparentButton(Btn("nextPage"), card, new Vector2(880f, 238f), new Vector2(90f, 38f), 18f, CartoonUiStyle.Paper);
            var page = Field("pageLabel");page.transform.SetParent(card, false);Text(page, 18f);
            page.alignment = TextAlignmentOptions.Center;
            CartoonUiStyle.Box(page.rectTransform, Vector2.zero, new Vector2(750f, 238f), new Vector2(120f, 38f));
            ReparentButton(Btn("buyInline"), card, new Vector2(38f, 160f), new Vector2(506f, 56f), 21f, CartoonUiStyle.Paper);
            ReparentButton(Btn("repay"), card, new Vector2(576f, 160f), new Vector2(506f, 56f), 21f, CartoonUiStyle.Paper);
            ReparentButton(Btn("replay"), card, new Vector2(38f, 76f), new Vector2(1044f, 66f), 28f, CartoonUiStyle.Mint);
            ReparentButton(Btn("backToTitle"), card, new Vector2(380f, 20f), new Vector2(360f, 38f), 18f, CartoonUiStyle.Paper);
            var note = card.Find("ReplayNote");if (note != null) note.gameObject.SetActive(false);
            var mark = Child(card, "CartoonEndingMark");
            CartoonUiStyle.Box(mark, new Vector2(0.5f, 1f), new Vector2(0f, -38f), new Vector2(78f, 78f));
            Card(mark, CartoonUiStyle.Mint, 18f);
            var check = Child(mark, "Check").GetComponent<Image>() ?? Child(mark, "Check").gameObject.AddComponent<Image>();
            check.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/Art/UI/DeliveryIcons/Check.png");check.color = CartoonUiStyle.Ink;check.raycastTarget = false;
            CartoonUiStyle.Box(check.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(46f, 46f));
            mark.gameObject.SetActive(false);
            data.FindProperty("cartoonCard").objectReferenceValue = card;
            data.FindProperty("cartoonIncome").objectReferenceValue = income;
            data.FindProperty("cartoonLedgerPanel").objectReferenceValue = money.gameObject;
            data.FindProperty("cartoonResultsPanel").objectReferenceValue = results.gameObject;
            data.FindProperty("cartoonEndingMark").objectReferenceValue = mark.gameObject;
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(hud);
        }

        private static void StyleTitle(Scene scene)
        {
            var title = Find<TitleUI>(scene);var data = new SerializedObject(title);
            var start = (Button)data.FindProperty("startButton").objectReferenceValue;
            var content = (RectTransform)start.transform.parent;
            var canvas = start.GetComponentInParent<Canvas>().rootCanvas;
            var scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler != null) { scaler.referenceResolution = new Vector2(1920f, 1080f);scaler.matchWidthOrHeight = 1f; }
            var labels = content.GetComponentsInChildren<TMP_Text>(true).Where(t => t.transform.parent == content).ToArray();
            var backdrop = Child(canvas.transform, "CartoonBackdrop");
            backdrop.anchorMin = Vector2.zero;backdrop.anchorMax = Vector2.one;backdrop.offsetMin = backdrop.offsetMax = Vector2.zero;
            var dim = backdrop.GetComponent<Image>() ?? backdrop.gameObject.AddComponent<Image>();dim.color = new Color(0.15f, 0.21f, 0.17f, 0.9f);dim.raycastTarget = false;
            backdrop.SetAsLastSibling();content.SetAsLastSibling();
            CartoonUiStyle.Box(content, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(600f, 760f));
            Card(content, CartoonUiStyle.Paper, 22f);
            var day = (TMP_Text)data.FindProperty("startDayLabel").objectReferenceValue;
            var headline = labels.FirstOrDefault(t => t != day && t.text.Contains("오늘")) ?? labels[1];
            var kicker = labels.First(t => t != headline && t != day);
            foreach (var label in labels) if (label != headline && label != kicker && label != day) label.gameObject.SetActive(false);
            kicker.text = "배달 라이더 시뮬레이터";Text(kicker, 18f);
            CartoonUiStyle.Box(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(42f, -36f), new Vector2(430f, 38f));
            headline.text = "오늘도 배달";Text(headline, 76f, true);
            CartoonUiStyle.Box(headline.rectTransform, new Vector2(0f, 1f), new Vector2(36f, -108f), new Vector2(528f, 126f));
            Text(day, 20f);
            CartoonUiStyle.Box(day.rectTransform, new Vector2(0f, 1f), new Vector2(36f, -240f), new Vector2(528f, 42f));
            PlaceTitleButton(start, content, -300f, CartoonUiStyle.Mint);
            PlaceTitleButton((Button)data.FindProperty("continueButton").objectReferenceValue, content, -398f, CartoonUiStyle.Paper);
            var quit = (Button)data.FindProperty("quitButton").objectReferenceValue;
            PlaceTitleButton(quit, content, -618f, CartoonUiStyle.Paper);
            quit.GetComponentInChildren<TMP_Text>(true).text = "종료";
            foreach (string name in new[] { "Edition", "Footer" }) { var old = canvas.transform.Find(name);if (old != null) old.gameObject.SetActive(false); }
            EditorUtility.SetDirty(title);
        }

        private static void PlaceTitleButton(Button button, Transform content, float y, Color color)
        {
            button.transform.SetParent(content, false);
            CartoonUiStyle.Box((RectTransform)button.transform, new Vector2(0f, 1f), new Vector2(36f, y), new Vector2(528f, 76f));
            Card((RectTransform)button.transform, color, 14f);CartoonUiStyle.Button(button);
            var label = button.GetComponentInChildren<TMP_Text>(true);Text(label, 28f, true);label.alignment = TextAlignmentOptions.Center;
        }

        private static void ReparentButton(Button button, RectTransform parent, Vector2 position, Vector2 size, float fontSize, Color color)
        {
            button.transform.SetParent(parent, false);CartoonUiStyle.Box((RectTransform)button.transform, Vector2.zero, position, size);
            Card((RectTransform)button.transform, color, 12f);CartoonUiStyle.Button(button);
            var text = button.GetComponentInChildren<TMP_Text>(true);Text(text, fontSize, true);text.alignment = TextAlignmentOptions.Center;text.enableAutoSizing = true;text.fontSizeMin = fontSize * 0.7f;text.fontSizeMax = fontSize;
        }

        private static RectTransform Child(Transform parent, string name)
        {
            var found = parent.Find(name) as RectTransform;if (found != null) return found;
            var go = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            Undo.RegisterCreatedObjectUndo(go, "Create cartoon UI");go.transform.SetParent(parent, false);return (RectTransform)go.transform;
        }

        private static TMP_Text Label(Transform parent, string name, string value, float size, bool heading)
        {
            var rect = Child(parent, name);var text = rect.GetComponent<TextMeshProUGUI>() ?? rect.gameObject.AddComponent<TextMeshProUGUI>();
            Text(text, size, heading);text.text = value;return text;
        }

        private static void Text(TMP_Text text, float size, bool heading = false)
        {
            text.font = heading ? display : body;text.fontSize = size;text.fontStyle = FontStyles.Normal;text.color = CartoonUiStyle.Ink;
            text.alignment = TextAlignmentOptions.MidlineLeft;text.textWrappingMode = TextWrappingModes.NoWrap;text.overflowMode = TextOverflowModes.Ellipsis;text.raycastTarget = false;
        }

        private static void Card(RectTransform rect, Color color, float radius)
        {
            foreach (string name in new[] { "Panel", "Shadow" }) { var old = rect.Find(name);if (old != null) old.gameObject.SetActive(false); }
            var image = rect.GetComponent<Image>() ?? rect.gameObject.AddComponent<Image>();image.enabled = true;image.sprite = rounded;image.type = Image.Type.Sliced;image.pixelsPerUnitMultiplier = 48f / radius;image.color = color;image.raycastTarget = rect.GetComponent<Button>() != null;
            CartoonUiStyle.Frame(image);
        }
    }
}
