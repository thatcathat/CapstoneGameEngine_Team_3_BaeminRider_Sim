using TMPro;
using UnityEngine;
using UnityEngine.TextCore;

namespace DeliveryRider
{
    // 경찰 단속's arrival on the phone (a timed event like the dinosaur): 「🚨 경찰 단속 중」. The game's fonts have no 🚨,
    // so the notification uses a small runtime sprite for the siren.
    public sealed partial class RiderPhone
    {
        private const int Siren = 0x1F6A8;
        private static TMP_SpriteAsset sirenSprite;

        private void OnPoliceMessage(string head, string body)
        {
            var note = Push(Tone.Warn, head, body, false);
            if (note == null) return;
            var siren = SirenSprite();
            string sirenCharacter = char.ConvertFromUtf32(Siren);
            if (note.joinedTail != null)
            {
                note.icon.spriteAsset = siren;
                note.icon.text = "<sprite index=0>";
                note.title.text = head.Replace(sirenCharacter, "").TrimStart();
                return;
            }

            // Other scenes keep the siren inline with the title.
            note.title.spriteAsset = siren;
            note.title.text = head.Replace(sirenCharacter, "<sprite index=0>");
        }

        private static TMP_SpriteAsset SirenSprite()
        {
            if (sirenSprite != null) return sirenSprite;
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "PoliceSiren", wrapMode = TextureWrapMode.Clamp };
            var clear = new Color(0f, 0f, 0f, 0f);
            var red = new Color32(232, 48, 40, 255);
            var shine = new Color32(255, 170, 160, 255);
            var ink = new Color32(38, 53, 49, 255);
            var grey = new Color32(200, 204, 196, 255);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x - 31.5f, dy = y - 22f;
                    Color pixel = clear;
                    if (y >= 6 && y < 16 && x >= 10 && x < 54) pixel = (y < 8 || y >= 14 || x < 12 || x >= 52) ? ink : grey; // base
                    else if (y >= 16 && dx * dx + dy * dy * 0.55f < 21f * 21f && y < 50)
                    {
                        float edge = dx * dx + dy * dy * 0.55f;
                        pixel = edge > 18.5f * 18.5f ? ink : (dx < -6f && dx > -12f && y > 24 && y < 40) ? shine : red;
                    }
                    else if (y >= 52 && (Mathf.Abs(dx) < 2f || Mathf.Abs(dx - (y - 52) * 1.6f - 12f) < 2f || Mathf.Abs(dx + (y - 52) * 1.6f + 12f) < 2f)) pixel = red; // rays
                    texture.SetPixel(x, y, pixel);
                }
            texture.Apply();
            var asset = ScriptableObject.CreateInstance<TMP_SpriteAsset>();
            asset.name = "PoliceSirenSprite";
            // A sprite asset made in code is already in the current format; without the version mark TMP would try to
            // upgrade it from the old sprite list (null here) on first use.
            const System.Reflection.BindingFlags field = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            typeof(TMP_SpriteAsset).GetField("m_Version", field)?.SetValue(asset, "1.1.0");
            asset.spriteSheet = texture;
            var template = TMP_Settings.defaultSpriteAsset != null ? TMP_Settings.defaultSpriteAsset.material : null;
            var material = template != null ? new Material(template) : new Material(Shader.Find("TextMeshPro/Sprite"));
            material.mainTexture = texture;
            asset.material = material;
            var glyph = new TMP_SpriteGlyph { index = 0, metrics = new GlyphMetrics(size, size, 0f, size * 0.82f, size), glyphRect = new GlyphRect(0, 0, size, size), scale = 1f };
            asset.spriteGlyphTable.Add(glyph);
            asset.spriteCharacterTable.Add(new TMP_SpriteCharacter(Siren, glyph) { name = "siren", scale = 1f });
            asset.UpdateLookupTables();
            return sirenSprite = asset;
        }
    }
}
