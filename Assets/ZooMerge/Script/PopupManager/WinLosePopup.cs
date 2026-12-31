using System;
using System.Collections;
using TMPro;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;
using static BallEventManager;

public class WinLosePopup : SfxBehaviourTirgger
{
    public static WinLosePopup Instance { get; private set; }

    [Header("Prefab Library")]
    [SerializeField] private PrefabLibrary prefabLibrary;

    [Header("Content Animator")]
    [SerializeField] private WinLosePopupContent popupContent;

    [Header("Out Of Tries Popup (Spawned)")]
    [SerializeField] private Transform outOfTriesContainer; // e.g. PopupsRoot / same container you use for roadmap/reveal
    private GameObject outOfTriesInstance;
    private OutOfTriesPopup outOfTriesPopup;
    private Coroutine waitForOutOfTriesFtueRoutine;

    private bool IsOutOfTriesPopupOpen => outOfTriesInstance != null;

    private const string CONNECTION_LOST_POPUP =
        "ConnectionLostPopup";

    private GameObject connectionLostInstance;
    private Coroutine internetCheckRoutine;

    private Coroutine summaryCloudSaveRoutine;
    private bool waitingForSummaryCloudSave;
    private bool coinCooldownFtueBlocking;
    private bool ballUnlockFeatureFtueBlocking;
    [SerializeField] private Button[] ballUnlockBlockedButtons;
    [SerializeField] private Animator returnConfirmationAnimator;
    private bool[] previousBallUnlockButtonEnabled;

    private void SetBallUnlockFeatureFtueBlocking(bool blocked)
    {
        if (ballUnlockFeatureFtueBlocking == blocked)
            return;

        ballUnlockFeatureFtueBlocking = blocked;
        if (ballUnlockBlockedButtons == null)
            return;

        if (blocked)
        {
            if (previousBallUnlockButtonEnabled == null ||
                previousBallUnlockButtonEnabled.Length != ballUnlockBlockedButtons.Length)
                previousBallUnlockButtonEnabled = new bool[ballUnlockBlockedButtons.Length];

            for (int i = 0; i < ballUnlockBlockedButtons.Length; i++)
            {
                Button button = ballUnlockBlockedButtons[i];
                if (button == null)
                    continue;

                previousBallUnlockButtonEnabled[i] = button.enabled;
                // Disable input itself, including Animator-trigger UnityEvents.
                // Leave the art and the existing button Animator in place.
                button.enabled = false;
            }
        }
        else if (previousBallUnlockButtonEnabled != null)
        {
            for (int i = 0; i < ballUnlockBlockedButtons.Length; i++)
            {
                Button button = ballUnlockBlockedButtons[i];
                if (button != null)
                    button.enabled = previousBallUnlockButtonEnabled[i];
            }
        }
    }

    private const string OUT_OF_TRIES_POPUP = "OutOfTriesPopup";
    private const string LEVEL_REVEAL = "LevelReveal";
    private const string GALAXY_ROADMAP = "GalaxyRoadmapPopup";
    private const string COLLECT_FTUE_POPUP = "CollectFTUEPopup";

    [SerializeField, Min(0f)] private float collectFtueDelay = 0.4f;
    [SerializeField, Min(0f)] private float ballUnlockFeatureFtueDelay = 0.4f;

    private GameObject collectFtuePopupInstance;

    [Header("Merge Summary")]
    [SerializeField] private MergeSummaryPanel mergeSummaryPanel;

    [Header("UI Refs")]
    [SerializeField] private TextMeshProUGUI messageText;
    [SerializeField] private TextMeshProUGUI levelMessageText;
    [SerializeField] private TextMeshProUGUI playButtonText;
    [SerializeField] private GameObject retryCostIcon;
    [SerializeField] private float retryCostLabelOffset = -70f;
    [SerializeField] private Animator animator;

    [Header("Progress FX")]
    [SerializeField, Min(0f)] private float enemyDoneDelay = 0.25f;         // delay before triggering "Done"
    [SerializeField, Min(0f)] private float sliderAdvanceDuration = 0.35f;  // how long the slider anim takes
    [SerializeField] private AnimationCurve sliderAdvanceCurve;
    [SerializeField] LevelProgressBarSlider levelProgressBarSlider;
    [SerializeField] private CollectibleFlyController collectibleFlyController;

    [Header("Level Art Reveal (Spawned Popup)")]
    [SerializeField] private Transform levelArtRevealContainer;             // ✅ scene container (PopupsRoot)
    private LevelArtRevealController levelArtRevealInstance;
    private bool IsLevelRevealWarming => levelArtRevealInstance != null && levelArtRevealInstance.IsWarmingUp;
    private static readonly ProfilerMarker RevealCommitMarker = new("LevelReveal.Warmup.CommitProgress");
    [SerializeField, Min(0f)] private float popupOutDelay = 0.35f; // delay before closing WinLosePopup

    [Header("Play Button Ready FX")]
    [SerializeField] private Animator playButtonAnimator; // assign the Play button animator
    [SerializeField] private string readyTrigger = "Ready"; // trigger name in that animator

    [SerializeField, Min(0f)] private float levelRevealDuration = 4.5f;      // ✅ how long reveal stays on screen
    [SerializeField, Min(0f)] private float revealOutDuration = 0.6f;        // ✅ how long reveal "Out" takes

    [Header("Ball Choice")]
    [SerializeField] private BallChoiceMenu ballChoiceMenu;

    [Header("Hero Selection Panel")]
    [SerializeField] private GameObject heroPanelHolder;

    [Header("Automatic Unlock Offer")]
    [SerializeField]
    private BallUnlockOfferPrompt unlockOfferPrompt;

    [Header("Settings Popup")]
    [SerializeField] private RectTransform settingsButtonFocusTarget;
    private GameObject settingsPopupInstance;
    private const string SETTINGS_POPUP = "SettingsPopup";

    private BallSelectionManager BallSelection =>
        BallSelectionManager.Instance;

    private BallUnlockPopup ballUnlockPopupInstance;

    private const string BALL_UNLOCK_POPUP =
        "BallUnlockPopup";

    private Coroutine playPressedRoutine;

    private bool isContinue = false;
    private bool levelCompleteContext = false;
    private GameOverReason currentReason;
    private Coroutine applyRoutine;

    private Popup_GalaxyRoadmap roadmapInstance;
    private bool roadmapOpenOrSpawning = false;

    public static event Action OnWinLoseClosed;

    private bool playPressedLocked = false;

    [SerializeField] private bool preloadLevelRevealOnStart = true;
    [SerializeField] private bool keepRevealInactiveWhenIdle = true;

    public static bool SuppressSessionStartFromReveal { get; private set; }

    private enum DeferredAction
    {
        None,
        PlayPressed,
        ShowGalaxyRoadmap
    }

    private DeferredAction deferredAction = DeferredAction.None;
    private bool deferredRoadmapFromLevelFlow = false;

    private void Awake()
    {
        Instance = this;
    }

    void OnEnable()
    {
        if (mergeSummaryPanel != null)
            mergeSummaryPanel.onAllCollectiblesFinished += HandleSummaryReady;

        OutOfTriesPopup.RetriesPurchased += HandleRetriesPurchased;

        if (ballChoiceMenu != null)
        {
            ballChoiceMenu.UnlockPopupRequested +=
                HandleUnlockPopupRequested;
        }
    }

    private void OnDisable()
    {
        ballChoiceMenu?.CancelBallUnlockFtue();
        SetBallUnlockFeatureFtueBlocking(false);
        if (mergeSummaryPanel != null)
            mergeSummaryPanel.onAllCollectiblesFinished -= HandleSummaryReady;

        if (applyRoutine != null)
        {
            StopCoroutine(applyRoutine);
            applyRoutine = null;
        }

        if (playPressedRoutine != null)
        {
            StopCoroutine(playPressedRoutine);
            playPressedRoutine = null;
        }

        if (roadmapInstance != null)
            roadmapInstance.OnClosedRoadmap -= HandleRoadmapClosed;

        OutOfTriesPopup.RetriesPurchased -= HandleRetriesPurchased;

        if (ballChoiceMenu != null)
        {
            ballChoiceMenu.UnlockPopupRequested -=
                HandleUnlockPopupRequested;
        }

        if (levelProgressBarSlider != null)
        {
            levelProgressBarSlider.OnEnemyMarkedDone -=
                HandleEnemyDone;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        if (mergeSummaryPanel != null)
        {
            mergeSummaryPanel.onAllCollectiblesFinished -=
                HandleSummaryReady;
        }

        OutOfTriesPopup.RetriesPurchased -=
            HandleRetriesPurchased;

        if (ballChoiceMenu != null)
        {
            ballChoiceMenu.UnlockPopupRequested -=
                HandleUnlockPopupRequested;
        }

        if (levelProgressBarSlider != null)
        {
            levelProgressBarSlider.OnEnemyMarkedDone -=
                HandleEnemyDone;
        }

        if (roadmapInstance != null)
        {
            roadmapInstance.OnClosedRoadmap -=
                HandleRoadmapClosed;

            Destroy(roadmapInstance.gameObject);
            roadmapInstance = null;
        }

        if (ballUnlockPopupInstance != null)
        {
            ballUnlockPopupInstance.Closed -=
                HandleBallUnlockPopupClosed;

            ballUnlockPopupInstance.AnimalUnlocked -=
                HandleAnimalUnlocked;

            Destroy(ballUnlockPopupInstance.gameObject);
            ballUnlockPopupInstance = null;
        }

        if (outOfTriesInstance != null)
        {
            Destroy(outOfTriesInstance);
            outOfTriesInstance = null;
        }

        if (levelArtRevealInstance != null)
        {
            Destroy(levelArtRevealInstance.gameObject);
            levelArtRevealInstance = null;
        }

        if (applyRoutine != null)
        {
            StopCoroutine(applyRoutine);
            applyRoutine = null;
        }

        if (playPressedRoutine != null)
        {
            StopCoroutine(playPressedRoutine);
            playPressedRoutine = null;
        }

        if (settingsPopupInstance != null)
        {
            Destroy(settingsPopupInstance);
            settingsPopupInstance = null;
        }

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
    }

    public void PrepareBeforeShow(GameOverReason reason, bool isLevelComplete)
    {
        currentReason = reason;
        levelCompleteContext = isLevelComplete;
        SetBallUnlockFeatureFtueBlocking(reason == GameOverReason.Won && isLevelComplete &&
            BallUnlockFeatureProgress.ShouldShowFtue);

        RefreshHeroPanelVisibility(reason);
    }

    public void PrepareAndShow(int currentLevel, GameOverReason reason, bool isLevelComplete)
    {
        currentReason = reason;
        levelCompleteContext = isLevelComplete;
        SetBallUnlockFeatureFtueBlocking(reason == GameOverReason.Won && isLevelComplete &&
            BallUnlockFeatureProgress.ShouldShowFtue);

        RefreshHeroPanelVisibility(reason);

        SetLevelMessage(currentLevel, reason);

        gameObject.SetActive(true);

        PlayPopupIn();
    }

    private void HandleUnlockPopupRequested(BallType type)
    {
        if (IsLevelRevealWarming)
            return;

        bool pending = type == BallType.Cat && BallUnlockFeatureProgress.ShouldShowFtue;
        if (ballUnlockFeatureFtueBlocking && (type != BallType.Cat ||
            ballChoiceMenu == null || !ballChoiceMenu.IsBallUnlockFocusActive))
            return;
        if (pending && IsSummaryBusy())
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
                // Keep FTUE pending for a later valid menu; never trap the user on a missing prefab.
                ballChoiceMenu?.CancelBallUnlockFtue();
            }
        }
    }

    private bool ShowBallUnlockPopup(BallType type)
    {
        if (prefabLibrary == null)
        {
            Debug.LogWarning("[WinLosePopup] PrefabLibrary is not assigned.");
            return false;
        }

        if (outOfTriesContainer == null)
        {
            Debug.LogWarning("[WinLosePopup] Popup container is not assigned.");
            return false;
        }

        if (ballUnlockPopupInstance != null)
            return false;

        BallUnlockPopup popupPrefab = prefabLibrary.GetBallUnlockPopup(BALL_UNLOCK_POPUP);

        if (popupPrefab == null || !popupPrefab.CanOpen(type))
        {
            Debug.LogWarning("[WinLosePopup] BallUnlockPopup prefab or unlock definition not found.");
            return false;
        }

        ballUnlockPopupInstance = Instantiate(popupPrefab, outOfTriesContainer);

        ResetRectTransform(ballUnlockPopupInstance.transform);

        ballUnlockPopupInstance.Closed += HandleBallUnlockPopupClosed;
        ballUnlockPopupInstance.AnimalUnlocked += HandleAnimalUnlocked;

        ballUnlockPopupInstance.Open(type, ballChoiceMenu);
        return true;
    }

    private void HandleBallUnlockPopupClosed()
    {
        if (ballUnlockPopupInstance != null)
        {
            ballUnlockPopupInstance.Closed -=
                HandleBallUnlockPopupClosed;

            ballUnlockPopupInstance.AnimalUnlocked -=
                HandleAnimalUnlocked;
        }

        ballUnlockPopupInstance = null;
    }

    private void HandleAnimalUnlocked(
    BallType type)
    {
        ballChoiceMenu?.RefreshAll();
    }

    public void SetMessage(string msg)
    {
        if (messageText != null)
            messageText.text = msg;
    }

    public void SetLevelMessage(
        int currentLevel,
        GameOverReason reason)
    {
        if (levelMessageText == null ||
            playButtonText == null)
        {
            return;
        }

        currentReason = reason;

        // Build merge summary
        if (mergeSummaryPanel != null &&
            MergeSessionTracker.Instance != null)
        {
            var snapshot =
                MergeSessionTracker.Instance
                    .GetCurrentSnapshot();

            mergeSummaryPanel.Build(snapshot);
        }

        if (levelProgressBarSlider != null)
        {
            var fly = collectibleFlyController;
            if (levelProgressBarSlider != null && collectibleFlyController != null)
            {
                levelProgressBarSlider.OnEnemyMarkedDone += HandleEnemyDone;
            }
        }

        switch (reason)
        {
            case GameOverReason.Won:
                {
                    // Current state (before advancing)
                    int levelInGalaxy = MergeLevelManager.CurrentLevelInGalaxy;         // 1..N
                    int levelsInGalaxy = Mathf.Max(1, MergeLevelManager.LevelsInCurrentGalaxy);
                    string galaxyName = MergeLevelManager.CurrentGalaxyName;

                    bool isGalaxyEnd = MergeLevelManager.IsLastLevelInCurrentGalaxy;

                    //levelMessageText.text = $"Level {currentLevel} Complete!";

                    if (!isGalaxyEnd)
                    {
                        int nextLevelInGalaxy = Mathf.Clamp(levelInGalaxy + 1, 1, levelsInGalaxy);

                        // Example short “smart” label:
                        // "Milky Way 2/7" (you can tweak format)
                        playButtonText.text = $"Next Level: {nextLevelInGalaxy}";

                        // If you still want a second line:
                        //levelMessageText.text += $"\nNext: {galaxyName} {nextLevelInGalaxy}/{levelsInGalaxy}";
                    }
                    else
                    {
                        // End of galaxy -> short “new galaxy” text
                        playButtonText.text = "Next Galaxy";
                        //levelMessageText.text += "\nNext: New Galaxy";
                    }

                    break;
                }

            case GameOverReason.Lost:
                {
                    levelMessageText.text =
                        $"Try Again: Level {currentLevel}";

                    if (!PlayerProgress.HasRetryLimitForCurrentLevel())
                    {
                        playButtonText.text = "Retry";
                    }
                    else
                    {
                        int remaining =
                            PlayerProgress.CurrentLevelRetriesRemaining();

                        playButtonText.text =
                            $"Retry ({remaining}/{PlayerProgress.GetRetryCap()})";
                    }

                    break;
                }

            default:
                levelMessageText.text = $"Level {currentLevel}";
                playButtonText.text = $"Level {currentLevel}";
                break;
        }

        RefreshRetryButtonVisual(reason);
    }

    private void RefreshRetryButtonVisual(GameOverReason reason)
    {
        // The icon is an optional prefab child. Other Win/Continue buttons keep
        // their existing labels and layout.
        if (retryCostIcon == null)
            return;

        bool lost = reason == GameOverReason.Lost;
        bool showCost = lost && PlayerProgress.HasRetryLimitForCurrentLevel();
        if (retryCostIcon.activeSelf != showCost)
            retryCostIcon.SetActive(showCost);

        if (playButtonText == null)
            return;

        RectTransform label = playButtonText.rectTransform;
        Vector2 position = label.anchoredPosition;
        position.x = showCost ? retryCostLabelOffset : 0f;
        label.anchoredPosition = position;
        if (lost)
            playButtonText.text = "TRY AGAIN";
    }

    private void RefreshHeroPanelVisibility(
        GameOverReason reason)
    {
        if (heroPanelHolder == null)
            return;

        bool shouldShow =
            reason == GameOverReason.Won &&
            levelCompleteContext;

        heroPanelHolder.SetActive(shouldShow);

        if (!shouldShow)
            return;

        ballChoiceMenu?.
            SetClearSelectionOnBuild(false);

        ballChoiceMenu?.Build();
    }

    public void SpawnWinCoins()
    {
        if (collectibleFlyController == null)
        {
            Debug.LogWarning("⚠️ WinLosePopup: CollectibleFlyController missing.");
            return;
        }

        collectibleFlyController.SpawnPendingEnemyCoinsToTopBar();
    }
    private void HandleEnemyDone(int index)
    {
        collectibleFlyController.PositionCoinContainerToIndex(index);
    }

    public void ShowContinueOption()
    {
        SetMessage("Try Again?");
        SetContinueMessageAfterFailure();

        isContinue = true;
    }

    public void ShowSettingsPopup()
    {
        if (IsLevelRevealWarming || settingsPopupInstance != null || ballUnlockPopupInstance != null)
            return;

        PlayUiSfx(SfxCue.ButtonClick);

        if (prefabLibrary == null || outOfTriesContainer == null)
        {
            Debug.LogWarning("[WinLosePopup] Missing PrefabLibrary or popup container.");
            return;
        }

        GameObject prefab = prefabLibrary.GetRaw(SETTINGS_POPUP);

        if (prefab == null)
        {
            Debug.LogWarning("[WinLosePopup] SettingsPopup prefab not found.");
            return;
        }

        settingsPopupInstance = Instantiate(prefab, outOfTriesContainer);
        ballChoiceMenu?.SuspendBallUnlockFocusForModal(settingsPopupInstance);
        ResetRectTransform(settingsPopupInstance.transform);
    }

    // The Back to Ark UnityEvent must pass through the same FTUE input gate
    // instead of triggering the confirmation Animator directly.
    public void ShowReturnConfirmation()
    {
        if (IsLevelRevealWarming || ballUnlockFeatureFtueBlocking ||
            (ballChoiceMenu != null && ballChoiceMenu.IsBallUnlockFocusActive) ||
            returnConfirmationAnimator == null)
            return;

        PlayUiSfx(SfxCue.ButtonClick);
        returnConfirmationAnimator.SetTrigger("In");
    }

    public void OnMainMenuButtonPressed()
    {
        if (IsLevelRevealWarming || ballUnlockFeatureFtueBlocking)
            return;
        ReturnToMainMenu();
    }

    public void OnCollectFtueGoCollectPressed()
    {
        ReturnToMainMenu();
    }

    private void ReturnToMainMenu()
    {
        PlayUiSfx(SfxCue.ButtonClick);

        if (IsSummaryBusy())
            return;

        ApplyProgressBeforeMainMenu();

        OnWinLoseClosed?.Invoke();

        AnalyticsEvents.MainMenuEnter("from_game");

        PopupManager.Instance?.ConfirmReturnToMainMenu();

        PlayPopupOut("Out");
        Destroy(gameObject, 1f);
    }

    public void OnCollectFtueClosed()
    {
        collectFtuePopupInstance = null;
        coinCooldownFtueBlocking = false;

        Debug.Log(
            "[WinLosePopup] Coin Cooldown FTUE closed. Normal flow resumed."
        );

        ContinueAfterSummarySaved();
    }

    private void ApplyProgressBeforeMainMenu()
    {
        // ✅ Full level completed:
        // going to main menu should keep the next-level progress,
        // same as if the player pressed Play.
        if (currentReason == GameOverReason.Won && levelCompleteContext)
        {
            MergeLevelManager.PeekNextProgress(out int nextG, out int nextL);

            PlayerProgress.SetResumePoint(nextG, nextL, 0);
            MergeLevelManager.SetProgress(nextG, nextL, 0);

            CloudSaveManager.ForceCloudProgressMap(nextG, nextL, 0);

            Debug.Log($"[WinLosePopup] MainMenu after level complete -> saved next level G{nextG} L{nextL}");
            return;
        }

        // ✅ Mid-level progress:
        // returning to main menu restarts this level from enemy 0.
        int g = MergeLevelManager.CurrentGalaxyId;
        int l = MergeLevelManager.CurrentLevelInGalaxy;

        PlayerProgress.SetResumePoint(g, l, 0);
        MergeLevelManager.SetProgress(g, l, 0);

        CloudSaveManager.ForceCloudProgressMap(g, l, 0);

        Debug.Log($"[WinLosePopup] MainMenu from mid-level -> restart current level G{g} L{l}");
    }

    public void ShowGalaxyRoadmap(bool fromLevelFlow = false)
    {
        if (IsLevelRevealWarming || coinCooldownFtueBlocking || ballUnlockFeatureFtueBlocking)
            return;

        PlayUiSfx(SfxCue.ButtonClick);
        
        // ✅ If already open/spawning, ignore repeated clicks
        if (roadmapOpenOrSpawning)
            return;

        // ✅ block while collectibles/summary is still running
        if (IsSummaryBusy())
        {
            deferredAction = DeferredAction.ShowGalaxyRoadmap; // last wins
            deferredRoadmapFromLevelFlow = fromLevelFlow;
            return;
        } 

        deferredAction = DeferredAction.None;

        if (!fromLevelFlow)
        {
            AnalyticsEvents.LogRoadmapView(
            !fromLevelFlow,
            MergeLevelManager.CurrentGalaxyId.ToString(), // Convert to string if your Log method expects string
            MergeLevelManager.CurrentLevelNumber
        );
        }

        // ✅ If we cached an instance but it got destroyed, clear it
        if (roadmapInstance == null)
        {
            roadmapInstance = null; // (Unity destroyed object becomes "fake null")
        }
        else
        {
            // ✅ Reuse existing roadmap
            roadmapOpenOrSpawning = true;
            roadmapInstance.gameObject.SetActive(true);
            roadmapInstance.Initialize();
            roadmapInstance.PlayIntro(fromLevelFlow);
            ResetRectTransform(roadmapInstance.transform);
            return;
        }

        // ✅ Create new roadmap
        roadmapOpenOrSpawning = true;

        roadmapInstance = SpawnGalaxyRoadmap();
        if (roadmapInstance == null)
        {
            roadmapOpenOrSpawning = false; // allow retry if something went wrong
            return;
        }

        // ✅ listen for close so we can allow opening again
        roadmapInstance.OnClosedRoadmap += HandleRoadmapClosed;

        // ✅ PREPARE BEFORE advancing level affects data
        roadmapInstance.PrepareProgressBeforeReveal();

        roadmapInstance.Initialize();
        roadmapInstance.PlayIntro(fromLevelFlow);
        ResetRectTransform(roadmapInstance.transform);
    }

    private void ResetRectTransform(Transform t)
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

    private void HandleRoadmapClosed()
    {
        roadmapOpenOrSpawning = false;

        if (roadmapInstance != null)
            roadmapInstance.OnClosedRoadmap -= HandleRoadmapClosed;

        roadmapInstance = null;
    }

    private Popup_GalaxyRoadmap SpawnGalaxyRoadmap()
    {
        if (prefabLibrary == null || levelArtRevealContainer == null)
            return null;

        var prefab = prefabLibrary.GetGalaxyRoadmap(GALAXY_ROADMAP);
        if (prefab == null)
            return null;

        return Instantiate(prefab, levelArtRevealContainer);
    }

    public void OnPlayPressed()
    {
        if (playPressedLocked)
            return;

        if (coinCooldownFtueBlocking || ballUnlockFeatureFtueBlocking)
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

        if (connected)
        {
            internetCheckRoutine = null;

            ContinuePlayPressed();
            yield break;
        }

        Debug.LogWarning(
            "[WinLosePopup] Internet unavailable. Showing connection popup."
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

        while (!restored)
            yield return null;

        connectionLostInstance = null;
        internetCheckRoutine = null;

        Debug.Log(
            "[WinLosePopup] Internet restored. Continuing Play."
        );

        ContinuePlayPressed();
    }

    private void ContinuePlayPressed()
    {
        if (IsSummaryBusy())
        {
            deferredAction =
                DeferredAction.PlayPressed;

            return;
        }

        BallSelectionManager selectionManager =
            BallSelection;

        if (selectionManager == null ||
            !selectionManager.HasRequiredSelection)
        {
            PlayUiSfx(
                SfxCue.ButtonClickNegative
            );

            ballChoiceMenu?.
                ShowIncompleteSelectionMessage();

            return;
        }

        int g =
            MergeLevelManager.CurrentGalaxyId;

        int l =
            MergeLevelManager.CurrentLevelInGalaxy;

        // If player has 0 retries left,
        // show OutOfTries instead of restarting.
        if (currentReason == GameOverReason.Lost &&
            PlayerProgress.IsOnNewLevel(g, l) &&
            PlayerProgress.NewLevelRetriesRemaining <= 0)
        {
            ShowOutOfTriesPopup();

            PlayUiSfx(
                SfxCue.ButtonClickNegative
            );

            return;
        }

        PlayUiSfx(
            SfxCue.ButtonClick
        );

        playPressedLocked = true;

        deferredAction =
            DeferredAction.None;

        HandleContinue();

        if (!IsNewLevel())
        {
            HandleNormalRestart();
            return;
        }

        PlayerProgress.OnLevelStarted(
            MergeLevelManager.CurrentGalaxyId,
            MergeLevelManager.CurrentLevelInGalaxy
        );

        StartNextLevelFlow();
    }

    private bool ShowConnectionLostPopup(
    Action onConnectionRestored)
    {
        if (prefabLibrary == null ||
            outOfTriesContainer == null)
        {
            Debug.LogWarning(
                "[WinLosePopup] Missing PrefabLibrary or popup container."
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
                "[WinLosePopup] ConnectionLostPopup prefab not found."
            );

            return false;
        }

        connectionLostInstance =
            Instantiate(
                prefab,
                outOfTriesContainer
            );

        ResetRectTransform(
            connectionLostInstance.transform
        );

        ConnectionLostPopup popup =
            connectionLostInstance.GetComponent<
                ConnectionLostPopup
            >();

        if (popup == null)
        {
            Debug.LogError(
                "[WinLosePopup] ConnectionLostPopup component is missing."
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

    private bool IsSummaryBusy()
    {
        if (mergeSummaryPanel != null &&
            mergeSummaryPanel.IsBusy)
        {
            Debug.Log(
                "⏳ Wait! Merge summary still running."
            );

            return true;
        }

        if (waitingForSummaryCloudSave)
        {
            Debug.Log(
                "⏳ Wait! Merge rewards are being saved."
            );

            return true;
        }

        return false;
    }

    private bool IsNewLevel()
    {
        return levelCompleteContext;
    }

    private void HandleContinue()
    {
        if (!isContinue) return;

        var dropped = CircleDragInput.Instance?.droppedContainer;
        if (dropped != null)
            BallStateSaver.Instance.RestoreState(dropped);

        isContinue = false;
    }

    private void HandleNormalRestart()
    {
        // ✅ This path is an actual session restart, so allow AE_OnRevealFinished to begin the session.
        WinLosePopup.SetSuppressSessionStartFromReveal(false);

        BallEventManager.RaiseResetCounters(keepUI: true);

        PopupManager.Instance?.BeginSession(isNewLevel: false);
        PopupManager.Instance?.InitializeProgressBarNow();

        ClosePopup();
    }

    private void ClosePopup()
    {
        OnWinLoseClosed?.Invoke();

        roadmapOpenOrSpawning = false;
        roadmapInstance = null;

        PlayPopupOut("Out");
        Destroy(gameObject, 2.5f);
    }

    public void PlayPopupIn()
    {
        RefreshHeroPanelVisibility(currentReason);
        RefreshRetryButtonVisual(currentReason);

        if (animator == null)
            return;

        string triggerName =
            currentReason == GameOverReason.Won
                ? "Win"
                : "Lose";

        animator.ResetTrigger(triggerName);
        animator.SetTrigger(triggerName);
    }

    private void StartNextLevelFlow()
    {
        if (playPressedRoutine != null)
            StopCoroutine(playPressedRoutine);

        playPressedRoutine = StartCoroutine(PlayNextLevelRevealThenAdvance());
    }

    private IEnumerator PlayNextLevelRevealThenAdvance()
    {
        bool isGalaxyEnd = MergeLevelManager.IsLastLevelInCurrentGalaxy;

        if (!isGalaxyEnd)
        {
            // Spawn and play reveal (if not already spawned)
            if (levelArtRevealInstance == null)
                levelArtRevealInstance = SpawnLevelRevealPopup();

            if (levelArtRevealInstance != null)
            {
                int curLevel = MergeLevelManager.CurrentLevelNumber;
                bool hiddenWarmup = levelArtRevealInstance.SupportsHiddenWarmup;
                if (hiddenWarmup)
                {
                    yield return levelArtRevealInstance.WarmupBeforeReveal(curLevel, afterCompletion: true);
                }
                else
                {
                    if (keepRevealInactiveWhenIdle)
                        levelArtRevealInstance.gameObject.SetActive(true);

                    levelArtRevealInstance.Prepare(curLevel, afterCompletion: true);
                    levelArtRevealInstance.PlayRevealAndSwap();
                }

                // Preserve the old/current stage data cached by Prepare.
                // Finish synchronous progression and save work before the
                // new reveal animates, so those costs cannot stall its entrance.
                using (RevealCommitMarker.Auto())
                {
                    MergeLevelManager.AdvanceLevel();
                    PlayerProgress.CheckpointGalaxyId = MergeLevelManager.CurrentGalaxyId;
                    PlayerProgress.CheckpointLevelInGalaxy = 1;
                    // CaptureFromManagers already calls SaveNow, including the checkpoint.
                    PlayerProgress.CaptureFromManagers();
                    BallEventManager.RaiseResetCounters(keepUI: false);
                    levelArtRevealInstance.updateProgressBarSlider();
                }

                if (hiddenWarmup)
                {
                    // Allow a frame for progress listeners / UI rebuilds to finish.
                    yield return null;
                    levelArtRevealInstance.PlayRevealAndSwap();
                }
            }
        }
        else
        {
            // ✅ Galaxy-end: advance into the next galaxy, then show roadmap popup
            int completedGalaxyId = MergeLevelManager.CurrentGalaxyId;

            // ✅ 1. Spawn popup FIRST
            var roadmap = SpawnGalaxyRoadmap();
            if (roadmap != null)
            {
                roadmap.PrepareProgressBeforeReveal(); // ✅ cache OLD state
                roadmap.PlayIntro(true);
                roadmap.Initialize();
                ResetRectTransform(roadmap.transform);
            }

            // ✅ 2. THEN advance level
            MergeLevelManager.AdvanceLevel();
            PlayerProgress.CaptureFromManagers();
            BallEventManager.RaiseResetCounters(keepUI: false);
        }

        OnWinLoseClosed?.Invoke();

        // ✅ Delay before closing Win/Lose popup (does NOT extend total reveal time)
        float revealDuration = !isGalaxyEnd && levelArtRevealInstance != null
            ? Mathf.Max(levelRevealDuration, levelArtRevealInstance.MinimumRevealDuration)
            : levelRevealDuration;
        float delay = Mathf.Clamp(popupOutDelay, 0f, revealDuration);
        if (delay > 0f)
            yield return new WaitForSeconds(delay);

        animator.SetTrigger("Out");
        popupContent?.PlayOut();

        // ✅ Keep reveal visible for the remaining time
        float remaining = Mathf.Max(0f, revealDuration - delay);
        if (remaining > 0f)
            yield return new WaitForSeconds(remaining);

        // Reveal OUT (only for the level reveal popup). The new reveal
        // can be edited without having its healing or final hold cut short.
        if (!isGalaxyEnd && levelArtRevealInstance != null)
        {
            float readyDeadline = Time.realtimeSinceStartup + 20f;
            while (levelArtRevealInstance != null && !levelArtRevealInstance.ReadyForRevealOut &&
                   levelArtRevealInstance.gameObject.activeInHierarchy && Time.realtimeSinceStartup < readyDeadline)
                yield return null;

            if (levelArtRevealInstance != null)
                levelArtRevealInstance.PlayRevealOut();
        }

        // Let reveal-out finish (only relevant for level reveal popup)
        if (!isGalaxyEnd && revealOutDuration > 0f)
            yield return new WaitForSeconds(revealOutDuration);

        // The reveal's animation event starts the next session. A slow frame
        // can delay the event past the nominal Out duration, so keep its
        // Animator alive until it has actually finished.
        if (!isGalaxyEnd && levelArtRevealInstance != null)
        {
            float revealDeadline = Time.realtimeSinceStartup + 3f;
            while (levelArtRevealInstance != null && !levelArtRevealInstance.RevealFinished &&
                   levelArtRevealInstance.gameObject.activeInHierarchy && Time.realtimeSinceStartup < revealDeadline)
                yield return null;
        }

        // Cleanup reveal popup
        if (!isGalaxyEnd && keepRevealInactiveWhenIdle && levelArtRevealInstance != null)
            levelArtRevealInstance.gameObject.SetActive(false);

        Destroy(gameObject, 6f);
        playPressedRoutine = null;
    }

    public void SetTemporaryMessage()
    {
        if (playButtonText != null)
            playButtonText.text = "Continue";

        if (levelMessageText != null)
        {
            int currentLevel = MergeLevelManager.CurrentLevelNumber;
            int currentEnemy = MergeLevelManager.CurrentEnemyIndex + 1; // next enemy index
            int totalEnemies = MergeLevelManager.TotalEnemiesInLevel;

            levelMessageText.text = $"Next: Enemy {currentEnemy}/{totalEnemies}\nLevel {currentLevel}";
        }
    }

    private void SetContinueMessageAfterFailure()
    {
        if (playButtonText != null)
            playButtonText.text = "Retry";

        RefreshRetryButtonVisual(currentReason);

        if (levelMessageText != null)
        {
            int currentLevel = MergeLevelManager.CurrentLevelNumber;
            int currentEnemy = MergeLevelManager.CurrentEnemyIndex + 1; // display-friendly (1-based)
            int totalEnemies = MergeLevelManager.TotalEnemiesInLevel;

            if (MergeLevelManager.CurrentEnemyIndex == 0)
            {
                // First enemy → show simpler message
                levelMessageText.text = $"You can retry from here\nLevel {currentLevel}";
            }
            else
            {
                // Mid-level retry → show more context
                levelMessageText.text = $"You can retry from here\nEnemy {currentEnemy}/{totalEnemies} · Level {currentLevel}";
            }
        }
    }

    public void ApplyProgressAdvance(bool toLevelEnd)
    {
        if (levelProgressBarSlider == null)
        {
            Debug.LogWarning("⚠️ WinLosePopup: LevelProgressBarSlider reference is missing.");
            return;
        }

        levelCompleteContext = toLevelEnd;

        if (toLevelEnd && preloadLevelRevealOnStart && !MergeLevelManager.IsLastLevelInCurrentGalaxy)
        {
            if (levelArtRevealInstance == null)
                levelArtRevealInstance = SpawnLevelRevealPopup();

            if (keepRevealInactiveWhenIdle && levelArtRevealInstance != null)
                levelArtRevealInstance.gameObject.SetActive(false);
        }

        levelProgressBarSlider?.PlayAdvanceAnimationFromPopup(
            toLevelEnd,
            enemyDoneDelay,
            sliderAdvanceDuration,
            sliderAdvanceCurve
        );
    }

    private LevelArtRevealController SpawnLevelRevealPopup()
    {
        if (prefabLibrary == null || levelArtRevealContainer == null)
            return null;

        var prefab = prefabLibrary.GetLevelReveal(LEVEL_REVEAL);
        if (prefab == null)
            return null;

        var inst = Instantiate(prefab, levelArtRevealContainer);

        var rt = inst.transform as RectTransform;
        if (rt != null)
        {
            rt.anchoredPosition3D = Vector3.zero;
            rt.localRotation = Quaternion.identity;
            rt.localScale = Vector3.one;
        }
        else
        {
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
        }

        return inst;
    }

    public void ResetProgressBarVisuals()
    {
        if (levelProgressBarSlider == null) return;

        levelProgressBarSlider.InitializeCurrentLevel(); // rebuild visuals
        levelProgressBarSlider.SyncIconsToCurrentProgress(includeCurrent: false); // keep grey state as-is
        //collectibleFlyController.PositionCoinContainerToCurrentIcon(); // reposition coin container
    }

    public void SetLevelCompleteContext(bool isComplete)
    {
        levelCompleteContext = isComplete;
    }

    private void HandleSummaryReady()
    {
        // --------------------------------
        // SAVE LOCAL PROGRESS FIRST
        // --------------------------------

        if (currentReason == GameOverReason.Won)
        {
            if (levelCompleteContext)
            {
                MergeLevelManager.PeekNextProgress(
                    out int nextG,
                    out int nextL
                );

                PlayerProgress.SetResumePoint(
                    nextG,
                    nextL,
                    0
                );
            }
            else
            {
                PlayerProgress.CaptureFromManagers();
            }
        }
        else
        {
            PlayerProgress.CaptureFromManagers();
        }

        // --------------------------------
        // NOW MAKE SURE ECONOMY REACHES CLOUD
        // --------------------------------

        if (summaryCloudSaveRoutine != null)
            StopCoroutine(summaryCloudSaveRoutine);

        waitingForSummaryCloudSave = true;

        summaryCloudSaveRoutine =
            StartCoroutine(
                SaveSummaryWhenOnline()
            );
    }

    private IEnumerator SaveSummaryWhenOnline()
    {
        while (true)
        {
            // --------------------------------
            // 1. CHECK INTERNET
            // --------------------------------

            bool connected = false;

            yield return InternetConnectionChecker.Check(
                result => connected = result
            );

            if (!connected)
            {
                Debug.LogWarning(
                    "[WinLosePopup] Internet lost before merge rewards were saved."
                );

                bool restored = false;

                bool popupOpened =
                    ShowConnectionLostPopup(
                        () => restored = true
                    );

                if (!popupOpened)
                {
                    yield return new WaitForSecondsRealtime(1f);
                    continue;
                }

                // Wait for your existing ConnectionLostPopup
                // to detect the restored connection and finish
                // the Connected animation.
                while (!restored)
                    yield return null;

                connectionLostInstance = null;

                Debug.Log(
                    "[WinLosePopup] Internet restored. Saving merge rewards."
                );
            }

            // --------------------------------
            // 2. SAVE MERGES / ECONOMY
            // --------------------------------

            bool saveFinished = false;
            bool saveSucceeded = false;

            CloudSaveManager.SaveEconomyStateImmediate(
                success =>
                {
                    saveSucceeded = success;
                    saveFinished = true;
                }
            );

            while (!saveFinished)
                yield return null;

            // Firestore confirmed the economy write.
            if (saveSucceeded)
                break;

            // Internet may have disappeared between
            // our connection test and the Firestore write.
            Debug.LogWarning(
                "[WinLosePopup] Economy upload failed. Retrying..."
            );

            yield return new WaitForSecondsRealtime(
                1f
            );
        }

        Debug.Log(
            "[WinLosePopup] Merge rewards successfully saved to Firestore."
        );

        // Keep your normal complete snapshot as well.
        CloudSaveManager.SaveSnapshot(
            currentReason == GameOverReason.Won
        );

        // The collectible/save flow is finished now.
        waitingForSummaryCloudSave = false;
        summaryCloudSaveRoutine = null;

        bool outOfRetries =
        currentReason == GameOverReason.Lost &&
        PlayerProgress.HasRetryLimitForCurrentLevel() &&
        PlayerProgress.CurrentLevelRetriesRemaining() <= 0;

        // Out Of Tries always gets priority.
        // ContinueAfterSummarySaved() will spawn it.
        // When it eventually closes, HandleOutOfTriesClosed()
        // will continue into the FTUE if one is pending.
        if (outOfRetries)
        {
            ContinueAfterSummarySaved();
            yield break;
        }

        // --------------------------------
        // BALL UNLOCK FEATURE FTUE
        // --------------------------------

        bool shouldTryBallUnlockFtue =
            currentReason == GameOverReason.Won &&
            levelCompleteContext &&
            BallUnlockFeatureProgress.ShouldShowFtue;

        if (shouldTryBallUnlockFtue)
        {
            // Block Play BEFORE the delay begins.
            SetBallUnlockFeatureFtueBlocking(true);

            if (ballUnlockFeatureFtueDelay > 0f)
                yield return new WaitForSecondsRealtime(ballUnlockFeatureFtueDelay);

            var sharedHint = PopupManager.Instance?.SharedTutorialFingerHint;
            while (settingsPopupInstance != null || (sharedHint != null && sharedHint.IsHintBusy))
                yield return null;

            if (BallUnlockFeatureProgress.ShouldShowFtue &&
                ballChoiceMenu != null && ballChoiceMenu.TryBeginBallUnlockFtue(settingsButtonFocusTarget))
            {
                // The existing Cat button opens the popup. No automatic offer or purchase.
                while (ballChoiceMenu.IsBallUnlockFocusActive)
                    yield return null;

                while (ballUnlockPopupInstance != null)
                    yield return null;
            }

            ballChoiceMenu?.CancelBallUnlockFtue();

            SetBallUnlockFeatureFtueBlocking(false);
        }

        // --------------------------------
        // COIN COOLDOWN FEATURE FTUE
        // --------------------------------

        bool shouldTryFtue =
            currentReason == GameOverReason.Won &&
            levelCompleteContext &&
            CooldownRewardProgress.ShouldShowFtue;

        if (shouldTryFtue)
            coinCooldownFtueBlocking = true;

        bool ftueOpened = false;

        yield return StartCoroutine(
            TryShowCoinCooldownFtueAfterDelay(
                opened => ftueOpened = opened
            )
        );

        // If the FTUE opened, keep the Play flow blocked.
        // The FTUE button will send the player to Main Menu.
        if (ftueOpened)
            yield break;

        // FTUE did not open, so normal WinLose flow can continue.
        coinCooldownFtueBlocking = false;

        ContinueAfterSummarySaved();
    }

    private void ContinueAfterSummarySaved()
    {
        bool outOfRetries =
            currentReason == GameOverReason.Lost &&
            PlayerProgress.HasRetryLimitForCurrentLevel() &&
            PlayerProgress.CurrentLevelRetriesRemaining() <= 0;

        // --------------------------------
        // OUT OF RETRIES / READY BUTTON
        // --------------------------------

        if (outOfRetries)
        {
            ShowOutOfTriesPopup();

            deferredAction =
                DeferredAction.None;

            deferredRoadmapFromLevelFlow =
                false;
        }
        else
        {
            if (playButtonAnimator != null &&
                !string.IsNullOrEmpty(
                    readyTrigger
                ))
            {
                playButtonAnimator.ResetTrigger(
                    readyTrigger
                );

                playButtonAnimator.SetTrigger(
                    readyTrigger
                );
            }
        }

        // --------------------------------
        // AUTOMATIC UNLOCK OFFER
        // --------------------------------

        if (heroPanelHolder != null &&
            heroPanelHolder.activeSelf &&
            unlockOfferPrompt != null &&
            unlockOfferPrompt.TryGetAvailableUnlock(
                out BallType availableType
            ))
        {
            bool popupOpened =
                ShowBallUnlockPopup(
                    availableType
                );

            if (popupOpened)
            {
                unlockOfferPrompt.MarkAsOffered(
                    availableType
                );

                deferredAction =
                    DeferredAction.None;

                deferredRoadmapFromLevelFlow =
                    false;

                return;
            }
        }

        // --------------------------------
        // RUN DEFERRED PLAYER ACTION
        // --------------------------------

        DeferredAction action =
            deferredAction;

        bool roadmapFlow =
            deferredRoadmapFromLevelFlow;

        deferredAction =
            DeferredAction.None;

        deferredRoadmapFromLevelFlow =
            false;

        if (outOfRetries)
            return;

        if (action ==
            DeferredAction.PlayPressed)
        {
            OnPlayPressed();
        }
        else if (
            action ==
            DeferredAction.ShowGalaxyRoadmap)
        {
            ShowGalaxyRoadmap(
                roadmapFlow
            );
        }
    }

    private void ShowOutOfTriesPopup()
    {
        if (IsOutOfTriesPopupOpen)
            return;

        if (prefabLibrary == null || outOfTriesContainer == null)
        {
            Debug.LogWarning("[WinLosePopup] Missing prefabLibrary or outOfTriesContainer.");
            return;
        }

        GameObject prefab = prefabLibrary.GetRaw(OUT_OF_TRIES_POPUP);

        if (prefab == null)
            return;

        outOfTriesInstance = Instantiate(prefab, outOfTriesContainer);
        ResetRectTransform(outOfTriesInstance.transform);

        outOfTriesPopup = OutOfTriesPopup.LastSpawned;

        if (outOfTriesPopup != null)
        {
            outOfTriesPopup.Closed -= HandleOutOfTriesClosed;
            outOfTriesPopup.Closed += HandleOutOfTriesClosed;

            outOfTriesPopup.SetQuitButtonVisible(true);
        }

        if (outOfTriesPopup != null)
        {
            outOfTriesPopup.Closed -= HandleOutOfTriesClosed;
            outOfTriesPopup = null;
        }

        if (waitForOutOfTriesFtueRoutine != null)
        {
            StopCoroutine(waitForOutOfTriesFtueRoutine);
            waitForOutOfTriesFtueRoutine = null;
        }

        // If the Coin Cooldown FTUE is pending,
        // block other WinLose actions until the
        // Out Of Tries -> FTUE sequence is finished.
        if (CooldownRewardProgress.ShouldShowFtue)
            coinCooldownFtueBlocking = true;
    }

    private void HandleOutOfTriesClosed()
    {
        OutOfTriesPopup closingPopup = outOfTriesPopup;

        if (closingPopup != null)
            closingPopup.Closed -= HandleOutOfTriesClosed;

        outOfTriesPopup = null;

        // No FTUE waiting? Nothing else to do.
        if (!CooldownRewardProgress.ShouldShowFtue)
        {
            coinCooldownFtueBlocking = false;
            return;
        }

        if (waitForOutOfTriesFtueRoutine != null)
            StopCoroutine(waitForOutOfTriesFtueRoutine);

        waitForOutOfTriesFtueRoutine = StartCoroutine(
            WaitForOutOfTriesThenShowFtue(closingPopup)
        );
    }

    private IEnumerator WaitForOutOfTriesThenShowFtue(OutOfTriesPopup closingPopup)
    {
        // Closed fires when the Out animation STARTS.
        // Wait until the popup is actually destroyed.
        while (closingPopup != null)
            yield return null;

        outOfTriesInstance = null;

        // Only after OutOfTries is completely gone
        // do we begin the FTUE delay.
        if (collectFtueDelay > 0f)
            yield return new WaitForSecondsRealtime(collectFtueDelay);

        waitForOutOfTriesFtueRoutine = null;

        if (!CooldownRewardProgress.ShouldShowFtue)
        {
            coinCooldownFtueBlocking = false;
            yield break;
        }

        bool opened = ShowCoinCooldownFtue();

        // If something prevented the FTUE from opening,
        // release the WinLose popup again.
        if (!opened)
            coinCooldownFtueBlocking = false;
    }

    private IEnumerator TryShowCoinCooldownFtueAfterDelay(Action<bool> onComplete)
    {
        if (currentReason != GameOverReason.Won || !levelCompleteContext)
        {
            onComplete?.Invoke(false);
            yield break;
        }

        if (!CooldownRewardProgress.ShouldShowFtue)
        {
            onComplete?.Invoke(false);
            yield break;
        }

        if (collectFtueDelay > 0f)
            yield return new WaitForSecondsRealtime(collectFtueDelay);

        if (!CooldownRewardProgress.ShouldShowFtue)
        {
            onComplete?.Invoke(false);
            yield break;
        }

        bool opened = ShowCoinCooldownFtue();

        onComplete?.Invoke(opened);
    }

    private bool ShowCoinCooldownFtue()
    {
        if (!CooldownRewardProgress.ShouldShowFtue)
            return false;

        if (collectFtuePopupInstance != null)
            return true;

        if (prefabLibrary == null || outOfTriesContainer == null)
        {
            Debug.LogWarning("[WinLosePopup] Missing PrefabLibrary or popup container for CollectFTUEPopup.");
            return false;
        }

        GameObject prefab = prefabLibrary.GetRaw(COLLECT_FTUE_POPUP);

        if (prefab == null)
        {
            Debug.LogWarning("[WinLosePopup] CollectFTUEPopup not found in PrefabLibrary.");
            return false;
        }

        collectFtuePopupInstance = Instantiate(prefab, outOfTriesContainer);
        ResetRectTransform(collectFtuePopupInstance.transform);

        CollectFTUEPopup popup = CollectFTUEPopup.LastSpawned;

        if (popup == null || popup.gameObject != collectFtuePopupInstance)
        {
            Debug.LogError("[WinLosePopup] Spawned CollectFTUEPopup did not register itself.");

            Destroy(collectFtuePopupInstance);
            collectFtuePopupInstance = null;

            return false;
        }

        popup.Initialize(this);

        CooldownRewardProgress.MarkFtueShown();

        Debug.Log("[WinLosePopup] Coin Cooldown FTUE shown.");

        return true;
    }

    private void HandleRetriesPurchased(int amount)
    {
        // ✅ Important: the popup may still be animating out.
        // Clear the reference immediately so gating won't think it's still "out of tries".
        outOfTriesInstance = null;

        // Update button label
        if (playButtonText != null)
            playButtonText.text = "Play";

        RefreshRetryButtonVisual(currentReason);

        // Play the ready animation
        if (playButtonAnimator != null && !string.IsNullOrEmpty(readyTrigger))
        {
            playButtonAnimator.ResetTrigger(readyTrigger);
            playButtonAnimator.SetTrigger(readyTrigger);
        }

        collectibleFlyController?.FlyHeartWinLose(amount);

        // Allow pressing again
        playPressedLocked = false;
    }

    public static void SetSuppressSessionStartFromReveal(bool value)
    {
        SuppressSessionStartFromReveal = value;
    }

    private void PlayPopupOut(string triggerName)
    {
        popupContent?.PlayOut();

        if (animator == null ||
            string.IsNullOrEmpty(triggerName))
        {
            return;
        }

        animator.ResetTrigger(triggerName);
        animator.SetTrigger(triggerName);
    } 
}
