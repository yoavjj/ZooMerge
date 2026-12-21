using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.UI;

public class TutorialDialogueView : MonoBehaviour
{
    // ============================================================
    // REFERENCES
    // ============================================================

    [Header("Refs")]
    [SerializeField]
    private RectTransform dialogueRoot;

    [SerializeField]
    private RectTransform tipUpRoot;

    [SerializeField]
    private RectTransform tipDownRoot;

    [SerializeField]
    private RectTransform crownRoot;

    [SerializeField]
    private TextMeshProUGUI dialogueText;

    [SerializeField]
    private Animator dialogueAnimator;

    [Header("Layout")]
    [SerializeField]
    private RectTransform layoutRefreshRoot;

    [Header("Animated Text")]
    [SerializeField]
    private TutorialAnimatedText animatedText;

    [Header("Spine Animation")]
    [SerializeField]
    private SpineAnimationCuePlayer spineCuePlayer;

    [Header("GameObject Control")]
    [SerializeField]
    private GameObject targetObject;

    [Header("Menu Dialogue Input")]
    [SerializeField] private InputSystemUIInputModule menuInput;
    [SerializeField, Min(0f)] private float fastFinalHold = 0.35f;
    [SerializeField, Min(1f)] private float fastOutMultiplier = 1.8f;

    [System.Serializable]
    private sealed class FocusedDialogue
    {
        public TutorialDialogueData database;
        public string dialogueId;
        public TutorialFingerHint hint;
        public RectTransform target;
        public Canvas sourceCanvas;
        public GameObject glow;
        [Min(0f)] public float fingerWidth = 450f;
        [Min(0f)] public float fingerHeight = 450f;
        [Tooltip("Reference target size for the pointing wave, independent of the highlighted panel width.")]
        public Vector2 fingerWaveFootprint = new(185.17f, 106.69f);
    }

    [Header("Optional Focused Dialogue")]
    [SerializeField] private FocusedDialogue focusedDialogue = new();

    public bool IsPlayingFocusedDialogue { get; private set; }
    private float previousFocusedTimeScale;
    private Coroutine focusedDialogueWatchdog;

    internal bool TryPlayFocusedDialogue()
    {
        var focus = focusedDialogue;
        if (!CanPlayExclusive || Time.timeScale <= 0f || focus == null || focus.database == null ||
            focus.hint == null || focus.target == null || !focus.target.gameObject.activeInHierarchy)
            return false;

        var entry = focus.database.Get(focus.dialogueId);
        if (entry == null || entry.useDisplayDelay || !entry.autoHide)
            return false;

        LayoutRebuilder.ForceRebuildLayoutImmediate(focus.target);
        if (!focus.hint.TryShowFocus(focus.target, focus.sourceCanvas))
            return false;

        if (!TryPlayDuringPause(focus.database, focus.dialogueId, allowTwoTapExit: true))
        {
            focus.hint.HideFocus();
            return false;
        }

        if (focus.glow != null)
            focus.glow.SetActive(true);
        focus.hint.TryPointAtFocus(focus.target, focus.sourceCanvas, focus.fingerWidth, focus.fingerHeight, focus.fingerWaveFootprint);

        previousFocusedTimeScale = Time.timeScale;
        BallEventManager.PushPauseBlock();
        Time.timeScale = 0f;
        IsPlayingFocusedDialogue = true;

        focusedDialogueWatchdog = StartCoroutine(FocusedDialogueTimeout(entry.autoHideDelay + 3f));
        return true;
    }

    private IEnumerator FocusedDialogueTimeout(float timeout)
    {
        // Normal cleanup comes from the existing Out animation event.
        yield return new WaitForSecondsRealtime(timeout);
        focusedDialogueWatchdog = null;
        CancelFocusedDialogue();
    }

    internal void CancelFocusedDialogue()
    {
        if (!IsPlayingFocusedDialogue)
            return;

        HideImmediate();
    }

    private void FinishFocusedDialogue()
    {
        if (!IsPlayingFocusedDialogue)
            return;

        IsPlayingFocusedDialogue = false;
        if (focusedDialogueWatchdog != null)
        {
            StopCoroutine(focusedDialogueWatchdog);
            focusedDialogueWatchdog = null;
        }

        if (focusedDialogue.hint != null)
            focusedDialogue.hint.HideFocus();
        if (focusedDialogue.glow != null)
            focusedDialogue.glow.SetActive(false);
        EndPlayDuringPause();
        BallEventManager.PopPauseBlock();
        if (Time.timeScale == 0f)
            Time.timeScale = previousFocusedTimeScale;
    }

    private bool playingDuringPause;
    private AnimatorUpdateMode previousDialogueUpdateMode;
    private bool pausedDialogueInputEnabled;
    private bool pausedDialogueTwoTapExit;

    public bool CanPlayExclusive => isActiveAndEnabled && !IsVisible && !hideInProgress &&
        showRoutine == null && !hasQueuedDialogue && !menuInputLocked && !playingDuringPause;

    public bool TryPlayDuringPause(TutorialDialogueData database, string dialogueId, bool allowTwoTapExit = false)
    {
        var entry = database != null ? database.Get(dialogueId) : null;
        if (!CanPlayExclusive || entry == null || entry.useDisplayDelay || dialogueRoot == null || dialogueText == null)
            return false;

        playingDuringPause = true;
        if (dialogueAnimator != null)
        {
            previousDialogueUpdateMode = dialogueAnimator.updateMode;
            dialogueAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
        }

        pausedDialogueTwoTapExit = allowTwoTapExit;
        pausedDialogueInputEnabled = !allowTwoTapExit && menuInput != null && menuInput.enabled;
        if (allowTwoTapExit)
            LockMenuInput();
        if (pausedDialogueInputEnabled)
            menuInput.enabled = false;

        StartDialogue(database, dialogueId, 0f);
        if (IsVisible)
            return true;

        EndPlayDuringPause();
        return false;
    }

    public void EndPlayDuringPause()
    {
        if (!playingDuringPause)
            return;

        playingDuringPause = false;
        pausedDialogueTwoTapExit = false;
        if (IsVisible)
            HideImmediate();
        if (dialogueAnimator != null)
            dialogueAnimator.updateMode = previousDialogueUpdateMode;
        if (pausedDialogueInputEnabled && menuInput != null)
            menuInput.enabled = true;
    }

    private InputAction menuClick;
    private ButtonControl pressedButton;
    private bool menuInputLocked;
    private bool enabledMenuClick;
    private bool fastExit;
    private bool acceleratedOut;
    private float outOriginalSpeed;
    private int dialogueTapCount;
    private Coroutine unlockAfterRelease;

    private Coroutine showRoutine;
    private Coroutine textPlayback;

    private bool hideInProgress;
    private string currentDialogueId;

    private Vector2 originalTipUpSize;
    private Vector2 originalTipDownSize;

    private TutorialDialogueData queuedDatabase;
    private string queuedDialogueId;
    private float queuedDelay;
    private bool hasQueuedDialogue;

    public bool IsVisible =>
    dialogueRoot != null &&
    dialogueRoot.gameObject.activeSelf;

    // ============================================================
    // ANIMATOR
    // ============================================================

    private static readonly int TR_In =
        Animator.StringToHash(
            "In"
        );

    private static readonly int TR_Out =
        Animator.StringToHash(
            "Out"
        );

    private static readonly int TR_Twxt =
    Animator.StringToHash(
        "Text"
    );

    // ============================================================
    // INITIALIZATION
    // ============================================================

    private void Awake()
    {
        if (tipUpRoot != null)
        {
            originalTipUpSize =
                tipUpRoot.sizeDelta;
        }

        if (tipDownRoot != null)
        {
            originalTipDownSize =
                tipDownRoot.sizeDelta;
        }

        if (dialogueRoot != null)
        {
            dialogueRoot.gameObject.SetActive(
                false
            );
        }
    }

    // ============================================================
    // PLAY
    // ============================================================

    public void Play(
        TutorialDialogueData database,
        string dialogueId,
        float delay = 0f)
    {
        // If the previous dialogue is still
        // playing its Out animation, wait.
        if (hideInProgress || playingDuringPause)
        {
            queuedDatabase =
                database;

            queuedDialogueId =
                dialogueId;

            queuedDelay =
                delay;

            hasQueuedDialogue =
                true;

            return;
        }

        StartDialogue(
            database,
            dialogueId,
            delay
        );
    }

    // ============================================================
    // PLAY TWO CONSECUTIVE DIALOGUES
    // ============================================================

    public void PlayPair(
        TutorialDialogueData database,
        string firstId,
        string secondId)
    {
        HideImmediate();

        var first = database != null ? database.Get(firstId) : null;
        var second = database != null ? database.Get(secondId) : null;
        if (first == null || second == null || dialogueRoot == null || dialogueText == null)
            return;

        if (first.autoHide && second.autoHide)
            LockMenuInput();

        StartDialogue(
            database,
            firstId,
            0f,
            secondId
        );
    }

    // ============================================================
    // START DIALOGUE
    // ============================================================

    private void LockMenuInput()
    {
        if (menuInput == null || !menuInput.isActiveAndEnabled)
            return;

        menuClick = menuInput.leftClick != null ? menuInput.leftClick.action : null;
        menuInputLocked = true;
        // Disabling the UI module also clears any pending press on a menu button.
        menuInput.enabled = false;

        if (menuClick == null)
            return;

        enabledMenuClick = !menuClick.enabled;
        if (enabledMenuClick)
            menuClick.Enable();

        menuClick.performed += HandleDialogueTap;
        menuClick.canceled += HandleDialogueTap;
    }

    private void HandleDialogueTap(InputAction.CallbackContext context)
    {
        if (context.control is not ButtonControl button)
            return;

        if (context.ReadValueAsButton())
        {
            if (pressedButton == null)
                pressedButton = button;
            return;
        }

        if (pressedButton != button)
            return;

        pressedButton = null;
        if (context.canceled || fastExit || unlockAfterRelease != null)
            return;

        if (++dialogueTapCount < 2)
            return;

        fastExit = true;
        if (hideInProgress)
            ApplyFastOut();
    }

    private void ApplyFastOut()
    {
        if (!fastExit || acceleratedOut || dialogueAnimator == null)
            return;

        outOriginalSpeed = dialogueAnimator.speed;
        acceleratedOut = true;
        dialogueAnimator.speed = outOriginalSpeed * fastOutMultiplier;
    }

    private void FinishMenuPair(bool waitForRelease)
    {
        if (acceleratedOut && dialogueAnimator != null)
            dialogueAnimator.speed = outOriginalSpeed;
        acceleratedOut = false;
        fastExit = false;
        dialogueTapCount = 0;

        if (!menuInputLocked)
            return;

        if (unlockAfterRelease != null)
        {
            StopCoroutine(unlockAfterRelease);
            unlockAfterRelease = null;
        }

        if (waitForRelease && pressedButton != null && pressedButton.isPressed)
            unlockAfterRelease = StartCoroutine(RestoreMenuAfterRelease());
        else
            RestoreMenuInput();
    }

    private IEnumerator RestoreMenuAfterRelease()
    {
        // A press started on the dialogue must not click through after Out.
        do { yield return null; }
        while (pressedButton != null && pressedButton.isPressed);

        unlockAfterRelease = null;
        RestoreMenuInput();
    }

    private void RestoreMenuInput()
    {
        if (menuClick != null)
        {
            menuClick.performed -= HandleDialogueTap;
            menuClick.canceled -= HandleDialogueTap;
            if (enabledMenuClick)
                menuClick.Disable();
        }

        menuClick = null;
        enabledMenuClick = false;
        pressedButton = null;
        menuInputLocked = false;

        if (menuInput != null)
            menuInput.enabled = true;
    }

    private void OnDisable()
    {
        FinishFocusedDialogue();
        EndPlayDuringPause();
        FinishMenuPair(false);
    }

    private void StartDialogue(
        TutorialDialogueData database,
        string dialogueId,
        float delay,
        string followUpId = null)
    {
        StopCurrentShow();
        currentDialogueId = dialogueId;

        showRoutine =
            StartCoroutine(
                ShowRoutine(
                    database,
                    dialogueId,
                    delay,
                    followUpId
                )
            );
    }

    private IEnumerator ShowRoutine(
        TutorialDialogueData database,
        string dialogueId,
        float delay,
        string followUpId,
        bool keepOpen = false)
    {
        // ========================================================
        // OPTIONAL DELAY
        // ========================================================

        if (delay > 0f)
        {
            yield return
                new WaitForSecondsRealtime(
                    delay
                );
        }

        // ========================================================
        // VALIDATE
        // ========================================================

        if (database == null ||
            dialogueRoot == null ||
            dialogueText == null)
        {
            showRoutine = null;
            yield break;
        }

        TutorialDialogueData.Entry data =
            database.Get(
                dialogueId
            );

        if (data == null)
        {
            Debug.LogWarning(
                $"[TutorialDialogueView] Dialogue ID " +
                $"'{dialogueId}' was not found."
            );

            showRoutine = null;
            yield break;
        }

        // ========================================================
        // OPTIONAL DISPLAY DELAY
        // ========================================================

        if (data.useDisplayDelay &&
            data.displayDelay > 0f)
        {
            if (!keepOpen)
            {
                dialogueRoot.gameObject.SetActive(
                    false
                );
            }

            yield return
                new WaitForSecondsRealtime(
                    data.displayDelay
                );
        }

        currentDialogueId = dialogueId;

        // Clear previous text before applying the new message.
        animatedText?.ClearAll();

        // ========================================================
        // GAMEOBJECT CONTROL
        // ========================================================

        if (targetObject != null)
        {
            if (targetObject == null)
            {
                Debug.LogWarning(
                    $"[TutorialDialogueView] Target Object " +
                    $"is missing for '{dialogueId}'.",
                    this
                );
            }
            else if (
                !data.targetActive &&
                (
                    transform.IsChildOf(targetObject.transform) ||
                    dialogueRoot.IsChildOf(targetObject.transform)
                ))
            {
                Debug.LogWarning(
                    "[TutorialDialogueView] Cannot disable " +
                    "the dialogue view or its parent.",
                    this
                );
            }
            else
            {
                targetObject.SetActive(
                    data.targetActive
                );
            }
        }

        // ========================================================
        // DIALOGUE POSITION
        // ========================================================

        if (data.useDialoguePosition)
        {
            dialogueRoot.anchoredPosition =
                data.dialogueAnchoredPosition;
        }

        // ========================================================
        // CROWN POSITION
        // ========================================================

        if (crownRoot != null &&
            data.useCrownPosition)
        {
            crownRoot.anchoredPosition =
                data.crownAnchoredPosition;
        }

        // ========================================================
        // TIP
        // ========================================================

        bool showUpTip =
            data.useTip &&
            data.tipUp;

        bool showDownTip =
            data.useTip &&
            !data.tipUp;

        // --------------------------------
        // UP TIP
        // --------------------------------

        if (tipUpRoot != null)
        {
            tipUpRoot.gameObject.SetActive(
                showUpTip
            );

            if (showUpTip)
            {
                tipUpRoot.anchoredPosition =
                    data.tipAnchoredPosition;

                tipUpRoot.sizeDelta =
                    data.useTipSize
                        ? data.tipSize
                        : originalTipUpSize;

                tipUpRoot.localRotation =
                    Quaternion.Euler(
                        0f,
                        0f,
                        data.tipRotation
                    );

                Vector3 scale =
                    tipUpRoot.localScale;

                scale.x =
                    Mathf.Abs(
                        scale.x
                    ) *
                    data.tipScaleX;

                tipUpRoot.localScale =
                    scale;
            }
        }

        // --------------------------------
        // DOWN TIP
        // --------------------------------

        if (tipDownRoot != null)
        {
            tipDownRoot.gameObject.SetActive(
                showDownTip
            );

            if (showDownTip)
            {
                tipDownRoot.anchoredPosition =
                    data.tipAnchoredPosition;

                tipDownRoot.sizeDelta =
                    data.useTipSize
                        ? data.tipSize
                        : originalTipDownSize;

                tipDownRoot.localRotation =
                    Quaternion.Euler(
                        0f,
                        0f,
                        data.tipRotation
                    );

                Vector3 scale =
                    tipDownRoot.localScale;

                scale.x =
                    Mathf.Abs(
                        scale.x
                    ) *
                    data.tipScaleX;

                tipDownRoot.localScale =
                    scale;
            }
        }

        // ========================================================
        // PREPARE TEXT
        // ========================================================

        if (!data.useAnimatedText)
        {
            dialogueText.text =
                data.GetFormattedMessage();

            dialogueText.color =
                data.textColor;

            dialogueText.richText =
                data.UsesRichText();

            RefreshLayout();
        }
        else
        {
            dialogueText.text =
                string.Empty;
        }

        // ========================================================
        // SHOW ROOT
        // ========================================================

        dialogueRoot.gameObject.SetActive(
            true
        );

        RefreshLayout();

        // ========================================================
        // PLAY SPINE ANIMATION CUE
        // ========================================================

        PlayDialogueSpineCue(data);

        // ========================================================
        // IN ANIMATION
        // ========================================================

        if (!keepOpen)
        {
            if (dialogueAnimator != null)
            {
                dialogueAnimator.ResetTrigger(
                    TR_Out
                );

                dialogueAnimator.ResetTrigger(
                    TR_In
                );

                dialogueAnimator.SetTrigger(
                    TR_In
                );
            }

            // Only the initial dialogue needs this frame.
            yield return null;
        }
        else if (dialogueAnimator != null &&
                 dialogueId == "Tutorial_Text_10")
        {
            // Bounce when switching from Text 9 to Text 10.
            dialogueAnimator.SetTrigger(
                TR_Twxt
            );
        }

        // ========================================================
        // ANIMATED TEXT
        // ========================================================

        // ========================================================
        // ANIMATED TEXT
        // ========================================================

        if (data.useAnimatedText)
        {
            if (animatedText != null)
            {
                textPlayback =
                    StartCoroutine(
                        animatedText.PlayAndWait(
                            dialogueId
                        )
                    );

                // The complete TMP string has now been
                // inserted by TutorialAnimatedText.
                yield return null;

                RefreshLayout();

                // Continue waiting for all word animation,
                // punctuation and pauses to finish.
                yield return textPlayback;

                textPlayback = null;
            }
            else
            {
                Debug.LogWarning(
                    "[TutorialDialogueView] " +
                    "TutorialAnimatedText is missing."
                );

                dialogueText.text =
                    data.GetFormattedMessage();

                dialogueText.color =
                    data.textColor;

                dialogueText.richText =
                    data.UsesRichText();

                RefreshLayout();
            }
        }

        // ========================================================
        // OPTIONAL AUTO HIDE
        // ========================================================

        if (data.autoHide)
        {
            if (data.autoHideDelay > 0f)
            {
                if (pausedDialogueTwoTapExit && menuInputLocked)
                {
                    float deadline = Time.unscaledTime + data.autoHideDelay;
                    while (!fastExit && Time.unscaledTime < deadline)
                        yield return null;
                }
                else if (keepOpen && menuInputLocked)
                {
                    float holdStarted = Time.unscaledTime;
                    while (Time.unscaledTime - holdStarted < (fastExit
                               ? Mathf.Min(fastFinalHold, data.autoHideDelay)
                               : data.autoHideDelay))
                        yield return null;
                }
                else
                {
                    yield return new WaitForSecondsRealtime(data.autoHideDelay);
                }
            }

            // ----------------------------------------------------
            // CONTINUE FOLLOW-UP DIALOGUE
            // ----------------------------------------------------

            if (!string.IsNullOrEmpty(followUpId))
            {
                yield return ShowRoutine(
                    database,
                    followUpId,
                    0f,
                    null,
                    true
                );

                yield break;
            }

            // ----------------------------------------------------
            // FINAL DIALOGUE - PLAY OUT ANIMATION
            // ----------------------------------------------------

            showRoutine = null;

            Hide();

            yield break;
        }

        showRoutine = null;
    }

    // ============================================================
    // SPINE ANIMATION
    // ============================================================

    private void PlayDialogueSpineCue(
        TutorialDialogueData.Entry data)
    {
        if (data == null ||
            !data.useSpineAnimation)
        {
            return;
        }

        if (spineCuePlayer == null)
        {
            Debug.LogWarning(
                "[TutorialDialogueView] " +
                "SpineAnimationCuePlayer is missing.",
                this
            );

            return;
        }

        if (string.IsNullOrWhiteSpace(
                data.spineCueId))
        {
            return;
        }

        spineCuePlayer.PlayCue(
            data.spineCueId
        );
    }

    // ============================================================
    // STOP CURRENT
    // ============================================================

    private void CancelPlayback()
    {
        if (textPlayback != null)
        {
            StopCoroutine(
                textPlayback
            );

            textPlayback = null;
        }

        if (showRoutine != null)
        {
            StopCoroutine(
                showRoutine
            );

            showRoutine = null;
        }
    }

    private void StopCurrentShow()
    {
        CancelPlayback();

        animatedText?.ClearAll();
    }

    // ============================================================
    // HIDE
    // ============================================================

    public void HideIfPlaying(string dialogueId)
    {
        if (string.IsNullOrEmpty(dialogueId))
            return;

        // A dismissed popup must not leave its dialogue waiting to appear.
        if (hasQueuedDialogue && queuedDialogueId == dialogueId)
        {
            hasQueuedDialogue = false;
            queuedDatabase = null;
            queuedDialogueId = null;
            queuedDelay = 0f;
        }

        if (currentDialogueId == dialogueId)
            Hide();
    }

    public void Hide()
    {
        currentDialogueId = null;
        if (dialogueRoot == null)
            return;

        if (!dialogueRoot.gameObject.activeSelf)
        {
            // Cancel a pending display delay.
            CancelPlayback();
            FinishMenuPair(false);
            return;
        }

        // IMPORTANT:
        // Don't interrupt or restart an existing Out animation.
        if (hideInProgress)
            return;

        // Cancel any pending follow-up dialogue.
        CancelPlayback();

        hideInProgress = true;

        if (dialogueAnimator == null || !dialogueAnimator.isActiveAndEnabled)
        {
            HideImmediate();
            return;
        }

        ApplyFastOut();
        dialogueAnimator.ResetTrigger(TR_In);
        dialogueAnimator.ResetTrigger(TR_Out);

        dialogueAnimator.SetTrigger(TR_Out);
    }


    public void HideImmediate()
    {
        currentDialogueId = null;
        FinishMenuPair(false);
        StopCurrentShow();

        hideInProgress =
            false;

        hasQueuedDialogue =
            false;

        queuedDatabase =
            null;

        queuedDialogueId =
            null;

        queuedDelay =
            0f;

        if (dialogueRoot != null)
            dialogueRoot.gameObject.SetActive(false);

        FinishFocusedDialogue();
    }

    // ============================================================
    // ANIMATION EVENTS
    // ============================================================

    public void AE_OutFinished()
    {
        if (dialogueRoot == null)
            return;

        if (!hideInProgress)
            return;

        hideInProgress =
            false;

        animatedText?.ClearAll();

        dialogueRoot.gameObject.SetActive(
            false
        );

        FinishFocusedDialogue();
        FinishMenuPair(true);

        // If another dialogue requested playback
        // while Out was running, start it only now.
        if (hasQueuedDialogue)
        {
            StartCoroutine(
                PlayQueuedDialogueNextFrame()
            );
        }
    }

    private IEnumerator PlayQueuedDialogueNextFrame()
    {
        // Let the Animator fully finish
        // the previous Out state.
        yield return null;

        if (!hasQueuedDialogue)
            yield break;

        TutorialDialogueData database =
            queuedDatabase;

        string dialogueId =
            queuedDialogueId;

        float delay =
            queuedDelay;

        queuedDatabase =
            null;

        queuedDialogueId =
            null;

        queuedDelay =
            0f;

        hasQueuedDialogue =
            false;

        StartDialogue(
            database,
            dialogueId,
            delay
        );
    }

    // ============================================================
    // LAYOUT
    // ============================================================

    private void RefreshLayout()
    {
        Canvas.ForceUpdateCanvases();

        RectTransform root =
            layoutRefreshRoot != null
                ? layoutRefreshRoot
                : dialogueRoot;

        if (root != null)
        {
            LayoutRebuilder
                .ForceRebuildLayoutImmediate(
                    root
                );
        }

        Canvas.ForceUpdateCanvases();
    }
}