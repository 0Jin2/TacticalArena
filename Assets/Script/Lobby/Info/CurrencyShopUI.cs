using System;
using System.Collections.Generic;
using BackEnd;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// CurrencyShopUI : 로비 상단의 골드/젬을 누르면 열리는 결제창 (Currency_BG 에 붙어 있음)
//   - [젬 충전]   : Google 결제 → 서버가 영수증 확인 → 젬 지급 (IAPManager)
//   - [골드 교환] : 젬을 골드로 바꾼다 (서버 펑션 exchangeGem)
//   - [무료 받기] : 광고를 보고 받는다 (AdRewardManager)
// 화면 오브젝트는 메뉴 Tools > TAA > 결제창 다시 만들기 가 만들고 인스펙터에 연결한다.
// ─────────────────────────────────────────────────────────────────────────────
public class CurrencyShopUI : MonoBehaviour
{
    [Serializable]
    public class GemCard
    {
        public string productId;
        public int defaultJem;
        public Button button;
        public TMP_Text amountText;
        public TMP_Text priceText;
        public GameObject bonusBadge;
        public TMP_Text bonusText;
    }

    [Serializable]
    public class GoldCard
    {
        public string itemId;
        public string itemName;
        public int defaultGold;
        public int defaultJem;
        public Button button;
        public TMP_Text amountText;
        public TMP_Text priceText;
    }

    [Serializable]
    public class AdCard
    {
        public string itemId;       // ad_gold / ad_jem
        public int defaultAmount;
        public int defaultLimit;
        public Button button;
        public TMP_Text amountText;
        public TMP_Text leftText;
    }

    [Header("탭 (0 젬 충전, 1 골드 교환, 2 무료 받기)")]
    public Button[] tabButtons;
    public Image[] tabImages;
    public GameObject[] tabPages;
    public Sprite tabOnSprite;
    public Sprite tabOffSprite;
    public Color tabOnColor = Color.white;
    public Color tabOffColor = Color.gray;

    [Header("상품")]
    public List<GemCard> gemCards = new List<GemCard>();
    public List<GoldCard> goldCards = new List<GoldCard>();
    public List<AdCard> adCards = new List<AdCard>();

    [Header("확인 창")]
    public GameObject confirmRoot;
    public TMP_Text confirmText;
    public Button confirmYes;
    public Button confirmNo;

    [Header("안내 창")]
    public GameObject noticeRoot;
    public TMP_Text noticeText;
    public Button noticeOk;

    [Header("처리 중 (모든 버튼 잠금)")]
    public GameObject busyRoot;

    [Header("효과음")]
    public AudioSource clickSound;

    private static CurrencyShopUI opened;
    private Action onYes;
    private bool exchanging;
    private float busySince;
    private bool wired;

    /// <summary>결제창이 열려 있으면 그 안에 안내를 띄우고 true</summary>
    public static bool Notify(string message)
    {
        if (opened == null || !opened.isActiveAndEnabled) return false;
        opened.ShowNotice(message);
        return true;
    }

    // 상단 골드 / 젬을 눌렀을 때 (인스펙터의 Button > OnClick 에 연결됨)
    public void OpenGem() { Open(0); }
    public void OpenGold() { Open(1); }

    private void Open(int tab)
    {
        gameObject.SetActive(true);
        Wire();
        HidePanels();
        ShowTab(tab);
        ShopServer.RefreshIfStale();   // 평소에는 갖고 있는 값을 그대로 쓴다
    }

    private void Wire()
    {
        if (wired) return;
        wired = true;

        for (int i = 0; i < tabButtons.Length; i++)
        {
            int index = i;
            tabButtons[i].onClick.AddListener(() => { Click(); ShowTab(index); });
        }
        foreach (var card in gemCards)
        {
            var c = card;
            c.button.onClick.AddListener(() => { Click(); BuyGem(c); });
        }
        foreach (var card in goldCards)
        {
            var c = card;
            c.button.onClick.AddListener(() => { Click(); AskExchange(c); });
        }
        foreach (var card in adCards)
        {
            var c = card;
            c.button.onClick.AddListener(() => { Click(); WatchAd(c); });
        }
        confirmYes.onClick.AddListener(() =>
        {
            Click();
            confirmRoot.SetActive(false);
            var action = onYes;
            onYes = null;
            if (action != null) action();
        });
        confirmNo.onClick.AddListener(() => { Click(); confirmRoot.SetActive(false); });
        noticeOk.onClick.AddListener(() => { Click(); noticeRoot.SetActive(false); });
    }

    private void OnEnable()
    {
        opened = this;
        Wire();
        ShopServer.Changed += Redraw;
        IAPManager.StateChanged += Redraw;
        AdRewardManager.StateChanged += Redraw;
        Redraw();
    }

    private void OnDisable()
    {
        ShopServer.Changed -= Redraw;
        IAPManager.StateChanged -= Redraw;
        AdRewardManager.StateChanged -= Redraw;
        if (opened == this) opened = null;
    }

    private void Update()
    {
        // 결제 응답이 끝내 오지 않아도 화면이 영원히 잠기지 않게 1분 뒤에는 풀어 준다
        if (busyRoot.activeSelf && Time.unscaledTime - busySince > 60f)
        {
            exchanging = false;
            IAPManager.ReleaseBusy();
            busyRoot.SetActive(false);
        }
    }

    private void HidePanels()
    {
        confirmRoot.SetActive(false);
        noticeRoot.SetActive(false);
    }

    private void ShowTab(int tab)
    {
        for (int i = 0; i < tabPages.Length; i++)
        {
            bool on = i == tab;
            tabPages[i].SetActive(on);
            tabImages[i].sprite = on ? tabOnSprite : tabOffSprite;
            tabImages[i].color = on ? tabOnColor : tabOffColor;
        }
        Redraw();
    }

    private void Redraw()
    {
        DrawGemCards();

        foreach (var c in goldCards)
        {
            c.amountText.text = $"골드 {Gold(c):N0}";
            c.priceText.text = $"젬 {Cost(c):N0}";
        }

        foreach (var c in adCards)
        {
            int limit = ShopServer.AdLimit(c.itemId, c.defaultLimit);
            int used = c.itemId == "ad_gold" ? ShopServer.AdGold : ShopServer.AdJem;
            int left = Mathf.Max(0, limit - used);
            string unit = c.itemId == "ad_gold" ? "골드" : "젬";
            c.amountText.text = $"{unit} {ShopServer.AdAmount(c.itemId, c.defaultAmount):N0}";
            c.leftText.text = $"광고 보기 {left}/{limit}";
            c.button.interactable = left > 0 && (AdRewardManager.Instance == null || !AdRewardManager.Instance.Busy);
        }

        bool busy = exchanging || IAPManager.Busy;
        if (busy && !busyRoot.activeSelf) busySince = Time.unscaledTime;
        busyRoot.SetActive(busy);
    }

    private void DrawGemCards()
    {
        var iap = IAPManager.Instance;
        // 가장 작은 상품의 "1원당 젬"을 기준으로 보너스 % 를 계산한다.
        // 단, 스토어가 준 가격이 서로 비교할 수 있을 때만 계산한다. (PricesComparable)
        bool showBonus = PricesComparable(iap);
        double baseRate = 0;
        if (showBonus)
            baseRate = Jem(gemCards[0]) / (double)iap.PriceValue(gemCards[0].productId);

        foreach (var c in gemCards)
        {
            string price = iap != null ? iap.PriceString(c.productId) : null;
            c.amountText.text = $"젬 {Jem(c):N0}";
            c.priceText.text = price ?? "준비 중";

            int bonus = 0;
            if (showBonus && baseRate > 0)
                bonus = Mathf.RoundToInt((float)((Jem(c) / (double)iap.PriceValue(c.productId) / baseRate - 1) * 100));
            c.bonusBadge.SetActive(bonus > 0);
            c.bonusText.text = $"+{bonus}%";
        }
    }

    /// <summary>
    /// 보너스 % 를 계산해도 되는지 확인한다.
    ///   - 모든 상품의 가격을 스토어에서 받았고
    ///   - 통화가 모두 같고
    ///   - 큰 상품일수록 가격이 비싸야 한다. (젬 개수 순서와 가격 순서가 같음)
    /// 하나라도 어긋나면(예: 에디터 가짜 스토어가 상품마다 다른 가격을 줄 때) 보너스를 숨긴다.
    /// </summary>
    private bool PricesComparable(IAPManager iap)
    {
        if (iap == null || gemCards.Count == 0) return false;

        string currency = null;
        decimal previousPrice = 0;
        int previousJem = 0;
        foreach (var c in gemCards)
        {
            if (iap.PriceString(c.productId) == null) return false;
            decimal price = iap.PriceValue(c.productId);
            if (price <= 0) return false;

            string code = iap.CurrencyCode(c.productId);
            if (currency == null) currency = code;
            else if (code != currency) return false;

            int jem = Jem(c);
            if (previousJem > 0 && jem > previousJem && price <= previousPrice) return false;
            previousPrice = price;
            previousJem = jem;
        }
        return true;
    }

    private static int Jem(GemCard c)
    {
        int jem = ShopServer.IapJem(c.productId);
        return jem > 0 ? jem : c.defaultJem;
    }

    private static int Gold(GoldCard c) { return ShopServer.ExchangeAmount(c.itemId, "gold", c.defaultGold); }
    private static int Cost(GoldCard c) { return ShopServer.ExchangeAmount(c.itemId, "jem", c.defaultJem); }

    private void BuyGem(GemCard c)
    {
        if (IAPManager.Instance == null) { ShowNotice("구매 시스템을 준비하고 있어요."); return; }
        IAPManager.Instance.BuyProduct(c.productId);   // 확인 창은 Google 결제창이 대신한다
    }

    private void AskExchange(GoldCard c)
    {
        if (!ShopServer.Loaded) { ShowNotice("내 정보를 불러오는 중이에요.\n잠시 후 다시 눌러 주세요."); ShopServer.Refresh(); return; }

        int gold = Gold(c), cost = Cost(c);
        if (ShopServer.Jem < cost)
        {
            Confirm("젬이 부족해요.\n젬 충전으로 이동할까요?", () => ShowTab(0));
            return;
        }
        Confirm($"젬 {cost:N0}개를 사용해서\n골드 {gold:N0}을 받을까요?", () => Exchange(c.itemId, gold));
    }

    private void Exchange(string itemId, int gold)
    {
        if (exchanging) return;
        exchanging = true;
        Redraw();

        var param = new Param();
        param.Add("itemId", itemId);
        ShopServer.Call("exchangeGem", param, json =>
        {
            exchanging = false;
            if (this == null) return;
            Redraw();
            ShowNotice($"골드 {gold:N0}을 받았어요!");
        }, error =>
        {
            exchanging = false;
            if (this == null) return;
            Redraw();
            ShowNotice(error == "not enough jem" ? "젬이 부족해요." : "교환하지 못했어요.\n잠시 후 다시 시도해 주세요.");
        });
    }

    private void WatchAd(AdCard c)
    {
        var ads = AdRewardManager.Instance;
        if (ads == null) { ShowNotice("광고를 준비하고 있어요."); return; }
        if (c.itemId == "ad_gold") ads.OnClickGoldAdReward();
        else ads.OnClickJemAdReward();
    }

    private void Confirm(string message, Action yes)
    {
        onYes = yes;
        confirmText.text = message;
        confirmRoot.SetActive(true);
    }

    private void ShowNotice(string message)
    {
        noticeText.text = message;
        noticeRoot.SetActive(true);
    }

    private void Click()
    {
        if (clickSound != null) clickSound.Play();
    }
}
