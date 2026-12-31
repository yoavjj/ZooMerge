using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BallUnlockPopup : SfxBehaviourTirgger
{
    [Header("Data")]
    [SerializeField] private BallUnlockCatalogSO unlockCatalog;
    [SerializeField] private BallSet ballSet;

    [Header("Animal Card")]
    [SerializeField] private Transform animalCardContainer;
    [SerializeField] private BallChoiceItemUI animalCardPrefab;
    [SerializeField] private BallCardUnlockIntro catUnlockIntroPrefab;
    private BallChoiceMenu revealDestinationMenu;
    private BallCardUnlockIntro activeUnlockIntro;
    private bool hatchRevealRunning;
    private Action<bool> catHatchPresentationChanged;
    private Action catHatchNavigationReturn;
    private bool catHatchPresentationActive;
    private bool purchasePanelExitFinished;
    private bool catPurchaseRevealCommitted;
    private bool CanPlayCatHatch => targetType == BallType.Cat &&
        catUnlockIntroPrefab != null && catUnlockIntroPrefab.IsConfigured;

    [Header("Requirement Items")]
    [SerializeField] private Transform requirementsContainer;

    [SerializeField]
    private BallUnlockRequirementItemUI requirementItemPrefab;

    [Header("Currency Requirement")]
    [SerializeField] private BallUnlockRequirementItemUI coinRequirementItem;
    [SerializeField] private Sprite coinIcon;

    [Header("UI")]
    [SerializeField] private Button coinPurchaseButton;
    [SerializeField] private TextMeshProUGUI coinPurchaseButtonText;
    [SerializeField] private string collectingCoinPurchaseText = "KEEP COLLECTING";
    [SerializeField] private string readyCoinPurchaseText = "UNLOCK NOW";

    [Header("In-App Purchase")]
    [SerializeField] private Button iapPurchaseButton;
    [SerializeField] private TextMeshProUGUI iapPriceText;

    [Header("Message Panel")]
    [SerializeField] private Animator messagePanelAnimator;
    [SerializeField] private TextMeshProUGUI messageText;
    [SerializeField] private string messageTrigger = "In";

    [Header("Purchase Button Ready FX")]
    [SerializeField] private Animator launchButtonAnimator;
    [SerializeField] private string readyTrigger = "Ready";
    [SerializeField] private CardSelectionVisualController coinPurchaseVisualController;

    [SerializeField, TextArea] private string purchaseSuccessMessage = "Purchase successful!";

    [SerializeField, Min(0f)]
    private float purchaseSuccessDelay = 1f;

    [SerializeField] private string purchaseSuccessMessageState =
        "Base Layer.ChoicePanleAnimation_In";

    [SerializeField] private CanvasGroup iapLoadingGroup;
    [SerializeField, Range(0f, 1f)] private float iapLoadingAlpha = 1f;
    [SerializeField, Min(0.01f)] private float iapLoadingFadeDuration = 0.2f;

    private Coroutine iapLoadingRoutine;

    private Coroutine iapSuccessRoutine;

    [SerializeField, Min(0f)]
    private float messageCooldown = 0.75f;

    [SerializeField, TextArea]
    private string insufficientResourcesMessage =
        "Not enough resources.";

    [SerializeField, TextArea]
    private string iapPurchaseFailedMessage =
        "Purchase failed. Please try again.";

    [SerializeField, TextArea]
    private string iapPurchaseDeferredMessage =
        "Purchase is waiting for approval.";

    private bool messageLocked;
    private Coroutine messageCooldownRoutine;

    [Header("Animator")]
    [SerializeField] private Animator animator;
    [SerializeField] private string inTrigger = "In";
    [SerializeField] private string outTrigger = "Out";
    [SerializeField] private string outRevealTrigger = "OutReveal";

    [SerializeField]
    private AnimationCurve iapLoadingFadeCurve =
    AnimationCurve.EaseInOut(
        0f,
        0f,
        1f,
        1f
    );

    public event Action Closed;
    public event Action<BallType> AnimalUnlocked;

    [Header("Opening")]
    [SerializeField, Range(1, 5)]
    private int layoutWarmupFrames = 2;

    [SerializeField] private RectTransform dimBackground;
    private float contentYOffset;

    private Coroutine openRoutine;
    private bool isOpening;
    private bool isCompletingPurchase;

    private readonly List<BallUnlockRequirementItemUI>
        spawnedRequirements = new();

    private BallChoiceItemUI spawnedAnimalCard;
    private BallType targetType;
    private float inputReadyAt;

    internal bool CanOpen(BallType type) =>
        unlockCatalog != null && unlockCatalog.GetDefinition(type) != null;

    public BallType TargetType => targetType;
    private bool wasReadyToUnlock;

    private Coroutine purchaseConnectionRoutine;

    private void Awake()
    {
        if (coinPurchaseButton != null)
        {
            coinPurchaseButton.onClick.AddListener(
                OnCoinPurchasePressed
            );
        }

        if (iapPurchaseButton != null)
        {
            iapPurchaseButton.onClick.AddListener(
                OnIapPurchasePressed
            );
        }

        if (iapLoadingGroup != null)
        {
            iapLoadingGroup.alpha = 0f;
            iapLoadingGroup.blocksRaycasts = false;
            iapLoadingGroup.interactable = false;
        }
    }

    private void OnCoinPurchasePressed()
    {
        RunPurchaseWhenConnected(
            PurchaseWithCoins
        );
    }

    private void OnIapPurchasePressed()
    {
        RunPurchaseWhenConnected(PurchaseWithIap, showPurchaseLoading: true);
    }

    private void OnEnable()
    {
        GameInventory.Instance.OnChanged +=
            HandleInventoryChanged;

        if (IAPManager.Instance != null)
        {
            IAPManager.Instance.PurchaseCompleted +=
                HandleIapPurchaseCompleted;

            IAPManager.Instance.Ready +=
                HandleIapReady;
        }
    }

    private void OnDisable()
    {
        SetCatHatchPresentationActive(false);
        GameInventory.Instance.OnChanged -=
            HandleInventoryChanged;

        if (openRoutine != null)
        {
            StopCoroutine(openRoutine);
            openRoutine = null;
        }

        if (messageCooldownRoutine != null)
        {
            StopCoroutine(messageCooldownRoutine);
            messageCooldownRoutine = null;
        }

        if (IAPManager.Instance != null)
        {
            IAPManager.Instance.PurchaseCompleted -=
                HandleIapPurchaseCompleted;

            IAPManager.Instance.Ready -=
                HandleIapReady;

            IAPManager.Instance.EndPurchasePreflight(this);
        }

        if (iapSuccessRoutine != null)
        {
            StopCoroutine(iapSuccessRoutine);
            iapSuccessRoutine = null;
        }

        if (iapLoadingRoutine != null)
        {
            StopCoroutine(
                iapLoadingRoutine
            );

            iapLoadingRoutine = null;
        }

        if (iapLoadingGroup != null)
        {
            iapLoadingGroup.alpha = 0f;
            iapLoadingGroup.blocksRaycasts = false;
            iapLoadingGroup.interactable = false;
        }

        if (purchaseConnectionRoutine != null)
        {
            StopCoroutine(
                purchaseConnectionRoutine
            );

            purchaseConnectionRoutine = null;
        }

        messageLocked = false;
        isOpening = false;
    }

    private void OnDestroy()
    {
        if (coinPurchaseButton != null)
        {
            coinPurchaseButton.onClick.RemoveListener(
                OnCoinPurchasePressed
            );
        }

        if (iapPurchaseButton != null)
        {
            iapPurchaseButton.onClick.RemoveListener(
                OnIapPurchasePressed
            );
        }

        if (purchaseConnectionRoutine != null)
        {
            StopCoroutine(
                purchaseConnectionRoutine
            );

            purchaseConnectionRoutine = null;
        }
    }

    private void HandleIapPurchaseCompleted(
        IAPPurchaseResult result)
    {
        BallUnlockCatalogSO.UnlockDefinition definition =
            unlockCatalog != null
                ? unlockCatalog.GetDefinition(targetType)
                : null;

        if (definition == null)
            return;

        bool resultHasProductId =
            !string.IsNullOrWhiteSpace(
                result.ProductId
            );

        if (resultHasProductId &&
            !string.Equals(
                result.ProductId,
                definition.iapProductId,
                StringComparison.Ordinal))
        {
            return;
        }

        if (IAPManager.Instance == null || !IAPManager.Instance.HasSharedPurchaseLoading)
            HideIapLoading();

        if (!result.Success)
        {
            isCompletingPurchase = false;

            // Allow the user to try the real-money purchase again.
            if (iapPurchaseButton != null)
            {
                iapPurchaseButton.interactable =
                    IAPManager.Instance != null &&
                    IAPManager.Instance.IsReady;
            }

            // Coin purchasing should also return to its normal state.
            RefreshLaunchButton();

            string message =
                result.FailureReason ==
                IAPPurchaseFailureReason.PurchaseDeferred
                    ? iapPurchaseDeferredMessage
                    : iapPurchaseFailedMessage;

            if (!string.IsNullOrWhiteSpace(result.Message))
            {
                message = result.Message;
            }

            ShowMessage(message);

            Debug.LogWarning(
                $"[BallUnlockPopup] IAP failed for {targetType}. " +
                $"Reason={result.FailureReason}, " +
                $"Message='{result.Message}'"
            );

            return;
        }

        CompletePurchasedUnlock(
            result.ProductId
        );
    }

    private void CompletePurchasedUnlock(
        string productId)
    {
        BallUnlockCatalogSO.UnlockDefinition definition =
            unlockCatalog != null
                ? unlockCatalog.GetDefinitionByProductId(
                    productId
                )
                : null;

        if (definition == null)
        {
            isCompletingPurchase = false;

            ShowMessage(
                "Purchase completed, but the product could not be displayed."
            );

            return;
        }

        if (definition.type != targetType)
        {
            isCompletingPurchase = false;

            Debug.LogError(
                $"[BallUnlockPopup] Product '{productId}' belongs to " +
                $"{definition.type}, but popup displays {targetType}."
            );

            return;
        }

        if (coinPurchaseButton != null)
            coinPurchaseButton.interactable = false;

        if (iapPurchaseButton != null)
            iapPurchaseButton.interactable = false;

        if (catPurchaseRevealCommitted || hatchRevealRunning)
            return;
        catPurchaseRevealCommitted = CanPlayCatHatch;

        if (iapSuccessRoutine != null)
            StopCoroutine(iapSuccessRoutine);

        iapSuccessRoutine = StartCoroutine(
            IapPurchaseSuccessRoutine(
                definition.type
            )
        );
    }

    private IEnumerator IapPurchaseSuccessRoutine(
    BallType unlockedType)
    {
        // A successful transaction must show its message even if a previous
        // informational message is still inside its cooldown.
        messageLocked = false;
        ShowMessage(purchaseSuccessMessage);
        PlayUiSfx(SfxCue.CurrentWorldLevel_Woosh);
        yield return WaitForPurchaseSuccessMessage();

        // Also cover restored/redelivered success when the unlock event was already raised.
        if (unlockedType == BallType.Cat)
            BallSelectionManager.Instance?.BeginManualSelectionWith(unlockedType);

        AnimalUnlocked?.Invoke(
            unlockedType
        );

        if (spawnedAnimalCard != null || CanPlayCatHatch)
        {
            StartOutReveal();
        }
        else
        {
            Close();
        }

        iapSuccessRoutine = null;
    }

    private IEnumerator WaitForPurchaseSuccessMessage()
    {
        // The existing message clip contains both its entrance and its exit.
        // Wait on the actual Animator state, not a guessed half-second delay.
        if (messagePanelAnimator != null && messagePanelAnimator.isActiveAndEnabled &&
            !string.IsNullOrEmpty(purchaseSuccessMessageState))
        {
            int stateHash = Animator.StringToHash(purchaseSuccessMessageState);
            if (messagePanelAnimator.HasState(0, stateHash))
            {
                messagePanelAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
                if (!string.IsNullOrEmpty(messageTrigger))
                    messagePanelAnimator.ResetTrigger(messageTrigger);

                // Restart the exact existing message clip if it was already visible.
                messagePanelAnimator.Play(stateHash, 0, 0f);
                messagePanelAnimator.Update(0f);
                AnimatorStateInfo state = messagePanelAnimator.GetCurrentAnimatorStateInfo(0);
                if (state.fullPathHash == stateHash)
                {
                    float speed = Mathf.Abs(messagePanelAnimator.speed * state.speed * state.speedMultiplier);
                    // Safety guard for an accidentally disabled or stalled animator.
                    float deadline = Time.unscaledTime + Mathf.Max(
                        purchaseSuccessDelay, state.length / Mathf.Max(0.1f, speed)) + 1f;
                    while (messagePanelAnimator.isActiveAndEnabled &&
                           Time.unscaledTime < deadline)
                    {
                        state = messagePanelAnimator.GetCurrentAnimatorStateInfo(0);
                        if (state.fullPathHash != stateHash || state.normalizedTime >= 1f)
                            yield break;
                        yield return null;
                    }
                    yield break;
                }
            }
        }

        // Fallback for a missing/changed controller, without blocking the reward.
        if (purchaseSuccessDelay > 0f)
            yield return new WaitForSecondsRealtime(purchaseSuccessDelay);
    }

    private void HandleIapReady()
    {
        RefreshIapButton();
    }

    private void RefreshIapButton()
    {
        if (iapPurchaseButton == null)
            return;

        BallUnlockCatalogSO.UnlockDefinition definition =
            unlockCatalog != null
                ? unlockCatalog.GetDefinition(targetType)
                : null;

        bool hasIapOffer =
            definition != null &&
            definition.purchasableWithIap &&
            !string.IsNullOrWhiteSpace(
                definition.iapProductId
            );

        IAPManager manager =
            IAPManager.Instance;

        bool available =
            hasIapOffer &&
            manager != null &&
            manager.IsReady &&
            BallUnlockManager.Instance != null &&
            !BallUnlockManager.Instance.IsUnlocked(
                targetType
            );

        iapPurchaseButton.gameObject.SetActive(
            hasIapOffer
        );

        iapPurchaseButton.interactable =
            available &&
            !isCompletingPurchase;

        if (iapPriceText != null)
        {
            iapPriceText.text =
                manager != null
                    ? manager.GetLocalizedPrice(targetType)
                    : string.Empty;
        }
    }

    // Move the animated popup as a unit, without moving its full-screen overlays.
    internal void SetContentYOffset(float offset)
    {
        if (!(transform is RectTransform popupRect) || dimBackground == null)
            return;

        Vector2 delta = Vector2.up * (offset - contentYOffset);
        popupRect.anchoredPosition += delta;
        dimBackground.anchoredPosition -= delta;

        if (iapLoadingGroup != null && iapLoadingGroup.transform is RectTransform loadingRect)
            loadingRect.anchoredPosition -= delta;

        contentYOffset = offset;
    }

    public void Open(BallType type, BallChoiceMenu destinationMenu = null,
        Action<bool> onCatHatchPresentationChanged = null, Action onCatHatchNavigationReturn = null)
    {
        SetCatHatchPresentationActive(false);
        catHatchPresentationChanged = onCatHatchPresentationChanged;
        catHatchNavigationReturn = onCatHatchNavigationReturn;
        revealDestinationMenu = destinationMenu;
        if (openRoutine != null)
        {
            StopCoroutine(openRoutine);
            openRoutine = null;
        }

        openRoutine = StartCoroutine(
            OpenRoutine(type)
        );
    }

    private IEnumerator OpenRoutine(BallType type)
    {
        isOpening = true;
        inputReadyAt = float.PositiveInfinity;
        isCompletingPurchase = false;
        catPurchaseRevealCommitted = false;
        targetType = type;
        wasReadyToUnlock = false;

        BallUnlockCatalogSO.UnlockDefinition definition =
            unlockCatalog != null
                ? unlockCatalog.GetDefinition(type)
                : null;

        if (definition == null)
        {
            Debug.LogWarning(
                $"[BallUnlockPopup] No unlock definition exists for {type}."
            );

            isOpening = false;
            openRoutine = null;
            yield break;
        }

        gameObject.SetActive(true);

        if (animator != null &&
            !string.IsNullOrEmpty(inTrigger))
        {
            animator.ResetTrigger(inTrigger);
        }

        BuildAnimalCard();
        BuildRequirements(definition);
        RefreshLaunchButton(immediate: true);
        RefreshIapButton();

        int frames = Mathf.Clamp(layoutWarmupFrames, 1, 5);

        for (int i = 0; i < frames; i++)
            yield return null;

        Canvas.ForceUpdateCanvases();

        if (transform is RectTransform popupRect)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(
                popupRect
            );
        }

        Canvas.ForceUpdateCanvases();

        PlayInAnimation();

        // A tap on the hero card must not also activate a button underneath the new popup.
        inputReadyAt = Time.unscaledTime + (animator != null ? 0.35f : 0f);
        isOpening = false;
        openRoutine = null;
    }

    private void BuildAnimalCard()
    {
        ClearAnimalCard();

        // The Cat popup's old card was hidden until its legacy reveal.
        // The new intro owns presentation, so do not instantiate that unused card.
        if (CanPlayCatHatch)
            return;

        if (animalCardPrefab == null ||
            animalCardContainer == null)
        {
            Debug.LogError(
                "[BallUnlockPopup] Missing animal-card prefab or container."
            );

            return;
        }

        Sprite profileSprite = ballSet != null
            ? ballSet.GetProfileSprite(targetType)
            : null;

        spawnedAnimalCard = Instantiate(
            animalCardPrefab,
            animalCardContainer
        );

        spawnedAnimalCard.Initialize(
            targetType,
            profileSprite
        );

        spawnedAnimalCard.SetDisplayOnly(
            showFullColor: true,
            showLockedOverlay: true
        );

        spawnedAnimalCard.RevealFinished +=
        HandleAnimalCardRevealFinished;
    }

    private void HandleAnimalCardRevealFinished()
    {
        CloseAfterReveal();
    }

    private void BuildRequirements(
        BallUnlockCatalogSO.UnlockDefinition definition)
    {
        ClearRequirementItems();

        if (requirementItemPrefab == null)
        {
            Debug.LogError(
                "[BallUnlockPopup] Requirement item prefab is missing."
            );
            return;
        }

        // The existing coin card is first in the horizontal layout.
        // Initialize it exactly like the dynamically created species cards.
        if (coinRequirementItem != null)
        {
            bool hasCoinCost = definition.coinCost > 0;
            coinRequirementItem.gameObject.SetActive(hasCoinCost);

            if (hasCoinCost)
            {
                int currentCoins = GameInventory.Instance.Get(CurrencyType.Coins);
                coinRequirementItem.Initialize(
                    "Coins", coinIcon, currentCoins, definition.coinCost
                );
                if (!isOpening)
                    coinRequirementItem.SetProgressImmediate();
            }
        }
        else if (definition.coinCost > 0)
        {
            Debug.LogError("[BallUnlockPopup] Coin requirement item is missing.");
        }

        // Merge requirements go into the normal requirements container.
        if (definition.mergeRequirements == null)
            return;

        if (requirementsContainer == null)
        {
            Debug.LogError(
                "[BallUnlockPopup] Merge requirements container is missing."
            );
            return;
        }

        foreach (
            BallUnlockCatalogSO.MergeRequirement requirement
            in definition.mergeRequirements)
        {
            if (requirement == null)
                continue;

            int currentMerges =
                GameInventory.Instance.Get(
                    requirement.type
                );

            Sprite requirementIcon =
                ballSet != null
                    ? ballSet.GetMergeIcon(
                        requirement.type
                    )
                    : null;

            BallUnlockRequirementItemUI item =
                CreateRequirementItem(
                    requirementsContainer,
                    requirement.type.ToString(),
                    requirementIcon,
                    currentMerges,
                    requirement.requiredAmount
                );

            if (item != null)
                spawnedRequirements.Add(item);
        }
    }

    private BallUnlockRequirementItemUI CreateRequirementItem(
        Transform targetContainer,
        string requirementName,
        Sprite icon,
        int currentAmount,
        int requiredAmount)
    {
        if (targetContainer == null ||
            requirementItemPrefab == null)
        {
            return null;
        }

        BallUnlockRequirementItemUI item =
            Instantiate(
                requirementItemPrefab,
                targetContainer
            );

        item.Initialize(
            requirementName,
            icon,
            currentAmount,
            requiredAmount
        );

        return item;
    }

    private void HandleInventoryChanged()
    {
        if (!gameObject.activeInHierarchy)
            return;

        // The popup is already playing the successful reveal.
        // Do not rebuild the requirement items and reset their sliders.
        if (isCompletingPurchase)
            return;

        Refresh();
    }

    public void Refresh()
    {
        if (unlockCatalog == null)
            return;

        BallUnlockCatalogSO.UnlockDefinition definition =
            unlockCatalog.GetDefinition(targetType);

        if (definition == null)
            return;

        BuildRequirements(definition);
        RefreshLaunchButton();
        RefreshIapButton();
    }

    private void RefreshLaunchButton(bool immediate = false)
    {
        if (coinPurchaseButton == null)
            return;

        BallUnlockManager manager = BallUnlockManager.Instance;
        bool isUnlocked = manager != null && manager.IsUnlocked(targetType);
        bool canUnlock = manager != null && !isUnlocked && manager.CanUnlock(targetType, out _);

        coinPurchaseButton.interactable = manager != null && !isUnlocked && !isCompletingPurchase;

        if (coinPurchaseButtonText != null)
            coinPurchaseButtonText.text = canUnlock ? readyCoinPurchaseText : collectingCoinPurchaseText;

        if (coinPurchaseVisualController != null)
        {
            if (immediate || manager == null)
                coinPurchaseVisualController.SetSelectedImmediate(canUnlock);
            else if (canUnlock != wasReadyToUnlock)
                coinPurchaseVisualController.SetSelected(canUnlock);
        }

        // Play only when changing from not-ready to ready.
        if (canUnlock &&
            !wasReadyToUnlock &&
            launchButtonAnimator != null &&
            !string.IsNullOrEmpty(readyTrigger))
        {
            launchButtonAnimator.ResetTrigger(readyTrigger);
            launchButtonAnimator.SetTrigger(readyTrigger);
        }

        wasReadyToUnlock = canUnlock;
    }

    private void PurchaseWithCoins()
    {
        BallUnlockManager manager =
            BallUnlockManager.Instance;

        if (manager == null)
        {
            Debug.LogError(
                "[BallUnlockPopup] BallUnlockManager.Instance is null."
            );

            return;
        }

        if (isCompletingPurchase)
            return;

        // Keep the button clickable, but show feedback
        // when the requirements have not been met.
        if (!manager.CanUnlock(
                targetType,
                out string reason))
        {
            if (!manager.IsUnlocked(targetType))
            {
                ShowMessage(
                    insufficientResourcesMessage
                );
            }

            Debug.Log(
                $"[BallUnlockPopup] Cannot unlock " +
                $"{targetType}: {reason}"
            );

            return;
        }

        // Prevent inventory notifications from rebuilding
        // the requirement sliders during the reveal.
        isCompletingPurchase = true;

        if (coinPurchaseButton != null)
            coinPurchaseButton.interactable = false;

        if (!manager.TryUnlock(
                targetType,
                out string result))
        {
            isCompletingPurchase = false;

            if (coinPurchaseButton != null)
                coinPurchaseButton.interactable = true;

            ShowMessage(
                insufficientResourcesMessage
            );

            Debug.Log(
                $"[BallUnlockPopup] Could not unlock " +
                $"{targetType}: {result}"
            );

            Refresh();
            return;
        }

        Debug.Log(
            $"[BallUnlockPopup] {result}"
        );
        catPurchaseRevealCommitted = CanPlayCatHatch;
        if (targetType == BallType.Cat)
            BallSelectionManager.Instance?.BeginManualSelectionWith(targetType);
        AnimalUnlocked?.Invoke(targetType);

        if (spawnedAnimalCard != null || CanPlayCatHatch)
        {
            StartOutReveal();
        }
        else
        {
            Close();
        }
    }

    private void StartOutReveal()
    {
        if (hatchRevealRunning)
            return;

        if (CanPlayCatHatch)
        {
            hatchRevealRunning = true;
            StartCoroutine(PlayCatHatchReveal());
            return;
        }

        if (animator == null ||
            string.IsNullOrEmpty(outRevealTrigger))
        {
            AE_StartAnimalReveal();
            return;
        }

        animator.ResetTrigger(inTrigger);
        animator.ResetTrigger(outTrigger);
        animator.ResetTrigger(outRevealTrigger);

        animator.SetTrigger(outRevealTrigger);
    }

    private void SetCatHatchPresentationActive(bool active)
    {
        if (catHatchPresentationActive == active)
            return;

        catHatchPresentationActive = active;
        catHatchPresentationChanged?.Invoke(active);
    }

    private IEnumerator PlayCatHatchReveal()
    {
        // The Main Menu may hide its navigation for the actual hatch only.
        // Win/Lose opens this popup without a presentation callback.
        SetCatHatchPresentationActive(true);
        activeUnlockIntro = Instantiate(catUnlockIntroPrefab, transform);
        if (activeUnlockIntro.transform is RectTransform introRect)
            introRect.anchoredPosition -= Vector2.up * contentYOffset;

        Sprite profile = ballSet != null ? ballSet.GetProfileSprite(targetType) : null;
        BallChoiceItemUI destination = revealDestinationMenu != null
            ? revealDestinationMenu.GetUnlockRevealTarget(targetType) : null;

        purchasePanelExitFinished = false;
        // The enumerator is lazy: the intro starts it only after the color
        // background has reached full opacity.
        yield return activeUnlockIntro.Play(targetType, profile, destination,
            ClosePurchasePopupWhileCovered(), catHatchNavigationReturn);
        SetCatHatchPresentationActive(false);
        FinishClose();
    }

    private IEnumerator ClosePurchasePopupWhileCovered()
    {
        // Reuse the normal purchase Out animation under the opaque intro.
        // Its animation event hides the panel, not the reward or its input blocker.
        if (animator != null && !string.IsNullOrEmpty(outTrigger))
        {
            animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            animator.ResetTrigger(inTrigger);
            animator.ResetTrigger(outRevealTrigger);
            animator.ResetTrigger(outTrigger);
            animator.SetTrigger(outTrigger);
        }
        else
        {
            HidePurchasePopupForIntro();
        }

        float exitDeadline = Time.unscaledTime + 1.4f;
        // Animation event is authoritative. A missing/interrupted event must
        // never leave a successful purchase stuck behind a modal.
        while (!purchasePanelExitFinished && Time.unscaledTime < exitDeadline)
            yield return null;
        if (!purchasePanelExitFinished)
            HidePurchasePopupForIntro();
    }

    private void HidePurchasePopupForIntro()
    {
        purchasePanelExitFinished = true;
        // Stop the completed Out animation and the old lab Spine loop.
        if (animator != null) animator.enabled = false;
        foreach (Transform child in transform)
            if (activeUnlockIntro != null && child != activeUnlockIntro.transform)
                child.gameObject.SetActive(false);
    }

    private void ShowMessage(string message)
    {
        if (messageLocked)
            return;

        messageLocked = true;

        if (messageText != null)
            messageText.text = message;

        if (messagePanelAnimator != null &&
            !string.IsNullOrEmpty(messageTrigger))
        {
            messagePanelAnimator.ResetTrigger(
                messageTrigger
            );

            messagePanelAnimator.SetTrigger(
                messageTrigger
            );
        }

        if (messageCooldownRoutine != null)
        {
            StopCoroutine(
                messageCooldownRoutine
            );
        }

        messageCooldownRoutine =
            StartCoroutine(
                MessageCooldownRoutine()
            );
    }

    private IEnumerator MessageCooldownRoutine()
    {
        yield return new WaitForSecondsRealtime(
            messageCooldown
        );

        messageLocked = false;
        messageCooldownRoutine = null;
    }

    private void PlayInAnimation()
    {
        if (animator == null ||
            string.IsNullOrEmpty(inTrigger))
        {
            return;
        }

        animator.ResetTrigger(inTrigger);
        animator.SetTrigger(inTrigger);
    }

    private void ClearAnimalCard()
    {
        if (spawnedAnimalCard != null)
        {
            spawnedAnimalCard.RevealFinished -=
                HandleAnimalCardRevealFinished;

            Destroy(spawnedAnimalCard.gameObject);
            spawnedAnimalCard = null;
        }

        if (animalCardContainer == null)
            return;

        foreach (Transform child in animalCardContainer)
        {
            Destroy(child.gameObject);
        }
    }

    private void ClearRequirementItems()
    {
        foreach (
            BallUnlockRequirementItemUI item
            in spawnedRequirements)
        {
            if (item != null)
                Destroy(item.gameObject);
        }

        spawnedRequirements.Clear();
    }

    private void PurchaseWithIap()
    {
        IAPManager manager =
            IAPManager.Instance;

        if (manager == null)
        {
            ShowMessage(
                "Store unavailable."
            );

            return;
        }

        if (isCompletingPurchase)
            return;

        isCompletingPurchase = true;

        if (iapPurchaseButton != null)
            iapPurchaseButton.interactable = false;

        if (!manager.HasSharedPurchaseLoading)
            ShowIapLoading();

        manager.PurchaseBall(
            targetType
        );
    }

    public void Close()
    {
        if (isOpening || catPurchaseRevealCommitted || hatchRevealRunning || Time.unscaledTime < inputReadyAt)
            return;

        if (animator == null ||
            string.IsNullOrEmpty(outTrigger))
        {
            FinishClose();
            return;
        }

        animator.ResetTrigger(inTrigger);
        animator.ResetTrigger(outRevealTrigger);
        animator.ResetTrigger(outTrigger);

        animator.SetTrigger(outTrigger);
        PlayUiSfx(SfxCue.ButtonClick);
    }

    private void CloseAfterReveal()
    {
        if (isOpening)
            return;

        if (animator == null ||
            string.IsNullOrEmpty(outRevealTrigger))
        {
            FinishClose();
            return;
        }

        animator.ResetTrigger(inTrigger);
        animator.ResetTrigger(outTrigger);
        animator.ResetTrigger(outRevealTrigger);

        animator.SetTrigger(outRevealTrigger);
    }

    public void AE_FinishClose(float delay = 0f)
    {
        if (hatchRevealRunning)
        {
            // This is only the old purchase panel's Out, not the end of the reward.
            HidePurchasePopupForIntro();
            return;
        }
        FinishClose(delay);
    }

    public void AE_StartAnimalReveal()
    {
        if (spawnedAnimalCard == null)
        {
            Debug.LogWarning(
                "[BallUnlockPopup] Cannot start animal reveal because the card is missing."
            );

            return;
        }

        spawnedAnimalCard.PlayUnlockReveal();
    }

    private void FinishClose(float delay = 0f)
    {
        Closed?.Invoke();
        Destroy(gameObject, delay);
    }

    public void AE_PlayRequirementFillAnimations()
    {
        if (coinRequirementItem != null && coinRequirementItem.gameObject.activeInHierarchy)
        {
            coinRequirementItem.PlayFillAnimation();
        }

        foreach (
            BallUnlockRequirementItemUI item
            in spawnedRequirements)
        {
            if (item != null)
                item.PlayFillAnimation();
        }
    }

    private void ShowIapLoading()
    {
        FadeIapLoadingTo(
            iapLoadingAlpha
        );
    }

    private void HideIapLoading()
    {
        FadeIapLoadingTo(
            0f
        );
    }

    private void FadeIapLoadingTo(
        float targetAlpha)
    {
        if (iapLoadingGroup == null)
            return;

        if (iapLoadingRoutine != null)
        {
            StopCoroutine(
                iapLoadingRoutine
            );
        }

        iapLoadingRoutine =
            StartCoroutine(
                FadeIapLoadingRoutine(
                    targetAlpha
                )
            );
    }

    private IEnumerator FadeIapLoadingRoutine(
        float targetAlpha)
    {
        float startAlpha =
            iapLoadingGroup.alpha;

        float elapsed = 0f;

        while (elapsed < iapLoadingFadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;

            float normalized =
                Mathf.Clamp01(
                    elapsed /
                    iapLoadingFadeDuration
                );

            float t =
                iapLoadingFadeCurve.Evaluate(
                    normalized
                );

            iapLoadingGroup.alpha =
                Mathf.Lerp(
                    startAlpha,
                    targetAlpha,
                    t
                );

            yield return null;
        }

        iapLoadingGroup.alpha =
            targetAlpha;

        iapLoadingGroup.blocksRaycasts =
            targetAlpha > 0f;

        iapLoadingGroup.interactable =
            targetAlpha > 0f;

        iapLoadingRoutine = null;
    }

    private void RunPurchaseWhenConnected(
        Action purchaseAction, bool showPurchaseLoading = false)
    {
        if (purchaseConnectionRoutine != null || isOpening || Time.unscaledTime < inputReadyAt)
            return;

        if (isCompletingPurchase)
            return;

        if (showPurchaseLoading)
            IAPManager.Instance?.BeginPurchasePreflight(this);

        purchaseConnectionRoutine = StartCoroutine(
            CheckInternetThenPurchase(purchaseAction, showPurchaseLoading));
    }

    private IEnumerator CheckInternetThenPurchase(
        Action purchaseAction, bool showPurchaseLoading)
    {
        bool connected = false;

        yield return InternetConnectionChecker.Check(
            result => connected = result
        );

        if (!connected)
        {
            if (showPurchaseLoading)
                IAPManager.Instance?.EndPurchasePreflight(this);

            Debug.LogWarning(
                "[BallUnlockPopup] No internet connection."
            );

            bool restored = false;

            bool popupOpened =
                PopupManager.Instance != null &&
                PopupManager.Instance
                    .ShowConnectionLostPopup(
                        () => restored = true
                    );

            if (!popupOpened)
            {
                purchaseConnectionRoutine = null;
                yield break;
            }

            while (!restored)
                yield return null;

            Debug.Log(
                "[BallUnlockPopup] Internet restored. Continuing purchase."
            );
        }

        purchaseConnectionRoutine = null;

        try
        {
            purchaseAction?.Invoke();
        }
        finally
        {
            if (showPurchaseLoading)
                IAPManager.Instance?.EndPurchasePreflight(this);
        }
    }
}