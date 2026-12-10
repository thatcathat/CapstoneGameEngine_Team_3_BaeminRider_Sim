using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // In-game growth cues (growth plan v1, sections 7 and 11): the ★ Q card at the bottom right with its charge, time or
    // fuel, and the ◆ break-free prompt with its press count while a monkey, dog or dinosaur holds the rider. Built at
    // runtime from text and plain boxes in the HUD's paper/ink/mint/yellow look, like the tree window.
    public sealed partial class DeliveryDayHud
    {
        private const float SkillCardWidth = 340f, SkillCardHeight = 100f, SkillTextLeft = 98f, SkillTextWidth = 226f;
        [Header("Growth Q card (bottom right, 1920×1080 reference pixels)")]
        [Tooltip("From the bottom right corner; just above the delivery reward toast (-36, 36, 440×80).")]
        [SerializeField] private Vector2 skillCardOffset = new Vector2(-36f, 132f);
        private RiderMotor skillRider;
        private RectTransform skillRoot, skillCard, skillBar, skillBarFill, breakFreeCard;
        private Image skillCardFace, skillKey;
        private TMP_Text skillName, skillState, skillKeyLabel, breakFreeTitle;
        private readonly RectTransform[] fuelFills = new RectTransform[3];
        private RectTransform[] breakFreePips = System.Array.Empty<RectTransform>();
        private Image[] breakFreePipFaces = System.Array.Empty<Image>();

        public bool IsSkillCardShown => skillCard != null && skillCard.gameObject.activeInHierarchy;
        public string SkillCardText => skillName != null ? skillName.text + " / " + skillState.text : "";
        public bool IsBreakFreeShown => breakFreeCard != null && breakFreeCard.gameObject.activeInHierarchy;
        public string BreakFreeText => breakFreeTitle != null ? breakFreeTitle.text : "";

        private void RefreshSkillHud()
        {
            if (skillRider == null)
            {
                skillRider = session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
                if (skillRider == null) return;
            }
            // Like the situation HUD's cues: hidden under pause, settlement, the map or call screen and the held-up phone.
            bool covered = session.IsPaused || session.IsSettled || session.IsMapOpen || session.IsOrderViewOpen || SceneController.IsLoading;
            // The deepest skill the build has (Task 4 draws all three; this card shows one until then).
            GrowthNode? star = null;
            foreach (var skill in RiderMotor.Skills) if (skillRider.SkillMaxCharges(skill) > 0) star = skill;
            bool showStar = star != null && !covered, showBreak = skillRider.CanBreakFree && !covered;
            if (skillRoot == null)
            {
                if (!showStar && !showBreak) return;
                BuildSkillHud();
            }
            skillCard.gameObject.SetActive(showStar);
            breakFreeCard.gameObject.SetActive(showBreak);
            if (showStar) RefreshStarCard(star.Value);
            if (showBreak) RefreshBreakFree();
        }

        private void RefreshStarCard(GrowthNode star)
        {
            bool jetpack = star == GrowthNode.Jetpack;
            bool active = skillRider.IsSkillActive(star);
            int charges = skillRider.SkillCharges(star), key = GrowthTree.SkillKey(star);
            bool ready = charges > 0 || jetpack && skillRider.JetChargeFuel01 > 0f;
            SetText(skillName, GrowthTree.Info(star).Name);
            SetText(skillKeyLabel, key.ToString());
            string state = active ? $"{skillRider.SkillSecondsLeft(star):0.0}초 남음"
                : ready ? $"준비됨 · {key} ({charges}/{skillRider.SkillMaxCharges(star)})" : "음식을 받으면 충전";
            SetText(skillState, state);
            skillCardFace.color = active ? CartoonUiStyle.Mint : CartoonUiStyle.Paper;
            skillKey.color = active || ready ? CartoonUiStyle.Yellow : CartoonUiStyle.SoftPaper;
            skillBar.gameObject.SetActive(!jetpack && active);
            if (!jetpack && active) Fill(skillBarFill, skillRider.SkillSecondsLeft(star) / Mathf.Max(0.01f, session.Growth.SkillSeconds(star)));
            for (int i = 0; i < fuelFills.Length; i++)
            {
                fuelFills[i].parent.gameObject.SetActive(jetpack && i == 0);
                if (jetpack && i == 0) Fill(fuelFills[i], skillRider.JetChargeFuel01);
            }
        }

        private void RefreshBreakFree()
        {
            int needed = skillRider.BreakFreeNeeded, count = skillRider.BreakFreeCount;
            if (breakFreePips.Length != needed) BuildBreakFreePips(needed);
            SetText(breakFreeTitle, $"A/D 연타로 빠져나오기!  {count}/{needed}");
            for (int i = 0; i < breakFreePipFaces.Length; i++) breakFreePipFaces[i].color = i < count ? CartoonUiStyle.Mint : CartoonUiStyle.Paper;
        }

        // Its own screen overlay with the situation HUD's scaling (1920×1080, by height), one step above it; the pause
        // receipt and comic effects stay on top.
        private void BuildSkillHud()
        {
            var card = settlementPanel.transform.Find("Card");
            var look = card != null ? card.GetComponent<Image>() : null;
            var root = new GameObject("GrowthSkillHud", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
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
            skillRoot = (RectTransform)root.transform;

            skillCard = Panel("GrowthStarCard", skillRoot, CartoonUiStyle.Paper, look, true);
            CartoonUiStyle.Box(skillCard, new Vector2(1f, 0f), skillCardOffset, new Vector2(SkillCardWidth, SkillCardHeight));
            skillCardFace = skillCard.GetComponent<Image>();
            skillCardFace.raycastTarget = false;
            var key = Panel("Key", skillCard, CartoonUiStyle.Yellow, look, false);
            TopLeft(key, 16f, 16f, 68f, 68f);
            skillKey = key.GetComponent<Image>();
            skillKey.raycastTarget = false;
            skillKeyLabel = PanelText("Key", key, 40f, true);
            skillKeyLabel.alignment = TextAlignmentOptions.Center;
            Stretch(skillKeyLabel.rectTransform);
            skillName = PanelText("Name", skillCard, 24f, true);
            TopLeft(skillName.rectTransform, SkillTextLeft, 10f, SkillTextWidth, 34f);
            skillState = PanelText("State", skillCard, 17f, false);
            skillState.color = CartoonUiStyle.Muted;
            TopLeft(skillState.rectTransform, SkillTextLeft, 42f, SkillTextWidth, 26f);
            skillBar = Panel("Time", skillCard, CartoonUiStyle.SoftPaper, look, false);
            TopLeft(skillBar, SkillTextLeft, 74f, SkillTextWidth, 14f);
            skillBarFill = Bar(skillBar, CartoonUiStyle.Yellow);
            for (int i = 0; i < fuelFills.Length; i++)
            {
                var cell = Panel("Fuel" + i, skillCard, CartoonUiStyle.SoftPaper, look, false);
                TopLeft(cell, SkillTextLeft + i * 76f, 72f, 70f, 16f);
                // Yellow like the ★ time bar: the card itself turns mint while the jetpack burns.
                fuelFills[i] = Bar(cell, CartoonUiStyle.Yellow);
            }

            breakFreeCard = Panel("GrowthBreakFree", skillRoot, CartoonUiStyle.Paper, look, true);
            // Above the team's escape cues (RiderPhone.SituationHud: bottom 138, up to two stacked 96 apart, 82 high) so a
            // monkey carry shows both the team's A/D cue and this count without overlap (12/10 capture).
            CartoonUiStyle.Box(breakFreeCard, new Vector2(0.5f, 0f), new Vector2(0f, 332f), new Vector2(440f, 92f));
            breakFreeCard.GetComponent<Image>().raycastTarget = false;
            breakFreeTitle = PanelText("Title", breakFreeCard, 26f, true);
            breakFreeTitle.alignment = TextAlignmentOptions.Center;
            TopLeft(breakFreeTitle.rectTransform, 16f, 8f, 408f, 40f);
        }

        private void BuildBreakFreePips(int count)
        {
            foreach (var pip in breakFreePips) if (pip != null) Destroy(pip.gameObject);
            breakFreePips = new RectTransform[count];
            breakFreePipFaces = new Image[count];
            float width = Mathf.Min(60f, (408f - (count - 1) * 8f) / count), left = (440f - (count * width + (count - 1) * 8f)) * 0.5f;
            var look = skillKey;
            for (int i = 0; i < count; i++)
            {
                breakFreePips[i] = Panel("Press" + i, breakFreeCard, CartoonUiStyle.Paper, look, false);
                TopLeft(breakFreePips[i], left + i * (width + 8f), 56f, width, 20f);
                breakFreePipFaces[i] = breakFreePips[i].GetComponent<Image>();
                breakFreePipFaces[i].raycastTarget = false;
            }
        }

        private void OnDestroy()
        {
            if (skillRoot != null) Destroy(skillRoot.gameObject);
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
