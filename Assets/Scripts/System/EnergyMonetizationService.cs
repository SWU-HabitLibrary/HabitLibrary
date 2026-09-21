using System;
using UnityEngine;
#if UNITY_PURCHASING
using UnityEngine.Purchasing;
#endif

public interface IRewardedEnergyAdProvider
{
    bool IsReady { get; }
    void Show(Action<bool> completed);
}

public class EnergyMonetizationService : MonoBehaviour
#if UNITY_PURCHASING
    , IStoreListener
#endif
{
    public const string EnergyProductId = "com.habitlibrary.energy3";
    public const int RewardedAdEnergy = 1;
    public const int PurchasedEnergy = 3;

    public static EnergyMonetizationService Instance { get; private set; }
    public string LocalizedEnergyPrice { get; private set; } = "₩1,000";
    public string LastStatus { get; private set; } = string.Empty;
    public event Action StatusChanged;

    private IRewardedEnergyAdProvider rewardedAdProvider;
    private bool initialized;
#if UNITY_PURCHASING
    private IStoreController storeController;
    private IExtensionProvider storeExtensions;
#endif

    public void Initialize()
    {
        if (initialized)
        {
            return;
        }

        initialized = true;
        Instance = this;
#if UNITY_PURCHASING
        ConfigurationBuilder builder = ConfigurationBuilder.Instance(StandardPurchasingModule.Instance());
        builder.AddProduct(EnergyProductId, ProductType.Consumable);
        UnityPurchasing.Initialize(this, builder);
#endif
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public void RegisterRewardedAdProvider(IRewardedEnergyAdProvider provider)
    {
        rewardedAdProvider = provider;
        SetStatus(provider != null && provider.IsReady ? "보상형 광고 준비 완료" : "광고를 불러오는 중입니다.");
    }

    public void ShowRewardedEnergyAd()
    {
#if UNITY_EDITOR
        GrantEnergy(RewardedAdEnergy, "editor-ad-" + Guid.NewGuid().ToString("N"), "광고 보상으로 에너지 1개를 받았습니다.");
#else
        if (rewardedAdProvider == null || !rewardedAdProvider.IsReady)
        {
            SetStatus("광고를 아직 불러오지 못했습니다. 잠시 후 다시 시도해 주세요.");
            return;
        }

        rewardedAdProvider.Show(success =>
        {
            if (!success)
            {
                SetStatus("광고 시청이 완료되지 않아 에너지가 지급되지 않았습니다.");
                return;
            }

            GrantEnergy(RewardedAdEnergy, "rewarded-ad-" + Guid.NewGuid().ToString("N"), "광고 보상으로 에너지 1개를 받았습니다.");
        });
#endif
    }

    public void PurchaseEnergyPack()
    {
#if UNITY_EDITOR
        GrantEnergy(PurchasedEnergy, "editor-purchase-" + Guid.NewGuid().ToString("N"), "테스트 구매로 에너지 3개를 받았습니다.");
#elif UNITY_PURCHASING
        if (storeController == null)
        {
            SetStatus("App Store 상품 정보를 불러오는 중입니다.");
            return;
        }
        storeController.InitiatePurchase(EnergyProductId);
#else
        SetStatus("Unity IAP 패키지와 App Store 상품 연결이 필요합니다.");
#endif
    }

    private bool GrantEnergy(int amount, string grantId, string successMessage)
    {
        bool granted = GameManager.Instance != null &&
                       GameManager.Instance.TryGrantExplorationEnergy(amount, grantId);
        SetStatus(granted ? successMessage : "에너지 지급 정보를 저장하지 못했습니다.");
        return granted;
    }

    private void SetStatus(string message)
    {
        LastStatus = message ?? string.Empty;
        StatusChanged?.Invoke();
    }

#if UNITY_PURCHASING
    public void OnInitialized(IStoreController controller, IExtensionProvider extensions)
    {
        storeController = controller;
        storeExtensions = extensions;
        Product product = controller.products.WithID(EnergyProductId);
        if (product != null && product.metadata != null && !string.IsNullOrEmpty(product.metadata.localizedPriceString))
        {
            LocalizedEnergyPrice = product.metadata.localizedPriceString;
        }
        SetStatus("App Store 에너지 상품 준비 완료");
    }

    public PurchaseProcessingResult ProcessPurchase(PurchaseEventArgs args)
    {
        Product product = args == null ? null : args.purchasedProduct;
        if (product == null || product.definition.id != EnergyProductId)
        {
            return PurchaseProcessingResult.Complete;
        }

        string transactionId = string.IsNullOrEmpty(product.transactionID)
            ? "iap-" + Guid.NewGuid().ToString("N")
            : "iap-" + product.transactionID;
        return GrantEnergy(PurchasedEnergy, transactionId, "구매가 완료되어 에너지 3개를 받았습니다.")
            ? PurchaseProcessingResult.Complete
            : PurchaseProcessingResult.Pending;
    }

    public void OnInitializeFailed(InitializationFailureReason error)
    {
        SetStatus("App Store 상품 초기화 실패: " + error);
    }

    public void OnInitializeFailed(InitializationFailureReason error, string message)
    {
        SetStatus("App Store 상품 초기화 실패: " + message);
    }

    public void OnPurchaseFailed(Product product, PurchaseFailureReason failureReason)
    {
        SetStatus("구매가 완료되지 않았습니다: " + failureReason);
    }
#endif
}
