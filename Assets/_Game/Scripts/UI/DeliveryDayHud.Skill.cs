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
        private const int MaxDots = 2;
        [Header("Growth skill slots (bottom right, 1920×1080 reference pixels)")]
        [Tooltip("The last slot's bottom right corner from the screen's; just above the delivery reward toast (-36, 36, 440×80).")]
        [SerializeField] private Vector2 skillCardOffset = new Vector2(-36f, 132f);
        private RiderMotor skillRider;
        private RectTransform growthOverlay;
        private SkillSlot[] skillSlots;

        private sealed class SkillSlot
        {
            public GrowthNode Skill;
            public RectTransform Root, Fuel, FuelFill;
            public Image Face, Icon;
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
                float right = skillCardOffset.x - (shown - 1 - place++) * (SlotWidth + SlotGap);
                slot.Root.anchoredPosition = new Vector2(right, skillCardOffset.y);
                RefreshSlot(slot);
            }
        }

        private void RefreshSlot(SkillSlot slot)
        {
            var skill = slot.Skill;
            int max = Mathf.Clamp(skillRider.SkillMaxCharges(skill), 1, MaxDots), charges = Mathf.Min(skillRider.SkillCharges(skill), max);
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
            bool timed = active && !jet && seconds > 0f;
            slot.Seconds.gameObject.SetActive(timed);
            if (timed) SetText(slot.Seconds, seconds.ToString("0.0", CultureInfo.InvariantCulture));
            slot.Fuel.gameObject.SetActive(jet);
            if (jet) Fill(slot.FuelFill, fuel);
            slot.Summary = $"{GrowthTree.SkillKey(skill)}키 {GrowthTree.Info(skill).Name} 충전 {charges}/{max}"
                + (timed ? $" {slot.Seconds.text}초" : "") + (jet ? $" 연료 {Mathf.RoundToInt(fuel * 100f)}%" : "");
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
            skillSlots = new SkillSlot[Skills.Length];
            for (int s = 0; s < Skills.Length; s++)
            {
                var slot = new SkillSlot { Skill = Skills[s] };
                slot.Root = Panel("GrowthSkillSlot_" + GrowthTree.SkillKey(Skills[s]), overlay, CartoonUiStyle.Paper, look, true);
                CartoonUiStyle.Box(slot.Root, new Vector2(1f, 0f), skillCardOffset, new Vector2(SlotWidth, SlotHeight));
                slot.Face = slot.Root.GetComponent<Image>();
                slot.Face.raycastTarget = false;
                var keyBadge = Part("KeyBadge", slot.Root, look, -6f, -6f, 30f, 30f, 8f);
                keyBadge.color = CartoonUiStyle.Ink;
                var key = PanelText("Key", keyBadge.transform, 22f, true);
                key.color = CartoonUiStyle.Yellow;
                key.alignment = TextAlignmentOptions.Center;
                key.text = GrowthTree.SkillKey(Skills[s]).ToString();
                Stretch(key.rectTransform);
                slot.Icon = Part("Icon", slot.Root, null, 23f, 12f, 46f, 46f, 0f);
                slot.Icon.sprite = icons != null ? icons.For(Skills[s]) : null;
                slot.Icon.preserveAspect = true;
                var dots = new GameObject("Dots", typeof(RectTransform)).GetComponent<RectTransform>();
                dots.SetParent(slot.Root, false);
                TopLeft(dots, 0f, 0f, SlotWidth, SlotHeight);
                slot.Dots = new Image[MaxDots];
                slot.DotFills = new Image[MaxDots];
                for (int i = 0; i < slot.Dots.Length; i++)
                {
                    slot.Dots[i] = Part("Dot" + i, dots, look, 10f + i * 20f, 66f, 16f, 16f, 8f);
                    slot.Dots[i].color = CartoonUiStyle.SoftPaper;
                    CartoonUiStyle.Frame(slot.Dots[i], false, 1.5f);
                    slot.DotFills[i] = Part("Fill", slot.Dots[i].transform, look, 3f, 3f, 10f, 10f, 5f);
                    slot.DotFills[i].color = CartoonUiStyle.Ink;
                }
                slot.Seconds = PanelText("Seconds", slot.Root, 24f, true);
                slot.Seconds.alignment = TextAlignmentOptions.MidlineRight;
                TopLeft(slot.Seconds.rectTransform, 44f, 60f, 40f, 28f);
                slot.Fuel = Panel("Fuel", slot.Root, CartoonUiStyle.SoftPaper, look, false);
                TopLeft(slot.Fuel, 8f, 86f, SlotWidth - 16f, 9f);
                slot.FuelFill = Bar(slot.Fuel, CartoonUiStyle.Yellow);
                slot.Root.gameObject.SetActive(false);
                skillSlots[s] = slot;
            }
        }

        private void OnDestroy()
        {
            if (growthOverlay != null) Destroy(growthOverlay.gameObject);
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
