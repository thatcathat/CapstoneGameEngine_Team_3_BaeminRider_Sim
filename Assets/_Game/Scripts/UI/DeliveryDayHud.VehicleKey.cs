using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The E cue, a card like the skill slots and left of them at the bottom right: the equipped vehicle's name and what
    // E does now (내리기 while riding, 타기 on foot), paler while walking. On a morning when a newly unlocked vehicle was
    // put on by itself it carries a NEW badge for a while and the callout 「새 탈것 ○○ 장착!」 shows once. Only with a
    // vehicle equipped; hidden like the skill slots under pause, settlement, the map or call screen.
    public sealed partial class DeliveryDayHud
    {
        private const float VehicleKeyWidth = 112f, VehicleNewSeconds = 10f;
        private RectTransform vehicleKeySlot, vehicleKeyNew;
        private Image vehicleKeyFace;
        private RawImage vehicleKeyModel;
        private Texture2D vehicleKeyModelFallback;
        private int vehicleKeyModelTier;
        private TMP_Text vehicleKeyName, vehicleKeyAction;
        private float vehicleNewUntil = -1f;
        private bool vehicleAnnounced;

        public bool IsVehicleKeyShown => vehicleKeySlot != null && vehicleKeySlot.gameObject.activeInHierarchy;
        // What the cue says, e.g. "E 오토바이 내리기" (with " NEW" while the badge shows).
        public string VehicleKeyText => IsVehicleKeyShown
            ? $"E {vehicleKeyName.text} {vehicleKeyAction.text}" + (vehicleKeyNew.gameObject.activeSelf ? " NEW" : "") : "";

        private void RefreshVehicleKey()
        {
            if (skillRider == null) skillRider = session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            if (skillRider == null) return;
            bool covered = session.IsPaused || session.IsSettled || session.IsMapOpen || session.IsOrderViewOpen || SceneController.IsLoading;
            bool show = skillRider.EquippedTier > 0 && !covered;
            if (vehicleKeySlot == null)
            {
                if (!show) return;
                BuildVehicleKey();
            }
            vehicleKeySlot.gameObject.SetActive(show);
            if (!show) return;
            if (!vehicleAnnounced && session.AnnouncedVehicleTier > 0 && session.HasDayStarted)
            {
                vehicleAnnounced = true;
                vehicleNewUntil = Time.time + VehicleNewSeconds;
                GrowthCallouts.Show($"새 탈것 {session.VehicleName(session.AnnouncedVehicleTier)} 장착!");
            }
            int skills = 0;
            if (skillSlots != null) foreach (var slot in skillSlots) if (slot.Root.gameObject.activeSelf) skills++;
            vehicleKeySlot.anchoredPosition = GrowthSlotPosition(skills);
            bool riding = skillRider.VehicleOn;
            vehicleKeyFace.color = riding ? CartoonUiStyle.Paper : CartoonUiStyle.SoftPaper;
            SetText(vehicleKeyName, session.VehicleName(skillRider.EquippedTier));
            SetText(vehicleKeyAction, riding ? "내리기" : "타기");
            vehicleKeyName.color = riding ? CartoonUiStyle.Ink : CartoonUiStyle.Muted;
            if (vehicleKeyModel != null)
            {
                int tier = skillRider.EquippedTier;
                if (vehicleKeyModelTier != tier)
                {
                    vehicleKeyModelTier = tier;
                    vehicleKeyModelFallback = Resources.Load<Texture2D>($"DeliveryPrep/Vehicle{tier}");
                }
                vehicleKeyModel.texture = tier == 1 && inlineThumbnail != null ? inlineThumbnail : vehicleKeyModelFallback;
                vehicleKeyModel.enabled = vehicleKeyModel.texture != null;
            }
            vehicleKeyNew.gameObject.SetActive(Time.time < vehicleNewUntil);
        }

        private void BuildVehicleKey()
        {
            var look = CardLook();
            vehicleKeySlot = Panel("VehicleKeySlot", GrowthOverlay(), CartoonUiStyle.Paper, look, true);
            SizeGrowthSlot(vehicleKeySlot, UseVerticalGrowthSlots ? SlotHeight : VehicleKeyWidth);
            vehicleKeyFace = vehicleKeySlot.GetComponent<Image>();
            vehicleKeyFace.raycastTarget = false;
            bool compact = UseVerticalGrowthSlots;
            float width = compact ? SlotHeight : VehicleKeyWidth;
            var keyBadge = compact
                ? Part("KeyBadge", vehicleKeySlot, null, width - 23f, -6f, 26f, 26f, 0f)
                : Part("KeyBadge", vehicleKeySlot, look, -6f, -6f, 30f, 30f, 8f);
            if (compact) DispatchDisc(keyBadge);
            keyBadge.color = CartoonUiStyle.Ink;
            var key = PanelText("Key", keyBadge.transform, compact ? 17f : 22f, true);
            key.color = CartoonUiStyle.Yellow;
            key.alignment = TextAlignmentOptions.Center;
            key.text = "E";
            Stretch(key.rectTransform);
            vehicleKeyName = PanelText("Name", vehicleKeySlot, 21f, false);
            vehicleKeyName.fontStyle = FontStyles.Bold;
            vehicleKeyName.alignment = TextAlignmentOptions.Center;
            TopLeft(vehicleKeyName.rectTransform, 8f, 26f, width - 16f, 30f);
            if (UseVerticalGrowthSlots)
            {
                vehicleKeyName.enabled = false;
                vehicleKeyModel = VehiclePicture("Model", vehicleKeySlot, 0f, 13f, width, 53f, null);
                keyBadge.rectTransform.SetAsLastSibling();
            }
            vehicleKeyAction = PanelText("Action", vehicleKeySlot, 19f, UseVerticalGrowthSlots);
            vehicleKeyAction.alignment = TextAlignmentOptions.Center;
            TopLeft(vehicleKeyAction.rectTransform, 8f, UseVerticalGrowthSlots ? 70f : 60f, width - 16f, 28f);
            var badge = Part("New", vehicleKeySlot, look, compact ? 3f : width - 58f, -14f, 64f, 26f, 8f);
            badge.color = CartoonUiStyle.Coral;
            CartoonUiStyle.Frame(badge, false, 1.5f);
            var word = PanelText("Word", badge.transform, 17f, true);
            word.alignment = TextAlignmentOptions.Center;
            word.text = "NEW";
            Stretch(word.rectTransform);
            vehicleKeyNew = badge.rectTransform;
            vehicleKeyNew.gameObject.SetActive(false);
            vehicleKeySlot.gameObject.SetActive(false);
        }
    }
}
