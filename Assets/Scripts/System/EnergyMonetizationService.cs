using System;
using System.Collections.Generic;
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
    [SerializeField] private bool simulateRewardsInEditor;
    private bool adInProgress;
    private float nextRetryTime;
    private List<PendingEnergyGrant> pendingGrants = new List<PendingEnergyGrant>();
#if UNITY_PURCHASING
    private readonly Dictionary<string, Product> pendingPurchases = new Dictionary<string, Product>();
#endif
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
        pendingGrants = GameManager.Instance.jsonManager.LoadDataList<PendingEnergyGrant>(Constants.PendingEnergyGrantsData);
        RetryPendingEnergyGrants();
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
        if (adInProgress || GameManager.Instance == null || GameManager.Instance.curCharacter == null) return;
        if (!CanRequestEnergy()) return;
        int ownerId = GameManager.Instance.curCharacter.id;
        string grantId = "rewarded-ad-" + Guid.NewGuid().ToString("N");
#if UNITY_EDITOR
        if (simulateRewardsInEditor)
        {
            QueueEnergyGrant(RewardedAdEnergy, grantId, ownerId);
            return;
        }
#endif
        if (rewardedAdProvider == null || !rewardedAdProvider.IsReady)
        {
            SetStatus("보상형 광고 제공자가 연결되지 않았거나 광고 준비 중입니다.");
            return;
        }

        adInProgress = true;
        bool callbackReceived = false;
        try
        {
            rewardedAdProvider.Show(success =>
            {
                if (callbackReceived) return;
                callbackReceived = true;
                adInProgress = false;
                if (!success)
                {
                    SetStatus("광고 시청이 완료되지 않아 에너지가 지급되지 않았습니다.");
                    return;
                }
                QueueEnergyGrant(RewardedAdEnergy, grantId, ownerId);
            });
        }
        catch (Exception exception)
        {
            adInProgress = false;
            SetStatus("광고 실행 실패: " + exception.Message);
        }
    }

    public void PurchaseEnergyPack()
    {
        if (GameManager.Instance == null || GameManager.Instance.curCharacter == null) return;
        if (!CanRequestEnergy()) return;
#if UNITY_EDITOR
        if (simulateRewardsInEditor)
        {
            QueueEnergyGrant(PurchasedEnergy, "editor-purchase-" + Guid.NewGuid().ToString("N"),
                GameManager.Instance.curCharacter.id);
            return;
        }
#endif
#if UNITY_PURCHASING
        Product product = storeController == null ? null : storeController.products.WithID(EnergyProductId);
        if (product == null || !product.availableToPurchase)
        {
            SetStatus("App Store 상품을 아직 구매할 수 없습니다.");
            return;
        }
        storeController.InitiatePurchase(EnergyProductId);
#else
        SetStatus("Unity IAP 패키지와 App Store 상품 연결이 필요합니다.");
#endif
    }

    private void Update()
    {
        if (!initialized || Time.unscaledTime < nextRetryTime || pendingGrants.Count == 0) return;
        nextRetryTime = Time.unscaledTime + 5f;
        RetryPendingEnergyGrants();
    }

    private bool CanRequestEnergy()
    {
        if (GameManager.Instance.IsGrowingCharacter && !GameManager.Instance.curCharacter.endingAchieved) return true;
        SetStatus("현재 캐릭터와는 투두 생활을 이어가요. 새 육성을 시작하면 탐험 에너지를 이용할 수 있어요.");
        return false;
    }

    private bool QueueEnergyGrant(int amount, string grantId, int ownerId)
    {
        if (!pendingGrants.Exists(item => item.grantId == grantId))
            pendingGrants.Add(new PendingEnergyGrant { amount = amount, grantId = grantId, ownerId = ownerId });
        RetryPendingEnergyGrants();
        return !pendingGrants.Exists(item => item.grantId == grantId);
    }

    public void RetryPendingEnergyGrants()
    {
        if (GameManager.Instance == null || pendingGrants.Count == 0) return;
        JSONManager manager = GameManager.Instance.jsonManager;
        // Persist the stable ID and original owner before granting anything.
        if (!manager.SaveDataList(Constants.PendingEnergyGrantsData, pendingGrants))
        {
            SetStatus("보상 저장을 다시 시도하고 있습니다.");
            return;
        }
        foreach (PendingEnergyGrant pending in new List<PendingEnergyGrant>(pendingGrants))
        {
            if (!GameManager.Instance.TryGrantExplorationEnergy(pending.amount, pending.grantId, pending.ownerId))
            {
                SetStatus("에너지 지급 정보를 저장하지 못해 다시 시도합니다.");
                continue;
            }
            pendingGrants.Remove(pending);
#if UNITY_PURCHASING
            Product product;
            if (storeController != null && pendingPurchases.TryGetValue(pending.grantId, out product))
            {
                storeController.ConfirmPendingPurchase(product);
                pendingPurchases.Remove(pending.grantId);
            }
#endif
            SetStatus("에너지 " + pending.amount + "개를 받았습니다.");
        }
        // A failed cleanup is safe: the owner also stores the same processed ID.
        manager.SaveDataList(Constants.PendingEnergyGrantsData, pendingGrants);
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
        if (product == null || product.definition.id != EnergyProductId ||
            string.IsNullOrEmpty(product.transactionID) || GameManager.Instance.curCharacter == null)
        {
            SetStatus("구매 거래 ID 또는 캐릭터 정보를 확인하지 못해 지급을 보류했습니다.");
            return PurchaseProcessingResult.Pending;
        }

        string transactionId = "iap-" + product.transactionID;
        if (QueueEnergyGrant(PurchasedEnergy, transactionId, GameManager.Instance.curCharacter.id))
            return PurchaseProcessingResult.Complete;
        pendingPurchases[transactionId] = product;
        return PurchaseProcessingResult.Pending;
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

[Serializable]
public sealed class PendingEnergyGrant
{
    public string grantId;
    public int amount;
    public int ownerId;
}
