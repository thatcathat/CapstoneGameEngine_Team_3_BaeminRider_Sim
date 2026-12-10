using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The vehicle window (12/10 수정목록 #7), opened and closed with the tree window's 「탈것」 button: the vehicle the stars
    // have earned, the stars still missing for the next one with a bar, and every vehicle with the stars it needs and its
    // top speed (GrowthSettings vehicles). It covers the tree area only, so the window's buttons stay in reach.
    public sealed partial class DeliveryDayHud
    {
        private const float VehicleRowTop = 186f, VehicleRowPitch = 64f;
        private RectTransform growthVehicleWindow, vehicleBarFill;
        private TMP_Text vehicleNow, vehicleNext;
        private readonly List<(Image face, TMP_Text name, TMP_Text stars, TMP_Text speed, TMP_Text note)> vehicleRows
            = new List<(Image, TMP_Text, TMP_Text, TMP_Text, TMP_Text)>();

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
            int tier = s.VehicleTier(run.Stars);
            SetText(vehicleNow, $"지금 탈것: {s.VehicleAt(tier).name}   ·   {session.VehicleSpeed(tier):0.#}m/s");
            if (tier + 1 < s.Vehicles.Count)
            {
                var here = s.VehicleAt(tier);
                var next = s.VehicleAt(tier + 1);
                SetText(vehicleNext, $"{next.name}까지 별 {next.stars - run.Stars:N0}개   (별 {run.Stars:N0} / {next.stars:N0})");
                Fill(vehicleBarFill, (run.Stars - here.stars) / (float)Mathf.Max(1, next.stars - here.stars));
            }
            else
            {
                SetText(vehicleNext, "마지막 탈것 · 더 바뀌지 않아요");
                Fill(vehicleBarFill, 1f);
            }
            for (int t = 0; t < vehicleRows.Count; t++)
            {
                var vehicle = s.VehicleAt(t);
                var (face, name, stars, speed, note) = vehicleRows[t];
                SetText(name, vehicle.name);
                SetText(stars, vehicle.stars > 0 ? $"별 {vehicle.stars}개" : "처음부터");
                SetText(speed, $"{session.VehicleSpeed(t):0.#}m/s");
                SetText(note, t == tier ? "지금" : t < tier ? "지나옴" : $"별 {vehicle.stars - run.Stars:N0}개 더");
                face.color = t == tier ? CartoonUiStyle.Yellow : t < tier ? CartoonUiStyle.SoftPaper : CartoonUiStyle.Paper;
                note.color = t > tier ? CartoonUiStyle.Muted : CartoonUiStyle.Ink;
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
            rule.text = "별은 배달로 받아요   ·   새 탈것은 다음 날부터 타요";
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
                var row = Panel("Vehicle" + t, growthVehicleWindow, CartoonUiStyle.Paper, look, false);
                TopLeft(row, 28f, VehicleRowTop + t * VehicleRowPitch, 1144f, 54f);
                var face = row.GetComponent<Image>();
                face.raycastTarget = false;
                vehicleRows.Add((face, Cell(row, "Name", 24f, true, 22f, 240f), Cell(row, "Stars", 20f, false, 300f, 200f),
                    Cell(row, "Speed", 20f, false, 560f, 200f), Cell(row, "Note", 20f, true, 840f, 280f)));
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
