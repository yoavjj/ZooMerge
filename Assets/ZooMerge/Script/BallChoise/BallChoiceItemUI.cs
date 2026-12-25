using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BallChoiceItemUI : SfxBehaviourTirgger
{
    [Header("UI")]
    [SerializeField] private TextMeshProUGUI animalTypeText;
    [SerializeField] private TextMeshProUGUI mergeCountText;
    [SerializeField] private Image profileImage;
    [SerializeField] private Button selectionButton;
    [SerializeField] private Graphic focusCanvasGraphic;
    [SerializeField] private RectTransform requiredFocusVisual;
    [SerializeField] private CanvasGroup revealFlightCanvasGroup;

    internal float RevealFlightAlpha => revealFlightCanvasGroup != null ? revealFlightCanvasGroup.alpha : 1f;
    internal void SetRevealFlightAlpha(float value)
    {
        if (revealFlightCanvasGroup != null) revealFlightCanvasGroup.alpha = value;
    }

    // Display-only travelling card mirrors the real selection without gaining input.
    internal void SetRevealSelectionMarker(int selectionNumber)
    {
        SetSelectionNumberImmediate(selectionNumber > 0, selectionNumber);
    }

    [Header("Selection Appearance")]
    [SerializeField]
    private CardSelectionVisualController selectionVisualController;

    [Header("Selection Number")]
    [SerializeField] private CanvasGroup selectedCanvasGroup;
    [SerializeField] private TextMeshProUGUI selectedNumberText;

    [SerializeField, Min(0f)]
    private float selectedFadeDuration = 0.2f;

    [SerializeField]
    private AnimationCurve selectedFadeCurve =
        AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Locked Appearance")]
    [SerializeField] private CanvasGroup lockedCanvasGroup;

    [SerializeField, Min(0f)]
    private float lockedFadeDuration = 0.2f;

    [Header("Cat Unlock Reveal")]
    [SerializeField] private Image catRevealImage;

    [SerializeField, Min(0f)]
    private float catRevealFadeDuration = 0.6f;

    [SerializeField]
    private AnimationCurve catRevealFadeCurve =
        AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    private Coroutine catRevealFadeRoutine;

    [Header("Unlock Reveal")]
    [SerializeField]
    private BallCardRevealAnimator revealAnimator;

    [SerializeField]
    private AnimationCurve lockedFadeCurve =
        AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    private Coroutine lockedFadeRoutine;
    private bool isLocked;
    private bool forceFullColor;
    private enum CardPresentation { Intro, Tutorial, LockedIdle }
    private CardPresentation presentation;
    private bool presentationInitialized;
    private bool featurePresentationIntroduced;
    private bool displayOnly;

    internal bool TryGetFocusTarget(out RectTransform target, out Canvas source)
    {
        target = transform as RectTransform;
        source = focusCanvasGraphic != null ? focusCanvasGraphic.canvas : null;
        return target != null && source != null;
    }

    internal RectTransform RequiredFocusVisual => requiredFocusVisual;

    internal float FeatureBounceDuration =>
        revealAnimator != null && presentation == CardPresentation.Tutorial
            ? revealAnimator.FeatureBounceDuration : 0f;
    internal bool IsFeatureBouncePlaying =>
        revealAnimator != null && revealAnimator.IsFeatureBouncePlaying;

    public BallType Type { get; private set; }
    public bool IsSelected { get; private set; }

    public event Action<BallChoiceItemUI> Clicked;
    public event Action RevealFinished;

    private Coroutine selectedFadeRoutine;

    private void Awake()
    {
        if (selectionButton != null)
            selectionButton.onClick.AddListener(HandleButtonPressed);

        if (revealAnimator != null)
            revealAnimator.RevealFinished += HandleRevealFinished;

        SetSelectionNumberImmediate(false, 0);
        SetLockedStateImmediate(false);
    }

    private void OnEnable()
    {
        // Reapply the owned/locked state if the menu is reopened without rebuilding.
        if (presentationInitialized && !displayOnly)
            SyncCardPresentation(force: true);
    }

    private void OnDisable()
    {
        if (selectedFadeRoutine != null)
        {
            StopCoroutine(selectedFadeRoutine);
            selectedFadeRoutine = null;
        }

        if (lockedFadeRoutine != null)
        {
            StopCoroutine(lockedFadeRoutine);
            lockedFadeRoutine = null;
        }

        if (catRevealFadeRoutine != null)
        {
            StopCoroutine(catRevealFadeRoutine);
            catRevealFadeRoutine = null;
        }
    }

    private void OnDestroy()
    {
        if (selectionButton != null)
            selectionButton.onClick.RemoveListener(HandleButtonPressed);

        if (revealAnimator != null)
            revealAnimator.RevealFinished -= HandleRevealFinished;
    }

    private void HandleRevealFinished()
    {
        RevealFinished?.Invoke();
    }

    public void Initialize(
        BallType type,
        Sprite profileSprite,
        bool locked = false)
    {
        Type = type;
        forceFullColor = false;

        revealAnimator?.CancelFeatureBounce();
        displayOnly = false;
        featurePresentationIntroduced = false;
        isLocked = locked;
        presentationInitialized = false;
        SyncCardPresentation(force: true);

        SetProfileSprite(profileSprite);
        Refresh();

        SetSelectionStateImmediate(
            false,
            false,
            0
        );

        SetLockedState(
            locked,
            immediate: true
        );
    }

    public void SetLockedState(
        bool locked,
        bool immediate = false)
    {
        bool stateChanged = isLocked != locked;

        if (!locked && IsFeatureBouncePlaying)
            revealAnimator.CancelFeatureBounce();

        isLocked = locked;

        float targetAlpha = locked ? 1f : 0f;

        if (immediate || !stateChanged)
        {
            SetLockedCanvasImmediate(targetAlpha);
        }
        else
        {
            AnimateLockedCanvas(targetAlpha);
        }

        RefreshCardVisual(immediate);
        if (!displayOnly && presentationInitialized)
            SyncCardPresentation();
    }

    public void PlayBallUnlockFeatureReveal()
    {
        if (Type != BallType.Cat || !isLocked || displayOnly ||
            featurePresentationIntroduced || IsFeatureBouncePlaying)
            return;

        if (presentation == CardPresentation.Tutorial && revealAnimator != null &&
            revealAnimator.TryPlayFeatureBounce(ApplyFeaturePresentationAtPeak))
            return;

        ApplyFeaturePresentationAtPeak();
    }

    private void ApplyFeaturePresentationAtPeak()
    {
        if (!isLocked || displayOnly)
            return;
        featurePresentationIntroduced = true;
        SyncCardPresentation(animateCover: true);
    }

    private void SyncCardPresentation(bool force = false, bool animateCover = false)
    {
        CardPresentation next = CardPresentation.Intro;
        if (Type == BallType.Cat && isLocked)
        {
            bool showTutorial = !BallUnlockFeatureProgress.IsUnlocked ||
                (BallUnlockFeatureProgress.ShouldShowFtue && !featurePresentationIntroduced);
            next = showTutorial ? CardPresentation.Tutorial : CardPresentation.LockedIdle;
        }

        if (!force && presentationInitialized && presentation == next)
            return;

        presentation = next;
        presentationInitialized = true;
        if (animateCover && next == CardPresentation.LockedIdle)
            PlayCatRevealFade();
        else
            SetCatRevealImmediate(next == CardPresentation.Tutorial);

        switch (next)
        {
            case CardPresentation.Tutorial:
                revealAnimator?.PlayTutorial();
                break;
            case CardPresentation.LockedIdle:
                revealAnimator?.PlayLockedIdle();
                break;
            default:
                revealAnimator?.PlayIntro();
                break;
        }
    }

    private void SetCatRevealImmediate(bool visible)
    {
        if (catRevealFadeRoutine != null)
        {
            StopCoroutine(catRevealFadeRoutine);
            catRevealFadeRoutine = null;
        }

        if (catRevealImage == null)
            return;

        Color color = catRevealImage.color;
        color.a = visible ? 1f : 0f;
        catRevealImage.color = color;

        catRevealImage.raycastTarget = false;
    }

    private void PlayCatRevealFade()
    {
        if (catRevealImage == null)
            return;

        if (catRevealFadeRoutine != null)
            StopCoroutine(catRevealFadeRoutine);

        catRevealFadeRoutine =
            StartCoroutine(CatRevealFadeRoutine());
    }

    private IEnumerator CatRevealFadeRoutine()
    {
        if (catRevealImage == null)
        {
            catRevealFadeRoutine = null;
            yield break;
        }

        Color color = catRevealImage.color;

        float startAlpha = color.a;

        if (catRevealFadeDuration <= 0f)
        {
            color.a = 0f;
            catRevealImage.color = color;

            catRevealFadeRoutine = null;
            yield break;
        }

        float elapsed = 0f;

        while (elapsed < catRevealFadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;

            float normalized =
                Mathf.Clamp01(
                    elapsed / catRevealFadeDuration
                );

            float eased =
                catRevealFadeCurve != null
                    ? catRevealFadeCurve.Evaluate(normalized)
                    : normalized;

            color.a =
                Mathf.Lerp(
                    startAlpha,
                    0f,
                    eased
                );

            catRevealImage.color = color;

            yield return null;
        }

        color.a = 0f;
        catRevealImage.color = color;

        catRevealFadeRoutine = null;
    }

    private void SetLockedStateImmediate(bool locked)
    {
        isLocked = locked;

        SetLockedCanvasImmediate(
            locked ? 1f : 0f
        );

        RefreshCardVisual(immediate: true);
    }

    private void SetLockedCanvasImmediate(float alpha)
    {
        if (lockedFadeRoutine != null)
        {
            StopCoroutine(lockedFadeRoutine);
            lockedFadeRoutine = null;
        }

        if (lockedCanvasGroup == null)
            return;

        lockedCanvasGroup.alpha = alpha;

        // The main selection button should continue receiving clicks
        // so it can open the unlock popup.
        lockedCanvasGroup.interactable = false;
        lockedCanvasGroup.blocksRaycasts = false;
    }

    private void AnimateLockedCanvas(float targetAlpha)
    {
        if (lockedCanvasGroup == null)
            return;

        if (lockedFadeRoutine != null)
            StopCoroutine(lockedFadeRoutine);

        lockedFadeRoutine = StartCoroutine(
            AnimateLockedCanvasRoutine(targetAlpha)
        );
    }

    private IEnumerator AnimateLockedCanvasRoutine(
    float targetAlpha)
    {
        float startAlpha = lockedCanvasGroup.alpha;

        if (lockedFadeDuration <= 0f)
        {
            lockedCanvasGroup.alpha = targetAlpha;
            lockedFadeRoutine = null;
            yield break;
        }

        float elapsed = 0f;

        while (elapsed < lockedFadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;

            float normalizedTime = Mathf.Clamp01(
                elapsed / lockedFadeDuration
            );

            float curvedTime = lockedFadeCurve != null
                ? lockedFadeCurve.Evaluate(normalizedTime)
                : normalizedTime;

            lockedCanvasGroup.alpha = Mathf.Lerp(
                startAlpha,
                targetAlpha,
                curvedTime
            );

            yield return null;
        }

        lockedCanvasGroup.alpha = targetAlpha;
        lockedFadeRoutine = null;
    }

    public void SetDisplayOnly(
        bool showFullColor = true,
        bool showLockedOverlay = false)
    {
        if (selectionButton != null)
            selectionButton.interactable = false;

        displayOnly = true;
        forceFullColor = showFullColor;
        isLocked = showLockedOverlay;
        SetCatRevealImmediate(false);
        if (showLockedOverlay)
            revealAnimator?.PlayLockedIdle();
        else
            revealAnimator?.PlayIntro();

        SetLockedCanvasImmediate(
            showLockedOverlay ? 1f : 0f
        );

        RefreshCardVisual(immediate: true);

        if (selectedCanvasGroup != null)
        {
            selectedCanvasGroup.alpha = 0f;
            selectedCanvasGroup.interactable = false;
            selectedCanvasGroup.blocksRaycasts = false;
        }

        if (selectedNumberText != null)
            selectedNumberText.text = string.Empty;
    }

    public void PlayUnlockReveal()
    {
        if (revealAnimator == null)
        {
            Debug.LogWarning(
                $"[{nameof(BallChoiceItemUI)}] " +
                $"Reveal animator is not assigned on {gameObject.name}."
            );

            return;
        }

        revealAnimator.PlayReveal();
    }

    public void Refresh()
    {
        SetAnimalTypeText();
        SetMergeCountText();
    }

    public void SetSelectionState(
        bool isSelected,
        bool selectionLimitReached,
        int selectionNumber)
    {
        bool stateChanged = IsSelected != isSelected;

        IsSelected = isSelected;

        RefreshCardVisual(immediate: false);

        if (selectedNumberText != null)
        {
            selectedNumberText.text = isSelected
                ? selectionNumber.ToString()
                : string.Empty;
        }

        if (stateChanged)
        {
            AnimateSelectedCanvas(
                isSelected ? 1f : 0f
            );
        }
        else if (selectedCanvasGroup != null)
        {
            // Keep alpha synchronized if the order changes
            // without changing this item's selected state.
            selectedCanvasGroup.alpha =
                isSelected ? 1f : 0f;
        }

        bool unavailable =
            selectionLimitReached &&
            !isSelected;

        if (selectionButton != null)
            selectionButton.interactable = true;
    }

    public void SetSelectionStateImmediate(
        bool isSelected,
        bool selectionLimitReached,
        int selectionNumber)
    {
        IsSelected = isSelected;

        RefreshCardVisual(immediate: true);

        SetSelectionNumberImmediate(
            isSelected,
            selectionNumber
        );

        if (selectionButton != null)
            selectionButton.interactable = true;
    }

    private void AnimateSelectedCanvas(float targetAlpha)
    {
        if (selectedCanvasGroup == null)
            return;

        if (selectedFadeRoutine != null)
            StopCoroutine(selectedFadeRoutine);

        selectedFadeRoutine = StartCoroutine(
            AnimateSelectedCanvasRoutine(targetAlpha)
        );
    }

    private IEnumerator AnimateSelectedCanvasRoutine(
        float targetAlpha)
    {
        float startAlpha = selectedCanvasGroup.alpha;

        if (selectedFadeDuration <= 0f)
        {
            selectedCanvasGroup.alpha = targetAlpha;
            selectedFadeRoutine = null;
            yield break;
        }

        float elapsed = 0f;

        while (elapsed < selectedFadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;

            float normalizedTime = Mathf.Clamp01(
                elapsed / selectedFadeDuration
            );

            float curvedTime = selectedFadeCurve != null
                ? selectedFadeCurve.Evaluate(normalizedTime)
                : normalizedTime;

            selectedCanvasGroup.alpha = Mathf.Lerp(
                startAlpha,
                targetAlpha,
                curvedTime
            );

            yield return null;
        }

        selectedCanvasGroup.alpha = targetAlpha;
        selectedFadeRoutine = null;
    }

    private void SetSelectionNumberImmediate(
        bool selected,
        int selectionNumber)
    {
        if (selectedCanvasGroup != null)
        {
            selectedCanvasGroup.alpha =
                selected ? 1f : 0f;

            selectedCanvasGroup.interactable = false;
            selectedCanvasGroup.blocksRaycasts = false;
        }

        if (selectedNumberText != null)
        {
            selectedNumberText.text = selected
                ? selectionNumber.ToString()
                : string.Empty;
        }
    }

    private void HandleButtonPressed()
    {
        PlayUiSfx(SfxCue.ButtonClick);
        Clicked?.Invoke(this);
    }

    private void SetAnimalTypeText()
    {
        if (animalTypeText != null)
            animalTypeText.text = Type.ToString();
    }

    private void SetMergeCountText()
    {
        if (mergeCountText == null)
            return;

        int mergeCount =
            GameInventory.Instance.Get(Type);

        mergeCountText.text =
            mergeCount.ToString();
    }

    private void SetProfileSprite(Sprite sprite)
    {
        if (profileImage == null)
            return;

        profileImage.sprite = sprite;
        profileImage.enabled = sprite != null;
    }

    private void RefreshCardVisual(bool immediate)
    {
        if (selectionVisualController == null)
            return;

        bool showFullColor =
            forceFullColor ||
            isLocked ||
            IsSelected;

        if (immediate)
        {
            selectionVisualController.SetSelectedImmediate(
                showFullColor
            );
        }
        else
        {
            selectionVisualController.SetSelected(
                showFullColor
            );
        }
    }

    public void AE_HideLockedOverlay()
    {
        SetLockedState(
            false,
            immediate: false
        );
    }
}