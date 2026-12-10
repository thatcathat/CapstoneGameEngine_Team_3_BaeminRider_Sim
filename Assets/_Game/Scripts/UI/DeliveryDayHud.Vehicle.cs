using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    public sealed partial class DeliveryDayHud
    {
        private const float VehicleDetailWidth = 452f, VehicleListLeft = 471f;
        private const float VehicleListWidth = PrepBodyWidth - VehicleListLeft;
        private const float VehiclePitch = 78f, VehicleRowHeight = 66f;
        private RectTransform growthVehicleWindow, vehicleBarFill, vehicleTrack;
        private TMP_Text previewName, previewSpeed, previewDelta, previewFeedback, vehicleNext, vehicleCount;
        private RawImage selectedVehicleImage;
        private Image selectedFootIcon;
        private Button equipPreview;
        private int previewTier = -1, noticedNewTier = -1;
        private float newHighlightAt = -10f;
        private string equipFeedback = "";
        private readonly List<VehicleRow> vehicleRows = new List<VehicleRow>();

        private sealed class VehicleRow
        {
            public Image Face;
            public Image SelectionMark;
            public TMP_Text Name, Requirement, Status, Fresh, Inspect;
            public Image StatePlate, NewPlate;
            public GameObject Lock;
            public Texture Texture;
        }

        public bool IsVehicleWindowOpen => IsGrowthWindowOpen && vehicleTab && growthVehicleWindow != null;

        private void OpenVehiclePreview()
        {
            var settings = session.GrowthSettings;
            if (previewTier < 0 || previewTier >= settings.Vehicles.Count)
                previewTier = Mathf.Clamp(session.TomorrowVehicleTier, 0, settings.Vehicles.Count - 1);
        }

        private void RefreshVehicleWindow()
        {
            if (!IsVehicleWindowOpen) return;
            var run = session.Progress;
            var settings = session.GrowthSettings;
            int equipped = session.TomorrowVehicleTier, unlocked = session.UnlockedVehicleTier, fresh = session.NewVehicleTier;
            if (fresh > 0 && fresh != noticedNewTier)
            {
                noticedNewTier = fresh;
                newHighlightAt = Time.unscaledTime;
                if (fresh == equipped) equipFeedback = $"{session.VehicleName(fresh)} 해금 · 자동 장착됐어요";
            }

            if (unlocked + 1 < settings.Vehicles.Count)
            {
                var next = settings.VehicleAt(unlocked + 1);
                long remaining = System.Math.Max(0L, next.stars - run.Stars);
                SetText(vehicleNext, $"{next.name}까지 별 {remaining:N0}개 남음");
                SetText(vehicleCount, $"{run.Stars:N0} / {next.stars:N0}");
                vehicleCount.gameObject.SetActive(true);
                vehicleTrack.gameObject.SetActive(true);
                Fill(vehicleBarFill, Mathf.Clamp01(run.Stars / (float)Mathf.Max(1, next.stars)));
            }
            else
            {
                SetText(vehicleNext, "모든 탈것 해금 완료");
                vehicleCount.gameObject.SetActive(false);
                vehicleTrack.gameObject.SetActive(false);
            }

            for (int tier = 0; tier < vehicleRows.Count; tier++)
            {
                var vehicle = settings.VehicleAt(tier);
                var row = vehicleRows[tier];
                bool foot = tier == 0, locked = tier > unlocked, current = tier == equipped, selected = tier == previewTier;
                SetText(row.Name, $"{(foot ? "도보" : vehicle.name)}  ·  {session.VehicleSpeed(tier):0.#} m/s");
                SetText(row.Requirement, foot ? "E로 내리면 도보 속도 적용" : $"누적 별 {vehicle.stars:N0}개로 해금");
                SetText(row.Status, foot ? (current ? "도보 출발" : "기본 이동") : current ? "장착 중" :
                    locked ? $"별 {System.Math.Max(0L, vehicle.stars - run.Stars):N0}개 더 필요" : "해금됨");
                row.Face.color = selected ? new Color32(209, 241, 224, 255) : CartoonUiStyle.Paper;
                row.Inspect.gameObject.SetActive(selected);
                row.SelectionMark.color = selected ? DispatchInk : Color.clear;
                row.Status.color = current ? new Color32(111, 73, 15, 255) : locked ? CartoonUiStyle.Muted : DispatchInk;
                row.StatePlate.color = current ? new Color32(247, 226, 162, 255) : Color.clear;
                row.Lock.SetActive(locked);
                if (locked)
                {
                    float lockX = Mathf.Clamp(182f - row.Status.GetPreferredValues().x - 19f, 6f, 158f);
                    TopLeft((RectTransform)row.Lock.transform, lockX, 5f, 13f, 13f);
                }
                row.NewPlate.gameObject.SetActive(!foot && tier == fresh);
            }

            bool valid = previewTier >= 0 && previewTier < settings.Vehicles.Count;
            if (!valid)
            {
                SetText(previewName, "미리 볼 탈것이 없어요");
                equipPreview.interactable = false;
                return;
            }
            var chosen = settings.VehicleAt(previewTier);
            float speed = session.VehicleSpeed(previewTier);
            float difference = speed - session.VehicleSpeed(equipped);
            bool walking = previewTier == 0, worn = previewTier == equipped, closed = previewTier > unlocked;
            SetText(previewName, walking ? "도보" : chosen.name);
            SetText(previewSpeed, $"{speed:0.#} m/s  ·  {(walking ? "도보 기본속도" : "기본 최고속도")}");
            SetText(previewDelta, walking ? "E로 내리면 도보 속도가 적용돼요" : worn ? "내일 아침 이 탈것으로 출발해요"
                : $"{(equipped > 0 ? $"장착 중인 {session.VehicleName(equipped)}" : "도보")} 대비 {difference:+0.#;-0.#;0} m/s");
            SetText(previewFeedback, walking ? (worn ? "내일은 도보로 출발해요" : "장착한 탈것은 그대로 유지돼요") : equipFeedback);
            selectedVehicleImage.texture = vehicleRows[previewTier].Texture;
            selectedVehicleImage.enabled = selectedVehicleImage.texture != null;
            selectedFootIcon.enabled = walking && selectedVehicleImage.texture == null && selectedFootIcon.sprite != null;
            equipPreview.gameObject.SetActive(!walking);
            equipPreview.interactable = !walking && !worn && session.CanEquipVehicle(previewTier);
            SetLabel(equipPreview, worn ? "장착 중" : closed ? $"별 {System.Math.Max(0L, chosen.stars - run.Stars):N0}개 더 필요" : "장착하기");
            DispatchAction(equipPreview, equipPreview.interactable, equipPreview.interactable ? DispatchMint
                : worn ? new Color32(124, 83, 18, 255) : CartoonUiStyle.Muted);
        }

        private void SelectVehiclePreview(int tier)
        {
            previewTier = tier;
            RefreshVehicleWindow();
        }

        private void EquipSelectedPreview()
        {
            if (!IsVehicleWindowOpen || previewTier == session.TomorrowVehicleTier) return;
            if (!session.TryEquipVehicle(previewTier)) return;
            string name = session.VehicleName(previewTier);
            equipFeedback = $"내일은 {name}{VehicleInstrument(name)} 출발해요";
            RefreshGrowthWindow();
        }

        private static string VehicleInstrument(string name)
        {
            if (string.IsNullOrEmpty(name)) return "로";
            int jong = name[name.Length - 1] - 0xac00;
            return jong >= 0 && jong <= 11171 && jong % 28 != 0 && jong % 28 != 8 ? "으로" : "로";
        }

        private void AnimateVehicleNewTag()
        {
            if (!IsVehicleWindowOpen || noticedNewTier < 1 || noticedNewTier >= vehicleRows.Count) return;
            var row = vehicleRows[noticedNewTier];
            float age = Time.unscaledTime - newHighlightAt;
            row.Fresh.color = Color.Lerp(new Color32(158, 81, 20, 255), DispatchInk, Mathf.Clamp01(age / .7f));
        }

        private void BuildVehicleWindow()
        {
            var look = CardLook();
            growthVehicleWindow = PrepBody("GrowthVehicleWindow");
            var detail = Panel("SelectedVehicle", growthVehicleWindow, Color.clear, null, false);
            detail.GetComponent<Image>().raycastTarget = false;
            LedgerRule(growthVehicleWindow, VehicleListLeft - 10f, 7f, 1f, PrepBodyHeight - 14f);
            TopLeft(detail, 0f, 0f, VehicleDetailWidth, PrepBodyHeight);
            var eyebrow = PrepText("PreviewHeading", detail, 16f, true, 16f, 8f, 420f, 26f);
            eyebrow.text = "배달 장비 확인서";
            eyebrow.color = CartoonUiStyle.Muted;
            var art = Part("PreviewPaper", detail, null, 16f, 43f, 420f, 160f, 0f);
            art.color = Color.clear;
            LedgerRule(detail, 16f, 35f, 420f);
            for (int i = 0; i < 25; i++)
                Part("ProofTicks", art.transform, null, 29f + i * 15f, 151f - (i % 5 == 0 ? 6f : 0f),
                    1f, i % 5 == 0 ? 12f : 6f, 0f).color = QuietRule;
            selectedVehicleImage = VehiclePicture("PreviewModel", art.transform, 42f, -2f, 336f, 157f, null);
            var icons = GrowthIconSet.Load();
            selectedFootIcon = Part("WalkIcon", art.transform, null, 156f, 26f, 108f, 108f, 0f);
            selectedFootIcon.sprite = icons != null ? icons.For(GrowthNode.FastFeet) : null;
            selectedFootIcon.preserveAspect = true;
            selectedFootIcon.enabled = false;
            previewName = PrepText("Name", detail, 27f, true, 16f, 212f, 420f, 35f);
            previewSpeed = PrepText("BaseSpeed", detail, 21f, true, 16f, 249f, 420f, 30f);
            previewDelta = PrepText("SpeedDifference", detail, 17f, false, 16f, 282f, 420f, 26f);
            previewFeedback = PrepText("EquipFeedback", detail, 15f, false, 16f, 321f, 420f, 29f);
            previewFeedback.color = new Color32(34, 101, 81, 255);
            equipPreview = PrepButton("EquipSelectedVehicle", detail, look, 16f, 369f, 420f, 42f, "장착하기");
            LedgerRule(detail, 16f, 360f, 420f);
            equipPreview.onClick.AddListener(EquipSelectedPreview);

            var settings = session.GrowthSettings;
            vehicleRows.Clear();
            for (int tier = 0; tier < settings.Vehicles.Count; tier++)
            {
                int index = tier;
                var card = PanelButton("Vehicle" + tier, growthVehicleWindow, look);
                Unframe(card.image);
                card.image.sprite = null;
                var hover = card.colors;
                hover.highlightedColor = new Color(.98f, .94f, .84f);
                hover.selectedColor = new Color(.97f, .94f, .84f);
                hover.pressedColor = new Color(.94f, .88f, .74f);
                card.colors = hover;
                var mark = Part("SelectedRoute", card.transform, null, 0f, 0f, 5f, VehicleRowHeight, 0f);
                LedgerRule(card.transform, 12f, VehicleRowHeight - 1f, VehicleListWidth - 30f);
                var placeholder = card.GetComponentInChildren<TMP_Text>();
                if (placeholder != null) placeholder.gameObject.SetActive(false);
                TopLeft((RectTransform)card.transform, VehicleListLeft + 3f, 3f + tier * VehiclePitch, VehicleListWidth - 6f, VehicleRowHeight);
                card.onClick.AddListener(() => SelectVehiclePreview(index));
                var row = new VehicleRow { Face = card.image, SelectionMark = mark,
                    Texture = Resources.Load<Texture2D>($"DeliveryPrep/Vehicle{tier}") };
                if (tier == 0 && row.Texture == null)
                {
                    var foot = Part("WalkIcon", card.transform, null, 41f, 10f, 46f, 46f, 0f);
                    foot.sprite = selectedFootIcon.sprite;
                    foot.preserveAspect = true;
                    foot.enabled = foot.sprite != null;
                }
                else VehiclePicture("Model", card.transform, 11f, 5f, 106f, 56f, row.Texture);
                row.Name = PrepText("Name", card.transform, 18f, true, 120f, 5f, 350f, 27f);
                row.Requirement = PrepText("Requirement", card.transform, 15f, false, 120f, 36f, 350f, 23f);
                row.Requirement.color = CartoonUiStyle.Muted;
                row.StatePlate = Part("StatePlate", card.transform, look, VehicleListWidth - 212f, 34f, 190f, 24f, 7f);
                row.StatePlate.color = Color.clear;
                row.Status = PrepText("State", row.StatePlate.transform, 14f, true, 23f, 0f, 158f, 24f);
                row.Status.alignment = TextAlignmentOptions.MidlineRight;
                row.Lock = PaperLock(row.StatePlate.transform, 39f, 5f, 13f, CartoonUiStyle.Muted, PrepMutedPaper);
                row.Inspect = PrepText("InspectState", card.transform, 13f, true, VehicleListWidth - 134f, 6f, 105f, 21f);
                row.Inspect.text = "미리보기";
                row.Inspect.alignment = TextAlignmentOptions.MidlineRight;
                row.Inspect.color = DispatchInk;
                row.NewPlate = Part("NewBadge", card.transform, null, VehicleListWidth - 245f, 5f, 105f, 22f, 0f);
                row.NewPlate.color = Color.clear;
                var spot = Part("FreshInk", row.NewPlate.transform, null, 2f, 7f, 7f, 7f, 0f);
                DispatchDisc(spot);
                spot.color = DispatchInk;
                row.NewPlate.sprite = null;
                row.Fresh = PrepText("New", row.NewPlate.transform, 13f, true, 12f, 0f, 92f, 22f);
                row.Fresh.alignment = TextAlignmentOptions.Center;
                row.Fresh.text = "NEW · 첫 해금";
                vehicleRows.Add(row);
            }
            var walkRule = Part("WalkDivider", growthVehicleWindow, null, VehicleListLeft + 13f, 75f, VehicleListWidth - 26f, 1f, 0f);
            walkRule.color = new Color32(182, 182, 166, 255);
            float progressTop = vehicleRows.Count * VehiclePitch + 6f;
            var progress = Panel("VehicleUnlockProgress", growthVehicleWindow, Color.clear, null, false);
            progress.GetComponent<Image>().raycastTarget = false;
            TopLeft(progress, VehicleListLeft, progressTop, VehicleListWidth, 106f);
            vehicleNext = PrepText("Next", progress, 17f, true, 12f, 5f, VehicleListWidth - 165f, 27f);
            vehicleCount = PrepText("ProgressCount", progress, 17f, true, VehicleListWidth - 145f, 5f, 130f, 27f);
            vehicleCount.alignment = TextAlignmentOptions.MidlineRight;
            vehicleCount.color = DispatchInk;
            const float trackWidth = VehicleListWidth - 26f;
            var track = Part("NextBar", progress, null, 13f, 39f, trackWidth, 11f, 0f);
            track.color = new Color32(227, 222, 200, 255);
            vehicleTrack = track.rectTransform;
            vehicleBarFill = Bar(vehicleTrack, DispatchMint);
            for (int i = 1; i < 10; i++)
                Part("LedgerTick", vehicleTrack, null, i * trackWidth / 10f - 1f, 0f, 2f, 11f, 0f).color = CartoonUiStyle.Paper;
            var rule = PrepText("UnlockRule", progress, 15f, false, 12f, 64f, VehicleListWidth - 24f, 34f);
            rule.text = "누적 별로 해금 · 특성 포인트를 사용해도 줄지 않아요";
            rule.color = CartoonUiStyle.Muted;

            growthVehicleWindow.gameObject.SetActive(false);
        }

        private static RawImage VehiclePicture(string name, Transform parent, float x, float y, float w, float h, Texture picture)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            image.transform.SetParent(parent, false);
            TopLeft(image.rectTransform, x + w * .5f - h * .8f, y, h * 1.6f, h);
            image.texture = picture;
            image.raycastTarget = false;
            image.enabled = picture != null;
            return image;
        }


    }
}
