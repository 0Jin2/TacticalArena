using UnityEngine;
using UnityEngine.Purchasing;
using System.Collections.Generic;

public class IAPManager : MonoBehaviour, IStoreListener
{
    public static IAPManager Instance;

    private static IStoreController storeController;
    private static IExtensionProvider storeExtensionProvider;

    [Header("결과 안내 (결제창이 닫혀 있을 때)")]
    public GameObject resultPopupPrefab; // ResultPopup 프리팹
    public Transform popupParent;        // 팝업이 표시될 Canvas Transform

    [System.Serializable]
    public class ProductInfo
    {
        public string id;       // Google Play 콘솔의 제품 ID
    }

    [Header("상품 목록 (화면은 CurrencyShopUI 가 그린다)")]
    public List<ProductInfo> products = new List<ProductInfo>();

    /// <summary>결제 중이거나 서버가 영수증을 확인하는 중</summary>
    public static bool Busy { get; private set; }
    /// <summary>가격을 받았거나 Busy 가 바뀔 때</summary>
    public static event System.Action StateChanged;

    public static void ReleaseBusy() { SetBusy(false); }

    private static void SetBusy(bool value)
    {
        Busy = value;
        if (StateChanged != null) StateChanged();
    }

    /// <summary>스토어가 알려 준 가격 글자. 아직 팔 수 없는 상품이면 null</summary>
    public string PriceString(string productId)
    {
        Product product = Find(productId);
        return product != null ? product.metadata.localizedPriceString : null;
    }

    public decimal PriceValue(string productId)
    {
        Product product = Find(productId);
        return product != null ? product.metadata.localizedPrice : 0;
    }

    /// <summary>스토어가 알려 준 통화 코드 (KRW, USD …). 모르면 빈 글자</summary>
    public string CurrencyCode(string productId)
    {
        Product product = Find(productId);
        return product != null && product.metadata.isoCurrencyCode != null ? product.metadata.isoCurrencyCode : "";
    }

    private static Product Find(string productId)
    {
        if (storeController == null) return null;
        Product product = storeController.products.WithID(productId);
        return product != null && product.availableToPurchase ? product : null;
    }

    private void Awake()
    {
        if (Instance == null) Instance = this;
    }

    private void Start()
    {
        InitializeIAP();
    }

    private void InitializeIAP()
    {
        if (storeController != null) return;

        var builder = ConfigurationBuilder.Instance(StandardPurchasingModule.Instance());

        foreach (var p in products)
        {
            builder.AddProduct(p.id, ProductType.Consumable);
        }

        UnityPurchasing.Initialize(this, builder);
        Debug.Log("🛒 IAP 초기화 요청됨");
    }

    public void OnInitialized(IStoreController controller, IExtensionProvider extensions)
    {
        Debug.Log("✅ IAP 초기화 성공");

        storeController = controller;
        storeExtensionProvider = extensions;

        ShopServer.Refresh();
        SetBusy(false);   // 결제창에 가격을 다시 그리게 알림
    }

    public void OnInitializeFailed(InitializationFailureReason error)
    {
        Debug.LogWarning($"❌ IAP 초기화 실패: {error}");
        ShowPopup($"구매 시스템 초기화 실패: {error}");
    }

    public void OnInitializeFailed(InitializationFailureReason error, string message)
    {
        Debug.LogWarning($"❌ IAP 초기화 실패: {error}, {message}");
        ShowPopup($"구매 시스템 초기화 실패: {message}");
    }

    public PurchaseProcessingResult ProcessPurchase(PurchaseEventArgs e)
    {
        Debug.Log($"🎉 구매 성공: {e.purchasedProduct.definition.id}");

        // 서버가 영수증을 확인하고 젬을 준 뒤에만 "구매 확정"한다.
        // 그 전에 앱이 꺼지면 다음 실행 때 같은 결제가 다시 전달되어 이어서 처리된다.
        Product product = e.purchasedProduct;
        var param = new BackEnd.Param();
        param.Add("receipt", product.receipt);
        SetBusy(true);
        ShopServer.Call("purchase", param, json =>
        {
            storeController.ConfirmPendingPurchase(product);
            SetBusy(false);
            int added = int.Parse(json["added"].ToString());
            if (added > 0) ShowPopup($"💎 젬 {added:N0}개가 성공적으로 지급되었습니다!");
        }, error =>
        {
            SetBusy(false);
            if (error == "test receipt")
            {
                storeController.ConfirmPendingPurchase(product);
                ShowPopup("에디터 시험 결제에는 젬을 지급하지 않아요.\n휴대폰에서 시험해 주세요.");
                return;
            }
            ShowPopup("결제 확인에 실패했어요.\n게임을 다시 켜면 다시 확인합니다.");
        });

        return PurchaseProcessingResult.Pending;
    }

    public void OnPurchaseFailed(Product product, PurchaseFailureReason failureReason)
    {
        SetBusy(false);
        Debug.LogWarning($"❌ 구매 실패: {product.definition.id}, 이유={failureReason}");
        ShowPopup(failureReason == PurchaseFailureReason.UserCancelled ? "결제를 취소했어요." : $"구매 실패: {failureReason}");
    }

    public void BuyProduct(string productId)
    {
        if (Busy) return;

        if (storeController == null)
        {
            Debug.LogWarning("❌ IAP 미초기화 상태에서 구매 시도");
            ShowPopup("구매가 불가능합니다. 잠시 후 다시 시도해주세요.");
            return;
        }

        // 서버 차트에 없는 상품은 결제창을 열지 않는다 (돈만 나가고 젬을 못 받는 일 방지)
        if (ShopServer.IapJem(productId) <= 0)
        {
            ShopServer.Refresh();
            ShowPopup("이 상품은 판매 준비 중이에요.");
            return;
        }

        Product product = storeController.products.WithID(productId);
        if (product != null && product.availableToPurchase)
        {
            SetBusy(true);
            storeController.InitiatePurchase(productId);
        }
        else
        {
            Debug.LogWarning("❌ 상품이 구매 불가 상태");
            ShowPopup("이 상품은 현재 구매할 수 없습니다.");
        }
    }

    private void ShowPopup(string message)
    {
        if (CurrencyShopUI.Notify(message)) return;

        IAPManager host = Instance != null ? Instance : this;
        if (host.resultPopupPrefab != null && host.popupParent != null)
        {
            var popup = Instantiate(host.resultPopupPrefab, host.popupParent);
            var script = popup.GetComponent<ResultPopup>();
            if (script != null)
            {
                script.SetMessage(message);
            }
        }
        else
        {
            Debug.Log($"[Popup] {message}");
        }
    }
}
