
using System;
using UnityEngine;
using UnityEngine.UI;

public class TutorialWelcomePopup : MonoBehaviour
{
    [Header("Animator")]
    [SerializeField]
    private Animator animator;

    [SerializeField]
    private string outTrigger = "Out";

    [Header("Continue Button")]
    [SerializeField]
    private Button continueButton;

    private Action onClosed;

    private bool isClosing;
    private bool closeFinished;

    // ============================================================
    // INITIALIZE
    // ============================================================

    public void Initialize(
        Action onClosedCallback)
    {
        onClosed = onClosedCallback;

        isClosing = false;
        closeFinished = false;

        if (continueButton != null)
        {
            continueButton.interactable = true;
        }
    }

    // ============================================================
    // BUTTON EVENT
    // ============================================================

    public void ClosePopup()
    {
        if (isClosing || closeFinished)
            return;

        isClosing = true;

        if (continueButton != null)
        {
            continueButton.interactable = false;
        }

        if (animator == null ||
            string.IsNullOrEmpty(outTrigger))
        {
            Debug.LogWarning(
                "[TutorialWelcomePopup] " +
                "Animator or Out trigger is missing."
            );

            AE_FinishClose();

            return;
        }

        animator.ResetTrigger(
            outTrigger
        );

        animator.SetTrigger(
            outTrigger
        );
    }

    // ============================================================
    // ANIMATION EVENT
    //
    // Call at the END of the Out animation.
    // ============================================================

    public void AE_FinishClose()
    {
        if (!isClosing || closeFinished)
            return;

        closeFinished = true;

        Action callback = onClosed;

        onClosed = null;

        // Schedule destruction.
        Destroy(gameObject, 0.5f);

        // Notify TutorialWinPopup.
        // This will trigger the Map animation.
        callback?.Invoke();
    }
}
