using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeliveryRider.Editor
{
    // Growth tree v2 screens (plan Task 4). Edit mode: the node icons and their notices. Play, two sections run from
    // GrowthCheck.Phase2Play.cs: during day 6 the skill HUD and the callouts, on its settlement the tree window (five rows,
    // skill spine, lines, icons, states, right-click refunds, hover text) and the vehicle window. Captures: skills_hud.png,
    // tree_v2.png, vehicle_window.png. Clicks and hovers are pointer events sent by code to the element under the pointer.
    public static partial class GrowthCheck
    {
        private const string IconFolder = "Assets/_Game/Art/UI/GrowthIcons/";

        private static bool Drawn(TMP_Text text)
        {
            text.ForceMeshUpdate();
            var info = text.textInfo;
            if (text.isTextTruncated || info.characterCount == 0) return false;
            for (int i = 0; i < info.characterCount; i++) if (!info.characterInfo[i].isVisible && !char.IsWhiteSpace(info.characterInfo[i].character)) return false;
            return true;
        }

        private const string IconSetResource = "GrowthIconSet";
        private static readonly Color32 IconInk = new Color32(38, 53, 49, 255);

        private static void V2UiLogic()
        {
            Log("성장 v2 화면 논리 확인");
            var set = Resources.Load<ScriptableObject>(IconSetResource);
            var icons = set != null ? new SerializedObject(set).FindProperty("icons") : null;
            var byKey = new Dictionary<string, Sprite>();
            for (int i = 0; icons != null && i < icons.arraySize; i++)
            {
                var entry = icons.GetArrayElementAtIndex(i);
                byKey[entry.FindPropertyRelative("key").stringValue] = entry.FindPropertyRelative("icon").objectReferenceValue as Sprite;
            }
            var wrong = new StringBuilder();
            for (int i = 0; i < GrowthTree.NodeCount; i++)
            {
                var info = GrowthTree.Info((GrowthNode)i);
                byKey.TryGetValue(info.Key, out var sprite);
                string path = sprite != null ? AssetDatabase.GetAssetPath(sprite) : "";
                if (sprite == null || path != IconFolder + info.Key + ".png" || sprite.texture.width != 96 || sprite.texture.height != 96)
                    wrong.Append($"{info.Name}({(sprite == null ? "없음" : path)}) ");
            }
            Check(set != null && wrong.Length == 0, $"아이콘 묶음 Resources/{IconSetResource}: 칸 40개 모두 GrowthIcons/<키>.png 96px 아이콘"
                + (wrong.Length > 0 ? ": 틀림 " + wrong : ""));
            Check(InkOnly(IconFolder + "power.png") && InkOnly(IconFolder + "jetpack.png"), "아이콘 선 색 = UI 테두리 색(38,53,49), 바탕 투명");
            string notice = File.Exists(IconFolder + "NOTICE.txt") ? File.ReadAllText(IconFolder + "NOTICE.txt") : "";
            string readme = File.Exists(IconFolder + "README.txt") ? File.ReadAllText(IconFolder + "README.txt") : "";
            var unnamed = new StringBuilder();
            for (int i = 0; i < GrowthTree.NodeCount; i++)
            {
                var info = GrowthTree.Info((GrowthNode)i);
                if (!readme.Contains(info.Name) || !readme.Contains(info.Key + ".png")) unnamed.Append(info.Name).Append(' ');
            }
            Check(notice.Contains("ISC") && notice.Contains("lucide-static@1.17.0") && unnamed.Length == 0,
                "NOTICE.txt(출처·ISC)와 README.txt(칸 40개 → 아이콘 이름 표)" + (unnamed.Length > 0 ? ": 빠진 칸 " + unnamed : ""));
        }

        // Every visible pixel of the icon is the ink colour; the rest is transparent.
        private static bool InkOnly(string path)
        {
            if (!File.Exists(path)) return false;
            var texture = new Texture2D(2, 2);
            try
            {
                if (!texture.LoadImage(File.ReadAllBytes(path))) return false;
                int ink = 0;
                foreach (Color32 pixel in texture.GetPixels32())
                {
                    if (pixel.a < 200) continue;
                    if (Mathf.Abs(pixel.r - IconInk.r) > 6 || Mathf.Abs(pixel.g - IconInk.g) > 6 || Mathf.Abs(pixel.b - IconInk.b) > 6) return false;
                    ink++;
                }
                return ink > 300;
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
        }

        // ── Play, during day 6 ──
        private static IEnumerator V2UiDuringDay()
        {
            yield return SkillHudShowsOnlyOwnedSkills();
            yield return CalloutAppearsAndFades();
        }

        private static IEnumerator SkillHudShowsOnlyOwnedSkills()
        {
            GrowthTree.DevApply("");
            yield return Settle();
            yield return null;
            Check(!dayHud.IsSkillCardShown && SlotsShown() == "", "스킬 없는 빌드: 스킬 HUD가 안 보임");
            GrowthTree.DevApply(UnstoppableBuild);
            yield return null;
            yield return null;
            Check(SlotsShown() == "1" && SlotKey(1) == "1", $"무적 질주만 찍음: 1번 칸만 보임 「{dayHud.SkillCardText}」");
            GrowthTree.DevApply(JetBuild);
            yield return null;
            yield return null;
            var one = SlotRect(1);
            var two = SlotRect(2);
            var three = SlotRect(3);
            bool order = one != null && two != null && three != null && OverlayPoint(one).y > OverlayPoint(two).y && OverlayPoint(two).y > OverlayPoint(three).y
                && InsideOverlay(one) && InsideOverlay(three) && OverlayPoint(three).x > 0f && OverlayPoint(three).y < 0f;
            Check(SlotsShown() == "123" && order && SlotKey(1) == "1" && SlotKey(2) == "2" && SlotKey(3) == "3",
                $"스킬 셋: 오른쪽 아래에 1·2·3 칸이 위에서 아래로 키 순서로 보임 「{dayHud.SkillCardText}」");
            // The bolts left of each slot show the charges held now (max 2), so the skills are filled first; the fuel bar
            // moved to the top center and exists only while the jetpack flies, never inside a slot.
            rider.DevFillSkills();
            yield return null;
            yield return null;
            Check(Bolts(1) == 2 && Bolts(2) == 1 && Bolts(3) == 1 && !HasFuel(1) && !HasFuel(2) && !HasFuel(3) && FuelGauge() == null,
                $"충전 번개 = 지금 충전(가득 채움: 무적 2회 → 2개, 불도저·제트팩 1개), 연료 막대는 쓰기 전엔 없음 (번개 {Bolts(1)}/{Bolts(2)}/{Bolts(3)})");

            // The bulldozer is charged and switched on with its key (2) to see the seconds.
            GrowthTree.DevApply(BulldozerBuild);
            yield return null;
            yield return null;
            rider.DevFillSkills();
            yield return null;
            int litBefore = Bolts(2);
            Tap(Key.Digit2);
            yield return WaitFor(() => rider.IsBulldozing, 1, "2로 불도저 켜기");
            yield return 0.3;
            string seconds = SlotSeconds(2);
            float left = rider.SkillSecondsLeft(GrowthNode.Bulldozer);
            bool parsed = float.TryParse(seconds, NumberStyles.Float, CultureInfo.InvariantCulture, out float shown);
            Check(litBefore == 1 && parsed && Near(shown, left, 0.25f) && Bolts(2) == 0,
                $"충전 1 → 번개 1개 켜짐, 켜진 동안 2번 칸에 남은 초 「{seconds}」(실제 {left:0.0}초), 번개 꺼짐");
            yield return WaitFor(() => !rider.IsBulldozing, 7, "불도저 끝");
            yield return null;
            Check(SlotSeconds(2) == "", "꺼지면 남은 초가 사라짐");

            yield return Settle();
            GrowthTree.DevApply(JetBuild);
            yield return null;
            yield return null;
            // Every skill charged, then 1 (무적 질주 running, its seconds) and 3 held (the jetpack burning its open charge).
            rider.DevFillSkills();
            yield return null;
            Tap(Key.Digit1);
            yield return 0.1;
            Hold(Key.Digit3);
            yield return 0.45;
            GrowthCallouts.Show("+60 퇴치 수당");
            // The delivery popup shows the call's stars under its pay (12/10 사용자 요청), in the same shot.
            var phone = UnityEngine.Object.FindFirstObjectByType<RiderPhone>();
            typeof(RiderPhone).GetMethod("DeliverySituation", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.Invoke(phone, new object[] { 3200, false, 2 });
            yield return 0.12;
            float fuel = FuelFill();
            // Drawn, not only set: a box too low for its font makes the ellipsis hide the whole line.
            bool starsShown = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Any(t => t.isActiveAndEnabled && t.text == "별 +2" && Drawn(t));
            yield return Capture("skills_hud.png");
            Check(phone != null && starsShown, "배달 완료 알림: 배달비 「+3,200원」 아래 「별 +2」");
            ReleaseKeys();
            Check(shotSaved && SlotsShown() == "123" && fuel > 0.05f && fuel < 0.99f,
                $"스킬 HUD 캡처(스킬 셋, 제트팩 쓰는 중 화면 위 가운데 연료 {fuel:P0}, 글자 하나): {shotPath}");

            // Stars beside the cash and the debt (12/10 사용자 요청): the Esc receipt and the phone's top bar under Tab.
            string stars = $"{session.Progress.Stars:N0}개";
            session.TogglePause();
            yield return 0.3;
            bool receipt = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Any(t => t.isActiveAndEnabled && t.text == "별 (특성 포인트)" && Drawn(t))
                && UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Any(t => t.isActiveAndEnabled && (t.text ?? "").StartsWith(stars) && Drawn(t));
            yield return Capture("pause_stars.png");
            Check(receipt && shotSaved, $"Esc 영수증: 보유 현금·남은 빚 아래 「별 (특성 포인트) {stars}」: {shotPath}");
            session.TogglePause();
            yield return 0.2;
            // Tab opens the order view instead of the call while a delivery is on: close whichever this opened.
            bool phoneOpened = !session.IsCallOpen && !session.IsOrderViewOpen;
            if (phoneOpened) session.ToggleCall();
            yield return 0.4;
            // Since 12/11 (ojs96 5bf9e6d) an open call or order hides that bar and the wallet band on top says the day,
            // cash and debt; the stars sit at the band's end as 「★ 39」 (user 12/11). Each band showing: all four cells
            // drawn whole inside their boxes. Shots with the phone at 1920×1080 and 1280×720.
            string starLabel = $"★ {session.Progress.Stars:N0}";
            var onScreen = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(t => t.isActiveAndEnabled).ToList();
            var bar = onScreen.FirstOrDefault(t => (t.text ?? "").StartsWith("별 ") && t.text.Contains("빚 "));
            bool barShown = bar != null && Drawn(bar);
            var bands = onScreen.Where(t => t.name == "WalletStars").Select(t => t.transform.parent).Distinct().ToList();
            var bandText = new List<string>();
            bool bandsFit = bands.Count > 0;
            foreach (var band in bands)
            {
                var cells = new[] { "ShiftDay", "WalletCash", "WalletDebt", "WalletStars" }.Select(n => band.Find(n)?.GetComponent<TMP_Text>()).ToArray();
                bool fit = cells.All(c => c != null && c.isActiveAndEnabled && Drawn(c) && c.textBounds.size.x <= c.rectTransform.rect.width + 0.5f);
                bandsFit &= fit && cells[3].text == starLabel;
                bandText.Add($"{band.parent?.name} 「{string.Join(" | ", cells.Select(c => c != null ? $"{c.text}({c.fontSize:0.#})" : "없음"))}」{(fit ? "" : " 넘침")}");
            }
            yield return Capture("phone_stars.png", phone: true);
            bool wideSaved = shotSaved;
            string widePath = shotPath;
            yield return Capture("phone_stars_1280.png", 1280, 720, phone: true);
            Check((barShown || bandsFit) && wideSaved && shotSaved,
                $"Tab 폰 위 줄 별(콜 {session.IsCallOpen}, 주문 {session.IsOrderViewOpen}, 기대 「{starLabel}」): "
                + (barShown ? $"상태 줄 「{bar.text}」 " : "") + string.Join(", ", bandText) + $": {widePath} · {shotPath}");
            if (phoneOpened && (session.IsCallOpen || session.IsOrderViewOpen)) session.ToggleCall();
            yield return 0.2;
        }

        private static IEnumerator CalloutAppearsAndFades()
        {
            const string first = "확인 글자 하나", second = "확인 글자 둘";
            double start = Now;
            GrowthCallouts.Show(first);
            yield return null;
            var a = Callout(first);
            Vector2 a0 = a != null ? OverlayPoint(a) : Vector2.zero;
            var overlay = OverlayRect();
            Check(a != null && overlay != null && Mathf.Abs(a0.x) < 2f && a0.y < -overlay.rect.height * 0.15f,
                $"글자가 화면 아래 가운데에 뜸 (가운데에서 {a0.x:0}, 아래쪽 {a0.y:0})");
            GrowthCallouts.Show(second);
            yield return null;
            var b = Callout(second);
            Check(a != null && b != null && OverlayPoint(b).y > OverlayPoint(a).y + 20f, "두 번째 글자는 위로 쌓임");
            yield return 0.35;
            Check(a != null && OverlayPoint(a).y > a0.y + 5f, $"떠오름: {a0.y:0} → {(a != null ? OverlayPoint(a).y : 0f):0}");
            while (Now - start < 0.95) yield return null;
            Check(a == null || !a.gameObject.activeInHierarchy, "0.8초 뒤 첫 글자가 사라짐");
            yield return 0.25;
            Check(b == null || !b.gameObject.activeInHierarchy, "둘째 글자도 0.8초 뒤 사라짐");
        }

        // ── Play, on day 6's settlement (after TreeWindowShot) ──
        private static IEnumerator V2UiWindows()
        {
            yield return null;
            var open = SettlementGrowthButton();
            bool clicked = open != null && ClickOn(open.gameObject, PointerEventData.InputButton.Left);
            yield return null;
            Check(clicked && dayHud.IsGrowthWindowOpen, "정산 카드의 「특성 트리 · 탈것」 → 특성 창이 다시 열림");
            if (!dayHud.IsGrowthWindowOpen) yield break;
            GrowthTree.DevApply(JetBuild);
            yield return null;
            yield return null;
            yield return TreeShowsFiveRowsSpineAndLines();
            yield return RightClickRefundsOneRank();
            yield return HoverShowsDescribe();
            yield return TreeShowsLastRowWithoutScrolling();
            yield return VehicleButtonOpensWindow();
        }

        private static IEnumerator TreeShowsFiveRowsSpineAndLines()
        {
            var window = TreeWindow();
            var whole = window.rect;
            var view = TreeView(window);
            var rects = new Rect[GrowthTree.NodeCount];
            var lost = new StringBuilder();
            for (int i = 0; i < rects.Length; i++)
            {
                var node = NodeObject((GrowthNode)i);
                if (node == null) { lost.Append((GrowthNode)i).Append("(없음) "); continue; }
                rects[i] = InWindow(window, (RectTransform)node.transform);
                if (rects[i].xMin < view.xMin || rects[i].xMax > view.xMax) lost.Append((GrowthNode)i).Append("(가로로 틀 밖) ");
            }
            Check(lost.Length == 0 && whole.width <= 1256f && whole.height <= 696f,
                $"칸 40개가 가로로 모두 트리 틀 안(가로 스크롤 없음), 창 {whole.width:0}×{whole.height:0} (1920×1080에서 줄지 않는 크기 ≤ 1256×696)"
                + (lost.Length > 0 ? ": " + lost : ""));
            if (lost.Length > 0) yield break;
            var scroll = window.Find("PreparationBody/GrowthTraitPage/Tree")?.GetComponent<ScrollRect>();
            Check(scroll != null && !scroll.vertical && !scroll.horizontal && rects.All(rect => Inside(view, rect)),
                "첫 화면에 5줄 전체 표시, 스크롤 없이 모든 특성 선택 가능");

            var rowY = new float?[GrowthTree.RowCount];
            var inRow = new List<Rect>[GrowthTree.RowCount];
            bool level = true;
            for (int i = 0; i < rects.Length; i++)
            {
                int row = GrowthTree.Info((GrowthNode)i).Row;
                inRow[row] ??= new List<Rect>();
                inRow[row].Add(rects[i]);
                if (rowY[row] == null) rowY[row] = rects[i].center.y;
                else level &= Mathf.Abs(rowY[row].Value - rects[i].center.y) < 0.5f;
            }
            bool stacked = true, apart = true;
            float rowGap = float.MaxValue, sideGap = float.MaxValue;
            for (int r = 1; r < GrowthTree.RowCount; r++)
            {
                stacked &= inRow[r][0].yMax < inRow[r - 1][0].yMin;
                rowGap = Mathf.Min(rowGap, inRow[r - 1][0].yMin - inRow[r][0].yMax);
            }
            foreach (var row in inRow)
            {
                row.Sort((x, y) => x.xMin.CompareTo(y.xMin));
                for (int k = 1; k < row.Count; k++)
                {
                    apart &= row[k].xMin > row[k - 1].xMax;
                    sideGap = Mathf.Min(sideGap, row[k].xMin - row[k - 1].xMax);
                }
            }
            Check(level && stacked && apart, "칸이 5줄로 위에서 아래로, 같은 줄은 같은 높이, 서로 겹치지 않음");
            // The old tree: 6.8 between neighbours, 20 between rows.
            Check(sideGap >= 10f && rowGap >= 16f, $"칸 사이 틈: 옆 칸과 가장 좁은 곳 {sideGap:0.0}(≥10), 줄 사이 {rowGap:0.0}(≥16)");

            // The middle of the node grid, from the leftmost card (column 0) to the rightmost (column 12). Since 12/11
            // (ojs96) the grid sits 32 tree px right of the frame's middle, the left margin holding the row thresholds.
            var tree = window.Find("PreparationBody/GrowthTraitPage/Tree/Viewport") as RectTransform;
            float frameCentre = tree != null ? InWindow(window, tree).center.x : float.NaN;
            float centre = (rects.Min(rect => rect.xMin) + rects.Max(rect => rect.xMax)) * 0.5f;
            float u = rects[(int)GrowthNode.Unstoppable].center.x, b = rects[(int)GrowthNode.Bulldozer].center.x, j = rects[(int)GrowthNode.Jetpack].center.x;
            bool hug = true;
            for (int r = 2; r < GrowthTree.RowCount; r++)
            {
                float skillFar = 0f, otherNear = float.MaxValue;
                for (int i = 0; i < rects.Length; i++)
                {
                    var info = GrowthTree.Info((GrowthNode)i);
                    if (info.Row != r) continue;
                    float off = Mathf.Abs(rects[i].center.x - centre);
                    if (info.Theme == GrowthTheme.Skill) skillFar = Mathf.Max(skillFar, off); else otherNear = Mathf.Min(otherNear, off);
                }
                hug &= skillFar < otherNear;
            }
            Check(Mathf.Abs(u - centre) < 1f && Mathf.Abs(b - centre) < 1f && Mathf.Abs(j - centre) < 1f && hug,
                $"가운데 세로 스킬 줄기: 무적 질주·불도저·제트팩이 칸 배치의 가운데({centre:0}, 틀 가운데 {frameCentre:0}), 업그레이드는 그 스킬 바로 양옆"
                + $" (스킬 {u:0}·{b:0}·{j:0})");

            int expected = 0, found = 0;
            float thinnest = float.MaxValue;
            // The lines' thickness (user 12/11: ojs96's TreeLinkThickness 4 kept, about 2-3 px on screen): every piece,
            // measured in screen pixels, is that setting through the tree's scale, rounded to whole pixels (at least 1).
            float setting = Convert.ToSingle(typeof(DeliveryDayHud).GetField("TreeLinkThickness",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetRawConstantValue() ?? 0f);
            float thinnestPx = float.MaxValue, thickestPx = 0f, worstPx = 0f, designPx = 0f;
            var badLinks = new StringBuilder();
            var crossing = new StringBuilder();
            for (int i = 0; i < rects.Length; i++)
            {
                foreach (var parent in GrowthTree.Info((GrowthNode)i).Parents)
                {
                    expected++;
                    var line = GameObject.Find($"GrowthLink_{parent}_{(GrowthNode)i}");
                    // 「Segment」: a bar turned along its piece; 「LinkSegment」 (12/11 ojs96, pixel-aligned): an upright or
                    // level box. Arrow wings are not part of the path.
                    var segments = line != null ? line.GetComponentsInChildren<Image>().Where(s => s.name == "Segment" || s.name == "LinkSegment").ToArray() : Array.Empty<Image>();
                    if (segments.Length == 0) { badLinks.Append($"{parent}→{(GrowthNode)i}(없음) "); continue; }
                    found++;
                    // Pieces joined end to end, each level or upright: parent's bottom centre → child's top centre
                    // (turning between the rows), or for a skill's upgrade in the same row a bracket under the row to the
                    // child's bottom centre. A piece is drawn half its thickness longer at each end (closed corners).
                    bool sameRow = GrowthTree.Info(parent).Row == GrowthTree.Info((GrowthNode)i).Row;
                    var from = new Vector2(rects[(int)parent].center.x, rects[(int)parent].yMin);
                    var to = new Vector2(rects[i].center.x, sameRow ? rects[i].yMin : rects[i].yMax);
                    var ends = new List<Vector2>();
                    bool square = true, under = true;
                    foreach (var segment in segments)
                    {
                        var rect = segment.rectTransform;
                        Vector2 mid = window.InverseTransformPoint(rect.TransformPoint(rect.rect.center));
                        Vector2 right = window.InverseTransformVector(rect.TransformVector(Vector3.right));
                        Vector2 up = window.InverseTransformVector(rect.TransformVector(Vector3.up));
                        // The long side runs along the line, the short side is its thickness.
                        bool wide = rect.rect.width >= rect.rect.height;
                        Vector2 along = wide ? right : up, across = wide ? up : right;
                        float length = wide ? rect.rect.width : rect.rect.height, breadth = wide ? rect.rect.height : rect.rect.width;
                        float thick = breadth * across.magnitude;
                        var way = along.normalized;
                        var half = along * ((length - breadth) * 0.5f);
                        Vector2 p = mid - half, q = mid + half;
                        ends.Add(p);
                        ends.Add(q);
                        thinnest = Mathf.Min(thinnest, thick);
                        var canvas = segment.canvas != null ? segment.canvas.rootCanvas : null;
                        if (canvas != null)
                        {
                            var root = (RectTransform)canvas.transform;
                            float px = breadth * root.InverseTransformVector(rect.TransformVector(wide ? Vector3.up : Vector3.right)).magnitude * canvas.scaleFactor;
                            float treeUnit = root.InverseTransformVector(rect.parent.TransformVector(Vector3.right)).magnitude;
                            designPx = setting * treeUnit * canvas.scaleFactor;
                            float expect = segment.name == "LinkSegment" ? Mathf.Max(1f, Mathf.Round(designPx)) : px;
                            thinnestPx = Mathf.Min(thinnestPx, px);
                            thickestPx = Mathf.Max(thickestPx, px);
                            worstPx = Mathf.Max(worstPx, Mathf.Abs(px - expect));
                        }
                        square &= Mathf.Abs(way.x) < 0.001f || Mathf.Abs(way.y) < 0.001f;
                        if (sameRow) under &= Mathf.Max(p.y, q.y) <= from.y + 0.5f;
                        var body = Rect.MinMaxRect(Mathf.Min(p.x, q.x) - thick * 0.5f, Mathf.Min(p.y, q.y) - thick * 0.5f,
                            Mathf.Max(p.x, q.x) + thick * 0.5f, Mathf.Max(p.y, q.y) + thick * 0.5f);
                        for (int k = 0; k < rects.Length; k++)
                            if (k != i && k != (int)parent && body.Overlaps(rects[k]))
                                crossing.Append($"{GrowthTree.Info(parent).Name}→{GrowthTree.Info((GrowthNode)i).Name}이 {GrowthTree.Info((GrowthNode)k).Name} 위 ");
                    }
                    // A path: the two ends once each, every corner shared by exactly two pieces.
                    bool path = ends.Count(e => (e - from).magnitude < 1.5f) == 1 && ends.Count(e => (e - to).magnitude < 1.5f) == 1
                        && ends.All(e => (e - from).magnitude < 1.5f || (e - to).magnitude < 1.5f || ends.Count(f => (f - e).magnitude < 1.5f) == 2);
                    if (!path || !square || !under) badLinks.Append($"{parent}→{(GrowthNode)i} ");
                }
            }
            Check(found == expected && badLinks.Length == 0,
                $"이어진 윗칸과 선(UI 그림) {found}/{expected}개: 윗칸 아래 가운데 → 아랫칸 위 가운데(가로·세로 꺾은선), 같은 줄 업그레이드는 줄 밑 꺾쇠"
                + (badLinks.Length > 0 ? ": 틀림 " + badLinks : ""));
            // The layer holding the lines (「Links」, or 「Pixel Aligned Links」 since 12/11 ojs96) comes before the cards.
            var links = GameObject.Find($"GrowthLink_{GrowthNode.PhoneGuard}_{GrowthNode.PhoneStrap}")?.transform.parent;
            var guardCard = NodeObject(GrowthNode.PhoneGuard).transform;
            bool behind = links != null && links.parent == guardCard.parent && links.GetSiblingIndex() < guardCard.GetSiblingIndex();
            Check(crossing.Length == 0 && setting > 0f && thinnestPx >= 1f && worstPx < 0.05f && behind,
                $"선 굵기: 설정 {setting:0.#}(트리 px) → 지금 화면 {designPx:0.00}px를 정수로 = {Mathf.Max(1f, Mathf.Round(designPx)):0}px,"
                + $" 잰 굵기 {thinnestPx:0.00}~{thickestPx:0.00}px(어긋남 {worstPx:0.00}, 창 단위 {thinnest:0.0}),"
                + $" 칸 뒤에 그림 {behind}, 어떤 선도 다른 칸 위를 지나지 않음(칸에 가려지는 선 없음)" + (crossing.Length > 0 ? ": " + crossing : ""));
            var frameColor = window.Find("PreparationBody/GrowthTraitPage/Tree")?.GetComponent<Image>()?.color ?? Color.white;
            var offLine = GameObject.Find($"GrowthLink_{GrowthNode.KnockPay}_{GrowthNode.SpinPunch}")?.GetComponentInChildren<Image>();
            float offContrast = offLine != null ? Contrast(offLine.color, frameColor) : 0f;
            Check(offLine != null && offLine.color.a > 0.99f && offContrast >= 3f && Contrast(offLine.color, CartoonUiStyle.Ink) >= 2.5f,
                $"안 이어진 선(퇴치 수당→회전 주먹)도 불투명하고 틀 바탕과 대비 {offContrast:0.0}:1(≥3), 이어진 선(먹색)과도 구분");

            var face = new StringBuilder();
            var run = session.Progress;
            for (int i = 0; i < rects.Length; i++)
            {
                var node = (GrowthNode)i;
                var info = GrowthTree.Info(node);
                var obj = NodeObject(node).transform;
                var icon = obj.Find("Icon")?.GetComponent<Image>();
                var name = obj.Find("Name")?.GetComponent<TMP_Text>();
                var rank = obj.Find("RankBadge/Rank")?.GetComponent<TMP_Text>();
                if (icon == null || icon.sprite == null || icon.sprite.name != info.Key) face.Append($"{info.Name}:아이콘 ");
                if (name == null || name.text != info.Name || !Fits(name)) face.Append($"{info.Name}:이름 ");
                if (rank == null || rank.text != $"{run.GrowthRank(node)}/{info.MaxRank}" || !Fits(rank)) face.Append($"{info.Name}:단계 ");
                var below = name != null ? InWindow(window, name.rectTransform) : default;
                var picture = icon != null ? InWindow(window, icon.rectTransform) : default;
                if (name != null && icon != null && below.yMax > picture.yMin + 0.5f) face.Append($"{info.Name}:이름이 아이콘 아래가 아님 ");
            }
            Check(face.Length == 0, "칸마다 가운데 아이콘(칸 키의 그림) + 아래 이름(원본 그대로, 칸 밖으로 안 넘침) + 구석 「단계/최대」"
                + (face.Length > 0 ? ": 틀림 " + face : ""));
            Check(KeyBadge(GrowthNode.Unstoppable) == "1" && KeyBadge(GrowthNode.Bulldozer) == "2" && KeyBadge(GrowthNode.Jetpack) == "3"
                && KeyBadge(GrowthNode.UnstoppableLonger) == "", "스킬 칸 구석에 키 숫자 1·2·3, 업그레이드 칸에는 없음");

            // JetBuild: 폰 지킴 3/3 (끝까지), 맷집 2/3 (찍음), 빠른 발 0 (찍을 수 있음), 회전 주먹 (이어진 윗칸 없음: 잠김).
            // The pointer rests on another card (체공 수당) meanwhile: the card shown in the detail panel gets a thicker
            // border, whichever card was clicked last.
            PointAt(LookRest, true);
            var looks = new HashSet<string> { Look(GrowthNode.PhoneGuard), Look(GrowthNode.Toughness), Look(GrowthNode.FastFeet), Look(GrowthNode.SpinPunch) };
            Check(looks.Count == 4 && Look(GrowthNode.HumanCannon) == Look(GrowthNode.SpinPunch),
                "상태 네 가지가 다르게 보임: 끝까지(폰 지킴 3/3)·찍음(맷집 2/3)·찍을 수 있음(빠른 발 0)·잠김(회전 주먹, 인간 대포와 같은 회색)"
                + $" (칸 색/단계 배지 색/테두리: {Look(GrowthNode.PhoneGuard)} · {Look(GrowthNode.Toughness)} · {Look(GrowthNode.FastFeet)} · {Look(GrowthNode.SpinPunch)})");
            Check(ThemeLooks(), "칸 색 다섯: 맞기·싸우기·이용하기·공통·스킬이 찍은 칸에서 서로 다름");

            GrowthTree.DevApply("");
            yield return null;
            yield return null;
            var settings = session.GrowthSettings;
            string[] captions = new string[GrowthTree.RowCount];
            for (int r = 0; r < captions.Length; r++) captions[r] = RowCaption(r);
            // Each locked row says what it needs (「N점 이상 필요」 beside the row since 12/11 ojs96; no padlock any more),
            // and its cards are the locked grey.
            bool needs = !captions[0].Contains("필요");
            for (int r = 1; r < captions.Length; r++) needs &= captions[r].Contains($"{settings.RowUnlockPoints(r)}점") && captions[r].Contains("필요");
            string lockedCard = CardColour(GrowthNode.SafeLanding);
            Check(needs && Look(GrowthNode.SafeLanding) == Look(GrowthNode.Jetpack),
                "아무것도 안 찍으면 2~5줄 칸이 잠김 회색이고 줄 옆에 필요한 점수: " + string.Join(" / ", captions));
            GrowthTree.DevApply(JetBuild);
            yield return null;
            yield return null;
            // Every row has a card out of the grey (taken or open); the row thresholds stay as labels.
            var shut = new List<int>();
            for (int r = 0; r < captions.Length; r++)
            {
                bool lit = false;
                for (int i = 0; i < GrowthTree.NodeCount; i++)
                    if (GrowthTree.Info((GrowthNode)i).Row == r && CardColour((GrowthNode)i) != lockedCard) lit = true;
                if (!lit || RowCaption(r).Contains("점 더")) shut.Add(r + 1);
            }
            PointAt(LookRest, false);
            Check(shut.Count == 0, "스킬 셋 빌드(45포인트)는 다섯 줄이 모두 열림(줄마다 회색 아닌 칸)" + (shut.Count > 0 ? ": 닫힌 줄 " + string.Join("·", shut) : ""));
        }

        private static IEnumerator RightClickRefundsOneRank()
        {
            var run = session.Progress;
            var s = session.GrowthSettings;
            GrowthTree.DevApply(JetBuild + ",strap=1");
            yield return null;
            int points = GrowthTree.RemainingPoints(run, s);
            bool reached = ClickNode(GrowthNode.PhoneStrap, PointerEventData.InputButton.Right);
            yield return null;
            Check(reached && run.GrowthRank(GrowthNode.PhoneStrap) == 0 && GrowthTree.RemainingPoints(run, s) == points + 1,
                $"폰 끈 우클릭(코드로 넣은 오른쪽 버튼) → 1 → {run.GrowthRank(GrowthNode.PhoneStrap)}, 포인트 {points} → {GrowthTree.RemainingPoints(run, s)}");
            ClickNode(GrowthNode.PhoneStrap, PointerEventData.InputButton.Left);
            yield return null;
            Check(run.GrowthRank(GrowthNode.PhoneStrap) == 1, "왼쪽 클릭으로 다시 찍힘 (1/1)");

            var guard = (RectTransform)NodeObject(GrowthNode.PhoneGuard).transform;
            var rest = guard.anchoredPosition;
            ClickNode(GrowthNode.PhoneGuard, PointerEventData.InputButton.Right);
            // What shakes: the card (its note beside it), or since 12/11 (ojs96) the warning in the window's footer, clear
            // of the cards, while the card stays put.
            var note = RefusalText();
            var noteBox = note != null ? note.transform.parent as RectTransform : null;
            var noteRest = noteBox != null ? noteBox.anchoredPosition : Vector2.zero;
            float shook = 0f, noteShook = 0f;
            for (double until = Now + 0.2; Now < until;)
            {
                shook = Mathf.Max(shook, (guard.anchoredPosition - rest).magnitude);
                if (noteBox != null) noteShook = Mathf.Max(noteShook, (noteBox.anchoredPosition - noteRest).magnitude);
                yield return null;
            }
            string reason = Refusal();
            var window = TreeWindow();
            bool seen = note != null && note.isActiveAndEnabled && Drawn(note) && Inside(window.rect, InWindow(window, note.rectTransform));
            var covered = CardsUnder(window, noteBox, GrowthNode.PhoneGuard);
            Check(run.GrowthRank(GrowthNode.PhoneGuard) == 3 && Mathf.Max(shook, noteShook) > 0.5f && reason == "「폰 끈」 먼저 내려요" && seen && covered.Count == 0,
                $"폰 끈이 기대는 폰 지킴 3 → 우클릭 거부: 흔들림(칸 {shook:0.0}, 거부 글자 {noteShook:0.0}) + 「{reason}」"
                + $" (창 안에 보임 {seen}, 가린 칸 {covered.Count}개{(covered.Count > 0 ? " " + string.Join("·", covered) : "")})");
            yield return 0.5;
            Check((guard.anchoredPosition - rest).magnitude < 0.01f && (noteBox == null || (noteBox.anchoredPosition - noteRest).magnitude < 0.01f),
                "흔들림이 끝나면 제자리");
            ClickNode(GrowthNode.PhoneStrap, PointerEventData.InputButton.Right);
            yield return null;

            ClickNode(GrowthNode.Redirect, PointerEventData.InputButton.Right);
            yield return 0.05;
            reason = Refusal();
            Check(run.GrowthRank(GrowthNode.Redirect) == 3 && reason == "「착지 가속」 먼저 내려요",
                $"착지 가속이 기대는 방향 꺾기 3 → 2도 거부(이어진 칸은 끝까지 찍혀 있어야 함) 「{reason}」");

            ClickNode(GrowthNode.FastFeet, PointerEventData.InputButton.Right);
            yield return 0.05;
            reason = Refusal();
            Check(run.GrowthRank(GrowthNode.FastFeet) == 0 && reason.Contains("찍은 단계"), $"찍지 않은 빠른 발 우클릭 → 거부 「{reason}」");

            ClickNode(GrowthNode.SpinPunch, PointerEventData.InputButton.Left);
            yield return 0.05;
            reason = Refusal();
            // The footer says the tree's own reason (user 12/11: not 「상위 노드를 해금해야 해요」): the row points still
            // missing, or the cards above it waits for, by name and rank (「「인간 볼링」 2단계·「퇴치 수당」 먼저」).
            var detail = TreeWindow().Find("PreparationBody/GrowthTraitPage/TraitDetail");
            string condition = StripTags(detail?.Find("Condition")?.GetComponent<TMP_Text>()?.text ?? "").Replace("\n", " / ");
            string expectedReason = GrowthTree.SpendRefusal(run, s, GrowthNode.SpinPunch) ?? "";
            bool named = expectedReason.Contains("포인트 더") || expectedReason.EndsWith(" 먼저") && expectedReason.Contains("인간 볼링");
            // The longer reason under 「선행: …」 stays inside the condition box and the footer box (no spill over the rules).
            var conditionText = detail?.Find("Condition")?.GetComponent<TMP_Text>();
            var warning = RefusalText();
            bool fits = conditionText != null && warning != null && Drawn(conditionText) && Drawn(warning)
                && conditionText.textBounds.size.y <= conditionText.rectTransform.rect.height + 0.5f
                && warning.textBounds.size.x <= warning.rectTransform.rect.width + 0.5f;
            string sizes = $"상세 칸 글자 {conditionText?.fontSize:0.#} 높이 {conditionText?.textBounds.size.y:0.#}/{conditionText?.rectTransform.rect.height:0.#},"
                + $" 아래 경고 글자 {warning?.fontSize:0.#} 폭 {warning?.textBounds.size.x:0.#}/{warning?.rectTransform.rect.width:0.#}";
            yield return Capture("tree_refusal.png");
            Check(run.GrowthRank(GrowthNode.SpinPunch) == 0 && reason == expectedReason && named && condition.Contains(expectedReason) && fits,
                $"이어진 윗칸이 없는 회전 주먹 왼쪽 클릭 → 거부 「{reason}」(트리의 이유 「{expectedReason}」), 상세 칸 「{condition}」 ({sizes}): {shotPath}");
            yield return 1.6;
            Check(Refusal() == "", "거부 글자는 잠시 뒤 사라짐");
        }

        private static IEnumerator HoverShowsDescribe()
        {
            GrowthTree.DevApply(JetBuild);
            var top = TreeWindow().Find("PreparationBody/GrowthTraitPage/Tree")?.GetComponent<ScrollRect>();
            if (top != null) top.verticalNormalizedPosition = 1f;
            yield return null;
            var window = TreeWindow();
            var node = NodeObject(GrowthNode.Bulldozer);
            ExecuteEvents.Execute(node, new PointerEventData(EventSystem.current), ExecuteEvents.pointerEnterHandler);
            yield return null;
            var tip = window.Find("PreparationBody/GrowthTraitPage/TraitDetail") as RectTransform;
            var detail = tip != null ? tip.Find("Effects/Description")?.GetComponent<TMP_Text>() : null;
            string text = detail != null ? StripTags(detail.text) : "";
            string expected = StripTags(GrowthTree.Describe(GrowthNode.Bulldozer, session.GrowthSettings, session.GrowthBases, 1));
            bool placed = tip != null && tip.gameObject.activeInHierarchy && window.rect.Contains(InWindow(window, tip).min)
                && window.rect.Contains(InWindow(window, tip).max) && !InWindow(window, tip).Overlaps(InWindow(window, (RectTransform)node.transform));
            // The rank reads 「1 / 1」, or 「1/1 · 2번 키」 in the badge since 12/11 (ojs96).
            string panel = AllText(tip != null ? tip.gameObject : null);
            bool rank = panel.Replace(" ", "").Contains("1/1");
            Check(placed && panel.Contains("불도저") && rank && text.Contains(expected) && detail != null && Fits(detail),
                $"불도저에 마우스 → 설명 창(Describe, 창 안, 칸을 안 가림): {text}"
                + (placed && rank && text.Contains(expected) ? "" : $" (창 안·안 가림 {placed}, 단계 1/1 {rank}, 설명 일치 {text.Contains(expected)})"));
            var hidden = CardsUnder(window, tip, GrowthNode.Bulldozer);
            Check(hidden.Count == 0, $"가운데 줄기 칸(불도저)의 설명 창이 다른 칸을 가리지 않음 (가린 칸 {hidden.Count}개 {string.Join("·", hidden)})");
            yield return Capture("tree_v2.png");
            Check(shotSaved, $"트리 창 캡처(스킬 셋 빌드 {GrowthTree.SpentPoints(session.Progress)}포인트, 불도저에 마우스): {shotPath}");
            ExecuteEvents.Execute(node, new PointerEventData(EventSystem.current), ExecuteEvents.pointerExitHandler);
            yield return null;
            Check(tip != null && tip.gameObject.activeSelf, "마우스가 떠나도 고정 상세 영역 유지");
        }

        // Last-row nodes can be inspected without moving the whole tree.
        private static IEnumerator TreeShowsLastRowWithoutScrolling()
        {
            GrowthTree.DevApply(JetBuild);
            yield return null;
            var window = TreeWindow();
            var frame = window.Find("PreparationBody/GrowthTraitPage/Tree") as RectTransform;
            var scroll = frame != null ? frame.GetComponent<ScrollRect>() : null;
            if (scroll == null) { Check(false, "트리 뷰포트 없음"); yield break; }
            var view = TreeView(window);
            var node = NodeObject(GrowthNode.Jetpack);
            var jet = InWindow(window, (RectTransform)node.transform);
            // The fifth row's label: its threshold 「40점 이상 필요」 since 12/11 (ojs96), 「5줄」 before.
            var caption = RowCaptionRect(4);
            Check(Inside(view, jet) && caption != null && Inside(view, InWindow(window, caption)) && scroll.verticalScrollbar == null,
                $"제트팩과 5줄 라벨(「{RowCaption(4)}」)이 처음부터 보임");
            var before = scroll.content.anchoredPosition;
            ExecuteEvents.ExecuteHierarchy(node, new PointerEventData(EventSystem.current) { scrollDelta = new Vector2(0f, -6f) }, ExecuteEvents.scrollHandler);
            ExecuteEvents.Execute(node, new PointerEventData(EventSystem.current), ExecuteEvents.pointerEnterHandler);
            yield return null;
            var tip = window.Find("PreparationBody/GrowthTraitPage/TraitDetail") as RectTransform;
            Check((scroll.content.anchoredPosition - before).sqrMagnitude < .01f
                && tip != null && AllText(tip.gameObject).Contains(GrowthTree.Info(GrowthNode.Jetpack).Name)
                && !InWindow(window, tip).Overlaps(jet), "휠로 트리가 움직이지 않고 5줄에 바로 마우스를 올려 상세 확인");
            ExecuteEvents.Execute(node, new PointerEventData(EventSystem.current), ExecuteEvents.pointerExitHandler);
        }

        private static IEnumerator VehicleButtonOpensWindow()
        {
            var s = session.GrowthSettings;
            long stars = session.Progress.Stars;
            Check(Click("GrowthVehicleButton"), "트리 창의 「탈것」 단추 클릭");
            yield return null;
            var panel = GameObject.Find("GrowthVehicleWindow");
            string text = AllText(panel);
            // Since 12/11 (ojs96) a vehicle's row shows its name and speed; the tomorrow vehicle's row says 「선택 중」, and a
            // locked one 「별 N개 더 필요」 (no stars-to-unlock line on an unlocked row, no 「E로 내리면…」 line under 도보).
            int tomorrow = session.TomorrowVehicleTier;
            bool rows = panel != null;
            for (int t = 0; rows && t < s.Vehicles.Count; t++)
            {
                string row = AllText(panel != null ? panel.transform.Find("Vehicle" + t)?.gameObject : null);
                rows = row.Contains(t == 0 ? "도보" : s.VehicleAt(t).name) && row.Contains($"{session.VehicleSpeed(t):0.#} m/s")
                    && row.Contains("선택 중") == (t == tomorrow);
            }
            Check(rows && text.Contains("모든 탈것 해금 완료"),
                $"탈것 창: 지금 탈것(내일 {tomorrow}단계 줄에 「선택 중」), 탈것별 속도, 마지막 탈것: " + text.Replace("\n", " / "));
            // The stars each vehicle opens at: with no stars every vehicle row shows all of its threshold still to go.
            GrowthTree.DevSetStars(0);
            yield return null;
            yield return null;
            var thresholds = new StringBuilder();
            bool ladder = panel != null;
            for (int t = 1; t < s.Vehicles.Count; t++)
            {
                string row = AllText(panel != null ? panel.transform.Find("Vehicle" + t)?.gameObject : null).Replace("\n", " ");
                ladder &= row.Contains($"별 {s.VehicleAt(t).stars:N0}개");
                thresholds.Append(t > 1 ? " / " : "").Append(row.Trim());
            }
            GrowthTree.DevSetStars(stars);
            yield return null;
            yield return null;
            Check(ladder, "별 0개: 탈것마다 해금 별 문턱(「별 N개 더 필요」): " + thresholds);
            GrowthTree.DevSetStars(40);
            yield return null;
            yield return null;
            text = AllText(panel);
            Check(text.Contains("자전거") && text.Contains("오토바이까지 별 15개 남음") && text.Contains("40 / 55"), "별 40개: 「오토바이까지 별 15개」: " + text.Replace("\n", " / "));
            yield return Capture("vehicle_window.png");
            Check(shotSaved, "탈것 창 캡처(별 40개): " + shotPath);
            GrowthTree.DevSetStars(stars);
            yield return null;
            Check(Click("GrowthTraitTab") && panel != null && !panel.activeSelf, "「특성 트리」 탭으로 돌아감");
        }

        // ── helpers ──
        private static RectTransform TreeWindow()
        {
            var window = GameObject.Find("GrowthTreeWindow");
            if (window == null) throw new Exception("특성 창 없음");
            return (RectTransform)window.transform;
        }

        private static GameObject NodeObject(GrowthNode node) => GameObject.Find("GrowthNode_" + node);

        // The tree frame (its scroll view) in window units.
        private static Rect TreeView(RectTransform window)
        {
            var viewport = window.Find("PreparationBody/GrowthTraitPage/Tree/Viewport") as RectTransform;
            return viewport != null ? InWindow(window, viewport) : Rect.zero;
        }

        private static bool Inside(Rect outer, Rect inner)
            => inner.xMin >= outer.xMin - 0.5f && inner.xMax <= outer.xMax + 0.5f && inner.yMin >= outer.yMin - 0.5f && inner.yMax <= outer.yMax + 0.5f;

        // The other cards the text box covers, counting only what the frame shows (a card scrolled away is not covered).
        private static List<string> CardsUnder(RectTransform window, RectTransform tip, GrowthNode hovered)
        {
            var hidden = new List<string>();
            if (tip == null) return hidden;
            var view = TreeView(window);
            var box = InWindow(window, tip);
            foreach (GrowthNode other in System.Enum.GetValues(typeof(GrowthNode)))
            {
                if (other == hovered) continue;
                var card = InWindow(window, (RectTransform)NodeObject(other).transform);
                var shown = Rect.MinMaxRect(Mathf.Max(card.xMin, view.xMin), Mathf.Max(card.yMin, view.yMin), Mathf.Min(card.xMax, view.xMax), Mathf.Min(card.yMax, view.yMax));
                if (shown.width > 0.5f && shown.height > 0.5f && box.Overlaps(shown)) hidden.Add(GrowthTree.Info(other).Name);
            }
            return hidden;
        }

        // WCAG contrast ratio of two opaque colours.
        private static float Contrast(Color a, Color b)
        {
            float la = a.linear.r * 0.2126f + a.linear.g * 0.7152f + a.linear.b * 0.0722f;
            float lb = b.linear.r * 0.2126f + b.linear.g * 0.7152f + b.linear.b * 0.0722f;
            return (Mathf.Max(la, lb) + 0.05f) / (Mathf.Min(la, lb) + 0.05f);
        }

        // A rect's corners in the window's own units (the window is scaled to fit the screen).
        private static Rect InWindow(RectTransform window, RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Vector2 min = window.InverseTransformPoint(corners[0]), max = window.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(Mathf.Min(min.x, max.x), Mathf.Min(min.y, max.y), Mathf.Max(min.x, max.x), Mathf.Max(min.y, max.y));
        }

        // The rendered text stays inside its box (auto-sized text that still spills past it fails).
        private static bool Fits(TMP_Text text)
        {
            text.ForceMeshUpdate();
            var box = text.rectTransform.rect;
            var bounds = text.textBounds;
            return text.text.Length > 0 && bounds.size.x <= box.width + 0.5f && bounds.size.y <= box.height + 0.5f
                && bounds.min.x >= box.xMin - 0.5f && bounds.max.x <= box.xMax + 0.5f && bounds.min.y >= box.yMin - 0.5f && bounds.max.y <= box.yMax + 0.5f;
        }

        private static string KeyBadge(GrowthNode node)
        {
            var key = NodeObject(node)?.transform.Find("KeyBadge/Key")?.GetComponent<TMP_Text>();
            return key != null && key.gameObject.activeInHierarchy ? key.text : "";
        }

        // The card colour, the rank badge colour and the border's thickness, which together tell the state. Since 12/11
        // (ojs96) a full card and a taken one share both colours; the full one has the thicker border (2.8 against 2).
        private static string Look(GrowthNode node)
        {
            var obj = NodeObject(node);
            var card = obj != null ? obj.GetComponent<Image>() : null;
            var badge = obj != null ? obj.transform.Find("RankBadge")?.GetComponent<Image>() : null;
            var border = obj != null ? obj.GetComponent<Outline>() : null;
            return card == null || badge == null ? "?" : ColorUtility.ToHtmlStringRGBA(card.color) + "/" + ColorUtility.ToHtmlStringRGBA(badge.color)
                + "/" + (border != null && border.enabled ? border.effectDistance.x.ToString("0.0", CultureInfo.InvariantCulture) : "-");
        }

        private static string CardColour(GrowthNode node)
        {
            var card = NodeObject(node)?.GetComponent<Image>();
            return card != null ? ColorUtility.ToHtmlStringRGBA(card.color) : "?";
        }

        // A card no look is compared on, for the pointer to rest on.
        private const GrowthNode LookRest = GrowthNode.AirPay;

        private static void PointAt(GrowthNode node, bool enter)
        {
            var target = NodeObject(node);
            if (target == null) return;
            if (enter) ExecuteEvents.Execute(target, new PointerEventData(EventSystem.current), ExecuteEvents.pointerEnterHandler);
            else ExecuteEvents.Execute(target, new PointerEventData(EventSystem.current), ExecuteEvents.pointerExitHandler);
        }

        // Taken nodes of each colour group: 폰 지킴 (맞기), 긴 팔 (싸우기), 공중 조종 (이용하기), 점프력 (공통), 무적 질주 (스킬).
        private static bool ThemeLooks()
        {
            var cards = new HashSet<string>();
            foreach (var node in new[] { GrowthNode.PhoneGuard, GrowthNode.LongArm, GrowthNode.AirControl, GrowthNode.JumpPower, GrowthNode.Unstoppable })
            {
                var card = NodeObject(node)?.GetComponent<Image>();
                if (card != null) cards.Add(ColorUtility.ToHtmlStringRGB(card.color));
            }
            return cards.Count == 5;
        }

        // The text beside a row: 「RowRequirement」 (its threshold, 12/11 ojs96) or the older 「RowLabel」.
        private static RectTransform RowCaptionRect(int row)
        {
            var content = GameObject.Find("GrowthTreeWindow/PreparationBody/GrowthTraitPage/Tree/Viewport/Content")?.transform;
            if (content == null) return null;
            return (content.Find("RowRequirement" + row) ?? content.Find("RowLabel" + row)) as RectTransform;
        }

        private static string RowCaption(int row)
        {
            var caption = RowCaptionRect(row)?.GetComponent<TMP_Text>();
            return caption != null ? StripTags(caption.text).Replace("\n", " ") : "(없음)";
        }

        // The refusal text where it shows now: a note by the card (「GrowthRefusal」) or, since 12/11 (ojs96), the
        // window's footer warning (「Growth Warning」). Empty when none is showing.
        private static TMP_Text RefusalText()
        {
            var refusal = GameObject.Find("GrowthRefusal");
            if (refusal == null) refusal = GameObject.Find("Growth Warning");
            return refusal != null ? refusal.GetComponentInChildren<TMP_Text>() : null;
        }

        private static string Refusal()
        {
            var text = RefusalText();
            return text != null ? text.text : "";
        }

        private static string AllText(GameObject root)
        {
            if (root == null) return "";
            var text = new StringBuilder();
            foreach (var label in root.GetComponentsInChildren<TMP_Text>()) text.Append(StripTags(label.text)).Append('\n');
            return text.ToString();
        }

        private static Button SettlementGrowthButton()
        {
            foreach (var button in UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None))
            {
                var label = button.GetComponentInChildren<TMP_Text>();
                if (label != null && label.text == "특성 트리 · 탈것" && button.gameObject.activeInHierarchy) return button;
            }
            return null;
        }

        private static bool ClickNode(GrowthNode node, PointerEventData.InputButton button) => ClickOn(NodeObject(node), button);

        // A pointer click with this button at the element's centre, after checking that the element is the top UI there.
        private static bool ClickOn(GameObject target, PointerEventData.InputButton button)
        {
            if (target == null) return false;
            var rect = (RectTransform)target.transform;
            // A card scrolled out of the tree frame is brought into view first, as a player scrolls to it.
            var scroll = target.GetComponentInParent<ScrollRect>();
            if (scroll != null) ScrollIntoView(scroll, rect);
            var canvas = target.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center)),
                button = button,
            };
            var hits = new List<RaycastResult>();
            if (EventSystem.current != null) EventSystem.current.RaycastAll(pointer, hits);
            bool reachable = hits.Count > 0 && (hits[0].gameObject == target || hits[0].gameObject.transform.IsChildOf(target.transform));
            if (!reachable) Log($"{target.name}: UI 레이캐스트로 닿지 않음 ({(hits.Count > 0 ? hits[0].gameObject.name : "없음")})");
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
            return reachable;
        }

        private static void ScrollIntoView(ScrollRect scroll, RectTransform rect)
        {
            var view = scroll.viewport;
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            float bottom = view.InverseTransformPoint(corners[0]).y, top = view.InverseTransformPoint(corners[1]).y;
            float shift = bottom < view.rect.yMin ? view.rect.yMin - bottom : top > view.rect.yMax ? view.rect.yMax - top : 0f;
            if (Mathf.Abs(shift) < 0.01f) return;
            scroll.content.anchoredPosition += Vector2.up * shift;
            Canvas.ForceUpdateCanvases();
        }

        private static RectTransform OverlayRect()
        {
            var root = GameObject.Find("GrowthOverlay");
            return root != null ? (RectTransform)root.transform : null;
        }

        // A point in the overlay canvas, from its centre (+x right, +y up).
        private static Vector2 OverlayPoint(Component part)
        {
            var overlay = OverlayRect();
            var rect = (RectTransform)part.transform;
            return overlay == null ? Vector2.zero : (Vector2)overlay.InverseTransformPoint(rect.TransformPoint(rect.rect.center));
        }

        private static bool InsideOverlay(RectTransform rect)
        {
            var overlay = OverlayRect();
            if (overlay == null) return false;
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            foreach (var corner in corners) if (!overlay.rect.Contains((Vector2)overlay.InverseTransformPoint(corner))) return false;
            return true;
        }

        private static TMP_Text Callout(string words)
        {
            var overlay = OverlayRect();
            if (overlay == null) return null;
            foreach (var text in overlay.GetComponentsInChildren<TMP_Text>())
                if (text.text == words && text.transform.parent != null && text.transform.parent.name.StartsWith("GrowthCallout", StringComparison.Ordinal)) return text;
            return null;
        }

        private static RectTransform SlotRect(int key)
        {
            var slot = GameObject.Find("GrowthSkillSlot_" + key);
            return slot != null ? (RectTransform)slot.transform : null;
        }

        private static string SlotsShown()
        {
            string keys = "";
            for (int key = 1; key <= 3; key++) if (SlotRect(key) != null) keys += key;
            return keys;
        }

        private static string SlotKey(int key) => SlotRect(key)?.Find("KeyBadge/Key")?.GetComponent<TMP_Text>()?.text ?? "";

        // Charge bolts shown beside a slot (ChargeBolt0..1, enabled = one held charge).
        private static int Bolts(int key)
        {
            var slot = SlotRect(key);
            int count = 0;
            if (slot != null) foreach (Transform part in slot) if (part.name.StartsWith("ChargeBolt", StringComparison.Ordinal) && part.GetComponent<Image>().enabled) count++;
            return count;
        }

        private static string SlotSeconds(int key)
        {
            var seconds = SlotRect(key)?.Find("Seconds");
            return seconds != null && seconds.gameObject.activeSelf ? seconds.GetComponent<TMP_Text>().text : "";
        }

        private static bool HasFuel(int key) => SlotRect(key)?.Find("Fuel") != null;

        // The jetpack fuel bar at the top center; only found while it is shown.
        private static GameObject FuelGauge() => GameObject.Find("JetpackFuel");

        private static float FuelFill()
        {
            var fill = FuelGauge()?.transform.Find("Fill") as RectTransform;
            return fill != null && fill.gameObject.activeSelf ? fill.anchorMax.x : 0f;
        }
    }
}
