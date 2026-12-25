using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Purchasing;

public class IAPManager : MonoBehaviour
{
    public static IAPManager Instance { get; private set; }

    [Header("Catalog")]
    [SerializeField] private BallUnlockCatalogSO unlockCatalog;
    [SerializeField] private IAPProductCatalogSO iapProductCatalog;

    [Header("Editor Testing")]
    [SerializeField]
    private bool simulatePurchasesInEditor = true;

    [SerializeField, Min(0f)]
    private float simulatedPurchaseDelay = 0.75f;

    [SerializeField]
    private string simulatedLocalizedPrice = "$0.99";

    [SerializeField]
    private bool simulatedPurchaseShouldFail = false;

    [Header("Purchase Timeout")]
    [SerializeField, Min(5f)]
    private float purchaseTimeoutSeconds = 20f;

    private Coroutine purchaseTimeoutRoutine;
    private string waitingForProductId;

    [Header("Shared Purchase Loading")]
    [SerializeField] private CanvasGroup purchaseLoadingPrefab;
    [SerializeField, Min(0f)] private float purchaseLoadingFadeIn = 0.18f;
    [SerializeField, Min(0f)] private float purchaseLoadingFadeOut = 0.16f;
    [SerializeField, Min(0f)] private float purchaseLoadingMinimumDuration = 1f;

    private CanvasGroup purchaseLoadingInstance;
    private Coroutine purchaseLoadingRoutine;
    private Coroutine purchaseResultRoutine;
    private IAPPurchaseResult pendingPresentationResult;
    private float purchaseLoadingStartedAt;
    private UnityEngine.Object purchasePreflightOwner;
    private string activePurchaseProductId;

    public bool HasSharedPurchaseLoading => purchaseLoadingPrefab != null;

    public bool IsReady { get; private set; }

    public event Action Ready;
    public event Action<IAPPurchaseResult> PurchaseCompleted;

    private StoreController storeController;

    private readonly Dictionary<string, Product>
        productsById = new();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void Start()
    {
        Initialize();
    }

    private void OnDestroy()
    {
        if (purchaseTimeoutRoutine != null)
        {
            StopCoroutine(
                purchaseTimeoutRoutine
            );

            purchaseTimeoutRoutine =
                null;
        }

        if (purchaseLoadingRoutine != null)
        {
            StopCoroutine(purchaseLoadingRoutine);
            purchaseLoadingRoutine = null;
        }

        if (purchaseResultRoutine != null)
        {
            StopCoroutine(purchaseResultRoutine);
            purchaseResultRoutine = null;
        }

        if (purchaseLoadingInstance != null)
            Destroy(purchaseLoadingInstance.gameObject);

        purchaseLoadingInstance = null;
        purchasePreflightOwner = null;
        activePurchaseProductId = null;

        UnsubscribeStoreEvents();

        if (Instance == this)
            Instance = null;
    }

    private async void Initialize()
    {
#if UNITY_EDITOR
        if (simulatePurchasesInEditor)
        {
            IsReady = true;

            Debug.Log(
                "[IAPManager] Editor purchase simulation is ready."
            );

            Ready?.Invoke();
            return;
        }
#endif

        try
        {
            Debug.Log(
                "[IAPManager] Starting Unity IAP initialization..."
            );

            storeController =
                UnityIAPServices.StoreController();

            SubscribeStoreEvents();

            await storeController.Connect();
            Debug.Log(
    $"[IAPManager] Bundle ID = {Application.identifier}"
);

            Debug.Log(
                "[IAPManager] Connected to store."
            );

            ProductCatalog catalog =
                ProductCatalog.LoadDefaultCatalog();

            Debug.Log(
$"[IAPManager] Loaded IAP catalog. " +
$"Products: {catalog.allProducts.Count}"
);

            foreach (ProductCatalogItem product in catalog.allProducts)
            {
                Debug.Log(
                    $"[IAPManager] Catalog product: " +
                    $"id='{product.id}', " +
                    $"type={product.type}"
                );
            }

            CatalogProvider catalogProvider =
                CodelessCatalogProvider.PopulateCatalogProvider(
                    catalog
                );

            catalogProvider.FetchProducts(
                products =>
                {
                    if (iapProductCatalog != null)
                    {
                        foreach (IAPProductCatalogSO.ProductDefinition definition in iapProductCatalog.Products)
                        {
                            if (definition == null || string.IsNullOrWhiteSpace(definition.productId))
                                continue;

                            bool alreadyExists = products.Exists(product =>
                                string.Equals(
                                    product.id,
                                    definition.productId,
                                    StringComparison.Ordinal
                                )
                            );

                            if (alreadyExists)
                                continue;

                            products.Add(
                                new ProductDefinition(
                                    definition.productId,
                                    definition.productType
                                )
                            );
                        }
                    }

                    Debug.Log($"[IAPManager] Asking store to fetch {products.Count} products.");

                    foreach (ProductDefinition product in products)
                    {
                        Debug.Log(
                            $"[IAPManager] Fetching product: " +
                            $"id='{product.id}', " +
                            $"storeId='{product.storeSpecificId}', " +
                            $"type={product.type}"
                        );
                    }

                    storeController.FetchProducts(products);
                }
            );
        }
        catch (Exception exception)
        {
            IsReady = false;

            Debug.LogError(
                $"[IAPManager] Initialization failed: " +
                $"{exception}"
            );
        }
    }

    private void SubscribeStoreEvents()
    {
        if (storeController == null)
            return;

        storeController.OnStoreDisconnected +=
            HandleStoreDisconnected;

        storeController.OnProductsFetched +=
            HandleProductsFetched;

        storeController.OnProductsFetchFailed +=
            HandleProductsFetchFailed;

        storeController.OnPurchasesFetched +=
            HandlePurchasesFetched;

        storeController.OnPurchasesFetchFailed +=
            HandlePurchasesFetchFailed;

        storeController.OnPurchasePending +=
            HandlePurchasePending;

        storeController.OnPurchaseFailed +=
            HandlePurchaseFailed;

        storeController.OnPurchaseDeferred +=
            HandlePurchaseDeferred;
    }

    private void UnsubscribeStoreEvents()
    {
        if (storeController == null)
            return;

        storeController.OnStoreDisconnected -=
            HandleStoreDisconnected;

        storeController.OnProductsFetched -=
            HandleProductsFetched;

        storeController.OnProductsFetchFailed -=
            HandleProductsFetchFailed;

        storeController.OnPurchasesFetched -=
            HandlePurchasesFetched;

        storeController.OnPurchasesFetchFailed -=
            HandlePurchasesFetchFailed;

        storeController.OnPurchasePending -=
            HandlePurchasePending;

        storeController.OnPurchaseFailed -=
            HandlePurchaseFailed;

        storeController.OnPurchaseDeferred -=
            HandlePurchaseDeferred;
    }

    private void HandlePurchaseFailed(
        FailedOrder order)
    {
        string productId = string.Empty;

        if (order != null &&
            order.CartOrdered != null &&
            order.CartOrdered.Items().Count > 0)
        {
            Product product =
                order.CartOrdered.Items()[0].Product;

            if (product != null)
                productId = product.definition.id;
        }

        StopPurchaseTimeout(
            productId
        );

        Debug.LogError(
            $"[IAPManager] PURCHASE FAILED\n" +
            $"Product ID: '{productId}'\n" +
            $"Order: {order}"
        );

        PublishPurchaseResult(
            IAPPurchaseResult.Failed(
                productId,
                IAPPurchaseFailureReason.PurchaseFailed,
                "Purchase was not completed."
            )
        );
    }

    private void HandlePurchaseDeferred(
        DeferredOrder order)
    {
        string productId = string.Empty;

        if (order != null &&
            order.CartOrdered != null &&
            order.CartOrdered.Items().Count > 0)
        {
            Product product =
                order.CartOrdered.Items()[0].Product;

            if (product != null)
                productId = product.definition.id;
        }

        Debug.LogWarning(
            $"[IAPManager] PURCHASE DEFERRED\n" +
            $"Product ID: '{productId}'\n" +
            $"Order: {order}"
        );

        PublishPurchaseResult(
            IAPPurchaseResult.Failed(
                productId,
                IAPPurchaseFailureReason.PurchaseDeferred,
                "Purchase is waiting for approval."
            )
        );

        StopPurchaseTimeout(
        productId
        );
    }

    private void HandleStoreDisconnected(
        StoreConnectionFailureDescription failure)
    {
        IsReady = false;

        Debug.LogError(
            $"[IAPManager] Store disconnected: " +
            $"{failure.Message}"
        );

        if (!string.IsNullOrEmpty(activePurchaseProductId))
        {
            PublishPurchaseResult(IAPPurchaseResult.Failed(
                activePurchaseProductId,
                IAPPurchaseFailureReason.StoreUnavailable,
                "Store disconnected. Please try again."));
        }
    }

    private void HandleProductsFetched(
        List<Product> products)
    {
        productsById.Clear();

        foreach (Product product in products)
        {
            if (product == null)
                continue;

            productsById[
                product.definition.id
            ] = product;

            Debug.Log(
                $"[IAPManager] Product fetched: " +
                $"{product.definition.id}, " +
                $"price={product.metadata.localizedPriceString}"
            );
        }

        Debug.Log(
            $"[IAPManager] Fetched {products.Count} products."
        );

        storeController.FetchPurchases();
    }

    private void HandleProductsFetchFailed(
        ProductFetchFailed failure)
    {
        IsReady = false;

        Debug.LogError(
            $"[IAPManager] PRODUCT FETCH FAILED\n" +
            $"Reason: {failure.FailureReason}\n" +
            $"Failed product count: " +
            $"{failure.FailedFetchProducts.Count}\n" +
            $"Bundle ID: {Application.identifier}"
        );

        foreach (
            ProductDefinition product
            in failure.FailedFetchProducts)
        {
            Debug.LogError(
                $"[IAPManager] Failed product:\n" +
                $"ID = '{product.id}'\n" +
                $"Store ID = '{product.storeSpecificId}'\n" +
                $"Type = {product.type}"
            );
        }
    }

    private void HandlePurchasesFetched(
        Orders orders)
    {
        IsReady = true;

        Debug.Log(
            "[IAPManager] Purchases fetched. Store ready."
        );

        Ready?.Invoke();
    }

    private void HandlePurchasesFetchFailed(
        PurchasesFetchFailureDescription failure)
    {
        // Product information is already available,
        // so we can still allow new purchases.
        IsReady = true;

        Debug.LogWarning(
            $"[IAPManager] Previous purchases could not " +
            $"be fetched: {failure}"
        );

        Ready?.Invoke();
    }

    public void PurchaseBall(
        BallType type)
    {
        if (!IsReady)
        {
            PublishPurchaseResult(
                IAPPurchaseResult.Failed(
                    string.Empty,
                    IAPPurchaseFailureReason.NotInitialized,
                    "The store is not ready."
                )
            );

            return;
        }

        BallUnlockCatalogSO.UnlockDefinition definition =
            unlockCatalog != null
                ? unlockCatalog.GetDefinition(type)
                : null;

        if (definition == null ||
            !definition.purchasableWithIap ||
            string.IsNullOrWhiteSpace(
                definition.iapProductId
            ))
        {
            PublishPurchaseResult(
                IAPPurchaseResult.Failed(
                    definition?.iapProductId,
                    IAPPurchaseFailureReason.ProductNotFound,
                    $"No IAP product is configured for {type}."
                )
            );

            return;
        }

        BeginStorePurchase(
            definition.iapProductId
        );
    }

    public void PurchaseRetries()
    {
        if (!IsReady)
        {
            PublishPurchaseResult(
                IAPPurchaseResult.Failed(
                    string.Empty,
                    IAPPurchaseFailureReason.NotInitialized,
                    "The store is not ready."
                )
            );

            return;
        }

        IAPProductCatalogSO.ProductDefinition definition = GetRetryProduct();

        if (definition == null || string.IsNullOrWhiteSpace(definition.productId))
        {
            PublishPurchaseResult(
                IAPPurchaseResult.Failed(
                    string.Empty,
                    IAPPurchaseFailureReason.ProductNotFound,
                    "No retry IAP product is configured."
                )
            );

            return;
        }

        BeginStorePurchase(definition.productId);
    }

    public string GetRetryLocalizedPrice()
    {
        IAPProductCatalogSO.ProductDefinition definition = GetRetryProduct();

        if (definition == null || string.IsNullOrWhiteSpace(definition.productId))
            return string.Empty;

        return GetStoreLocalizedPrice(definition.productId);
    }

    private void BeginStorePurchase(
        string productId)
    {
        if (!string.IsNullOrEmpty(activePurchaseProductId))
        {
            Debug.LogWarning("[IAPManager] A purchase is already in progress.");
            return;
        }

#if UNITY_EDITOR
        if (simulatePurchasesInEditor)
        {
            BeginPurchaseVisual(productId);
            StartCoroutine(SimulatePurchaseRoutine(productId));
            return;
        }
#endif

        if (storeController == null ||
            !productsById.TryGetValue(
                productId,
                out Product product))
        {
            PublishPurchaseResult(
                IAPPurchaseResult.Failed(
                    productId,
                    IAPPurchaseFailureReason.ProductNotFound,
                    "The product is not available from the store."
                )
            );

            return;
        }

        Debug.Log(
            $"[IAPManager] Starting purchase: {productId}"
        );

        Debug.Log(
            $"[IAPManager] Starting purchase:\n" +
            $"Product ID = '{productId}'\n" +
            $"Store ID = '{product.definition.storeSpecificId}'\n" +
            $"Price = '{product.metadata.localizedPriceString}'\n" +
            $"Available = {product.availableToPurchase}"
        );

        BeginPurchaseVisual(productId);
        // Arm before invoking the store: a synchronous failure must also stop the timer.
        StartPurchaseTimeout(productId);

        try
        {
            storeController.PurchaseProduct(product);
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[IAPManager] Could not start purchase: {exception.Message}");
            PublishPurchaseResult(IAPPurchaseResult.Failed(
                productId,
                IAPPurchaseFailureReason.PurchaseFailed,
                "Could not start purchase. Please try again."));
        }
    }

    // A single overlay covers both purchase entry points, including the connection check.
    // The caller owns only its preflight; once StoreKit/Billing starts, this manager owns it.
    public void BeginPurchasePreflight(UnityEngine.Object owner)
    {
        if (owner == null || purchaseLoadingPrefab == null ||
            !string.IsNullOrEmpty(activePurchaseProductId) ||
            (purchasePreflightOwner != null && purchasePreflightOwner != owner))
            return;

        purchasePreflightOwner = owner;
        ShowPurchaseLoading();
    }

    public void EndPurchasePreflight(UnityEngine.Object owner)
    {
        if (purchasePreflightOwner != owner)
            return;

        purchasePreflightOwner = null;
        if (string.IsNullOrEmpty(activePurchaseProductId))
            HidePurchaseLoading();
    }

    private void BeginPurchaseVisual(string productId)
    {
        activePurchaseProductId = productId;
        purchasePreflightOwner = null;
        ShowPurchaseLoading();
    }

    private void ShowPurchaseLoading()
    {
        if (purchaseLoadingPrefab == null)
            return;

        if (purchaseLoadingRoutine != null)
        {
            StopCoroutine(purchaseLoadingRoutine);
            purchaseLoadingRoutine = null;
        }

        if (purchaseLoadingInstance == null || !purchaseLoadingInstance.blocksRaycasts)
            purchaseLoadingStartedAt = Time.unscaledTime;

        if (purchaseLoadingInstance == null)
        {
            purchaseLoadingInstance = Instantiate(purchaseLoadingPrefab);
            DontDestroyOnLoad(purchaseLoadingInstance.gameObject);
            purchaseLoadingInstance.alpha = 0f;
        }

        // Block immediately, even during the first transparent frame.
        purchaseLoadingInstance.blocksRaycasts = true;
        purchaseLoadingInstance.interactable = true;
        purchaseLoadingRoutine = StartCoroutine(FadePurchaseLoading(1f, purchaseLoadingFadeIn, false));
    }

    private void HidePurchaseLoading()
    {
        if (purchaseLoadingInstance == null)
            return;

        if (purchaseLoadingRoutine != null)
        {
            StopCoroutine(purchaseLoadingRoutine);
            purchaseLoadingRoutine = null;
        }

        // The underlying result/connection popup is usable immediately.
        purchaseLoadingInstance.blocksRaycasts = false;
        purchaseLoadingInstance.interactable = false;
        purchaseLoadingRoutine = StartCoroutine(FadePurchaseLoading(0f, purchaseLoadingFadeOut, true));
    }

    private IEnumerator FadePurchaseLoading(float targetAlpha, float duration, bool destroyAtEnd)
    {
        CanvasGroup instance = purchaseLoadingInstance;
        float from = instance.alpha;
        float elapsed = 0f;

        while (elapsed < duration && instance != null)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.001f, duration));
            instance.alpha = Mathf.Lerp(from, targetAlpha, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }

        if (instance != null)
        {
            instance.alpha = targetAlpha;
            if (destroyAtEnd)
            {
                instance.blocksRaycasts = false;
                instance.interactable = false;
                Destroy(instance.gameObject);
            }
        }

        if (destroyAtEnd && purchaseLoadingInstance == instance)
            purchaseLoadingInstance = null;

        purchaseLoadingRoutine = null;
    }

    private void PublishPurchaseResult(IAPPurchaseResult result)
    {
        // Some native failures have no cart/product ID. Route them to the transaction
        // currently waiting so both the correct popup and overlay can recover.
        if (!string.IsNullOrEmpty(activePurchaseProductId))
        {
            if (!result.Success && string.IsNullOrEmpty(result.ProductId))
            {
                result = IAPPurchaseResult.Failed(
                    activePurchaseProductId, result.FailureReason, result.Message);
            }

            if (string.Equals(activePurchaseProductId, result.ProductId, StringComparison.Ordinal))
            {
                // Stop the transaction timer now. Only presentation waits;
                // fulfillment and store confirmation have already happened.
                StopPurchaseTimeout(activePurchaseProductId);
                if (purchaseResultRoutine != null)
                {
                    // A late successful store result takes precedence over a
                    // failure that is still waiting to be presented.
                    if (result.Success && !pendingPresentationResult.Success)
                        pendingPresentationResult = result;
                    return;
                }

                if (purchaseLoadingInstance != null)
                {
                    pendingPresentationResult = result;
                    purchaseResultRoutine = StartCoroutine(PresentPurchaseResult());
                    return;
                }
                activePurchaseProductId = null;
            }
        }

        PurchaseCompleted?.Invoke(result);
    }

    private IEnumerator PresentPurchaseResult()
    {
        // Keep the blocker and the looping Spine visible for at least the
        // configured time, even on a very fast store response.
        yield return null;
        float earliestExit = purchaseLoadingStartedAt + purchaseLoadingMinimumDuration;
        while (purchaseLoadingInstance != null && Time.unscaledTime < earliestExit)
            yield return null;

        if (purchaseLoadingRoutine != null)
        {
            StopCoroutine(purchaseLoadingRoutine);
            purchaseLoadingRoutine = null;
        }

        // Do not overlap the successful message with the loader's fade.
        // The overlay blocks taps until the final transparent frame.
        if (purchaseLoadingInstance != null)
            yield return FadePurchaseLoading(0f, purchaseLoadingFadeOut, true);

        IAPPurchaseResult result = pendingPresentationResult;
        activePurchaseProductId = null;
        purchaseResultRoutine = null;
        PurchaseCompleted?.Invoke(result);
    }

    private void StartPurchaseTimeout(
    string productId)
    {
        if (purchaseTimeoutRoutine != null)
        {
            StopCoroutine(
                purchaseTimeoutRoutine
            );
        }

        waitingForProductId =
            productId;

        purchaseTimeoutRoutine =
            StartCoroutine(
                PurchaseTimeoutRoutine(
                    productId
                )
            );
    }

    private IEnumerator PurchaseTimeoutRoutine(
        string productId)
    {
        yield return new WaitForSecondsRealtime(
            purchaseTimeoutSeconds
        );

        purchaseTimeoutRoutine = null;

        if (!string.Equals(
                waitingForProductId,
                productId,
                StringComparison.Ordinal))
        {
            yield break;
        }

        waitingForProductId =
            null;

        Debug.LogWarning(
            $"[IAPManager] Purchase timed out after " +
            $"{purchaseTimeoutSeconds} seconds: {productId}"
        );

        PublishPurchaseResult(
            IAPPurchaseResult.Failed(
                productId,
                IAPPurchaseFailureReason.PurchaseFailed,
                "Purchase timed out. Please try again."
            )
        );
    }

    private void StopPurchaseTimeout(
    string productId)
    {
        if (!string.Equals(
                waitingForProductId,
                productId,
                StringComparison.Ordinal))
        {
            return;
        }

        waitingForProductId =
            null;

        if (purchaseTimeoutRoutine != null)
        {
            StopCoroutine(
                purchaseTimeoutRoutine
            );

            purchaseTimeoutRoutine =
                null;
        }
    }

    private void HandlePurchasePending(PendingOrder order)
    {
        if (order == null)
            return;

        Product purchasedProduct =
            order.CartOrdered.Items().Count > 0
                ? order.CartOrdered.Items()[0].Product
                : null;

        if (purchasedProduct == null)
        {
            Debug.LogError("[IAPManager] Pending order has no product.");
            return;
        }

        string productId = purchasedProduct.definition.id;

        StopPurchaseTimeout(productId);

        Debug.Log($"[IAPManager] Purchase pending: {productId}");

        // 1. Generic IAP products: retries, coins, packs, etc.
        IAPProductCatalogSO.ProductDefinition genericDefinition = GetIapDefinition(productId);

        if (genericDefinition != null)
        {
            FulfillGenericPurchase(order, genericDefinition);
            return;
        }

        // 2. Permanent animal unlock products.
        BallUnlockCatalogSO.UnlockDefinition unlockDefinition =
            unlockCatalog != null
                ? unlockCatalog.GetDefinitionByProductId(productId)
                : null;

        if (unlockDefinition != null)
        {
            FulfillBallUnlockPurchase(order, productId);
            return;
        }

        Debug.LogError($"[IAPManager] No fulfillment definition found for product '{productId}'.");

        PublishPurchaseResult(
            IAPPurchaseResult.Failed(
                productId,
                IAPPurchaseFailureReason.ProductNotFound,
                $"No fulfillment definition exists for '{productId}'."
            )
        );
    }

    private void FulfillGenericPurchase(
    PendingOrder order,
    IAPProductCatalogSO.ProductDefinition definition)
    {
        string productId = definition.productId;

        bool granted = TryFulfillGenericIap(definition, out string reason);

        if (!granted)
        {
            Debug.LogError($"[IAPManager] Could not fulfill {productId}: {reason}");

            PublishPurchaseResult(
                IAPPurchaseResult.Failed(
                    productId,
                    IAPPurchaseFailureReason.FulfillmentFailed,
                    reason
                )
            );

            return;
        }

        CloudSaveManager.RegisterIapPurchase();

        if (definition.rewardType == IAPRewardType.Retries)
        {
            CloudSaveManager.RegisterRetryIapPurchase();
        }

        Debug.Log($"[IAPManager] {reason} Confirming purchase.");

        storeController.ConfirmPurchase(order);

        PublishPurchaseResult(IAPPurchaseResult.Succeeded(productId));
    }

    private void FulfillBallUnlockPurchase(
    PendingOrder order,
    string productId)
    {
        BallUnlockManager unlockManager = BallUnlockManager.Instance;

        if (unlockManager == null)
        {
            PublishPurchaseResult(
                IAPPurchaseResult.Failed(
                    productId,
                    IAPPurchaseFailureReason.FulfillmentFailed,
                    "Unlock manager is unavailable."
                )
            );

            return;
        }

        bool granted = unlockManager.TryUnlockFromIap(
            productId,
            out BallType unlockedType,
            out string reason
        );

        if (!granted)
        {
            Debug.LogError($"[IAPManager] Could not fulfill {productId}: {reason}");

            PublishPurchaseResult(
                IAPPurchaseResult.Failed(
                    productId,
                    IAPPurchaseFailureReason.FulfillmentFailed,
                    reason
                )
            );

            return;
        }

        CloudSaveManager.RegisterIapPurchase();

        AnalyticsEvents.IapPurchaseCompleted(productId, unlockedType);

        Debug.Log($"[IAPManager] Granted {unlockedType}. Confirming purchase.");

        storeController.ConfirmPurchase(order);

        PublishPurchaseResult(IAPPurchaseResult.Succeeded(productId));
    }

    private bool TryFulfillGenericIap(
        IAPProductCatalogSO.ProductDefinition definition,
        out string reason)
    {
        if (definition == null)
        {
            reason = "IAP definition is missing.";
            return false;
        }

        if (definition.rewardAmount <= 0)
        {
            reason = "IAP reward amount is invalid.";
            return false;
        }

        switch (definition.rewardType)
        {
            case IAPRewardType.Retries:
                reason = $"Retry purchase validated for {definition.rewardAmount} retries.";
                return true;

            default:
                reason = $"Unsupported IAP reward type: {definition.rewardType}.";
                return false;
        }
    }

    public string GetLocalizedPrice(
        BallType type)
    {
        BallUnlockCatalogSO.UnlockDefinition definition =
            unlockCatalog != null
                ? unlockCatalog.GetDefinition(type)
                : null;

        if (definition == null ||
            string.IsNullOrWhiteSpace(
                definition.iapProductId
            ))
        {
            return string.Empty;
        }

        return GetStoreLocalizedPrice(
            definition.iapProductId
        );
    }

    private string GetStoreLocalizedPrice(
        string productId)
    {
#if UNITY_EDITOR
        if (simulatePurchasesInEditor)
            return simulatedLocalizedPrice;
#endif

        if (productsById.TryGetValue(
                productId,
                out Product product) &&
            product != null &&
            product.metadata != null)
        {
            return product.metadata.localizedPriceString;
        }

        return string.Empty;
    }

    private IEnumerator SimulatePurchaseRoutine(string productId)
    {
        if (simulatedPurchaseDelay > 0f)
            yield return new WaitForSecondsRealtime(simulatedPurchaseDelay);

        if (simulatedPurchaseShouldFail)
        {
            PublishPurchaseResult(
                IAPPurchaseResult.Failed(
                    productId,
                    IAPPurchaseFailureReason.PurchaseFailed,
                    "Simulated purchase failed."
                )
            );

            yield break;
        }

        IAPProductCatalogSO.ProductDefinition genericDefinition = GetIapDefinition(productId);

        if (genericDefinition != null)
        {
            bool granted = TryFulfillGenericIap(genericDefinition, out string reason);

            if (!granted)
            {
                PublishPurchaseResult(
                    IAPPurchaseResult.Failed(
                        productId,
                        IAPPurchaseFailureReason.FulfillmentFailed,
                        reason
                    )
                );

                yield break;
            }

            Debug.Log($"[IAPManager] Simulated generic purchase: {reason}");

            PublishPurchaseResult(IAPPurchaseResult.Succeeded(productId));
            yield break;
        }

        BallUnlockCatalogSO.UnlockDefinition unlockDefinition =
            unlockCatalog != null
                ? unlockCatalog.GetDefinitionByProductId(productId)
                : null;

        if (unlockDefinition != null)
        {
            BallUnlockManager unlockManager = BallUnlockManager.Instance;

            if (unlockManager == null)
            {
                PublishPurchaseResult(
                    IAPPurchaseResult.Failed(
                        productId,
                        IAPPurchaseFailureReason.FulfillmentFailed,
                        "Unlock manager is unavailable."
                    )
                );

                yield break;
            }

            bool granted = unlockManager.TryUnlockFromIap(
                productId,
                out BallType unlockedType,
                out string reason
            );

            if (!granted)
            {
                PublishPurchaseResult(
                    IAPPurchaseResult.Failed(
                        productId,
                        IAPPurchaseFailureReason.FulfillmentFailed,
                        reason
                    )
                );

                yield break;
            }

            Debug.Log($"[IAPManager] Simulated purchase granted {unlockedType}.");

            PublishPurchaseResult(IAPPurchaseResult.Succeeded(productId));
            yield break;
        }

        PublishPurchaseResult(
            IAPPurchaseResult.Failed(
                productId,
                IAPPurchaseFailureReason.ProductNotFound,
                $"No fulfillment definition exists for '{productId}'."
            )
        );
    }

    public IAPProductCatalogSO.ProductDefinition GetIapDefinition(string productId)
    {
        if (iapProductCatalog == null)
            return null;

        return iapProductCatalog.GetDefinition(productId);
    }

    public IAPProductCatalogSO.ProductDefinition GetRetryProduct()
    {
        if (iapProductCatalog == null)
            return null;

        return iapProductCatalog.GetDefinition(IAPRewardType.Retries);
    }
}