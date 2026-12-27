using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-1000)]
public class TutorialController : MonoBehaviour
{
    [Serializable]
    private class TutorialDialogueStep
    {
        [Tooltip(
            "ID inside TutorialDialogueData."
        )]
        public string dialogueId;

        [Min(0f)]
        [Tooltip(
            "Delay before showing this dialogue."
        )]
        public float delayBefore;

        [Tooltip(
            "Keep this dialogue visible until " +
            "the player's first successful merge."
        )]
        public bool hideOnFirstMerge;

        [Header("Beam Intro")]
        public bool playBeamIntro;
    }

    public static bool IsActive { get; private set; }
    public static bool TutorialEnemyEnabled { get; private set; }
    public static event System.Action<bool> TutorialStateChanged;

    [Header("Tutorial Debug")]
    [SerializeField]
    private bool startTutorialOnBoot;

    [SerializeField]
    [Tooltip(
        "Debug only. Skips TutorialIntroPopup and " +
        "starts directly at the gameplay tutorial."
    )]
    private bool skipTutorialIntro;

    [SerializeField]
    [Tooltip(
        "Debug only. Skips the entire gameplay tutorial " +
        "and starts directly at the main menu tutorial " +
        "(Tutorial_Text_9 and Tutorial_Text_10)."
    )]
    private bool skipToMainMenuTutorial;

    [Header("Refs")]
    [SerializeField] private BallSpawner ballSpawner;
    [SerializeField] private BallSet ballSet;

    [Header("Tutorial Beam")]
    [SerializeField]
    private SpaceshipSkinRevealAnimator beamAnimator;

    [Header("Tutorial Intro")]
    [SerializeField] private PrefabLibrary prefabLibrary;
    [SerializeField] private Transform tutorialPopupContainer;

    private const string TUTORIAL_INTRO_POPUP =
        "TutorialIntroPopup";

    private TutorialIntroPopup tutorialIntroInstance;

    private bool waitingForFirstDropPress;
    private bool waitingForFirstMerge;

    private bool tutorialScorePopupClaimed;
    private bool tutorialText7Shown;

    private const string TUTORIAL_SCORE_DIALOGUE =
        "Tutorial_Text_7";

    private const string TUTORIAL_MENU_DIALOGUE_1 =
        "Tutorial_Text_9";

    private const string TUTORIAL_MENU_DIALOGUE_2 =
        "Tutorial_Text_10";

    private bool menuDialoguePending;
    private bool menuDialogueStarted;

    private Coroutine dialogueSequenceRoutine;

    [Header("Tutorial Dialogue")]
    [SerializeField]
    private TutorialDialogueView dialogueView;

    [SerializeField]
    private TutorialDialogueData dialogueDatabase;

    [Header("Tutorial Dialogue Sequence")]
    [SerializeField]
    private List<TutorialDialogueStep>
        dialogueSequence = new();

    [Header("Tutorial Hints")]
    [SerializeField]
    private TutorialFingerHint firstDropFingerHint;

    [SerializeField, Min(0)]
    private int firstDropFingerArtIndex;

    [Header("Tutorial Ball")]
    [SerializeField] private BallType tutorialBallType = BallType.Doggy;

    [SerializeField, Min(1)]
    private int tutorialBallLevel = 1;

    [Header("Tutorial Enemy")]
    [SerializeField, Min(1)]
    private int tutorialEnemyId = 1;

    [SerializeField]
    private bool delayTutorialEnemyEnter = true;

    [SerializeField, Min(1f)]
    private float tutorialEnemyHealth = 2f;

    [SerializeField, Min(0f)]
    private float tutorialWinPopupDelay = 0.5f;

    public static TutorialController Instance { get; private set; }

    public int TutorialEnemyHealth =>
        Mathf.Max(1, Mathf.CeilToInt(tutorialEnemyHealth));

    private bool tutorialVictoryStarted;
    private bool tutorialEnemyDeathFinished;

    private GameObject defeatedTutorialEnemy;
    private Coroutine tutorialWinRoutine;

    [Header("Tutorial Enemy Debug")]
    [SerializeField] private bool blockTutorialEnemy;

    private void Awake()
    {
        Instance = this;

        // ========================================================
        // DEBUG - SKIP DIRECTLY TO MAIN MENU TUTORIAL
        // ========================================================

        if (skipToMainMenuTutorial && !TutorialReplayBoot.MobileReplayLaunch)
        {
            IsActive = false;

            TutorialEnemyEnabled = false;

            menuDialoguePending = true;
            menuDialogueStarted = false;

            Debug.Log(
                "[TutorialController] DEBUG - " +
                "Skipping directly to main menu tutorial. " +
                "Waiting for MainMenuUI."
            );

            return;
        }

        // ========================================================
        // NORMAL TUTORIAL INITIALIZATION
        // ========================================================

        IsActive = TutorialReplayBoot.StartInMain(startTutorialOnBoot);

        TutorialEnemyEnabled =
            TutorialReplayBoot.MobileReplayLaunch || !blockTutorialEnemy;
    }

    private IEnumerator Start()
    {
        // When booting straight to Main Menu, the menu signals its own readiness.
        if (!IsActive)
            yield break;

        Debug.Log(
            "[TutorialController] Tutorial requested."
        );

        yield return new WaitUntil(
            () => FirebaseInitializer.BootComplete
        );

        if (!TutorialReplayBoot.Playing && !TutorialTracking.CanStart)
        {
            SetTutorialActive(false);
            yield break;
        }
        TutorialTracking.StartAttempt();

        bool showIntro = TutorialReplayBoot.MobileReplayLaunch || !skipTutorialIntro;
        yield return new WaitUntil(
            () =>
                CircleDragInput.Instance != null &&
                BallFactoryAddressables.Instance != null &&
                SessionManager.Instance != null &&
                EnemySpawner.Instance != null
        );

        CircleDragInput.Instance.DisableInput();
        ballSpawner?.SetPreviewVisible(false);

        // ============================================================
        // PREPARE SPACESHIP FOR TUTORIAL
        // ============================================================

        beamAnimator?.PrepareTutorialMode();

        // ============================================================
        // OPTIONAL INTRO
        // ============================================================

        if (showIntro)
        {
            yield return StartCoroutine(
                PlayTutorialIntro()
            );
        }
        else
        {
            Debug.Log(
                "[TutorialController] Tutorial intro skipped. " +
                "Starting gameplay tutorial directly."
            );
        }

        // ============================================================
        // GAMEPLAY TUTORIAL
        // ============================================================

        yield return StartTutorial();
    }



    private IEnumerator StartTutorial()
    {
        if (ballSpawner == null || ballSet == null)
        {
            Debug.LogError(
                "[TutorialController] Missing references."
            );

            yield break;
        }

        BallSet.Entry entry =
            ballSet.GetEntry(
                tutorialBallType,
                tutorialBallLevel
            );

        if (entry == null)
        {
            Debug.LogError(
                "[TutorialController] Tutorial ball missing."
            );

            yield break;
        }

        BallSet.EnemyEntry enemyEntry =
            ballSet.GetEnemyEntryById(tutorialEnemyId);

        if (enemyEntry == null)
        {
            Debug.LogError(
                "[TutorialController] Tutorial enemy missing."
            );

            yield break;
        }

        tutorialScorePopupClaimed = false;
        tutorialText7Shown = false;

        tutorialVictoryStarted = false;
        tutorialEnemyDeathFinished = false;
        defeatedTutorialEnemy = null;

        // ============================================================
        // FRAME A — CLEAN GAME STATE
        // ============================================================

        CircleDragInput.Instance.DisableInput();
        CircleDragInput.Instance.ClearSpawnContainer();

        EnemySpawner.Instance?.ClearEnemy();

        BallEventManager.RaiseResetCounters(
            keepUI: false
        );

        yield return null;

        // ============================================================
        // FRAME B — FORCE TUTORIAL BALL
        // ============================================================

        ballSpawner.SetPreviewVisible(false);

        ballSpawner.SetForcedEntry(entry);

        yield return null;

        // ============================================================
        // ASYNC BALL WARMUP
        // ============================================================

        yield return ballSpawner.EnsureSessionWarmAsync();

        // Never enter the synchronous fallback
        // if asynchronous preparation failed.
        if (!ballSpawner.IsSessionWarm)
        {
            Debug.LogError(
                "[TutorialController] Ball warmup failed."
            );

            yield break;
        }

        yield return null;

        // ============================================================
        // ASYNC ENEMY WARMUP
        // ============================================================

        if (TutorialEnemyEnabled)
        {
            EnemySpawner.Instance.WarmupEnemy(
                tutorialEnemyId
            );

            yield return new WaitUntil(
                () => !EnemySpawner.Instance
                    .IsWarmingEnemy(tutorialEnemyId)
            );

            if (!EnemySpawner.Instance
                    .IsEnemyWarm(tutorialEnemyId))
            {
                Debug.LogError(
                    "[TutorialController] Enemy warmup failed."
                );

                yield break;
            }
        }

        yield return null;

        // ============================================================
        // START SESSION USING PREWARMED OBJECTS
        // ============================================================

        // ============================================================
        // REVEAL GAMEPLAY
        // ============================================================

        // The intro-less tutorial is a valid Splash destination too. Only
        // release Splash after ball/enemy warmup; don't start gameplay under it.
        if (TutorialSkipTransition.IsSplashHandoffActive)
        {
            TutorialSkipTransition.SignalSplashDestinationReady();
            while (TutorialSkipTransition.IsSplashHandoffActive)
                yield return null;
        }

        // Everything is already prewarmed.
        ballSpawner.SetPreviewVisible(true);

        // Promote the first ball and reveal the second.
        ballSpawner.BeginSession();

        // Play the spaceship beam intro.
        beamAnimator?.PlayTutorialIntro();

        yield return null;

        BallEventManager.ResetMidLevelLossFlag();
        BallEventManager.RaiseSessionStarted();

        yield return null;

        // ============================================================
        // FIRST TUTORIAL INSTRUCTION
        // ============================================================

        dialogueSequenceRoutine =
            StartCoroutine(
                PlayTutorialDialogueSequence()
            );

        yield return null;

        // ============================================================
        // ACTIVATE PREWARMED ENEMY
        // ============================================================

        if (TutorialEnemyEnabled)
        {
            EnemySpawner.Instance.SpawnEnemy(
                tutorialEnemyId,
                delayTutorialEnemyEnter
            );
        }

        Debug.Log(
            "[TutorialController] Tutorial started " +
            "using asynchronously prewarmed assets."
        );
    }


    private IEnumerator PlayTutorialIntro()
    {
        if (prefabLibrary == null)
        {
            Debug.LogWarning(
                "[TutorialController] PrefabLibrary is missing. " +
                "Skipping tutorial intro."
            );

            // If no intro can be shown, the gameplay warmup supplies readiness.
            yield break;
        }

        TutorialIntroPopup prefab =
            prefabLibrary.GetTutorialIntroPopup(
                TUTORIAL_INTRO_POPUP
            );

        if (prefab == null)
        {
            Debug.LogWarning(
                "[TutorialController] TutorialIntroPopup " +
                "was not found. Skipping intro."
            );

            // If no intro can be shown, the gameplay warmup supplies readiness.
            yield break;
        }

        Transform parent =
            tutorialPopupContainer != null
                ? tutorialPopupContainer
                : transform;

        tutorialIntroInstance =
            Instantiate(
                prefab,
                parent
            );

        bool introFinished = false;

        void HandleFinished()
        {
            introFinished = true;
        }

        tutorialIntroInstance.Finished +=
            HandleFinished;

        var intro = tutorialIntroInstance;
        if (TutorialSkipTransition.IsSplashHandoffActive)
        {
            intro.PrepareForSplashHandoff();
            while (TutorialSkipTransition.IsSplashHandoffActive && intro != null && !intro.IsSplashFrameReady)
                yield return null;

            TutorialSkipTransition.SignalSplashDestinationReady();
            while (TutorialSkipTransition.IsSplashHandoffActive)
                yield return null;

            if (intro != null)
                intro.ResumeAfterSplashHandoff();
        }
        else
        {
            intro.Open();
        }

        Debug.Log(
            "[TutorialController] Tutorial intro started."
        );

        yield return new WaitUntil(
            () => introFinished || intro == null
        );

        if (tutorialIntroInstance != null)
        {
            tutorialIntroInstance.Finished -=
                HandleFinished;
        }

        tutorialIntroInstance = null;

        Debug.Log(
            "[TutorialController] Tutorial intro finished. " +
            "Starting gameplay tutorial."
        );
    }

    private IEnumerator PlayTutorialDialogueSequence()
    {
        if (dialogueSequence == null ||
            dialogueSequence.Count == 0)
        {
            dialogueSequenceRoutine = null;
            yield break;
        }

        for (int i = 0;
             i < dialogueSequence.Count;
             i++)
        {
            TutorialDialogueStep step =
                dialogueSequence[i];

            if (step == null)
            {
                Debug.LogError(
                    $"[TutorialController] " +
                    $"Dialogue sequence element {i} is NULL."
                );

                continue;
            }

            if (string.IsNullOrWhiteSpace(
                    step.dialogueId))
            {
                Debug.LogError(
                    $"[TutorialController] " +
                    $"Dialogue sequence element {i} " +
                    $"has an EMPTY dialogue ID."
                );

                continue;
            }

            // ========================================================
            // DELAY BEFORE THIS DIALOGUE
            // ========================================================

            if (step.delayBefore > 0f)
            {
                yield return
                    new WaitForSecondsRealtime(
                        step.delayBefore
                    );
            }

            // ========================================================
            // OPTIONAL MERGE WAIT
            // ========================================================

            bool waitForMerge =
                step.hideOnFirstMerge ||
                step.dialogueId == "Tutorial_Text_6";

            if (waitForMerge)
            {
                StartWaitingForFirstMerge();
            }

            // ========================================================
            // SHOW DIALOGUE
            // ========================================================

            PlayTutorialDialogue(
                step.dialogueId
            );

            // ========================================================
            // WAIT UNTIL DIALOGUE IS ACTUALLY VISIBLE
            // ========================================================

            if (dialogueView != null)
            {
                yield return new WaitUntil(
                    () => dialogueView.IsVisible
                );
            }

            // Give TMP/UI one extra frame to settle.
            yield return null;

            // ========================================================
            // FIRST DIALOGUE SPECIAL BEHAVIOUR
            // ========================================================

            if (i == 0)
            {
                firstDropFingerHint?.Play(
                    CircleDragInput.Instance,
                    firstDropFingerArtIndex
                );

                StartWaitingForFirstDropPress();

                // Only now can the player interact.
                CircleDragInput.Instance?.EnableInput();
            }

            // ========================================================
            // WAIT UNTIL DIALOGUE IS FULLY GONE
            // ========================================================

            if (dialogueView != null)
            {
                yield return
                    new WaitUntil(
                        () =>
                            !dialogueView.IsVisible
                    );
            }

            if (waitForMerge)
            {
                StopWaitingForFirstMerge();
            }

            // ========================================================
            // FIRST STEP ALSO WAITS FOR FINGER
            // ========================================================

            if (i == 0 &&
                firstDropFingerHint != null)
            {
                yield return
                    new WaitUntil(
                        () =>
                            !firstDropFingerHint.IsVisible
                    );
            }
        }

        dialogueSequenceRoutine = null;
    }

    private void StartWaitingForFirstMerge()
    {
        if (waitingForFirstMerge)
            return;

        waitingForFirstMerge =
            true;

        BallEventManager.OnMergeSucceeded +=
            HandleFirstTutorialMerge;
    }

    private void StopWaitingForFirstMerge()
    {
        if (!waitingForFirstMerge)
            return;

        waitingForFirstMerge =
            false;

        BallEventManager.OnMergeSucceeded -=
            HandleFirstTutorialMerge;
    }

    private void HandleFirstTutorialMerge()
    {
        if (!waitingForFirstMerge)
            return;

        if (!IsActive)
            return;

        StopWaitingForFirstMerge();

        dialogueView?.Hide();
    }

    private void StartWaitingForFirstDropPress()
    {
        if (waitingForFirstDropPress)
            return;

        if (CircleDragInput.Instance == null)
            return;

        waitingForFirstDropPress =
            true;

        CircleDragInput.Instance.ValidPointerDown +=
            HandleFirstDropPointerDown;
    }

    private void StopWaitingForFirstDropPress()
    {
        if (!waitingForFirstDropPress)
            return;

        waitingForFirstDropPress =
            false;

        if (CircleDragInput.Instance != null)
        {
            CircleDragInput.Instance.ValidPointerDown -=
                HandleFirstDropPointerDown;
        }
    }

    private void HandleFirstDropPointerDown()
    {
        if (!waitingForFirstDropPress)
            return;

        // Only react once.
        StopWaitingForFirstDropPress();

        // Dialogue plays its Out animation.
        dialogueView?.Hide();

        // Do NOT hide the finger here.
        //
        // TutorialFingerHint is already subscribed
        // to CircleDragInput.ValidPointerDown and
        // automatically runs HideRoutine().
    }

    // ============================================================
    // TUTORIAL VICTORY
    // ============================================================

    public void PrepareTutorialVictory(GameObject enemy)
    {
        if (!IsActive || tutorialVictoryStarted)
            return;

        tutorialVictoryStarted = true;
        tutorialEnemyDeathFinished = false;

        BallEventManager.OnEnemyDeathSpineEvent -=
        HandleTutorialEnemyDeathFinished;

        BallEventManager.OnEnemyDeathSpineEvent +=
            HandleTutorialEnemyDeathFinished;

        GameObject currentEnemyRoot =
        EnemySpawner.Instance?.CurrentEnemyRoot;

        defeatedTutorialEnemy =
            currentEnemyRoot != null
                ? currentEnemyRoot
                : enemy;

        if (defeatedTutorialEnemy != null)
        {
            Debug.Log(
                $"[TutorialController] Waiting for death of: " +
                $"{defeatedTutorialEnemy.name}",
                defeatedTutorialEnemy
            );
        }

        // Stop further gameplay.
        CircleDragInput.Instance?.DisableInput();

        BallEventManager.SetMergesBlocked(true);

        StopWaitingForFirstDropPress();
        StopWaitingForFirstMerge();

        // Stop any remaining tutorial instructions.
        if (dialogueSequenceRoutine != null)
        {
            StopCoroutine(dialogueSequenceRoutine);
            dialogueSequenceRoutine = null;
        }

        firstDropFingerHint?.HideImmediate();
        dialogueView?.Hide();

        Debug.Log(
            "[TutorialController] Tutorial enemy defeated. " +
            "Waiting for death animation."
        );
    }

    private void HandleTutorialEnemyDeathFinished(
        GameObject enemyRoot)
    {
        // Ignore all normal gameplay events.
        if (!IsActive ||
            !tutorialVictoryStarted ||
            tutorialEnemyDeathFinished)
        {
            return;
        }

        // Unity-safe destroyed object validation.
        if (enemyRoot == null ||
            defeatedTutorialEnemy == null)
        {
            return;
        }

        if (enemyRoot != defeatedTutorialEnemy)
        {
            Debug.LogWarning(
                "[TutorialController] Enemy root mismatch. " +
                "Death event ignored."
            );

            return;
        }

        tutorialEnemyDeathFinished = true;

        // We no longer need the enemy reference.
        defeatedTutorialEnemy = null;

        // This is a one-time tutorial event.
        BallEventManager.OnEnemyDeathSpineEvent -=
            HandleTutorialEnemyDeathFinished;

        Debug.Log(
            "[TutorialController] Enemy death confirmed. " +
            "Tutorial win popup can now open."
        );
    }

    public void PlayTutorialVictory()
    {
        if (!IsActive || !tutorialVictoryStarted)
            return;

        if (tutorialWinRoutine != null)
            return;

        tutorialWinRoutine =
            StartCoroutine(TutorialVictoryRoutine());
    }


    private IEnumerator TutorialVictoryRoutine()
    {
        // Wait for the enemy death animation.
        yield return new WaitUntil(
            () => tutorialEnemyDeathFinished
        );

        // Wait for the tutorial dialogue Out animation.
        if (dialogueView != null)
        {
            yield return new WaitUntil(
                () => !dialogueView.IsVisible
            );
        }

        // Optional delay before the win popup.
        if (tutorialWinPopupDelay > 0f)
        {
            yield return new WaitForSecondsRealtime(
                tutorialWinPopupDelay
            );
        }

        PopupManager.Instance?.ShowTutorialWinPopup();

        tutorialWinRoutine = null;
    }


    public void CompleteTutorial()
    {
        if (!IsActive)
            return;

        TutorialTracking.Complete();

        // ============================================================
        // REMOVE TUTORIAL EVENT LISTENERS
        // ============================================================

        BallEventManager.OnEnemyDeathSpineEvent -=
            HandleTutorialEnemyDeathFinished;

        StopWaitingForFirstDropPress();
        StopWaitingForFirstMerge();

        // ============================================================
        // STOP TUTORIAL COROUTINES
        // ============================================================

        if (dialogueSequenceRoutine != null)
        {
            StopCoroutine(dialogueSequenceRoutine);
            dialogueSequenceRoutine = null;
        }

        if (tutorialWinRoutine != null)
        {
            StopCoroutine(tutorialWinRoutine);
            tutorialWinRoutine = null;
        }

        // ============================================================
        // CLEAR TUTORIAL VICTORY STATE
        // ============================================================

        defeatedTutorialEnemy = null;

        tutorialVictoryStarted = false;
        tutorialEnemyDeathFinished = false;

        tutorialScorePopupClaimed = false;
        tutorialText7Shown = false;

        // ============================================================
        // CLEANUP INTRO
        // ============================================================

        if (tutorialIntroInstance != null)
        {
            Destroy(tutorialIntroInstance.gameObject);
            tutorialIntroInstance = null;
        }

        // ============================================================
        // RESTORE NORMAL GAME FLOW
        // ============================================================

        ballSpawner?.ClearForcedEntry();

        firstDropFingerHint?.HideImmediate();
        dialogueView?.HideImmediate();

        // Prepare the final main menu dialogues.
        menuDialoguePending = true;
        TutorialReplayBoot.Finish();

        SetTutorialActive(false);

        Debug.Log(
            "[TutorialController] Tutorial completed. " +
            "Normal game flow restored."
        );
    }

    // ============================================================
    // MAIN MENU TUTORIAL DIALOGUES
    // ============================================================

    internal bool IsDialogueBusy => dialogueView != null && dialogueView.isActiveAndEnabled && !dialogueView.CanPlayExclusive;

    public void TryStartMenuDialogue()
    {
        if (!menuDialoguePending || IsActive)
            return;

        menuDialoguePending = false;

        if (dialogueView == null ||
            !dialogueView.isActiveAndEnabled ||
            dialogueDatabase == null)
        {
            Debug.LogWarning(
                "[TutorialController] Missing or inactive " +
                "dialogue references.",
                this
            );

            return;
        }

        TutorialDialogueData.Entry first =
            dialogueDatabase.Get(
                TUTORIAL_MENU_DIALOGUE_1
            );

        TutorialDialogueData.Entry second =
            dialogueDatabase.Get(
                TUTORIAL_MENU_DIALOGUE_2
            );

        if (first == null || second == null)
        {
            Debug.LogWarning(
                "[TutorialController] Tutorial_Text_9 " +
                "or Tutorial_Text_10 was not found.",
                this
            );

            return;
        }

        if (!first.autoHide)
        {
            Debug.LogWarning(
                "[TutorialController] Enable Auto Hide " +
                "on Tutorial_Text_9 to advance to " +
                "Tutorial_Text_10.",
                this
            );
        }

        menuDialogueStarted = true;

        dialogueView.PlayPair(
            dialogueDatabase,
            TUTORIAL_MENU_DIALOGUE_1,
            TUTORIAL_MENU_DIALOGUE_2
        );
    }

    public void StopMenuDialogue()
    {
        if (!menuDialogueStarted)
            return;

        menuDialogueStarted = false;

        if (dialogueView != null)
        {
            dialogueView.HideImmediate();
        }
    }

    private void SetTutorialActive(bool active)
    {
        if (IsActive == active)
            return;

        IsActive = active;

        TutorialStateChanged?.Invoke(
            active
        );
    }

    // ============================================================
    // TUTORIAL DIALOGUE
    // ============================================================

    public void PlayTutorialDialogue(
        string dialogueId)
    {
        PlayTutorialDialogue(
            dialogueId,
            0f
        );
    }

    public void HideTutorialDialogue(string dialogueId)
    {
        dialogueView?.HideIfPlaying(dialogueId);
    }

    private void PlayTutorialDialogue(
        string dialogueId,
        float delay)
    {
        if (dialogueView == null)
        {
            Debug.LogWarning(
                "[TutorialController] " +
                "TutorialDialogueView is missing."
            );

            return;
        }

        if (dialogueDatabase == null)
        {
            Debug.LogWarning(
                "[TutorialController] " +
                "TutorialDialogueData is missing."
            );

            return;
        }

        if (string.IsNullOrEmpty(
                dialogueId))
        {
            return;
        }

        dialogueView.Play(
            dialogueDatabase,
            dialogueId,
            delay
        );
    }

    // ============================================================
    // TUTORIAL SCORE POPUP
    // ============================================================

    public bool TryClaimTutorialScorePopup(
        out float holdDuration)
    {
        holdDuration = 0f;

        if (!IsActive)
            return false;

        // Only the FIRST tutorial score popup gets this behavior.
        if (tutorialScorePopupClaimed)
            return false;

        if (dialogueDatabase == null)
            return false;

        TutorialDialogueData.Entry data =
            dialogueDatabase.Get(
                TUTORIAL_SCORE_DIALOGUE
            );

        if (data == null)
        {
            Debug.LogWarning(
                $"[TutorialController] " +
                $"'{TUTORIAL_SCORE_DIALOGUE}' was not found."
            );

            return false;
        }

        tutorialScorePopupClaimed =
            true;

        holdDuration =
            data.autoHideDelay +
            (
                data.useDisplayDelay
                    ? Mathf.Max(0f, data.displayDelay)
                    : 0f
            );

        return true;
    }

    public void HandleTutorialScorePopupReachedCenter()
    {
        if (!IsActive || tutorialVictoryStarted)
            return;

        if (tutorialText7Shown)
            return;

        tutorialText7Shown =
            true;

        PlayTutorialDialogue(
            TUTORIAL_SCORE_DIALOGUE
        );
    }

    private void OnDisable()
    {
        BallEventManager.OnEnemyDeathSpineEvent -=
            HandleTutorialEnemyDeathFinished;

        StopWaitingForFirstDropPress();
        StopWaitingForFirstMerge();

        if (dialogueSequenceRoutine != null)
        {
            StopCoroutine(dialogueSequenceRoutine);
            dialogueSequenceRoutine = null;
        }

        if (tutorialWinRoutine != null)
        {
            StopCoroutine(tutorialWinRoutine);
            tutorialWinRoutine = null;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }
}