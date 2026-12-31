using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class MainMenuUI : SfxBehaviourTirgger
{
    [Header("Top Bar")]
    [SerializeField] private TopBarMenu topBarMenu;

    [Header("Ball Choice")]
    [SerializeField] private BallChoiceMenu ballChoiceMenu;
    private BallSelectionManager BallSelection =>
    BallSelectionManager.Instance;

    [Header("UI Buttons")]
    [SerializeField] private Button playButton;
    [SerializeField] private CardSelectionVisualController playButtonVisual;

    [SerializeField] Animator mainMenuAnimator;


    [SerializeField] private LevelArtController levelArtController;

    private bool playLocked = false;

    private int cachedLevelNumber;
    private bool cachedIsNewLevel;
    private bool cacheReady = false;

    [Header("Main Menu Overlay")]
    [SerializeField]
    private PrefabLibrary prefabLibrary;

    [FormerlySerializedAs("outOfTriesContainer")]
    [SerializeField]
    private Transform mainMenuOverlayContainer;
    private GameObject outOfTriesInstance;
    private const string OUT_OF_TRIES_POPUP = "OutOfTriesPopup";

    [Header("Coin Cooldown Feature")]
    [SerializeField] private CoinCooldownWidget coinCooldownWidget;
    [SerializeField, Min(0f)] private float collectFtueDelay = 1.5f;

    private Coroutine collectFtueDelayRoutine;
    private GameObject collectFtuePopupInstance;

    private const string COLLECT_FTUE_POPUP = "CollectFTUEPopup";

    [Header("Settings Popup")]
    [SerializeField] private RectTransform settingsButtonFocusTarget;
    private GameObject settingsPopupInstance;
    private const string SETTINGS_POPUP = "SettingsPopup";

    [Header("Galaxy Roadmap Popup")]
    [SerializeField] private Transform roadmapContainer;

    private Popup_GalaxyRoadmap roadmapInstance;
    private bool roadmapOpenOrSpawning = false;

    private const string GALAXY_ROADMAP = "GalaxyRoadmapPopup";

    [Header("Ball Unlock Feature FTUE")]
    [SerializeField] private BallUnlockOfferPrompt unlockOfferPrompt;
    [SerializeField, Min(0f)] private float ballUnlockFeatureFtueDelay = 1.5f;
    [SerializeField] private float ballUnlockPopupYOffset = 120f;

    private Coroutine ballUnlockFeatureFtueRoutine;
    private bool ballUnlockFeatureFtueBlocking;
    private bool catHatchPresentationActive;

    private void SetBallUnlockFeatureFtueBlocking(bool blocked)
    {
        ballUnlockFeatureFtueBlocking = blocked;
        PopupNavigationSlider.Instance?.SetInputBlocked(this, blocked || catHatchPresentationActive);
    }

    private void HandleCatHatchPresentationChanged(bool active)
    {
        if (catHatchPresentationActive == active)
            return;

        catHatchPresentationActive = active;
        PopupNavigationSlider.Instance?.SetInputBlocked(this,
            ballUnlockFeatureFtueBlocking || active);
        SessionManager.Instance?.SetBottomMenuHiddenForReveal(this, active,
            restoreWhenReleased: !menuExiting);
    }


    private void HandleCatHatchNavigationReturn()
    {
        if (!catHatchPresentationActive || menuExiting)
            return;

        // Start the existing Menu_In now, keeping navigation input locked
        // until the card lands completely and the reveal closes.
        SessionManager.Instance?.SetBottomMenuHiddenForReveal(this, false);
    }

    // Main menu tutorial dialogue
    private bool menuStarted;
    private bool menuBuilt;
    internal static MainMenuUI ActiveRemoteConfigMenu { get; private set; }
    internal bool CanApplyRemoteConfigRefresh =>
        isActiveAndEnabled && menuBuilt && !menuExiting && !playLocked &&
        internetCheckRoutine == null && !TutorialController.IsActive &&
        PopupNavigationSlider.Instance?.IsHomeSelected != false &&
        !ballUnlockFeatureFtueBlocking && !IsGarageFtueActive &&
        ballUnlockPopupInstance == null && settingsPopupInstance == null &&
        collectFtuePopupInstance == null && outOfTriesInstance == null &&
        !MergeLevelManager.LevelCompletePending && BallRegistry.SavedBallCount == 0;
    private Coroutine garageFtueRoutine;
    private bool IsGarageFtueActive => PopupNavigationSlider.Instance?.IsGarageFtueActive == true;
    private bool menuExiting;

    private BallUnlockPopup ballUnlockPopupInstance;
    private const string BALL_UNLOCK_POPUP = "BallUnlockPopup";

    private const string CONNECTION_LOST_POPUP = "ConnectionLostPopup";

    private GameObject connectionLostInstance;
    private Coroutine internetCheckRoutine;


    private bool IsOutOfTriesPopupOpen => outOfTriesInstance != null;

    private Coroutine resumeAfterRetriesRoutine;

    private Coroutine waitForWarmupRoutine;

    private Coroutine waitForBallWarmupRoutine;

    [SerializeField] private CollectibleFlyTarget heartFlyTarget; // target on your UI (tries/heart icon)
    [SerializeField] private string heartMenuEntryId = "Heart_menu"; // collectible fly entry for retry reward (optional)

    private void Awake()
    {
        // Only the startup curtain can hold this existing entrance animation.
        TutorialSkipTransition.StageSplashMainMenu(this, mainMenuAnimator);

        if (playButton != null)
            playButton.onClick.AddListener(OnPlayPressed);

        RefreshCoinCooldownFeatureVisibility();
    }

    private void OnTutorialStateChanged(bool active)
    {
        if (!active &&
            menuStarted &&
            !menuExiting)
        {
            TutorialController.Instance?
                .TryStartMenuDialogue();
        }
    }

    private void OnEnable()
    {
        ActiveRemoteConfigMenu = this;
        TutorialController.TutorialStateChanged +=
            OnTutorialStateChanged;
        BallEventManager.OnMainMenuPopupOpened += QueueGarageFtue;

        if (menuStarted && !menuExiting)
        {
            TutorialController.Instance?
                .TryStartMenuDialogue();
            InitializeBallUnlockFeatureFtue();
        }

        OutOfTriesPopup.RetriesPurchased +=
            HandleRetriesPurchasedFromPopup;

        if (BallSelection != null)
        {
            BallSelection.OnSelectionChanged +=
                HandleBallSelectionChanged;
        }

        if (ballChoiceMenu != null)
        {
            ballChoiceMenu.UnlockPopupRequested +=
                HandleUnlockPopupRequested;
        }
    }

    private void OnDisable()
    {
        HandleCatHatchPresentationChanged(false);
        if (ActiveRemoteConfigMenu == this)
            ActiveRemoteConfigMenu = null;
        BallEventManager.OnMainMenuPopupOpened -= QueueGarageFtue;
        if (garageFtueRoutine != null)
        {
            StopCoroutine(garageFtueRoutine);
            garageFtueRoutine = null;
        }
        PopupNavigationSlider.Instance?.CancelGarageFtue();
        ballChoiceMenu?.CancelBallUnlockFtue();
        if (ballUnlockFeatureFtueRoutine != null)
        {
            StopCoroutine(ballUnlockFeatureFtueRoutine);
            ballUnlockFeatureFtueRoutine = null;
        }
        SetBallUnlockFeatureFtueBlocking(false);
        TutorialController.TutorialStateChanged -=
            OnTutorialStateChanged;

        if (menuStarted)
        {
            TutorialController.Instance?
                .StopMenuDialogue();
        }

        OutOfTriesPopup.RetriesPurchased -=
            HandleRetriesPurchasedFromPopup;

        if (BallSelection != null)
        {
            BallSelection.OnSelectionChanged -=
                HandleBallSelectionChanged;
        }

        if (ballChoiceMenu != null)
        {
            ballChoiceMenu.UnlockPopupRequested -=
                HandleUnlockPopupRequested;
        }
    }

    private void Start()
    {
        menuStarted = true;

        TutorialController.Instance?
            .TryStartMenuDialogue();

        AnalyticsEvents.MainMenuEnter("MainMenuUI.Start");

        // Do not add a second network wait when Splash already timed out.
        if (!FirebaseInitializer.IsReady)
            TutorialSkipTransition.SignalSplashMainMenuReady(this);

        StartCoroutine(BuildTopBarWhenReady());
    }

    private void OnDestroy()
    {
        HandleCatHatchPresentationChanged(false);
        if (playButton != null)
            playButton.onClick.RemoveListener(OnPlayPressed);

        if (outOfTriesInstance != null)
            Destroy(outOfTriesInstance);

        if (ballUnlockPopupInstance != null)
        {
            ballUnlockPopupInstance.Closed -=
                HandleBallUnlockPopupClosed;

            ballUnlockPopupInstance.AnimalUnlocked -=
                HandleAnimalUnlocked;

            Destroy(ballUnlockPopupInstance.gameObject);
            ballUnlockPopupInstance = null;
        }

        if (roadmapInstance != null)
        {
            roadmapInstance.OnClosedRoadmap -=
                HandleRoadmapClosed;

            Destroy(roadmapInstance.gameObject);
        }

        if (settingsPopupInstance != null)
            Destroy(settingsPopupInstance);

        if (internetCheckRoutine != null)
        {
            StopCoroutine(internetCheckRoutine);
            internetCheckRoutine = null;
        }

        if (connectionLostInstance != null)
        {
            Destroy(connectionLostInstance);
            connectionLostInstance = null;
        }

        if (collectFtuePopupInstance != null)
        {
            Destroy(
                collectFtuePopupInstance
            );

            collectFtuePopupInstance = null;
        }

        if (collectFtueDelayRoutine != null)
        {
            StopCoroutine(
                collectFtueDelayRoutine
            );

            collectFtueDelayRoutine = null;
        }

        if (ballUnlockFeatureFtueRoutine != null)
        {
            StopCoroutine(ballUnlockFeatureFtueRoutine);
            ballUnlockFeatureFtueRoutine = null;
        }
    }

    public void RefreshCoinCooldownFeatureVisibility()
    {
        if (coinCooldownWidget == null)
        {
            Debug.LogWarning("[MainMenuUI] CoinCooldownWidget reference is missing.");
            return;
        }

        coinCooldownWidget.gameObject.SetActive(CooldownRewardProgress.IsFeatureUnlocked);
    }

    private void HandleRetriesPurchasedFromPopup(int amount)
    {
        FlyHeartMenu(amount);

        // Keep Play locked until:
        // 1. the heart actually credits the retry
        // 2. the Out Of Tries popup has finished closing
        playLocked = true;

        if (playButton != null)
            playButton.interactable = false;

        if (resumeAfterRetriesRoutine != null)
            StopCoroutine(resumeAfterRetriesRoutine);

        resumeAfterRetriesRoutine =
            StartCoroutine(UnlockPlayAfterRetries());
    }

    private IEnumerator UnlockPlayAfterRetries()
    {
        // Wait until the flying heart actually adds the retry.
        yield return new WaitUntil(() =>
            PlayerProgress.CurrentLevelRetriesRemaining() > 0
        );

        // Wait until OutOfTriesPopup has finished its closing animation
        // and Unity has destroyed it.
        yield return new WaitUntil(() =>
            outOfTriesInstance == null
        );

        Debug.Log(
            "[MainMenuUI] Retry received. Player can press Play again."
        );

        outOfTriesInstance = null;
        resumeAfterRetriesRoutine = null;

        playLocked = false;

        if (playButton != null)
            playButton.interactable = true;

        RefreshPlayButtonState();
    }

    private void HandleBallSelectionChanged()
    {
        RefreshPlayButtonState();
    }

    private void RefreshPlayButtonState()
    {
        if (playButton == null)
            return;

        BallSelectionManager manager = BallSelection;

        bool canPlay =
            !playLocked &&
            !ballUnlockFeatureFtueBlocking &&
            manager != null &&
            manager.HasRequiredSelection;

        // Keep clickable so an invalid press can show the message.
        playButton.interactable =
        !playLocked &&
        !ballUnlockFeatureFtueBlocking;

        if (playButtonVisual != null)
            playButtonVisual.SetSelected(canPlay);
    }

    private IEnumerator BuildTopBarWhenReady()
    {
        yield return new WaitUntil(() =>
            GameInventory.Instance != null &&
            MergeSessionTracker.Instance != null
        );

        yield return new WaitUntil(() => FirebaseInitializer.IsReady);

        bool staging = TutorialSkipTransition.IsSplashHandoffActive;
        topBarMenu?.BuildCoinUI();
        if (staging) yield return null;
        topBarMenu?.BuildAllBallTypesUI();
        if (staging) yield return null;

        ballChoiceMenu?.Build();
        RefreshPlayButtonState();

        CacheSessionStartData();
        if (staging) yield return null;

        levelArtController?.Refresh();
        if (staging) yield return null;

        // Only create this feature after the player
        // has earned it.
        InitializeCoinCooldownFeature();
        InitializeBallUnlockFeatureFtue();

        TutorialSkipTransition.SignalSplashMainMenuReady(this);
        menuBuilt = true;
        QueueGarageFtue();
    }

    private void QueueGarageFtue()
    {
        if (!menuBuilt || menuExiting || !isActiveAndEnabled ||
            TutorialController.IsActive || garageFtueRoutine != null ||
            !SpaceshipSkinProgress.ShouldShowGarageFtue)
            return;

        garageFtueRoutine = StartCoroutine(ShowGarageFtueWhenReady());
    }

    private IEnumerator ShowGarageFtueWhenReady()
    {
        while (TutorialSkipTransition.IsSplashHandoffActive) yield return null;
        // Let the Main Menu entrance and other first-time popups finish.
        yield return new WaitForSecondsRealtime(1.5f);
        var nav = PopupNavigationSlider.Instance;
        var hint = PopupManager.Instance?.SharedTutorialFingerHint;
        while (!menuExiting && nav != null && nav.IsHomeSelected &&
               SpaceshipSkinProgress.ShouldShowGarageFtue)
        {
            if (!playLocked && internetCheckRoutine == null &&
                collectFtueDelayRoutine == null && collectFtuePopupInstance == null &&
                ballUnlockFeatureFtueRoutine == null && !ballUnlockFeatureFtueBlocking &&
                ballUnlockPopupInstance == null && settingsPopupInstance == null &&
                outOfTriesInstance == null && connectionLostInstance == null &&
                !roadmapOpenOrSpawning && TutorialController.Instance?.IsDialogueBusy != true &&
                hint != null && !hint.IsHintBusy)
            {
                nav.TryBeginGarageFtue();
                break;
            }

            // If the shared hint is missing, don't strand the player.
            if (hint == null)
                break;
            yield return null;
        }
        garageFtueRoutine = null;
    }

    private void InitializeCoinCooldownFeature()
    {
        RefreshCoinCooldownFeatureVisibility();

        if (!CooldownRewardProgress.IsFeatureUnlocked)
            return;

        if (CooldownRewardProgress.ShouldShowFtue && collectFtueDelayRoutine == null)
            collectFtueDelayRoutine = StartCoroutine(ShowCoinCooldownFtueAfterDelay());
    }

    private void InitializeBallUnlockFeatureFtue()
    {
        if (!BallUnlockFeatureProgress.ShouldShowFtue)
            return;

        if (ballUnlockFeatureFtueRoutine != null)
            return;

        // Block Play immediately.
        // Do not wait until the popup actually appears.
        SetBallUnlockFeatureFtueBlocking(true);

        RefreshPlayButtonState();

        ballUnlockFeatureFtueRoutine = StartCoroutine(
            ShowBallUnlockFeatureFtueAfterDelay()
        );
    }

    private IEnumerator ShowBallUnlockFeatureFtueAfterDelay()
    {
        while (TutorialSkipTransition.IsSplashHandoffActive) yield return null;
        // If the Coin Cooldown FTUE is currently being prepared,
        // let that flow finish first so the popups never overlap.
        while (collectFtueDelayRoutine != null)
            yield return null;

        // If the Coin Cooldown popup is actually open,
        // wait until it has been destroyed.
        while (collectFtuePopupInstance != null)
            yield return null;

        if (ballUnlockFeatureFtueDelay > 0f)
            yield return new WaitForSecondsRealtime(ballUnlockFeatureFtueDelay);

        var sharedHint = PopupManager.Instance?.SharedTutorialFingerHint;
        while (settingsPopupInstance != null || (sharedHint != null && sharedHint.IsHintBusy))
            yield return null;

        if (BallUnlockFeatureProgress.ShouldShowFtue &&
            ballChoiceMenu != null && ballChoiceMenu.TryBeginBallUnlockFtue(settingsButtonFocusTarget))
        {
            while (ballChoiceMenu.IsBallUnlockFocusActive)
                yield return null;

            while (ballUnlockPopupInstance != null)
                yield return null;
        }

        ballChoiceMenu?.CancelBallUnlockFtue();
        ballUnlockFeatureFtueRoutine = null;
        SetBallUnlockFeatureFtueBlocking(false);
        RefreshPlayButtonState();
    }

    private IEnumerator ShowCoinCooldownFtueAfterDelay()
    {
        while (TutorialSkipTransition.IsSplashHandoffActive) yield return null;
        if (collectFtueDelay > 0f)
        {
            yield return new WaitForSecondsRealtime(
                collectFtueDelay
            );
        }

        collectFtueDelayRoutine = null;

        // Check again in case something changed
        // while we were waiting.
        if (!CooldownRewardProgress.ShouldShowFtue)
            yield break;

        ShowCoinCooldownFtue();
    }

    private void ShowCoinCooldownFtue()
    {
        if (collectFtuePopupInstance != null)
            return;

        if (prefabLibrary == null ||
            mainMenuOverlayContainer == null)
        {
            Debug.LogWarning(
                "[MainMenuUI] Missing PrefabLibrary " +
                "or Main Menu Overlay Container."
            );

            return;
        }

        GameObject prefab =
            prefabLibrary.GetRaw(
                COLLECT_FTUE_POPUP
            );

        if (prefab == null)
        {
            Debug.LogWarning(
                "[MainMenuUI] CollectFTUEPopup " +
                "was not found in PrefabLibrary."
            );

            return;
        }

        collectFtuePopupInstance =
            Instantiate(
                prefab,
                mainMenuOverlayContainer
            );

        // Once per launch until the player claims the first reward.
        CooldownRewardProgress.MarkFtueShown();

        Debug.Log(
            "[MainMenuUI] " +
            "Coin Cooldown FTUE shown."
        );
    }

    private void CacheSessionStartData()
    {
        // If your level can be read without Firebase, this is instant.
        // If it depends on Firebase level load, make sure this runs after it's ready.
        cachedLevelNumber = MergeLevelManager.CurrentLevelNumber;
        cachedIsNewLevel = MergeLevelManager.CurrentEnemyIndex == 0;

        cacheReady = true;
    }

    private void OnPlayPressed()
    {
        if (playLocked || ballUnlockFeatureFtueBlocking || catHatchPresentationActive ||
            IsGarageFtueActive || FirebaseInitializer.IsRefreshingRemoteConfig)
            return;

        if (internetCheckRoutine != null)
            return;

        internetCheckRoutine =
            StartCoroutine(
                CheckInternetThenContinuePlay()
            );
    }

    private IEnumerator CheckInternetThenContinuePlay()
    {
        bool connected = false;

        yield return InternetConnectionChecker.Check(
            result => connected = result
        );

        // Internet is available.
        if (connected)
        {
            internetCheckRoutine = null;

            yield return ContinuePlayPressed();
            yield break;
        }

        Debug.LogWarning(
            "[MainMenuUI] Internet unavailable. Showing connection popup."
        );

        bool restored = false;

        bool popupOpened =
            ShowConnectionLostPopup(
                () => restored = true
            );

        if (!popupOpened)
        {
            internetCheckRoutine = null;
            yield break;
        }

        // Wait until ConnectionLostPopup detects internet,
        // plays Connected, and its animation event completes.
        while (!restored)
            yield return null;

        connectionLostInstance = null;
        internetCheckRoutine = null;

        Debug.Log(
            "[MainMenuUI] Internet restored. Continuing Play."
        );

        // Continue the SAME Play press automatically.
        yield return ContinuePlayPressed();
    }

    private bool ShowConnectionLostPopup(Action onConnectionRestored)
    {
        if (prefabLibrary == null ||
            mainMenuOverlayContainer == null)
        {
            Debug.LogWarning(
                "[MainMenuUI] Missing PrefabLibrary or popup container."
            );

            return false;
        }

        GameObject prefab =
            prefabLibrary.GetRaw(
                CONNECTION_LOST_POPUP
            );

        if (prefab == null)
        {
            Debug.LogWarning(
                "[MainMenuUI] ConnectionLostPopup prefab not found."
            );

            return false;
        }

        connectionLostInstance =
            Instantiate(
                prefab,
                mainMenuOverlayContainer
            );

        ConnectionLostPopup popup =
            connectionLostInstance.GetComponent<
                ConnectionLostPopup
            >();

        if (popup == null)
        {
            Debug.LogError(
                "[MainMenuUI] ConnectionLostPopup component is missing."
            );

            Destroy(connectionLostInstance);
            connectionLostInstance = null;

            return false;
        }

        popup.Initialize(
            onConnectionRestored
        );

        return true;
    }

    private IEnumerator ContinuePlayPressed()
    {
        if (FirebaseInitializer.IsRefreshingRemoteConfig)
            yield break;
        BallSelectionManager manager = BallSelection;

        if (manager == null || !manager.HasRequiredSelection)
        {
            PlayUiSfx(SfxCue.ButtonClickNegative);
            ballChoiceMenu?.ShowIncompleteSelectionMessage();

            Debug.LogWarning(
                "[MainMenuUI] Select exactly three animals before playing."
            );

            yield break;
        }

        // --------------------------------
        // CHECK RETRIES FIRST
        // --------------------------------

        if (!IsOutOfTriesPopupOpen &&
            !PlayerProgress.HasPendingHeartReward &&
            PlayerProgress.HasRetryLimitForCurrentLevel() &&
            PlayerProgress.CurrentLevelRetriesRemaining() <= 0)
        {
            PlayUiSfx(SfxCue.ButtonClickNegative);

            ShowOutOfTriesPopupFromMainMenu();
            yield break;
        }

        // From this point onward the Play request is accepted.
        // Keep the button locked while any required warmup finishes.
        playLocked = true;

        if (playButton != null)
            playButton.interactable = false;

        // --------------------------------
        // MAKE SURE BALLS ARE WARM
        // --------------------------------

        BallSpawner ballSpawner =
            CircleDragInput.Instance?.spawner;

        if (ballSpawner != null &&
            !ballSpawner.IsSessionWarm)
        {
            Debug.Log(
                "[MainMenuUI] Warming ball session before Play."
            );

            yield return ballSpawner.EnsureSessionWarmAsync();

            // Safety check.
            if (!ballSpawner.IsSessionWarm)
            {
                Debug.LogWarning(
                    "[MainMenuUI] Ball session warmup failed."
                );

                playLocked = false;

                if (playButton != null)
                    playButton.interactable = true;

                RefreshPlayButtonState();
                yield break;
            }

            Debug.Log(
                "[MainMenuUI] Ball session warmup complete."
            );
        }

        // --------------------------------
        // MAKE SURE ENEMY IS WARM
        // --------------------------------

        int enemyId =
            MergeLevelManager.GetCurrentEnemyId();

        if (EnemySpawner.Instance != null &&
            !EnemySpawner.Instance.IsEnemyWarm(enemyId))
        {
            Debug.Log(
                $"[MainMenuUI] Warming enemy {enemyId} before Play."
            );

            EnemySpawner.Instance.WarmupEnemy(enemyId);

            if (waitForWarmupRoutine != null)
                StopCoroutine(waitForWarmupRoutine);

            waitForWarmupRoutine =
                StartCoroutine(
                    WaitForEnemyWarmupThenPlay(
                        enemyId
                    )
                );

            yield break;
        }

        // --------------------------------
        // EVERYTHING IS READY
        // --------------------------------

        StartMainMenuOut();
    }

    private IEnumerator WaitForEnemyWarmupThenPlay(int enemyId)
    {
        while (
            EnemySpawner.Instance != null &&
            EnemySpawner.Instance.IsWarmingEnemy(enemyId)
        )
        {
            yield return null;
        }

        waitForWarmupRoutine = null;

        if (EnemySpawner.Instance != null &&
            !EnemySpawner.Instance.IsEnemyWarm(enemyId))
        {
            Debug.LogWarning(
                $"[MainMenuUI] Enemy {enemyId} warmup failed."
            );

            playLocked = false;

            if (playButton != null)
                playButton.interactable = true;

            RefreshPlayButtonState();
            yield break;
        }

        StartMainMenuOut();
    }

    private void StartMainMenuOut()
    {
        menuExiting = true;

        TutorialController.Instance?
            .StopMenuDialogue();

        PlayUiSfx(SfxCue.ButtonClick);

        playLocked = true;

        if (playButton != null)
            playButton.interactable = false;

        CloudSaveManager.StartPlayTimer();

        AnalyticsEvents.MainMenuExit(
            "play_pressed"
        );

        mainMenuAnimator.SetTrigger("Out");
    }

    private void ShowOutOfTriesPopupFromMainMenu()
    {
        if (IsOutOfTriesPopupOpen) return;

        PlayUiSfx(SfxCue.ButtonClick);

        if (prefabLibrary == null || mainMenuOverlayContainer == null)
        {
            Debug.LogWarning("[MainMenuUI] Missing prefabLibrary or mainMenuOverlayContainer.");
            return;
        }

        var prefab = prefabLibrary.GetRaw(OUT_OF_TRIES_POPUP);
        if (prefab == null) return;

        outOfTriesInstance = Instantiate(prefab, mainMenuOverlayContainer);

        // ✅ Main-menu context => HIDE quit button to prevent crash flow
        OutOfTriesPopup.LastSpawned?.SetQuitButtonVisible(false);
    }

    public void ShowSettingsPopup()
    {
        if (settingsPopupInstance != null || ballUnlockPopupInstance != null || IsGarageFtueActive)
            return;

        PlayUiSfx(SfxCue.ButtonClick);

        if (prefabLibrary == null || mainMenuOverlayContainer == null)
        {
            Debug.LogWarning("[MainMenuUI] Missing PrefabLibrary or popup container.");
            return;
        }

        GameObject prefab = prefabLibrary.GetRaw(SETTINGS_POPUP);

        if (prefab == null)
        {
            Debug.LogWarning("[MainMenuUI] SettingsPopup prefab not found.");
            return;
        }

        settingsPopupInstance = Instantiate(prefab, mainMenuOverlayContainer);
        ballChoiceMenu?.SuspendBallUnlockFocusForModal(settingsPopupInstance);
    }

    public void ForceRefreshProgressUIAndCache()
    {
        // Refresh any level art / display
        levelArtController?.Refresh();

        // Re-cache which level should start when Play is pressed
        CacheSessionStartData();
    }

    internal void RefreshAfterRemoteConfig()
    {
        ForceRefreshProgressUIAndCache();
        ballChoiceMenu?.RefreshAll();
        RefreshPlayButtonState();
    }

    public void FlyHeartMenu(int amount)
    {
        if (CollectibleFlyService.Instance == null)
        {
            Debug.LogWarning("[CollectibleFlyController] CollectibleFlyService.Instance is null.");
            return;
        }

        if (heartFlyTarget == null)
        {
            Debug.LogWarning("[CollectibleFlyController] heartFlyTarget not assigned.");
            return;
        }

        CollectibleFlyService.Instance.Fly(heartMenuEntryId, amount, heartFlyTarget, null);
    }

    public void ShowGalaxyRoadmap()
    {
        if (ballUnlockFeatureFtueBlocking || roadmapOpenOrSpawning || IsGarageFtueActive)
            return;

        PlayUiSfx(SfxCue.ButtonClick);

        AnalyticsEvents.LogRoadmapView(
            true,
            MergeLevelManager.CurrentGalaxyId.ToString(),
            MergeLevelManager.CurrentLevelNumber
        );

        if (roadmapInstance != null)
        {
            roadmapOpenOrSpawning = true;

            roadmapInstance.gameObject.SetActive(true);
            roadmapInstance.Initialize();
            roadmapInstance.PlayIntro(false);

            ResetRoadmapRectTransform(roadmapInstance.transform);
            return;
        }

        roadmapOpenOrSpawning = true;

        roadmapInstance = SpawnGalaxyRoadmap();

        if (roadmapInstance == null)
        {
            roadmapOpenOrSpawning = false;
            return;
        }

        roadmapInstance.OnClosedRoadmap += HandleRoadmapClosed;

        roadmapInstance.PrepareProgressBeforeReveal();
        roadmapInstance.Initialize();
        roadmapInstance.PlayIntro(false);

        ResetRoadmapRectTransform(roadmapInstance.transform);
    }

    private Popup_GalaxyRoadmap SpawnGalaxyRoadmap()
    {
        if (prefabLibrary == null || roadmapContainer == null)
        {
            Debug.LogWarning("[MainMenuUI] Missing prefabLibrary or roadmapContainer.");
            return null;
        }

        var prefab = prefabLibrary.GetGalaxyRoadmap(GALAXY_ROADMAP);

        if (prefab == null)
        {
            Debug.LogWarning("[MainMenuUI] GalaxyRoadmapPopup prefab not found.");
            return null;
        }

        return Instantiate(prefab, roadmapContainer);
    }

    private void HandleRoadmapClosed()
    {
        roadmapOpenOrSpawning = false;

        if (roadmapInstance != null)
            roadmapInstance.OnClosedRoadmap -= HandleRoadmapClosed;

        roadmapInstance = null;
    }

    private void ResetRoadmapRectTransform(Transform t)
    {
        var rt = t as RectTransform;

        if (rt != null)
        {
            rt.anchoredPosition3D = Vector3.zero;
        }
        else
        {
            t.localPosition = Vector3.zero;
        }

        t.localRotation = Quaternion.identity;
        t.localScale = Vector3.one;
    }

    private void HandleUnlockPopupRequested(BallType type)
    {
        if (IsGarageFtueActive)
            return;

        bool pending = type == BallType.Cat && BallUnlockFeatureProgress.ShouldShowFtue;
        if (ballUnlockFeatureFtueBlocking && (type != BallType.Cat ||
            ballChoiceMenu == null || !ballChoiceMenu.IsBallUnlockFocusActive))
            return;

        bool opened = ShowBallUnlockPopup(type);
        if (pending)
        {
            if (opened)
            {
                ballChoiceMenu?.CompleteBallUnlockFtue();
            }
            else
            {
                ballChoiceMenu?.CancelBallUnlockFtue();
                SetBallUnlockFeatureFtueBlocking(false);
                RefreshPlayButtonState();
            }
        }
    }

    private bool ShowBallUnlockPopup(BallType type)
    {
        if (prefabLibrary == null)
        {
            Debug.LogWarning("[MainMenuUI] PrefabLibrary is not assigned.");
            return false;
        }

        if (mainMenuOverlayContainer == null)
        {
            Debug.LogWarning("[MainMenuUI] Popup container is not assigned.");
            return false;
        }

        if (ballUnlockPopupInstance != null)
            return false;

        BallUnlockPopup popupPrefab = prefabLibrary.GetBallUnlockPopup(BALL_UNLOCK_POPUP);

        if (popupPrefab == null || !popupPrefab.CanOpen(type))
            return false;

        ballUnlockPopupInstance = Instantiate(
            popupPrefab,
            mainMenuOverlayContainer
        );

        ballUnlockPopupInstance.Closed += HandleBallUnlockPopupClosed;
        ballUnlockPopupInstance.AnimalUnlocked += HandleAnimalUnlocked;

        ballUnlockPopupInstance.SetContentYOffset(ballUnlockPopupYOffset);
        ballUnlockPopupInstance.Open(type, ballChoiceMenu, HandleCatHatchPresentationChanged,
            HandleCatHatchNavigationReturn);

        return true;
    }

    private void HandleAnimalUnlocked(BallType type)
    {
        ballChoiceMenu?.RefreshAll();
    }

    private void HandleBallUnlockPopupClosed()
    {
        HandleCatHatchPresentationChanged(false);
        if (ballUnlockPopupInstance != null)
        {
            ballUnlockPopupInstance.Closed -= HandleBallUnlockPopupClosed;
            ballUnlockPopupInstance.AnimalUnlocked -= HandleAnimalUnlocked;
        }

        ballUnlockPopupInstance = null;

        // If this popup was being used as the feature FTUE,
        // the player may continue only now.
        if (ballUnlockFeatureFtueBlocking)
        {
            SetBallUnlockFeatureFtueBlocking(false);
            RefreshPlayButtonState();
        }
    }

    public void AE_MainMenuOutFinished()
    {
        if (!cacheReady)
            CacheSessionStartData();

        MergeLevelManager.SetLevel(cachedLevelNumber);

        PlayerProgress.OnLevelStarted(
            MergeLevelManager.CurrentGalaxyId,
            MergeLevelManager.CurrentLevelInGalaxy
        );

        BallEventManager.RaiseMainMenuPopupClosed();

        // Safe now: the visible Main Menu Out animation is finished.
        PopupNavigationSlider.Instance?.DestroyOtherTabPopups();

        PopupManager.Instance?.BeginSessionDeferred(
            cachedIsNewLevel,
            warmupFrames: 2,
            pendingRewardsOnly: true
        );

        Destroy(gameObject, 0.5f);
    }
}
