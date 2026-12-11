using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    public sealed partial class DeliveryDayHud
    {
        private const float VehicleDetailWidth = 452f, VehicleListLeft = 471f;
        private const float VehicleListWidth = PrepBodyWidth - VehicleListLeft;
        private const float VehiclePitch = 78f, VehicleRowHeight = 66f;
        private const float VehicleActionCenter = VehicleListWidth - 93f;
        private static readonly Color VehicleCardStroke = new Color32(109, 127, 114, 255);
        private RectTransform growthVehicleWindow, vehicleBarFill, vehicleTrack;
        private RectTransform previewInfoContent;
        private TMP_Text previewName, previewSpeed, previewDelta, previewFeedback, vehicleNext, vehicleCount;
        private RawImage selectedVehicleImage;
        private const int VehiclePreviewLayer = 31;
        private static readonly int PreviewIdleState = Animator.StringToHash("Base Layer.Idle");
        private static readonly Vector3 VehiclePreviewOrigin = new Vector3(0f, -256f, 0f);
        private Camera vehiclePreviewCamera;
        private Shader riderPreviewShader;
        private RawImage inlineListImage;
        private RenderTexture inlineThumbnail;
        private bool inlineThumbnailAttempted;
        private Transform vehicleTurntable;
        private RenderTexture vehiclePreviewTexture;
        private readonly List<Object> vehiclePreviewAssets = new List<Object>();
        private int turntableTier = -1;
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
            public Button Select;
            public GameObject Check;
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
                if (row.Requirement != null) SetText(row.Requirement, foot ? "E로 내리면 도보 속도 적용" : $"누적 별 {vehicle.stars:N0}개로 해금");
                row.NewPlate.gameObject.SetActive(!foot && tier == fresh);
                if (useCompactGrowthHeader)
                {
                    row.Face.color = current ? new Color32(183, 233, 211, 255)
                        : selected ? new Color32(219, 242, 228, 255) : CartoonUiStyle.Paper;
                    row.StatePlate.gameObject.SetActive(locked);
                    row.Select.gameObject.SetActive(!locked);
                    row.Select.interactable = !current && session.CanEquipVehicle(tier);
                    row.Select.image.color = current ? CartoonUiStyle.Yellow
                        : row.Select.interactable ? DispatchMint : PrepMutedPaper;
                    SetLabel(row.Select, current ? "선택 중" : "선택");
                    row.Check.SetActive(current);
                    var label = row.Select.GetComponentInChildren<TMP_Text>();
                    float labelWidth = Mathf.Ceil(label.GetPreferredValues(label.text).x) + 2f;
                    float checkSpace = current ? 22f : 0f;
                    float labelLeft = (142f - labelWidth - checkSpace) * 0.5f;
                    TopLeft(label.rectTransform, labelLeft + checkSpace, 0f, labelWidth, 36f);
                    if (current) TopLeft((RectTransform)row.Check.transform, labelLeft, 10f, 17f, 16f);
                }
                if (!useCompactGrowthHeader) SetText(row.Status, foot ? (current ? "도보 출발" : "기본 이동") : current ? "장착 중" :
                    locked ? $"별 {System.Math.Max(0L, vehicle.stars - run.Stars):N0}개 더 필요" : "해금됨");
                if (!useCompactGrowthHeader)
                {
                    row.Face.color = selected ? new Color32(209, 241, 224, 255) : CartoonUiStyle.Paper;
                    row.Inspect.gameObject.SetActive(selected);
                    row.SelectionMark.color = selected ? DispatchInk : Color.clear;
                    row.Status.color = current ? new Color32(111, 73, 15, 255) : locked ? CartoonUiStyle.Muted : DispatchInk;
                    row.StatePlate.color = current ? new Color32(247, 226, 162, 255) : Color.clear;
                }
                row.Lock.SetActive(locked);
                if (locked)
                {
                    if (useCompactGrowthHeader)
                    {
                        SetText(row.Status, $"별 {System.Math.Max(0L, vehicle.stars - run.Stars):N0}개 더 필요");
                        float textWidth = Mathf.Ceil(row.Status.GetPreferredValues(row.Status.text).x) + 2f;
                        float badgeWidth = textWidth + 38f;
                        TopLeft(row.StatePlate.rectTransform, VehicleActionCenter - badgeWidth * 0.5f, 21f, badgeWidth, 24f);
                        TopLeft(row.Status.rectTransform, 29f, 0f, textWidth, 24f);
                    }
                    else
                    {
                        float lockX = Mathf.Clamp(182f - row.Status.GetPreferredValues().x - 19f, 6f, 158f);
                        TopLeft((RectTransform)row.Lock.transform, lockX, 5f, 13f, 13f);
                    }
                }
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
            SetText(previewFeedback, walking ? (worn
                ? (useCompactGrowthHeader ? string.Empty : "내일은 도보로 출발해요")
                : "장착한 탈것은 그대로 유지돼요") : equipFeedback);
            if (previewInfoContent != null)
            {
                bool hasFeedback = !string.IsNullOrEmpty(previewFeedback.text);
                previewFeedback.gameObject.SetActive(hasFeedback);
                float height = hasFeedback ? 128f : 101f;
                TopLeft(previewInfoContent, 16f, (147f - height) * 0.5f, 388f, height);
            }
            if (useCompactGrowthHeader) EnsureVehicleTurntable(previewTier);
            selectedVehicleImage.texture = vehiclePreviewTexture != null
                ? vehiclePreviewTexture : vehicleRows[previewTier].Texture;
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

        private static void StyleVehicleCapsule(Image image, Image look, float radius)
        {
            Round(image, look, radius);
            Unframe(image);
            foreach (var shadow in image.GetComponents<Shadow>())
            {
                if (shadow.GetType() != typeof(Shadow)) continue;
                shadow.effectColor = new Color32(58, 75, 65, 49);
                shadow.effectDistance = new Vector2(0f, -2.2f);
                shadow.enabled = true;
                break;
            }
            var outline = image.GetComponent<Outline>();
            outline.effectColor = VehicleCardStroke;
            outline.effectDistance = Vector2.one * 1.6f;
            outline.enabled = true;
        }

        private static GameObject BuildVehicleLock(Image badge, Image look)
        {
            Color ink = new Color32(85, 103, 91, 255);
            var icon = Part("LockIcon", badge.transform, null, 9f, 4f, 14f, 16f, 0f);
            icon.color = Color.clear;
            Part("Shackle", icon.transform, look, 2.5f, 0f, 9f, 10f, 4.5f).color = ink;
            Part("ShackleOpening", icon.transform, look, 4.2f, 1.7f, 5.6f, 8f, 2.8f).color = PrepMutedPaper;
            Part("LockBody", icon.transform, look, 0f, 6f, 14f, 10f, 2.5f).color = ink;
            Part("Keyhole", icon.transform, look, 6f, 9f, 2f, 4f, 1f).color = PrepMutedPaper;
            return icon.gameObject;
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
            var art = Part("PreviewPaper", detail, useCompactGrowthHeader ? look : null, 16f, 43f, 420f, 160f, 14f);
            art.color = useCompactGrowthHeader ? PrepInsetPaper : Color.clear;
            if (!useCompactGrowthHeader)
            {
                LedgerRule(detail, 16f, 35f, 420f);
                for (int i = 0; i < 25; i++)
                    Part("ProofTicks", art.transform, null, 29f + i * 15f, 151f - (i % 5 == 0 ? 6f : 0f),
                        1f, i % 5 == 0 ? 12f : 6f, 0f).color = QuietRule;
            }
            selectedVehicleImage = VehiclePicture("PreviewModel", art.transform, 42f,
                useCompactGrowthHeader ? 7f : -2f, 336f, useCompactGrowthHeader ? 146f : 157f, null);
            var icons = GrowthIconSet.Load();
            selectedFootIcon = Part("WalkIcon", art.transform, null, 156f, 26f, 108f, 108f, 0f);
            selectedFootIcon.sprite = icons != null ? icons.For(GrowthNode.FastFeet) : null;
            selectedFootIcon.preserveAspect = true;
            selectedFootIcon.enabled = false;
            if (useCompactGrowthHeader)
            {
                var info = Part("VehicleInformation", detail, look, 16f, 213f, 420f, 147f, 14f);
                info.color = CartoonUiStyle.Paper;
                var outline = info.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color32(186, 185, 166, 255);
                outline.effectDistance = Vector2.one;
                previewInfoContent = new GameObject("InformationContent", typeof(RectTransform)).GetComponent<RectTransform>();
                previewInfoContent.SetParent(info.transform, false);
                previewName = PrepText("Name", previewInfoContent, 25f, true, 0f, 0f, 388f, 32f);
                previewSpeed = PrepText("BaseSpeed", previewInfoContent, 20f, true, 0f, 35f, 388f, 26f);
                LedgerRule(previewInfoContent, 0f, 68f, 388f);
                previewDelta = PrepText("SpeedDifference", previewInfoContent, 17f, false, 0f, 76f, 388f, 25f);
                previewFeedback = PrepText("EquipFeedback", previewInfoContent, 15f, false, 0f, 104f, 388f, 24f);
            }
            else
            {
                previewName = PrepText("Name", detail, 27f, true, 16f, 212f, 420f, 35f);
                previewSpeed = PrepText("BaseSpeed", detail, 21f, true, 16f, 249f, 420f, 30f);
                previewDelta = PrepText("SpeedDifference", detail, 17f, false, 16f, 282f, 420f, 26f);
                previewFeedback = PrepText("EquipFeedback", detail, 15f, false, 16f, 321f, 420f, 29f);
                LedgerRule(detail, 16f, 360f, 420f);
            }
            previewFeedback.color = new Color32(34, 101, 81, 255);
            equipPreview = PrepButton("EquipSelectedVehicle", detail, look, 16f, 369f, 420f, 42f, "장착하기");
            ActionShape(equipPreview, look);
            equipPreview.onClick.AddListener(EquipSelectedPreview);

            var settings = session.GrowthSettings;
            vehicleRows.Clear();
            for (int tier = 0; tier < settings.Vehicles.Count; tier++)
            {
                int index = tier;
                var card = PanelButton("Vehicle" + tier, growthVehicleWindow, look);
                CartoonButtonFeedback.Configure(card, CartoonButtonFeedback.Style.Legacy);
                if (useCompactGrowthHeader)
                {
                    StyleVehicleCapsule(card.image, look, 15f);
                }
                else
                {
                    Unframe(card.image);
                    card.image.sprite = null;
                }
                var hover = card.colors;
                hover.highlightedColor = new Color(.98f, .94f, .84f);
                hover.selectedColor = new Color(.97f, .94f, .84f);
                hover.pressedColor = new Color(.94f, .88f, .74f);
                card.colors = hover;
                Image mark = null;
                if (!useCompactGrowthHeader)
                {
                    mark = Part("SelectedRoute", card.transform, null, 0f, 0f, 5f, VehicleRowHeight, 0f);
                    LedgerRule(card.transform, 12f, VehicleRowHeight - 1f, VehicleListWidth - 30f);
                }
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
                else
                {
                    var picture = VehiclePicture("Model", card.transform, 11f, 5f, 106f, 56f, row.Texture);
                    if (useCompactGrowthHeader && tier == 1) inlineListImage = picture;
                }
                row.Name = PrepText("Name", card.transform, 18f, true, 120f,
                    useCompactGrowthHeader ? (VehicleRowHeight - 27f) * 0.5f : 5f, 350f, 27f);
                if (useCompactGrowthHeader)
                    row.Name.alignment = TextAlignmentOptions.MidlineLeft;
                else
                {
                    row.Requirement = PrepText("Requirement", card.transform, 15f, false, 120f, 36f, 350f, 23f);
                    row.Requirement.color = CartoonUiStyle.Muted;
                }
                row.StatePlate = Part("StatePlate", card.transform, look, VehicleListWidth - 212f,
                    useCompactGrowthHeader ? 21f : 34f, 190f, 24f, 10f);
                row.StatePlate.color = useCompactGrowthHeader ? PrepMutedPaper : Color.clear;
                row.Status = PrepText("State", row.StatePlate.transform, 14f, true, 23f, 0f, 158f, 24f);
                row.Status.alignment = TextAlignmentOptions.MidlineRight;
                row.Lock = useCompactGrowthHeader
                    ? BuildVehicleLock(row.StatePlate, look)
                    : PaperLock(row.StatePlate.transform, 39f, 5f, 13f, CartoonUiStyle.Muted, PrepMutedPaper);
                if (useCompactGrowthHeader)
                {
                    row.Status.alignment = TextAlignmentOptions.Center;
                    row.Status.textWrappingMode = TextWrappingModes.NoWrap;
                }
                if (useCompactGrowthHeader)
                {
                    row.Select = PrepButton("Select", card.transform, look, VehicleListWidth - 164f, 15f, 142f, 36f, "선택");
                    StyleVehicleCapsule(row.Select.image, look, 18f);
                    row.Select.GetComponentInChildren<TMP_Text>().textWrappingMode = TextWrappingModes.NoWrap;
                    var check = Part("SelectedCheck", row.Select.transform, null, 15f, 10f, 17f, 16f, 0f);
                    check.color = Color.clear;
                    Segment(check.rectTransform, new Vector2(2f, 8f), new Vector2(6f, 12f), 2.4f).color = DispatchInk;
                    Segment(check.rectTransform, new Vector2(6f, 12f), new Vector2(15f, 3f), 2.4f).color = DispatchInk;
                    row.Check = check.gameObject;
                    row.Select.onClick.AddListener(() =>
                    {
                        SelectVehiclePreview(index);
                        EquipSelectedPreview();
                    });
                }
                else
                {
                    row.Inspect = PrepText("InspectState", card.transform, 13f, true, VehicleListWidth - 134f, 6f, 105f, 21f);
                    row.Inspect.text = "미리보기";
                    row.Inspect.alignment = TextAlignmentOptions.MidlineRight;
                    row.Inspect.color = DispatchInk;
                }
                if (useCompactGrowthHeader)
                {
                    row.NewPlate = Part("NewBadge", card.transform, look, 23f, -9f, 46f, 18f, 9f);
                    row.NewPlate.color = CartoonUiStyle.Yellow;
                    CartoonUiStyle.Frame(row.NewPlate, false, 0.9f);
                    row.Fresh = PrepText("New", row.NewPlate.transform, 12f, true, 0f, 0f, 46f, 18f);
                    row.Fresh.text = "NEW";
                }
                else
                {
                    row.NewPlate = Part("NewBadge", card.transform, null, VehicleListWidth - 245f, 5f, 105f, 22f, 0f);
                    row.NewPlate.color = Color.clear;
                    var spot = Part("FreshInk", row.NewPlate.transform, null, 2f, 7f, 7f, 7f, 0f);
                    DispatchDisc(spot);
                    spot.color = DispatchInk;
                    row.Fresh = PrepText("New", row.NewPlate.transform, 13f, true, 12f, 0f, 92f, 22f);
                    row.Fresh.text = "NEW · 첫 해금";
                }
                row.Fresh.alignment = TextAlignmentOptions.Center;
                row.NewPlate.gameObject.SetActive(false);
                vehicleRows.Add(row);
            }
            if (!useCompactGrowthHeader)
            {
                var walkRule = Part("WalkDivider", growthVehicleWindow, null, VehicleListLeft + 13f, 75f, VehicleListWidth - 26f, 1f, 0f);
                walkRule.color = new Color32(182, 182, 166, 255);
            }
            float progressTop = useCompactGrowthHeader
                ? (vehicleRows.Count - 1) * VehiclePitch + VehicleRowHeight + 7f
                : vehicleRows.Count * VehiclePitch + 6f;
            float progressHeight = useCompactGrowthHeader ? PrepBodyHeight - progressTop - 7f : 106f;
            float labelTop = useCompactGrowthHeader ? (progressHeight - 45f) * 0.5f : 5f;
            var progress = Panel("VehicleUnlockProgress", growthVehicleWindow, Color.clear, null, false);
            progress.GetComponent<Image>().raycastTarget = false;
            TopLeft(progress, VehicleListLeft, progressTop, VehicleListWidth, progressHeight);
            vehicleNext = PrepText("Next", progress, 17f, true, 12f, labelTop, VehicleListWidth - 165f, 27f);
            vehicleCount = PrepText("ProgressCount", progress, 17f, true, VehicleListWidth - 145f, labelTop, 130f, 27f);
            vehicleCount.alignment = TextAlignmentOptions.MidlineRight;
            vehicleCount.color = DispatchInk;
            const float trackWidth = VehicleListWidth - 26f;
            var track = Part("NextBar", progress, null, 13f, labelTop + 34f, trackWidth, 11f, 0f);
            track.color = new Color32(227, 222, 200, 255);
            vehicleTrack = track.rectTransform;
            vehicleBarFill = Bar(vehicleTrack, DispatchMint);
            for (int i = 1; i < 10; i++)
                Part("LedgerTick", vehicleTrack, null, i * trackWidth / 10f - 1f, 0f, 2f, 11f, 0f).color = CartoonUiStyle.Paper;
            if (!useCompactGrowthHeader)
            {
                var rule = PrepText("UnlockRule", progress, 15f, false, 12f, 64f, VehicleListWidth - 24f, 34f);
                rule.text = "누적 별로 해금 · 특성 포인트를 사용해도 줄지 않아요";
                rule.color = CartoonUiStyle.Muted;
            }

            growthVehicleWindow.gameObject.SetActive(false);
        }

        private void UpdateVehicleTurntable()
        {
            if (!useCompactGrowthHeader || !IsVehicleWindowOpen)
            {
                if (turntableTier >= 0) ReleaseVehicleTurntable();
                return;
            }

            if (inlineListImage != null && !inlineThumbnailAttempted) CaptureInlineThumbnail();
            if (vehicleTurntable != null)
                vehicleTurntable.Rotate(Vector3.up, 32f * Time.unscaledDeltaTime, Space.World);
        }

        private void EnsureVehicleTurntable(int tier)
        {
            if (turntableTier == tier) return;
            ReleaseVehicleTurntable();
            turntableTier = tier;
            if (tier == 1)
            {
                var inlineShader = GetRiderPreviewShader();
                if (inlineShader != null)
                {
                    vehicleTurntable = BuildInlineModel(VehiclePreviewOrigin, inlineShader, vehiclePreviewAssets);
                    vehiclePreviewTexture = CreateVehiclePreviewTexture(384, 240);
                    vehiclePreviewCamera = CreateVehiclePreviewCamera(VehiclePreviewOrigin, 1.25f);
                    vehiclePreviewCamera.targetTexture = vehiclePreviewTexture;
                    vehiclePreviewCamera.enabled = true;
                }
                return;
            }

            var rider = session.RiderPreviewSource;
            bool riderPreview = tier == 0;
            var shader = riderPreview ? GetRiderPreviewShader() : Shader.Find("Universal Render Pipeline/Unlit");
            if (rider == null || shader == null) return;

            var source = riderPreview ? BuildIdlePreviewSource(rider) : rider.PreviewVehicle(tier);
            if (source == null) return;

            var model = new GameObject("Vehicle Turntable").transform;
            model.SetPositionAndRotation(VehiclePreviewOrigin, Quaternion.identity);
            vehicleTurntable = model;
            var materials = new Dictionary<Material, Material>();
            var renderers = source.GetComponentsInChildren<Renderer>(true);
            var toModel = Quaternion.Inverse(source.rotation);
            Bounds bounds = default;
            bool hasMesh = false;
            if (renderers != null)
            {
                foreach (var renderer in renderers)
                {
                    if (renderer == null) continue;
                    if (riderPreview)
                    {
                        if (renderer.name == "Eyes" || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                    }

                    Mesh mesh;
                    if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh != null)
                    {
                        mesh = new Mesh();
                        skin.BakeMesh(mesh);
                        vehiclePreviewAssets.Add(mesh);
                    }
                    else mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                    if (mesh == null || mesh.vertexCount == 0) continue;

                    var part = new GameObject(renderer.name, typeof(MeshFilter), typeof(MeshRenderer));
                    part.layer = VehiclePreviewLayer;
                    part.transform.SetParent(model, false);
                    part.transform.SetLocalPositionAndRotation(toModel * (renderer.transform.position - source.position),
                        toModel * renderer.transform.rotation);
                    part.transform.localScale = renderer.transform.lossyScale;
                    var filter = part.GetComponent<MeshFilter>();
                    filter.sharedMesh = mesh;
                    var face = part.GetComponent<MeshRenderer>();
                    var slots = renderer.sharedMaterials;
                    for (int i = 0; i < slots.Length; i++)
                    {
                        var original = slots[i];
                        if (original == null) continue;
                        if (!materials.TryGetValue(original, out var material))
                        {
                            if (riderPreview)
                            {
                                material = new Material(shader);
                                if (original.HasProperty("_BaseMap"))
                                {
                                    material.SetTexture("_BaseMap", original.GetTexture("_BaseMap"));
                                    material.SetTextureScale("_BaseMap", original.GetTextureScale("_BaseMap"));
                                    material.SetTextureOffset("_BaseMap", original.GetTextureOffset("_BaseMap"));
                                }
                                if (original.HasProperty("_BaseColor"))
                                    material.SetColor("_BaseColor", original.GetColor("_BaseColor"));
                            }
                            else
                            {
                                material = new Material(shader);
                                material.CopyMatchingPropertiesFromMaterial(original);
                            }
                            materials.Add(original, material);
                            vehiclePreviewAssets.Add(material);
                        }
                        slots[i] = material;
                    }
                    face.sharedMaterials = slots;
                    if (hasMesh) bounds.Encapsulate(face.bounds);
                    else { bounds = face.bounds; hasMesh = true; }
                }
            }
            if (riderPreview)
            {
                source.gameObject.SetActive(false);
                Destroy(source.gameObject);
            }
            if (!hasMesh)
            {
                ReleaseVehicleTurntable();
                turntableTier = tier;
                return;
            }

            Vector3 offset = bounds.center - VehiclePreviewOrigin;
            foreach (Transform part in model) part.localPosition -= offset;
            model.rotation = Quaternion.Euler(0f, 25f, 0f);
            vehiclePreviewTexture = CreateVehiclePreviewTexture(384, 240);
            vehiclePreviewCamera = CreateVehiclePreviewCamera(VehiclePreviewOrigin, Mathf.Max(0.1f, bounds.extents.magnitude));
            vehiclePreviewCamera.targetTexture = vehiclePreviewTexture;
            vehiclePreviewCamera.enabled = true;
        }

        private Transform BuildIdlePreviewSource(RiderModelVisual rider)
        {
            var original = rider.GetComponent<Animator>();
            var originalRoot = rider.ModelRoot;
            if (original == null || original.runtimeAnimatorController == null || originalRoot == null) return null;

            var stage = new GameObject("Idle Pose Capture").transform;
            stage.position = VehiclePreviewOrigin;
            stage.gameObject.SetActive(false);
            var copy = Instantiate(original.gameObject, stage, false);
            copy.transform.SetLocalPositionAndRotation(
                Quaternion.Inverse(originalRoot.rotation) * (original.transform.position - originalRoot.position),
                Quaternion.Inverse(originalRoot.rotation) * original.transform.rotation);
            copy.transform.localScale = original.transform.lossyScale;

            foreach (var part in copy.GetComponentsInChildren<Transform>(true))
            {
                if (part.name is "BackpackAnchor" or "PhoneGrip" or "JetpackSocket" or "UmbrellaSocket"
                    or "Vehicle_Bicycle" or "Vehicle_Scooter" or "Wheel")
                    part.gameObject.SetActive(false);
            }
            var scripts = copy.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = scripts.Length - 1; i >= 0; i--)
                if (scripts[i] != null) DestroyImmediate(scripts[i]);
            foreach (var joint in copy.GetComponentsInChildren<Joint>(true)) DestroyImmediate(joint);
            foreach (var shape in copy.GetComponentsInChildren<Collider>(true)) DestroyImmediate(shape);
            foreach (var mass in copy.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(mass);
            DistanceAnimation.RestoreCopiedVisuals(copy);
            foreach (var part in copy.GetComponentsInChildren<Renderer>(true))
                part.gameObject.layer = VehiclePreviewLayer;

            var animator = copy.GetComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            stage.gameObject.SetActive(true);
            animator.Rebind();
            if (!animator.HasState(0, PreviewIdleState))
            {
                stage.gameObject.SetActive(false);
                Destroy(stage.gameObject);
                return null;
            }

            for (int layer = 1; layer < animator.layerCount; layer++) animator.SetLayerWeight(layer, 0f);
            animator.Play(PreviewIdleState, 0, 0f);
            animator.Update(0f);
            return stage;
        }

        private Shader GetRiderPreviewShader()
        {
            if (riderPreviewShader == null)
                riderPreviewShader = Resources.Load<Shader>("DeliveryPrep/VehiclePreview");
            return riderPreviewShader;
        }

        private static RenderTexture CreateVehiclePreviewTexture(int width, int height) =>
            new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = "Vehicle Preview",
                wrapMode = TextureWrapMode.Clamp
            };

        private static Camera CreateVehiclePreviewCamera(Vector3 center, float radius)
        {
            var camera = new GameObject("Vehicle Preview Camera", typeof(Camera)).GetComponent<Camera>();
            camera.enabled = false;
            var direction = new Vector3(0f, 0.42f, 1f).normalized;
            camera.transform.SetPositionAndRotation(center + direction * (radius * 3f + 1f),
                Quaternion.LookRotation(-direction));
            camera.orthographic = true;
            camera.orthographicSize = radius * 1.12f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.cullingMask = 1 << VehiclePreviewLayer;
            camera.farClipPlane = radius * 5f + 2f;
            camera.allowHDR = false;
            return camera;
        }

        private void CaptureInlineThumbnail()
        {
            inlineThumbnailAttempted = true;
            var shader = GetRiderPreviewShader();
            if (shader == null) return;

            // Separate the one-shot capture from the turntable, even when both show inline skates.
            Vector3 center = VehiclePreviewOrigin + Vector3.right * 30f;
            var camera = CreateVehiclePreviewCamera(center, 1.12f);
            var assets = new List<Object>();
            var model = BuildInlineModel(center, shader, assets);
            var texture = CreateVehiclePreviewTexture(224, 140);
            try
            {
                if (!texture.Create()) return;
                camera.aspect = (float)texture.width / texture.height;
                var projection = GL.GetGPUProjectionMatrix(camera.projectionMatrix, true);
                using (var draw = new CommandBuffer { name = "Capture inline thumbnail meshes" })
                {
                    draw.SetRenderTarget(texture);
                    draw.SetViewport(new Rect(0f, 0f, texture.width, texture.height));
                    draw.ClearRenderTarget(true, true, Color.clear);
                    draw.SetViewProjectionMatrices(camera.worldToCameraMatrix, projection);
                    draw.SetInvertCulling(projection.m11 < 0f);
                    foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
                    {
                        var renderer = filter.GetComponent<MeshRenderer>();
                        draw.DrawMesh(filter.sharedMesh, filter.transform.localToWorldMatrix, renderer.sharedMaterial, 0, 0);
                    }
                    draw.SetInvertCulling(false);
                    Graphics.ExecuteCommandBuffer(draw);
                }
                inlineThumbnail = texture;
                inlineListImage.texture = texture;
                inlineListImage.uvRect = projection.m11 < 0f ? new Rect(0f, 1f, 1f, -1f) : new Rect(0f, 0f, 1f, 1f);
                inlineListImage.enabled = true;
            }
            catch (System.InvalidOperationException exception)
            {
                Debug.LogWarning($"Could not capture the inline skate thumbnail: {exception.Message}", this);
            }
            finally
            {
                model.gameObject.SetActive(false);
                Destroy(model.gameObject);
                Destroy(camera.gameObject);
                foreach (var asset in assets) Destroy(asset);
                if (inlineThumbnail != texture)
                {
                    texture.Release();
                    Destroy(texture);
                }
            }
        }

        private void ReleaseInlineThumbnail()
        {
            if (inlineThumbnail != null)
            {
                inlineThumbnail.Release();
                Destroy(inlineThumbnail);
            }
            inlineThumbnail = null;
            inlineThumbnailAttempted = false;
        }

        private static Transform BuildInlineModel(Vector3 center, Shader shader, List<Object> assets)
        {
            var model = new GameObject("Inline Skate Pair").transform;
            model.position = center;
            model.rotation = Quaternion.Euler(0f, 32f, 0f);

            Material ColorMaterial(Color color)
            {
                var material = new Material(shader);
                material.SetColor("_BaseColor", color);
                assets.Add(material);
                return material;
            }

            var shell = ColorMaterial(new Color32(51, 56, 58, 255));
            var cuff = ColorMaterial(new Color32(41, 45, 48, 255));
            var sole = ColorMaterial(new Color32(31, 35, 37, 255));
            var rail = ColorMaterial(new Color32(77, 82, 81, 255));
            var tire = ColorMaterial(new Color32(174, 180, 174, 255));
            var hub = ColorMaterial(new Color32(112, 121, 118, 255));
            var bevel = BuildInlineBevel();
            assets.Add(bevel);
            // Reuse Unity's cylinder mesh without keeping a primitive or collider in the preview.
            var cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            var wheelMesh = cylinder.GetComponent<MeshFilter>().sharedMesh;
            cylinder.SetActive(false);
            Destroy(cylinder);

            void PartMesh(string name, Transform parent, Mesh mesh, Material material, Vector3 position,
                Vector3 scale, Quaternion rotation)
            {
                var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                part.layer = VehiclePreviewLayer;
                part.transform.SetParent(parent, false);
                part.transform.SetLocalPositionAndRotation(position, rotation);
                part.transform.localScale = scale;
                part.GetComponent<MeshFilter>().sharedMesh = mesh;
                part.GetComponent<MeshRenderer>().sharedMaterial = material;
            }

            for (int side = -1; side <= 1; side += 2)
            {
                var boot = new GameObject("Skate").transform;
                boot.SetParent(model, false);
                boot.SetLocalPositionAndRotation(new Vector3(side * 0.34f, 0f, side * 0.18f),
                    Quaternion.Euler(0f, side * 9f, 0f));
                PartMesh("Toe and shell", boot, bevel, shell, new Vector3(0f, 0.02f, 0.07f), new Vector3(0.53f, 0.36f, 1.27f), Quaternion.Euler(-8f, 0f, 0f));
                PartMesh("Ankle cuff", boot, bevel, cuff, new Vector3(0f, 0.19f, -0.34f), new Vector3(0.55f, 0.51f, 0.53f), Quaternion.Euler(12f, 0f, 0f));
                PartMesh("Collar", boot, bevel, sole, new Vector3(0f, 0.42f, -0.37f), new Vector3(0.48f, 0.07f, 0.43f), Quaternion.Euler(12f, 0f, 0f));
                PartMesh("Ankle strap", boot, bevel, rail, new Vector3(0f, 0.20f, -0.14f), new Vector3(0.56f, 0.08f, 0.16f), Quaternion.Euler(-13f, 0f, 0f));
                PartMesh("Sole", boot, bevel, sole, new Vector3(0f, -0.16f, 0.04f), new Vector3(0.53f, 0.13f, 1.30f), Quaternion.identity);
                PartMesh("Wheel frame", boot, bevel, rail, new Vector3(0f, -0.23f, 0.02f), new Vector3(0.24f, 0.11f, 1.09f), Quaternion.identity);
                var axle = Quaternion.Euler(0f, 0f, 90f);
                for (int wheel = 0; wheel < 4; wheel++)
                {
                    float z = -0.43f + wheel * 0.29f;
                    PartMesh("Wheel", boot, wheelMesh, tire, new Vector3(0f, -0.35f,z), new Vector3(0.27f, 0.081f, 0.27f), axle);
                    PartMesh("Hub", boot, wheelMesh, hub, new Vector3(0f, -0.35f,z), new Vector3(0.11f, 0.086f, 0.11f), axle);
                }
            }
            return model;
        }

        private static Mesh BuildInlineBevel()
        {
            var vertices = new Vector3[32];
            var triangles = new List<int>(180);
            for (int ring = 0; ring < 4; ring++)
            {
                float y = ring == 0 ? -0.5f : ring == 1 ? -0.32f : ring == 2 ? 0.32f : 0.5f;
                float extent = ring == 0 || ring == 3 ? 0.40f : 0.50f;
                float inner = extent * 0.70f;
                var corners = new[]
                {
                    new Vector2(extent, inner), new Vector2(inner, extent), new Vector2(-inner, extent),
                    new Vector2(-extent, inner), new Vector2(-extent, -inner), new Vector2(-inner, -extent),
                    new Vector2(inner, -extent), new Vector2(extent, -inner)
                };
                for (int i = 0; i < 8; i++) vertices[ring * 8 + i] = new Vector3(corners[i].x, y, corners[i].y);
            }
            for (int ring = 0; ring < 3; ring++)
                for (int i = 0; i < 8; i++)
                {
                    int a = ring * 8 + i, next = ring * 8 + (i + 1) % 8;
                    triangles.Add(a); triangles.Add(a + 8); triangles.Add(next);
                    triangles.Add(next); triangles.Add(a + 8); triangles.Add(next + 8);
                }
            for (int i = 1; i < 7; i++)
            {
                triangles.Add(0); triangles.Add(i); triangles.Add(i + 1);
                triangles.Add(24); triangles.Add(25 + i); triangles.Add(24 + i);
            }
            var mesh = new Mesh { name = "Beveled Skate Part" };
            mesh.vertices = vertices;
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        private void ReleaseVehicleTurntable()
        {
            if (vehiclePreviewCamera != null)
            {
                vehiclePreviewCamera.enabled = false;
                vehiclePreviewCamera.targetTexture = null;
                Destroy(vehiclePreviewCamera.gameObject);
            }
            if (vehicleTurntable != null) Destroy(vehicleTurntable.gameObject);
            if (vehiclePreviewTexture != null)
            {
                vehiclePreviewTexture.Release();
                Destroy(vehiclePreviewTexture);
            }
            foreach (var asset in vehiclePreviewAssets) Destroy(asset);
            vehiclePreviewAssets.Clear();
            vehicleTurntable = null;
            vehiclePreviewCamera = null;
            vehiclePreviewTexture = null;
            turntableTier = -1;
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
