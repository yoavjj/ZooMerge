using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class TutorialIntroPopup : MonoBehaviour
{
    [Serializable]
    private class PhaseSettings
    {
        public string trigger;

        [Min(0f)]
        public float autoDelay = 5f;

        [NonSerialized]
        public bool triggered;
    }

    public event Action Finished;

    [Header("Animator")]
    [SerializeField] private Animator animator;
    [SerializeField] private Image splashReadyBackground;
    [SerializeField] private string inTrigger = "In";
    [SerializeField] private string outTrigger = "Out";

    [Header("Phases")]
    [SerializeField]
    private PhaseSettings[] phases =
    {
        new PhaseSettings
        {
            trigger = "Phase_1"
        },

        new PhaseSettings
        {
            trigger = "Phase_2"
        },

        new PhaseSettings
        {
            trigger = "Phase_3"
        }
    };

    [Header("Dialogue")]
    [SerializeField]
    private TutorialAnimatedText animatedText;

    [SerializeField] private TutorialSkipTransition skipTransition;

    private bool skipping;
    private bool transitionStarted;
    private Coroutine autoContinueRoutine;

    private bool isFinishing;
    private bool finished;

    private double trackingOpened;
    private float entrancePlaybackSpeed;
    private bool entranceHeld;

    internal bool IsSplashFrameReady =>
        (animator == null || animator.isInitialized) &&
        splashReadyBackground != null &&
        splashReadyBackground.isActiveAndEnabled &&
        splashReadyBackground.canvas != null &&
        splashReadyBackground.canvas.isActiveAndEnabled &&
        !splashReadyBackground.canvasRenderer.cull &&
        splashReadyBackground.rectTransform.rect.width > 0f &&
        splashReadyBackground.rectTransform.rect.height > 0f;

    internal void PrepareForSplashHandoff()
    {
        Open();
        if (animator == null)
            return;

        entrancePlaybackSpeed = animator.speed;
        animator.speed = 0f;
        entranceHeld = true;
    }

    internal void ResumeAfterSplashHandoff()
    {
        trackingOpened = Time.realtimeSinceStartupAsDouble;
        if (!entranceHeld)
            return;

        entranceHeld = false;
        if (animator != null)
            animator.speed = entrancePlaybackSpeed;
    }

    public void Open()
    {
        trackingOpened = Time.realtimeSinceStartupAsDouble;
        isFinishing = false;
        finished = false;
        skipping = false;
        transitionStarted = false;

        ResetPhases();
        StopAutoContinue();

        if (animator == null)
            return;

        animator.ResetTrigger(
            outTrigger
        );

        animator.ResetTrigger(
            inTrigger
        );

        animator.SetTrigger(
            inTrigger
        );
    }

    // ============================================================
    // PHASES
    // ============================================================

    public void ContinueToPhase(
        string triggerName)
    {
        if (skipping || transitionStarted || finished) return;

        PhaseSettings phase =
            GetPhase(triggerName);

        if (phase == null ||
            phase.triggered)
        {
            return;
        }

        phase.triggered = true;

        StopAutoContinue();

        if (animator == null)
            return;

        animator.ResetTrigger(
            phase.trigger
        );

        animator.SetTrigger(
            phase.trigger
        );
    }

    public void StartAutoContinue(
        string triggerName)
    {
        if (skipping || transitionStarted || finished) return;

        PhaseSettings phase =
            GetPhase(triggerName);

        if (phase == null ||
            phase.triggered)
        {
            return;
        }

        StopAutoContinue();

        autoContinueRoutine =
            StartCoroutine(
                AutoContinue(
                    phase
                )
            );
    }

    private IEnumerator AutoContinue(
        PhaseSettings phase)
    {
        if (phase.autoDelay > 0f)
        {
            yield return
                new WaitForSecondsRealtime(
                    phase.autoDelay
                );
        }

        autoContinueRoutine = null;

        ContinueToPhase(
            phase.trigger
        );
    }

    private void StopAutoContinue()
    {
        if (autoContinueRoutine == null)
            return;

        StopCoroutine(
            autoContinueRoutine
        );

        autoContinueRoutine = null;
    }

    private PhaseSettings GetPhase(
        string triggerName)
    {
        if (phases == null ||
            string.IsNullOrEmpty(
                triggerName))
        {
            return null;
        }

        foreach (
            PhaseSettings phase
            in phases)
        {
            if (phase != null &&
                phase.trigger ==
                triggerName)
            {
                return phase;
            }
        }

        Debug.LogWarning(
            $"[TutorialIntroPopup] " +
            $"Phase '{triggerName}' was not found."
        );

        return null;
    }

    private void ResetPhases()
    {
        if (phases == null)
            return;

        foreach (
            PhaseSettings phase
            in phases)
        {
            if (phase != null)
                phase.triggered = false;
        }
    }

    // ============================================================
    // FINISH
    // ============================================================

    public void FinishIntro()
    {
        if (isFinishing ||
            finished)
        {
            return;
        }

        StopAutoContinue();

        isFinishing = true;

        if (animator != null &&
            !string.IsNullOrEmpty(
                outTrigger))
        {
            animator.ResetTrigger(
                inTrigger
            );

            animator.ResetTrigger(
                outTrigger
            );

            animator.SetTrigger(
                outTrigger
            );

            return;
        }

        AE_OutFinished();
    }

    public void SkipIntro()
    {
        if (finished || skipping || transitionStarted)
            return;

        skipping = true;
        TutorialTracking.IntroTap(animator, trackingOpened);
        PlayIntroDoorTransition();
    }

    // Called by Phase Five at the former curtain's entrance cue.
    // Normal completion and Skip share the exact same door prefab and handoff.
    public void AE_PhaseFiveDoorTransition()
    {
        PlayIntroDoorTransition();
    }

    private void PlayIntroDoorTransition()
    {
        if (finished || transitionStarted)
            return;

        transitionStarted = true;
        isFinishing = true;
        StopAutoContinue();

        if (skipTransition == null)
        {
            CompleteIntro(immediate: true);
            return;
        }

        var transition = Instantiate(skipTransition, transform.parent, false);
        transition.Play(
            () => gameObject.SetActive(false),
            () => CompleteIntro(immediate: true));
    }

    public void AE_OutFinished()
    {
        if (!skipping && !transitionStarted)
            CompleteIntro(immediate: false);
    }

    private void CompleteIntro(bool immediate)
    {
        if (finished)
            return;

        finished = true;
        isFinishing = false;

        StopAutoContinue();

        if (immediate)
            gameObject.SetActive(false);

        Finished?.Invoke();

        Destroy(gameObject, immediate ? 0f : 0.25f);
    }

    public void AE_PlayDialogue(
    string dialogueId)
    {
        if (animatedText == null)
        {
            Debug.LogWarning(
                "[TutorialIntroPopup] " +
                "TutorialAnimatedText is missing."
            );

            return;
        }

        animatedText.Play(
            dialogueId
        );
    }
}