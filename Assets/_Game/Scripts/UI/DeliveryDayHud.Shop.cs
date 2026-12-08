using TMPro;
using UnityEngine;
namespace DeliveryRider
{
    public sealed partial class DeliveryDayHud
    {
        private RectTransform upgradeShop;
        private TMP_Text shopCash;
        private readonly UnityEngine.UI.Button[] upgradeButtons = new UnityEngine.UI.Button[4];
        private static readonly string[] UpgradeNames = { "인라인", "마네키네코", "손목밴드", "고급 철가방" };
        private static readonly string[] UpgradeDescriptions = {
            "이동속도 50% 증가", "배달 완료 시 50% 확률로\n배달 수수료 및 별점 두 배 획득",
            "사고 시 휴대폰 낙하 확률 18% → 3%",
            "일반 사고 음식 낙하 18% → 10%\n음식 탈취를 40% 확률로 방어" };
        private void OpenUpgradeShop()
        {
            if (!session.IsSettled || session.Progress.IsEnded || session.Economy == null) return;
            if (upgradeShop == null) BuildUpgradeShop();
            upgradeShop.gameObject.SetActive(true);
            upgradeShop.SetAsLastSibling();
            RefreshUpgradeShop();
        }
        private void RefreshUpgradeShop()
        {
            shopCash.text = $"업그레이드 상점     보유 별점 {session.Progress.Stars:N0}점\n한 번 구매하면 계속 보유 · 다음 날부터 적용";
            for (int i = 0; i < 4; i++)
            {
                var kind = (UpgradeKind)i;
                bool owned = session.Progress.Owns(kind);
                upgradeButtons[i].interactable = session.CanBuyUpgrade(kind);
                string label = owned ? "보유 중" : kind == UpgradeKind.Inline && session.Progress.Day < session.Economy.InlineSaleDay
                    ? $"{session.Economy.InlineSaleDay}일차부터 판매" : session.Progress.Stars < session.Economy.UpgradeStarPrice
                    ? $"{session.Economy.UpgradeStarPrice:N0}점 · 별점 부족" : $"{session.Economy.UpgradeStarPrice:N0}점 · 구매";
                SetLabel(upgradeButtons[i], label);
            }
        }
        private void BuildUpgradeShop()
        {
            var obj = new GameObject("UpgradeShop", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            upgradeShop = (RectTransform)obj.transform;
            upgradeShop.SetParent(settlementPanel.transform, false);
            PlaceShopRect(upgradeShop, 0f, 0f, 1f, 1f);
            obj.GetComponent<UnityEngine.UI.Image>().color = CartoonUiStyle.Paper;
            shopCash = ShopText("Heading", "", upgradeShop, 26f);
            PlaceShopRect(shopCash.rectTransform, .05f, .84f, .95f, .96f);
            for (int i = 0; i < 4; i++)
            {
                float top = .80f - i * .155f;
                var text = ShopText("Upgrade" + i, UpgradeNames[i] + "\n" + UpgradeDescriptions[i], upgradeShop, 23f);
                PlaceShopRect(text.rectTransform, .06f, top - .13f, .68f, top);
                var button = ShopButton("Purchase" + i, upgradeShop);
                PlaceShopRect((RectTransform)button.transform, .71f, top - .105f, .94f, top - .015f);
                int index = i;
                button.onClick.AddListener(() => { session.TryBuyUpgrade((UpgradeKind)index); RefreshUpgradeShop(); });
                upgradeButtons[i] = button;
            }
            var back = ShopButton("BackToSettlement", upgradeShop);
            PlaceShopRect((RectTransform)back.transform, .06f, .045f, .94f, .14f);
            SetLabel(back, "정산으로 돌아가기");
            back.onClick.AddListener(() => upgradeShop.gameObject.SetActive(false));
        }
        private TMP_Text ShopText(string name, string value, Transform parent, float size)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            obj.transform.SetParent(parent, false);
            var text = obj.GetComponent<TextMeshProUGUI>();
            text.font = summary.font; text.fontSize = size; text.enableAutoSizing = true; text.fontSizeMin = 14f; text.fontSizeMax = size;
            text.color = CartoonUiStyle.Ink; text.text = value; text.raycastTarget = false;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            return text;
        }
        private UnityEngine.UI.Button ShopButton(string name, Transform parent)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
            obj.transform.SetParent(parent, false);
            var image = obj.GetComponent<UnityEngine.UI.Image>(); image.color = CartoonUiStyle.Mint;
            var source = buyInline.GetComponent<UnityEngine.UI.Image>();
            if (source != null) { image.sprite = source.sprite; image.type = source.type; }
            var button = obj.GetComponent<UnityEngine.UI.Button>(); button.targetGraphic = image;
            CartoonUiStyle.Button(button);
            var text = ShopText("Label", "", obj.transform, 22f);
            text.alignment = TextAlignmentOptions.Center;
            PlaceShopRect(text.rectTransform, .04f, .06f, .96f, .94f);
            return button;
        }
        private static void PlaceShopRect(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = new Vector2(left, bottom); rect.anchorMax = new Vector2(right, top);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
