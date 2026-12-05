using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeliveryRider.Editor
{
    // Applies the reviewed HTML assets through the Editor API; preserves the map's world bounds,
    // phone placement, event bindings and all gameplay rules. Safe to run more than once.
    public static class DeliveryUiRefinementInstaller
    {
        private const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private const string Art = "Assets/_Game/Art/UI/";
        private static readonly string[] IconNames = { "Navigation", "Store", "Flag", "Timer", "Sun", "Sunset", "Check", "Alert", "Recovery", "Package" };
        private static readonly Color Ink = new Color32(35, 58, 52, 255);
        private static readonly Color Blue = new Color32(57, 120, 237, 255);
        private static readonly Color Orange = new Color32(255, 184, 78, 255);
        private static readonly Color Mint = new Color32(18, 216, 188, 255);

        [MenuItem("Delivery Rider/Apply HTML UI Refinements")]
        public static void Apply() => Debug.Log(InstallCurrent());

        public static string InstallCurrent()
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Apply in edit mode after compilation.");
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) throw new InvalidOperationException("Open the expanded Myeongji scene first.");
            T Find<T>() where T : Component => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).FirstOrDefault()
                ?? throw new InvalidOperationException("Missing " + typeof(T).Name);

            ImportTexture(Art + "DeliveryMapClean.png", false);
            var mapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "DeliveryMapClean.png");
            if (mapTexture == null || mapTexture.width != 2000 || mapTexture.height != 1622) throw new InvalidOperationException("Missing full-resolution HTML map.");
            var icons = new Sprite[IconNames.Length];
            for (int i = 0; i < IconNames.Length; i++)
            {
                string path = Art + "DeliveryIcons/" + IconNames[i] + ".png";
                ImportTexture(path, true);
                icons[i] = AssetDatabase.LoadAssetAtPath<Sprite>(path) ?? throw new InvalidOperationException("Missing " + path);
            }
            var rounded = AssetDatabase.LoadAssetAtPath<Sprite>(Art + "RoundedCard.png") ?? throw new InvalidOperationException("Missing rounded card.");
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Game/Art/Fonts/PrototypeKoreanRegular.asset") ?? throw new InvalidOperationException("Missing Korean font.");
            var phone = Find<RiderPhone>();
            var phoneData = new SerializedObject(phone);
            phoneData.FindProperty("enableSituationHud").boolValue = true;
            var sprites = phoneData.FindProperty("situationIcons");
            sprites.arraySize = icons.Length;
            for (int i = 0; i < icons.Length; i++) sprites.GetArrayElementAtIndex(i).objectReferenceValue = icons[i];
            phoneData.FindProperty("mapPicture").objectReferenceValue = mapTexture;
            phoneData.ApplyModifiedPropertiesWithoutUndo();

            var map = Find<DeliveryMapView>();
            var mapData = new SerializedObject(map);
            var area = mapData.FindProperty("mapArea").objectReferenceValue as RectTransform;
            var picture = area != null ? area.Find("MapGeometryBackground")?.GetComponent<RawImage>() : null;
            if (picture == null) throw new InvalidOperationException("Missing map background.");
            Undo.RecordObject(picture, "Apply HTML map picture");
            picture.texture = mapTexture;
            picture.color = Color.white;
            picture.raycastTarget = false;
            mapData.FindProperty("useCleanMapStyle").boolValue = true;
            phoneData.Update();
            phoneData.FindProperty("mapMinimum").vector2Value = mapData.FindProperty("worldMinimum").vector2Value;
            phoneData.FindProperty("mapSize").vector2Value = mapData.FindProperty("worldSize").vector2Value;
            phoneData.ApplyModifiedPropertiesWithoutUndo();

            var player = (RectTransform)mapData.FindProperty("playerMarker").objectReferenceValue;
            StyleMarker(player, Blue, icons[0], null, font, rounded, true);
            var customer = (RectTransform)mapData.FindProperty("activeCustomerMarker").objectReferenceValue;
            var customerLabel = (TMP_Text)mapData.FindProperty("activeCustomerLabel").objectReferenceValue;
            StyleMarker(customer, Mint, icons[2], customerLabel, font, rounded, false, "전달지");
            var pickups = mapData.FindProperty("pickupMarkers");
            for (int i = 0; i < pickups.arraySize; i++)
            {
                var image = (Image)pickups.GetArrayElementAtIndex(i).objectReferenceValue;
                StyleMarker(image.rectTransform, Orange, icons[1], image.GetComponentInChildren<TMP_Text>(true), font, rounded, false, "수령지", true);
            }
            var candidates = mapData.FindProperty("candidateMarkers");
            for (int i = 0; i < candidates.arraySize; i++)
            {
                var pin = (RectTransform)candidates.GetArrayElementAtIndex(i).objectReferenceValue;
                StyleMarker(pin, Mint, icons[2], pin.GetComponentInChildren<TMP_Text>(true), font, rounded, false);
            }
            var thief = mapData.FindProperty("thiefMarker").objectReferenceValue as RectTransform;
            if (thief != null) StyleMarker(thief, new Color32(255, 215, 207, 255), icons[8], thief.GetComponentInChildren<TMP_Text>(true), font, rounded, false, "도둑");
            foreach (string key in new[] { "pickupConnection", "deliveryConnection" })
            {
                var line = mapData.FindProperty(key).objectReferenceValue as RectTransform;
                var graphic = line != null ? line.GetComponent<Graphic>() : null;
                if (graphic == null) continue;
                Undo.RecordObject(graphic, "Style map connection");
                Color color = key == "pickupConnection" ? Orange : Mint;
                color.a = 0.6f;
                graphic.color = color;
                graphic.raycastTarget = false;
            }
            mapData.ApplyModifiedPropertiesWithoutUndo();
            var north = Child(area, "HtmlNorth");
            var northPlate = north.GetComponent<Image>() ?? north.gameObject.AddComponent<Image>();
            Round(northPlate, rounded, Color.white, 8f);
            Box(north, new Vector2(1f, 1f), new Vector2(-12f, -12f), new Vector2(36f, 34f));
            var northText = Child(north, "Label").GetComponent<TextMeshProUGUI>() ?? Child(north, "Label").gameObject.AddComponent<TextMeshProUGUI>();
            northText.font = font;
            northText.text = "N";
            northText.fontSize = 17f;
            northText.fontStyle = FontStyles.Bold;
            northText.alignment = TextAlignmentOptions.Center;
            northText.color = Ink;
            northText.raycastTarget = false;
            Stretch(northText.rectTransform);

            var hudData = new SerializedObject(Find<GameHud>());
            foreach (string field in new[] { "callsOnPhone", "mapOnPhone", "pauseOnReceipt" }) hudData.FindProperty(field).boolValue = true;
            hudData.ApplyModifiedPropertiesWithoutUndo();
            var ui = scene.GetRootGameObjects().First(g => g.name == "UI").transform;
            foreach (string name in new[] { "DayClocks", "ObjectiveBarShadow", "ObjectiveBar", "WalletShadow", "Wallet", "Controls" })
            {
                var part = ui.Find(name);
                if (part != null) { Undo.RecordObject(part.gameObject, "Replace legacy HUD"); part.gameObject.SetActive(false); }
            }
            DeliveryComicUiInstaller.Configure(phone);
            EditorUtility.SetDirty(phone);
            EditorUtility.SetDirty(map);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the UI changes.");
            return "HTML UI applied and saved: expanded scene, 2000x1622 map, 10 icons, situation HUD, compact day cue. Phone controls and world bounds preserved. No Play mode entered.";
        }

        private static void ImportTexture(string path, bool sprite)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter ?? throw new InvalidOperationException("No texture importer: " + path);
            importer.textureType = sprite ? TextureImporterType.Sprite : TextureImporterType.Default;
            if (sprite) importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = sprite ? 128 : 4096;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.SaveAndReimport();
        }

        private static void StyleMarker(RectTransform root, Color color, Sprite icon, TMP_Text label, TMP_FontAsset font, Sprite rounded, bool player, string role = null, bool shop = false)
        {
            Undo.RecordObject(root, "Style map marker");
            root.sizeDelta = player ? new Vector2(28f, 28f) : new Vector2(36f, 36f);
            var image = root.GetComponent<Image>() ?? root.gameObject.AddComponent<Image>();
            Round(image, rounded, color, player || shop ? 18f : 9f);
            image.raycastTarget = root.GetComponent<Button>() != null;
            var outline = root.GetComponent<Outline>() ?? root.gameObject.AddComponent<Outline>();
            outline.effectColor = Color.white;
            outline.effectDistance = new Vector2(2f, 2f);
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true)) if (text != label) text.gameObject.SetActive(false);
            var glyph = Child(root, "HtmlIcon");
            var graphic = glyph.GetComponent<Image>() ?? glyph.gameObject.AddComponent<Image>();
            graphic.sprite = icon;
            graphic.color = player ? Color.white : Ink;
            graphic.preserveAspect = true;
            graphic.raycastTarget = false;
            Box(glyph, new Vector2(0.5f, 0.5f), Vector2.zero, player ? new Vector2(18f, 18f) : new Vector2(22f, 22f));
            glyph.localRotation = Quaternion.Euler(0f, 0f, player ? 45f : 0f);
            if (label == null) return;
            var tag = Child(root, "HtmlRoleTag");
            var tagImage = tag.GetComponent<Image>() ?? tag.gameObject.AddComponent<Image>();
            Round(tagImage, rounded, Color.white, 7f);
            Box(tag, new Vector2(0.5f, 0f), new Vector2(0f, -34f), new Vector2(78f, 28f));
            Undo.SetTransformParent(label.transform, tag, "Keep map label reference");
            label.gameObject.SetActive(true);
            label.font = font;
            label.fontSize = 14f;
            label.fontStyle = FontStyles.Bold;
            label.color = Ink;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.raycastTarget = false;
            if (role != null) label.text = role;
            Stretch(label.rectTransform);
        }

        private static RectTransform Child(Transform parent, string name)
        {
            var existing = parent.Find(name) as RectTransform;
            if (existing != null) return existing;
            var go = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            Undo.RegisterCreatedObjectUndo(go, "Create HTML map element");
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static void Round(Image image, Sprite rounded, Color color, float radius)
        {
            image.sprite = rounded;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 48f / radius;
            image.color = color;
            image.raycastTarget = false;
        }

        private static void Box(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
        }
    }
}
