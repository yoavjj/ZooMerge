
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class TutorialWinPopup : MonoBehaviour
{
    [Header("Skip")]
    [SerializeField] private TutorialSkipTransition skipTransition;
    [SerializeField] private RectTransform winRoot;
    [SerializeField] private GameObject skipHolder;
    [SerializeField] private int skipCurtainOrder = 102;
    private bool skipping;
    private bool transitionStarted;

    private double trackingOpened;

    private void OnEnable() => trackingOpened = Time.realtimeSinceStartupAsDouble;

    public void SkipToMainMenu()
    {
        if (skipping || transitionStarted || tutorialFinished || welcomePopupOpened || !CanFinishTutorial())
            return;

        skipping = true;
        TutorialTracking.WinTap(trackingOpened);
        PlayWinDoorTransition();
    }

    // Both the normal Map outro and Skip use the existing door prefab.
    private void PlayWinDoorTransition()
    {
        if (transitionStarted || tutorialFinished || !CanFinishTutorial())
            return;

        transitionStarted = true;
        if (outMapRoutine != null)
        {
            StopCoroutine(outMapRoutine);
            outMapRoutine = null;
        }

        if (skipTransition == null || winRoot == null)
        {
            FinishTutorial();
            return;
        }

        var transition = Instantiate(skipTransition, winRoot.parent, false);
        transition.Play(HideCoveredWin, null, FinishTutorial, skipCurtainOrder);
    }

    private void HideCoveredWin()
    {
        if (winRoot != null) winRoot.gameObject.SetActive(false);
    }

    [Header("Refs")]
    [SerializeField]
    private PrefabLibrary prefabLibrary;

    [SerializeField]
    private RectTransform popupContainer;

    [Header("Animator")]
    [SerializeField]
    private Animator animator;

    [SerializeField]
    private string mapTrigger = "Map";

    [SerializeField]
    private string outMapTrigger = "Out_Map";

    [Header("Map Timing")]
    [SerializeField, Min(0f)]
    private float outMapDelay = 4f;

    [SerializeField, Min(0f)]
    private float destroyPopupDelay = 0.5f;

    [Header("Continue Button")]
    [SerializeField]
    private Button continueButton;

    [SerializeField]
    private RectTransform buttonScaleTarget;

    [SerializeField]
    private UIButtonPulse buttonPulse;

    [Header("Button Scale Out")]
    [SerializeField, Min(0f)]
    private float buttonScaleOutDuration = 0.25f;

    [SerializeField]
    private AnimationCurve buttonScaleOutCurve =
        AnimationCurve.EaseInOut(
            0f, 0f,
            1f, 1f
        );

    private const string TUTORIAL_WELCOME_POPUP =
        "TutorialWelcomePopup";

    private TutorialWelcomePopup welcomePopupInstance;

    private Coroutine buttonScaleOutRoutine;

    private Coroutine outMapRoutine;
    private Coroutine destroyPopupRoutine;

    private bool mapStarted;
    private bool tutorialFinished;

    private bool welcomePopupOpened;

    // ============================================================
    // BUTTON EVENT
    // ============================================================

    public void OpenTutorialWelcomePopup()
    {
        // Prevent duplicate popup instances.
        if (skipping || transitionStarted || tutorialFinished || welcomePopupOpened ||
            welcomePopupInstance != null)
        {
            return;
        }

        if (prefabLibrary == null)
        {
            Debug.LogError(
                "[TutorialWinPopup] PrefabLibrary is missing."
            );

            return;
        }

        if (popupContainer == null)
        {
            Debug.LogError(
                "[TutorialWinPopup] PopupContainer is missing."
            );

            return;
        }

        if (animator == null)
        {
            Debug.LogError(
                "[TutorialWinPopup] Animator is missing."
            );

            return;
        }

        // Retrieve the cached typed prefab.
        TutorialWelcomePopup prefab =
            prefabLibrary.GetTutorialWelcomePopup(
                TUTORIAL_WELCOME_POPUP
            );

        if (prefab == null)
            return;

        welcomePopupInstance =
            Instantiate(
                prefab,
                popupContainer,
                false
            );

        if (welcomePopupInstance.transform
            is RectTransform rect)
        {
            StretchToParent(rect);
        }

        welcomePopupInstance.transform
            .SetAsLastSibling();

        // Register callback before activating.
        welcomePopupInstance.Initialize(
            HandleWelcomePopupClosed
        );

        welcomePopupInstance.gameObject
            .SetActive(true);

        welcomePopupOpened = true;
        if (skipHolder != null) skipHolder.SetActive(false);

        // Only hide the button after opening
        // the Welcome Popup successfully.
        HideContinueButton();

        Debug.Log(
            "[TutorialWinPopup] TutorialWelcomePopup opened."
        );
    }

    // ============================================================
    // BUTTON SCALE OUT
    // ============================================================

    public void HideContinueButton()
    {
        if (continueButton != null)
        {
            continueButton.interactable = false;
        }

        // Stop pulsing without resetting scale.
        buttonPulse?.StopPulse(false);

        if (buttonScaleTarget == null)
            return;

        if (buttonScaleOutRoutine != null)
            return;

        if (buttonScaleOutDuration <= 0f)
        {
            buttonScaleTarget.localScale =
                Vector3.zero;

            return;
        }

        buttonScaleOutRoutine =
            StartCoroutine(
                ScaleOutButtonRoutine()
            );
    }

    private IEnumerator ScaleOutButtonRoutine()
    {
        Vector3 startScale =
            buttonScaleTarget.localScale;

        float duration =
            buttonScaleOutDuration;

        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;

            float normalized =
                Mathf.Clamp01(
                    elapsed / duration
                );

            float eased =
                buttonScaleOutCurve.Evaluate(
                    normalized
                );

            buttonScaleTarget.localScale =
                Vector3.LerpUnclamped(
                    startScale,
                    Vector3.zero,
                    eased
                );

            yield return null;
        }

        buttonScaleTarget.localScale =
            Vector3.zero;

        buttonScaleOutRoutine = null;
    }

    // ============================================================
    // WELCOME POPUP FINISHED
    // ============================================================

    private void HandleWelcomePopupClosed()
    {
        welcomePopupInstance = null;

        PlayMap();
    }

    // ============================================================
    // MAP ANIMATION
    // ============================================================

    public void PlayMap()
    {
        if (skipping || transitionStarted || tutorialFinished || animator == null ||
            string.IsNullOrEmpty(mapTrigger))
        {
            return;
        }

        animator.ResetTrigger(
            mapTrigger
        );

        animator.SetTrigger(
            mapTrigger
        );

        Debug.Log(
            "[TutorialWinPopup] Map animation triggered."
        );
    }

    public void AE_PlayOutMap()
    {
        if (skipping || transitionStarted || tutorialFinished ||
            outMapRoutine != null)
        {
            return;
        }

        if (animator == null ||
            string.IsNullOrEmpty(outMapTrigger))
        {
            return;
        }

        outMapRoutine =
            StartCoroutine(PlayOutMapAfterDelay());
    }

    private IEnumerator PlayOutMapAfterDelay()
    {
        // Keep the map visible for the configured duration.
        yield return new WaitForSecondsRealtime(
            outMapDelay
        );

        outMapRoutine = null;

        if (transitionStarted || tutorialFinished || animator == null)
            yield break;

        animator.ResetTrigger(mapTrigger);
        animator.ResetTrigger(outMapTrigger);

        animator.SetTrigger(outMapTrigger);

        Debug.Log(
            "[TutorialWinPopup] Out_Map animation triggered."
        );
    }

    // ============================================================
    // TUTORIAL COMPLETION
    // ============================================================

    // Animation Event:
    // Called at the former curtain-close cue in Out_Map.
    public void AE_FinishTutorialAndOpenMainMenu()
    {
        if (!skipping) PlayWinDoorTransition();
    }

    private bool CanFinishTutorial()
    {
        if (PopupManager.Instance == null)
        {
            Debug.LogError(
                "[TutorialWinPopup] PopupManager is missing."
            );

            return false;
        }

        if (TutorialController.IsActive &&
            TutorialController.Instance == null)
        {
            Debug.LogError(
                "[TutorialWinPopup] TutorialController is missing."
            );

            return false;
        }

        return true;
    }

    private void FinishTutorial()
    {
        if (this == null || tutorialFinished || !CanFinishTutorial())
            return;

        tutorialFinished = true;

        // Stop any remaining Map countdown.
        if (outMapRoutine != null)
        {
            StopCoroutine(outMapRoutine);
            outMapRoutine = null;
        }

        // IMPORTANT:
        // Complete the tutorial BEFORE opening the Main Menu.
        TutorialController.Instance?.CompleteTutorial();

        // Open the normal Main Menu.
        PopupManager.Instance.ShowMainMenu();

        if (transitionStarted)
        {
            Destroy(winRoot != null ? winRoot.gameObject : gameObject);
            return;
        }

        // Destroy this popup after a short delay.
        destroyPopupRoutine =
            StartCoroutine(DestroyPopupAfterDelay());

        Debug.Log(
            "[TutorialWinPopup] Tutorial finished. " +
            "Main Menu opened."
        );
    }

    private IEnumerator DestroyPopupAfterDelay()
    {
        yield return new WaitForSecondsRealtime(
            destroyPopupDelay
        );

        destroyPopupRoutine = null;

        Destroy(gameObject);
    }

    // ============================================================
    // BUTTON PULSE
    // ============================================================

    public void StartButtonPulse()
    {
        if (skipping || transitionStarted || welcomePopupOpened)
            return;

        buttonPulse?.StartPulse();
    }

    // ============================================================
    // RECT TRANSFORM
    // ============================================================

    private static void StretchToParent(
        RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;

        rect.pivot =
            new Vector2(0.5f, 0.5f);

        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        rect.anchoredPosition3D =
            Vector3.zero;

        rect.localRotation =
            Quaternion.identity;

        rect.localScale =
            Vector3.one;
    }

    // ============================================================
    // CLEANUP
    // ============================================================

    private void OnDisable()
    {
        if (buttonScaleOutRoutine != null)
        {
            StopCoroutine(buttonScaleOutRoutine);
            buttonScaleOutRoutine = null;
        }

        if (outMapRoutine != null)
        {
            StopCoroutine(outMapRoutine);
            outMapRoutine = null;
        }

        if (destroyPopupRoutine != null)
        {
            StopCoroutine(destroyPopupRoutine);
            destroyPopupRoutine = null;
        }

        buttonPulse?.StopPulse();

        if (welcomePopupOpened &&
            buttonScaleTarget != null)
        {
            buttonScaleTarget.localScale =
                Vector3.zero;
        }

        // If disabled during the final transition,
        // ensure the completed popup is still destroyed.
        if (tutorialFinished)
        {
            Destroy(gameObject);
        }
    }
}
