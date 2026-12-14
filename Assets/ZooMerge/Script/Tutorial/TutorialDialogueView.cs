using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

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

    private Coroutine showRoutine;
    private Coroutine textPlayback;

    private bool hideInProgress;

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
        if (hideInProgress)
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

    private void StartDialogue(
        TutorialDialogueData database,
        string dialogueId,
        float delay,
        string followUpId = null)
    {
        StopCurrentShow();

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
                yield return
                    new WaitForSecondsRealtime(
                        data.autoHideDelay
                    );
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

    public void Hide()
    {
        if (dialogueRoot == null)
            return;

        if (!dialogueRoot.gameObject.activeSelf)
        {
            // Cancel a pending display delay.
            CancelPlayback();
            return;
        }

        // IMPORTANT:
        // Don't interrupt or restart an existing Out animation.
        if (hideInProgress)
            return;

        // Cancel any pending follow-up dialogue.
        CancelPlayback();

        hideInProgress = true;

        if (dialogueAnimator == null)
        {
            HideImmediate();
            return;
        }

        dialogueAnimator.ResetTrigger(TR_In);
        dialogueAnimator.ResetTrigger(TR_Out);

        dialogueAnimator.SetTrigger(TR_Out);
    }


    public void HideImmediate()
    {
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

        if (dialogueRoot == null)
            return;

        dialogueRoot.gameObject.SetActive(
            false
        );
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