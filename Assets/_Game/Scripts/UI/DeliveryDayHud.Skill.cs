using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // In-game growth cues on their own overlay canvas (GrowthOverlay, also the callouts' home): at the bottom right one
    // slot per skill the build has (1 무적 질주 · 2 불도저 · 3 제트팩) with its key, charge dots (up to 2), the seconds
    // left while it runs and, for the jetpack, the fuel of the charge in use; and the ◆ break-free prompt with its press
    // count while a monkey, dog or dinosaur holds the rider. The slots read the rider's skill API (RiderMotor.Star.cs).
    public sealed partial class DeliveryDayHud
    {
        private static GrowthNode[] Skills => RiderMotor.Skills;
        private const float SlotWidth = 92f, SlotHeight = 100f, SlotGap = 12f;
        private const float CompactSlotSize = 82f, CompactSlotGap = 8f;
        private const int MaxSkillIndicators = 2;
        private const float ChargeBoltWidth = 26f, ChargeBoltHeight = 32f, ChargeBoltGap = 5f;
        private bool UseVerticalGrowthSlots => gameObject.scene.path == DestinationGuide.ExpandedScenePath;

        private Vector2 GrowthSlotPosition(int precedingSlots) => skillCardOffset + (UseVerticalGrowthSlots
            ? Vector2.up * (precedingSlots * (CompactSlotSize + CompactSlotGap))
            : Vector2.left * (precedingSlots * (SlotWidth + SlotGap)));

        private void SizeGrowthSlot(RectTransform slot, float width)
        {
            CartoonUiStyle.Box(slot, new Vector2(1f, 0f), skillCardOffset, new Vector2(width, SlotHeight));
            if (UseVerticalGrowthSlots)
                slot.localScale = Vector3.one * (CompactSlotSize / SlotHeight);
        }
        [Header("Growth skill slots (bottom right, 1920×1080 reference pixels)")]
        [Tooltip("The last slot's bottom right corner from the screen's; just above the delivery reward toast (-36, 36, 440×80).")]
        [SerializeField] private Vector2 skillCardOffset = new Vector2(-36f, 132f);
        private RiderMotor skillRider;
        private RectTransform growthOverlay, jetFuelTrack, jetFuelFill;
        private SkillSlot[] skillSlots;
        private Sprite chargeBoltSprite;

        private sealed class SkillSlot
        {
            public GrowthNode Skill;
            public RectTransform Root, Fuel, FuelFill;
            public Image Face, Icon;
            public Image[] ChargeBolts;
            public TMP_Text Seconds;
            public Image[] Dots, DotFills;
            public string Summary = "";
        }

        public bool IsSkillCardShown
        {
            get
            {
                if (skillSlots == null) return false;
                foreach (var slot in skillSlots) if (slot.Root.gameObject.activeInHierarchy) return true;
                return false;
            }
        }

        // What the shown slots say, e.g. "1키 무적 질주 충전 1/2 / 3키 제트팩 충전 1/1 연료 60%".
        public string SkillCardText
        {
            get
            {
                if (skillSlots == null) return "";
                var text = new StringBuilder();
                foreach (var slot in skillSlots)
                    if (slot.Root.gameObject.activeInHierarchy) text.Append(text.Length > 0 ? " / " : "").Append(slot.Summary);
                return text.ToString();
            }
        }

        // A skill the build has: the rider allows it at least one charge.
        private bool OwnsSkill(GrowthNode skill) => skillRider.SkillMaxCharges(skill) > 0;

        private void RefreshSkillHud()
        {
            if (skillRider == null)
            {
                skillRider = session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
                if (skillRider == null) return;
            }
            // Like the situation HUD's cues: hidden under pause, settlement, the map or call screen and the held-up phone.
            bool covered = session.IsPaused || session.IsSettled || session.IsMapOpen || session.IsOrderViewOpen || SceneController.IsLoading;
            if (UseVerticalGrowthSlots) RefreshJetFuelGauge(covered);
            bool anySkill = false;
            foreach (var skill in Skills) anySkill |= OwnsSkill(skill);
            if (skillSlots == null)
            {
                if (!anySkill || covered) return;
                BuildSkillHud();
            }
            int shown = 0;
            foreach (var skill in Skills) if (OwnsSkill(skill) && !covered) shown++;
            int place = 0;
            foreach (var slot in skillSlots)
            {
                bool show = OwnsSkill(slot.Skill) && !covered;
                slot.Root.gameObject.SetActive(show);
                if (!show) continue;
                slot.Root.anchoredPosition = GrowthSlotPosition(shown - 1 - place++);
                RefreshSlot(slot, skillRider.SkillCharges(slot.Skill));
            }
        }

        private void RefreshSlot(SkillSlot slot, int charges)
        {
            var skill = slot.Skill;
            int max = Mathf.Clamp(skillRider.SkillMaxCharges(skill), 1, MaxSkillIndicators);
            bool active = skillRider.IsSkillActive(skill), jet = skill == GrowthNode.Jetpack;
            float seconds = skillRider.SkillSecondsLeft(skill), fuel = jet ? skillRider.JetChargeFuel01 : 0f;
            // A jetpack charge already opened still flies while its tank holds fuel.
            bool ready = charges > 0 || fuel > 0f;
            slot.Face.color = active ? CartoonUiStyle.Mint : ready ? CartoonUiStyle.Paper : CartoonUiStyle.SoftPaper;
            slot.Icon.color = new Color(1f, 1f, 1f, active || ready ? 1f : 0.45f);
            for (int i = 0; i < slot.Dots.Length; i++)
            {
                slot.Dots[i].gameObject.SetActive(i < max);
                slot.DotFills[i].gameObject.SetActive(i < charges);
            }
            if (slot.ChargeBolts != null) RefreshChargeBolts(slot.ChargeBolts, charges);
            bool timed = active && !jet && seconds > 0f;
            slot.Seconds.gameObject.SetActive(timed);
            if (timed) SetText(slot.Seconds, seconds.ToString("0.0", CultureInfo.InvariantCulture));
            if (slot.Fuel != null)
            {
                slot.Fuel.gameObject.SetActive(jet);
                if (jet) Fill(slot.FuelFill, fuel);
            }
            slot.Summary = $"{GrowthTree.SkillKey(skill)}키 {GrowthTree.Info(skill).Name} 충전 {charges}/{max}"
                + (timed ? $" {slot.Seconds.text}초" : "") + (jet ? $" 연료 {Mathf.RoundToInt(fuel * 100f)}%" : "");
        }

        private static void RefreshChargeBolts(Image[] bolts, int charges)
        {
            int count = Mathf.Clamp(charges, 0, bolts.Length);
            float height = count * ChargeBoltHeight + Mathf.Max(0, count - 1) * ChargeBoltGap;
            float top = (SlotHeight - height) * 0.5f;
            for (int i = 0; i < bolts.Length; i++)
            {
                var bolt = bolts[i];
                bolt.enabled = i < count;
                if (i < count)
                    bolt.rectTransform.anchoredPosition = new Vector2(-34f, -(top + i * (ChargeBoltHeight + ChargeBoltGap)));
            }
        }

        private Sprite ChargeBoltSprite()
        {
            if (chargeBoltSprite != null) return chargeBoltSprite;

            const int width = 30, height = 40;
            var points = new[]
            {
                new Vector2(18, 36), new Vector2(5, 19), new Vector2(13, 19), new Vector2(9, 4),
                new Vector2(25, 23), new Vector2(17, 23), new Vector2(21, 36)
            };
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Skill Charge Bolt",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    Vector2 point = new Vector2(x + 0.5f, y + 0.5f);
                    bool inside = false;
                    float distance = float.PositiveInfinity;
                    for (int i = 0; i < points.Length; i++)
                    {
                        Vector2 a = points[i], b = points[(i + 1) % points.Length];
                        if ((a.y > point.y) != (b.y > point.y) &&
                            point.x < a.x + (point.y - a.y) * (b.x - a.x) / (b.y - a.y))
                            inside = !inside;
                        Vector2 edge = b - a;
                        float along = Mathf.Clamp01(Vector2.Dot(point - a, edge) / edge.sqrMagnitude);
                        distance = Mathf.Min(distance, (point - a - edge * along).sqrMagnitude);
                    }
                    pixels[y * width + x] = inside ? new Color32(255, 210, 59, 255)
                        : distance <= 4f ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            chargeBoltSprite = Sprite.Create(texture, new Rect(0f, 0f, width, height), Vector2.one * 0.5f);
            return chargeBoltSprite;
        }

        private void RefreshJetFuelGauge(bool covered)
        {
            float fuel = skillRider.JetChargeFuel01;
            bool show = !covered && skillRider.IsJetting && fuel > 0f;
            if (jetFuelTrack == null)
            {
                if (!show) return;
                jetFuelTrack = Panel("JetpackFuel", GrowthOverlay(), new Color32(43, 76, 59, 210), CardLook(), false);
                CartoonUiStyle.Box(jetFuelTrack, new Vector2(0.5f, 1f), new Vector2(0f, -84f), new Vector2(248f, 12f));
                jetFuelFill = Bar(jetFuelTrack, new Color32(83, 217, 120, 255));
                var caption = PanelText("FuelLabel", jetFuelTrack, 18f, true);
                caption.text = "제트팩 연료";
                caption.color = Color.white;
                caption.fontStyle = FontStyles.Bold;
                caption.alignment = TextAlignmentOptions.Center;
                TopLeft(caption.rectTransform, 0f, 16f, 248f, 26f);
            }
            jetFuelTrack.gameObject.SetActive(show);
            if (show) Fill(jetFuelFill, fuel);
        }

        // Its own screen overlay with the situation HUD's scaling (1920×1080, by height), one step above it; the pause
        // receipt and comic effects stay on top.
        private RectTransform GrowthOverlay()
        {
            if (growthOverlay != null) return growthOverlay;
            var root = new GameObject("GrowthOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            root.layer = gameObject.layer;
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            growthOverlay = (RectTransform)root.transform;
            return growthOverlay;
        }

        private void BuildSkillHud()
        {
            var look = CardLook();
            var overlay = GrowthOverlay();
            var icons = GrowthIconSet.Load();
            bool compact = UseVerticalGrowthSlots;
            float width = compact ? SlotHeight : SlotWidth;
            skillSlots = new SkillSlot[Skills.Length];
            for (int s = 0; s < Skills.Length; s++)
            {
                var slot = new SkillSlot { Skill = Skills[s] };
                slot.Root = Panel("GrowthSkillSlot_" + GrowthTree.SkillKey(Skills[s]), overlay, CartoonUiStyle.Paper, look, true);
                SizeGrowthSlot(slot.Root, width);
                slot.Face = slot.Root.GetComponent<Image>();
                slot.Face.raycastTarget = false;
                var keyBadge = compact
                    ? Part("KeyBadge", slot.Root, null, width - 23f, -6f, 26f, 26f, 0f)
                    : Part("KeyBadge", slot.Root, look, -6f, -6f, 30f, 30f, 8f);
                if (compact) DispatchDisc(keyBadge);
                keyBadge.color = CartoonUiStyle.Ink;
                var key = PanelText("Key", keyBadge.transform, compact ? 17f : 22f, true);
                key.color = CartoonUiStyle.Yellow;
                key.alignment = TextAlignmentOptions.Center;
                key.text = GrowthTree.SkillKey(Skills[s]).ToString();
                Stretch(key.rectTransform);
                float iconSize = compact ? 40f : 46f;
                slot.Icon = Part("Icon", slot.Root, null, (width - iconSize) * 0.5f, 12f, iconSize, iconSize, 0f);
                slot.Icon.sprite = icons != null ? icons.For(Skills[s]) : null;
                slot.Icon.preserveAspect = true;
                if (compact)
                {
                    var name = PanelText("Name", slot.Root, 17f, true);
                    name.fontSizeMin = 11f;
                    name.textWrappingMode = TextWrappingModes.NoWrap;
                    name.alignment = TextAlignmentOptions.Center;
                    name.text = GrowthTree.Info(slot.Skill).Name;
                    TopLeft(name.rectTransform, 5f, 69f, width - 10f, 22f);
                }
                int dotsCount = compact ? 0 : MaxSkillIndicators;
                slot.Dots = new Image[dotsCount];
                slot.DotFills = new Image[dotsCount];
                if (compact)
                {
                    slot.ChargeBolts = new Image[MaxSkillIndicators];
                    for (int i = 0; i < slot.ChargeBolts.Length; i++)
                    {
                        var bolt = Part("ChargeBolt" + i, slot.Root, null, -34f, 0f, ChargeBoltWidth, ChargeBoltHeight, 0f);
                        bolt.sprite = ChargeBoltSprite();
                        bolt.preserveAspect = true;
                        bolt.enabled = false;
                        slot.ChargeBolts[i] = bolt;
                    }
                }
                for (int i = 0; i < dotsCount; i++)
                {
                    slot.Dots[i] = Part("Dot" + i, slot.Root, look, 10f + i * 20f, 66f, 16f, 16f, 8f);
                    slot.Dots[i].color = CartoonUiStyle.SoftPaper;
                    CartoonUiStyle.Frame(slot.Dots[i], false, 1.5f);
                    slot.DotFills[i] = Part("Fill", slot.Dots[i].transform, look, 3f, 3f, 10f, 10f, 5f);
                    slot.DotFills[i].color = CartoonUiStyle.Ink;
                }
                slot.Seconds = PanelText("Seconds", slot.Root, compact ? 17f : 24f, true);
                slot.Seconds.alignment = compact ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineRight;
                TopLeft(slot.Seconds.rectTransform, compact ? (width - 40f) * 0.5f : width - 48f, compact ? 50f : 60f, 40f, compact ? 21f : 28f);
                if (!compact && slot.Skill == GrowthNode.Jetpack)
                {
                    slot.Fuel = Panel("Fuel", slot.Root, CartoonUiStyle.SoftPaper, look, false);
                    TopLeft(slot.Fuel, 8f, 86f, width - 16f, 9f);
                    slot.FuelFill = Bar(slot.Fuel, CartoonUiStyle.Yellow);
                }
                slot.Root.gameObject.SetActive(false);
                skillSlots[s] = slot;
            }
        }

        private void OnDestroy()
        {
            if (growthOverlay != null) Destroy(growthOverlay.gameObject);
            if (chargeBoltSprite != null)
            {
                Destroy(chargeBoltSprite.texture);
                Destroy(chargeBoltSprite);
            }
        }

        // A fill box inside a track, sized by Fill.
        private static RectTransform Bar(RectTransform track, Color color)
        {
            track.GetComponent<Image>().raycastTarget = false;
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            fill.SetParent(track, false);
            var image = fill.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            fill.anchorMin = Vector2.zero; fill.anchorMax = Vector2.one;
            fill.offsetMin = new Vector2(2f, 2f); fill.offsetMax = new Vector2(-2f, -2f);
            return fill;
        }

        private static void Fill(RectTransform fill, float share)
        {
            share = Mathf.Clamp01(share);
            fill.gameObject.SetActive(share > 0.001f);
            fill.anchorMax = new Vector2(share, 1f);
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static void SetText(TMP_Text text, string value)
        {
            if (text.text != value) text.text = value;
        }
    }
}
