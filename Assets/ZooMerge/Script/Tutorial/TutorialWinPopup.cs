
using UnityEngine;

public class TutorialWinPopup : MonoBehaviour
{
    [Header("Refs")]
    [SerializeField] private PrefabLibrary prefabLibrary;
    [SerializeField] private RectTransform popupContainer;

    [SerializeField]
    private UIButtonPulse buttonPulse;

    private const string TUTORIAL_WELCOME_POPUP =
        "TutorialWelcomePopup";

    private GameObject welcomePopupInstance;

    // ============================================================
    // BUTTON EVENT
    // ============================================================

    public void OpenTutorialWelcomePopup()
    {
        // Prevent duplicate popup instances.
        if (welcomePopupInstance != null)
            return;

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

        GameObject prefab =
            prefabLibrary.GetRaw(
                TUTORIAL_WELCOME_POPUP
            );

        if (prefab == null)
            return;

        // Instantiate inside the local popup container.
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

        welcomePopupInstance.SetActive(true);

        buttonPulse?.StopPulse();

        Debug.Log(
            "[TutorialWinPopup] TutorialWelcomePopup opened."
        );
    }

    // ============================================================
    // RECT TRANSFORM
    // ============================================================

    private static void StretchToParent(
        RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);

        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        rect.anchoredPosition3D = Vector3.zero;
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one;
    }

    public void StartButtonPulse()
    {
        buttonPulse?.StartPulse();
    }
}
