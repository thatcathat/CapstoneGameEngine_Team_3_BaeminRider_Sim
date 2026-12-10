using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The vehicle window (12/10 수정목록 #7, 장착 12/10 팀 메모), opened and closed with the tree window's 「탈것」 button:
    // the equipped vehicle, the stars still missing for the next one with a bar, and every vehicle with the stars it
    // needs, its top speed and a 「장착」 button once the stars have unlocked it (GrowthSettings vehicles). 뚜벅이 is not
    // equipped: it is the walk with the vehicle off (E). A vehicle unlocked for the first time is put on by itself and
    // marked 「새로 열림」. It covers the tree area only, so the window's buttons stay in reach.
    public sealed partial class DeliveryDayHud
    {
        private const float VehicleRowTop = 186f, VehicleRowPitch = 64f;
        private RectTransform growthVehicleWindow, vehicleBarFill;
        private TMP_Text vehicleNow, vehicleNext;
        private readonly List<VehicleRow> vehicleRows = new List<VehicleRow>();

        private sealed class VehicleRow
        {
            public Image Face;
            public TMP_Text Name, Stars, Speed, Note;
            public Button Equip;
            public Image EquipFace;
        }

        public bool IsVehicleWindowOpen => growthVehicleWindow != null && growthVehicleWindow.gameObject.activeSelf;

        private void ToggleVehicleWindow()
        {
            if (IsVehicleWindowOpen) { CloseVehicleWindow(); return; }
            if (growthVehicleWindow == null) BuildVehicleWindow();
            HideGrowthPopups();
            growthVehicleWindow.gameObject.SetActive(true);
            growthVehicleWindow.SetAsLastSibling();
            SetLabel(growthVehicle, "탈것 닫기");
            RefreshVehicleWindow();
        }

        private void CloseVehicleWindow()
        {
            if (growthVehicleWindow != null) growthVehicleWindow.gameObject.SetActive(false);
            if (growthVehicle != null) SetLabel(growthVehicle, "탈것");
        }

        private void RefreshVehicleWindow()
        {
            if (!IsVehicleWindowOpen) return;
            var run = session.Progress;
            var s = session.GrowthSettings;
            int equipped = session.EquippedVehicleTier, unlocked = session.UnlockedVehicleTier, fresh = session.NewVehicleTier;
            SetText(vehicleNow, equipped > 0
                ? $"지금 장착: {s.VehicleAt(equipped).name}   ·   {session.VehicleSpeed(equipped):0.#}m/s   ·   길에서 E로 내리고 타기"
                : $"지금 장착: 없음 (뚜벅이 {session.VehicleSpeed(0):0.#}m/s)");
            if (unlocked + 1 < s.Vehicles.Count)
            {
                var here = s.VehicleAt(unlocked);
                var next = s.VehicleAt(unlocked + 1);
                SetText(vehicleNext, $"{next.name}까지 별 {next.stars - run.Stars:N0}개   (별 {run.Stars:N0} / {next.stars:N0})");
                Fill(vehicleBarFill, (run.Stars - here.stars) / (float)Mathf.Max(1, next.stars - here.stars));
            }
            else
            {
                SetText(vehicleNext, "마지막 탈것까지 열었어요");
                Fill(vehicleBarFill, 1f);
            }
            for (int t = 0; t < vehicleRows.Count; t++)
            {
                var vehicle = s.VehicleAt(t);
                var row = vehicleRows[t];
                bool open = t <= unlocked, worn = t == equipped;
                SetText(row.Name, vehicle.name);
                SetText(row.Stars, vehicle.stars > 0 ? $"별 {vehicle.stars}개" : "처음부터");
                SetText(row.Speed, $"{session.VehicleSpeed(t):0.#}m/s");
                SetText(row.Note, t == 0 ? "탈것 없이 · E로 내리면 이 속도"
                    : !open ? $"잠김 · 별 {vehicle.stars - run.Stars:N0}개 더"
                    : t == fresh ? "새로 열림 · 자동 장착!"
                    : worn ? "다음 날 아침부터 이것" : "열림");
                row.Note.fontStyle = t == fresh && worn ? FontStyles.Bold : FontStyles.Normal;
                row.Face.color = worn ? CartoonUiStyle.Yellow : open ? CartoonUiStyle.Paper : CartoonUiStyle.SoftPaper;
                row.Note.color = open ? CartoonUiStyle.Ink : CartoonUiStyle.Muted;
                row.Name.color = row.Stars.color = row.Speed.color = open ? CartoonUiStyle.Ink : CartoonUiStyle.Muted;
                bool button = t > 0 && open;
                row.Equip.gameObject.SetActive(button);
                if (!button) continue;
                row.Equip.interactable = !worn && session.CanEquipVehicle(t);
                row.EquipFace.color = worn ? CartoonUiStyle.Ink : CartoonUiStyle.Mint;
                SetLabel(row.Equip, worn ? "장착 중" : "장착");
                var label = row.Equip.GetComponentInChildren<TMP_Text>();
                if (label != null) label.color = worn ? CartoonUiStyle.Yellow : CartoonUiStyle.Ink;
            }
        }

        private void BuildVehicleWindow()
        {
            var look = CardLook();
            growthVehicleWindow = Panel("GrowthVehicleWindow", growthWindow, CartoonUiStyle.Paper, look, true);
            TopLeft(growthVehicleWindow, TreeLeft, TreeTop, TreeWidth, TreeHeight);
            var title = PanelText("Title", growthVehicleWindow, 30f, false);
            title.fontStyle = FontStyles.Bold;
            title.text = "탈것";
            TopLeft(title.rectTransform, 28f, 16f, 300f, 40f);
            var rule = PanelText("Rule", growthVehicleWindow, 17f, false);
            rule.color = CartoonUiStyle.Muted;
            rule.alignment = TextAlignmentOptions.MidlineRight;
            rule.text = "별을 모으면 열려요   ·   「장착」한 탈것을 아침마다 타요";
            TopLeft(rule.rectTransform, 560f, 22f, 612f, 30f);
            vehicleNow = PanelText("Now", growthVehicleWindow, 25f, false);
            vehicleNow.fontStyle = FontStyles.Bold;
            TopLeft(vehicleNow.rectTransform, 28f, 64f, 1144f, 36f);
            vehicleNext = PanelText("Next", growthVehicleWindow, 19f, false);
            TopLeft(vehicleNext.rectTransform, 28f, 104f, 700f, 28f);
            var bar = Panel("NextBar", growthVehicleWindow, CartoonUiStyle.SoftPaper, look, false);
            TopLeft(bar, 28f, 138f, 700f, 20f);
            vehicleBarFill = Bar(bar, CartoonUiStyle.Mint);
            vehicleRows.Clear();
            for (int t = 0; t < session.GrowthSettings.Vehicles.Count; t++)
            {
                var root = Panel("Vehicle" + t, growthVehicleWindow, CartoonUiStyle.Paper, look, false);
                TopLeft(root, 28f, VehicleRowTop + t * VehicleRowPitch, 1144f, 54f);
                var row = new VehicleRow { Face = root.GetComponent<Image>() };
                row.Face.raycastTarget = false;
                row.Name = Cell(root, "Name", 24f, true, 22f, 220f);
                row.Stars = Cell(root, "Stars", 20f, false, 260f, 170f);
                row.Speed = Cell(root, "Speed", 20f, false, 440f, 150f);
                row.Note = Cell(root, "Note", 20f, false, 600f, 360f);
                row.Equip = PanelButton("VehicleEquip" + t, root, look);
                TopLeft((RectTransform)row.Equip.transform, 976f, 6f, 156f, 42f);
                row.EquipFace = (Image)row.Equip.targetGraphic;
                int tier = t;
                row.Equip.onClick.AddListener(() => session.TryEquipVehicle(tier));
                vehicleRows.Add(row);
            }
            growthVehicleWindow.gameObject.SetActive(false);
        }

        private TMP_Text Cell(RectTransform row, string name, float size, bool bold, float left, float width)
        {
            // The display font lacks many Hangul glyphs: emphasis is the regular font in bold.
            var text = PanelText(name, row, size, false);
            if (bold) text.fontStyle = FontStyles.Bold;
            TopLeft(text.rectTransform, left, 7f, width, 40f);
            return text;
        }
    }
}
