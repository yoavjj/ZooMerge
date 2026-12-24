using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class TutorialFingerHint : MonoBehaviour, ICanvasRaycastFilter
{
    [Header("Refs")]
    [SerializeField] private RectTransform movementRoot;
    [SerializeField] private RectTransform fingerRoot;
    [SerializeField] private Image fingerImage;
    [SerializeField] private Canvas canvas;

    [Header("Finger Art")]
    [SerializeField] private List<Sprite> fingerArts = new();
    [SerializeField, Min(0)] private int defaultFingerIndex;

    [Header("Horizontal Movement")]
    [SerializeField, Range(0f, 0.45f)]
    private float horizontalInset = 0.12f;

    [SerializeField, Min(0.1f)]
    private float oneWayDuration = 1.1f;

    [SerializeField]
    private AnimationCurve movementCurve =
        AnimationCurve.EaseInOut(
            0f,
            0f,
            1f,
            1f
        );

    [Header("Ball Drop Layout")]
    [SerializeField, Tooltip("Y position of the finger Image RectTransform during the ball-drop swipe, in canvas units.")]
    private float ballDropY = 0f;
    [SerializeField, Min(0f), Tooltip("Image width in canvas units. Zero keeps the authored width.")]
    private float ballDropWidth;
    [SerializeField, Min(0f), Tooltip("Image height in canvas units. Zero keeps the authored height.")]
    private float ballDropHeight;

    [Header("Timed Pointing")]
    [SerializeField, Min(0.1f)] private float pointDuration = 3f;
    [SerializeField] private Vector2 fingertip = new Vector2(0.8f, 0.8f);

    [Tooltip("Moves the entire pointing motion in hint canvas units, relative to the Claim button.")]
    [SerializeField] private Vector2 claimOffset;
    [SerializeField, Min(0f), Tooltip("Image width in canvas units. Zero keeps the authored width.")]
    private float claimWidth = 600f;
    [SerializeField, Min(0f), Tooltip("Image height in canvas units. Zero keeps the authored height.")]
    private float claimHeight = 600f;

    [Header("Required Focus")]
    [SerializeField, Min(0f)] private float requiredFocusWidth = 450f;
    [SerializeField, Min(0f)] private float requiredFocusHeight = 450f;
    [SerializeField] private Vector2 requiredFocusOffset = new Vector2(-45f, -30f);
    [SerializeField, Min(0f)] private float requiredFocusPadding = 0f;
    [SerializeField, Min(0f)] private float requiredFocusFeather = 6f;
    [SerializeField] private int requiredFocusSortingOrder = 1000;
    [SerializeField, Min(0f)] private float requiredFocusFadeInDuration = 0.6f;
    [SerializeField, Min(0f)] private float requiredFingerEntryDelay = 0.10f;
    [SerializeField, Min(0f)] private float requiredFingerFadeInDuration = 0.50f;
    [SerializeField, Range(0f, 1f)] private float requiredFingerStartScale = 0.72f;

    [Header("Required Focus From Above")]
    [SerializeField] private Vector2 requiredFocusAboveOffset = new Vector2(-45f, 30f);
    [SerializeField] private float requiredFocusAboveRotation = -90f;

    [Header("Pointing Spotlight")]
    [SerializeField] private Image pointingSpotlight;
    [SerializeField, Min(0f)] private float spotlightPadding = 22f;

    [Header("Scale In / Out")]
    [SerializeField, Min(0f)]
    private float scaleInDuration = 0.25f;

    [SerializeField, Min(0f)]
    private float scaleOutDuration = 0.18f;

    [SerializeField]
    private AnimationCurve scaleCurve =
        AnimationCurve.EaseInOut(
            0f,
            0f,
            1f,
            1f
        );

    private static readonly int FocusRectId = Shader.PropertyToID("_FocusRect");
    private static readonly int AccentEllipseId = Shader.PropertyToID("_AccentEllipse");
    private static readonly int DimRectId = Shader.PropertyToID("_DimRect");
    private static readonly int FeatherId = Shader.PropertyToID("_Feather");

    private CircleDragInput input;
    private RectTransform spotlightRect;
    private CanvasRenderer spotlightRenderer;
    private Material spotlightMaterial;
    private bool spotlightHasBounds;
    private bool previousSpotlightWasRequired;
    private float authoredSpotlightFeather;
    private Rect previousTargetRect;
    private Rect previousAccentRect;
    private Rect previousSpotlightRect;
    private Matrix4x4 previousTargetMatrix;
    private Matrix4x4 previousAccentMatrix;
    private Matrix4x4 previousSpotlightMatrix;
    private Vector2Int previousSpotlightScreen;

    private Coroutine movementRoutine;
    private Coroutine hideRoutine;

    private Vector3 baseScale;
    private Quaternion baseFingerRotation;
    private bool requiredFocusFromAbove;
    private Vector3 baseLocalPosition;
    private RectTransform fingerImageRect;
    private Vector2 authoredImageSizeDelta;
    private float authoredImageY;

    private float leftX;
    private float rightX;

    private bool isShowing;
    private bool isPointing;
    private bool pointingAtFocus;
    private Image pointingTarget;
    private bool pointingDismissRequested;
    private bool previousRaycastTarget;
    private bool requiredFocusActive;
    private RectTransform requiredFocusTarget;
    private RectTransform requiredFocusVisualTarget;
    private Vector2 requiredFocusVisualOffset;
    private RectTransform requiredFocusAllowedTarget;
    private GameObject requiredFocusModal;
    private bool requiredFocusSuspended;
    private Canvas requiredFocusRootCanvas;
    private int previousFocusSortingOrder;
    private bool previousCullTransparentMesh;
    private Camera requiredFocusCamera;
    private bool previousSpotlightRaycastTarget;
    private int previousFocusSiblingIndex;
    private float requiredFocusInputReadyAt;
    private float previousRequiredFingerAlpha;
    private bool requiredFingerAlphaCaptured;

    public bool IsRequiredFocusActive => requiredFocusActive;
    internal bool IsRequiredFocusReady =>
        requiredFocusActive && !requiredFocusSuspended && Time.unscaledTime >= requiredFocusInputReadyAt;
    public bool IsHintBusy => isShowing || isPointing || standaloneFocus;

    public bool IsClaimPointingAt(Image target) =>
        isPointing && !pointingAtFocus && pointingTarget == target;

    // The same dim Image becomes a click-through spotlight only for mandatory hints.
    public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
    {
        if (!requiredFocusActive)
            return true;

        if (requiredFocusSuspended)
            return false;

        // An explicitly permitted secondary control (e.g. Settings) remains
        // tappable even while the required card is still animating in.
        if (requiredFocusAllowedTarget != null && requiredFocusAllowedTarget.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint(requiredFocusAllowedTarget, screenPoint, requiredFocusCamera))
            return false;

        return !IsRequiredFocusReady || requiredFocusTarget == null ||
               !RectTransformUtility.RectangleContainsScreenPoint(
                   requiredFocusVisualTarget != null ? requiredFocusVisualTarget : requiredFocusTarget,
                   screenPoint, requiredFocusCamera);
    }

    internal bool TryShowRequiredFocus(RectTransform target, Canvas source, float cardTransitionDuration = 0f, RectTransform visualTarget = null, RectTransform allowedTarget = null, bool fromAbove = false, Vector2 visualOffset = default)
    {
        if (IsHintBusy || pointingSpotlight == null ||
            !TryGetPointingCameras(source, out Camera sourceCamera, out _))
            return false;

        requiredFocusVisualTarget = visualTarget != null ? visualTarget : target;
        requiredFocusVisualOffset = visualOffset;
        if (!TryShowFocusInternal(target, source, 0f, true))
        {
            requiredFocusVisualTarget = null;
            requiredFocusVisualOffset = Vector2.zero;
            return false;
        }

        requiredFocusTarget = target;
        requiredFocusAllowedTarget = allowedTarget;
        requiredFocusCamera = sourceCamera;
        previousSpotlightRaycastTarget = pointingSpotlight.raycastTarget;
        requiredFocusActive = true;
        requiredFocusFromAbove = fromAbove;
        previousFocusSiblingIndex = transform.GetSiblingIndex();
        transform.SetAsLastSibling();

        // Override-sorting popup button canvases can otherwise outrank the HUD raycaster.
        // Lift the existing overlay for this mandatory hint only, then restore it.
        requiredFocusRootCanvas = canvas.rootCanvas;
        previousFocusSortingOrder = requiredFocusRootCanvas.sortingOrder;
        requiredFocusRootCanvas.sortingOrder = Mathf.Max(previousFocusSortingOrder, requiredFocusSortingOrder);
        previousCullTransparentMesh = spotlightRenderer.cullTransparentMesh;
        spotlightRenderer.cullTransparentMesh = false;
        pointingSpotlight.raycastTarget = true;
        requiredFocusInputReadyAt = Time.unscaledTime + Mathf.Max(
            Mathf.Max(requiredFocusFadeInDuration, requiredFingerEntryDelay + requiredFingerFadeInDuration),
            cardTransitionDuration + 0.05f);

        if (!TryPointAtFocus(target, source, requiredFocusWidth, requiredFocusHeight,
                default, fromAbove ? requiredFocusAboveOffset : requiredFocusOffset))
        {
            HideFocus();
            return false;
        }

        return true;
    }

    internal void SuspendRequiredFocusForModal(GameObject modal)
    {
        if (!requiredFocusActive || modal == null || requiredFocusSuspended)
            return;

        // Keep the mandatory flow active, but let the existing modal handle input.
        requiredFocusModal = modal;
        requiredFocusSuspended = true;
        if (requiredFocusRootCanvas != null)
            requiredFocusRootCanvas.sortingOrder = previousFocusSortingOrder;
        pointingSpotlight.raycastTarget = false;
        spotlightRenderer.SetAlpha(0f);
        fingerImage.canvasRenderer.SetAlpha(0f);
    }

    private void ResumeRequiredFocusAfterModal()
    {
        requiredFocusModal = null;
        requiredFocusSuspended = false;
        if (requiredFocusRootCanvas != null)
            requiredFocusRootCanvas.sortingOrder = Mathf.Max(previousFocusSortingOrder, requiredFocusSortingOrder);
        pointingSpotlight.raycastTarget = true;
        requiredFocusInputReadyAt = Time.unscaledTime +
            Mathf.Max(requiredFocusFadeInDuration, requiredFingerEntryDelay + requiredFingerFadeInDuration);
    }

    internal bool IsRequiredFocusFor(RectTransform target) =>
        requiredFocusActive && requiredFocusTarget == target;

    internal void HideRequiredFocus(RectTransform target)
    {
        if (IsRequiredFocusFor(target))
            HideFocus();
    }

    internal void DismissRequiredFocus(RectTransform target)
    {
        if (IsRequiredFocusFor(target))
            pointingDismissRequested = true;
    }

    private void ReleaseRequiredFocus()
    {
        if (!requiredFocusActive)
            return;

        requiredFocusActive = false;
        requiredFocusFromAbove = false;
        requiredFocusTarget = null;
        requiredFocusVisualTarget = null;
        requiredFocusVisualOffset = Vector2.zero;
        requiredFocusAllowedTarget = null;
        requiredFocusModal = null;
        requiredFocusSuspended = false;
        requiredFocusCamera = null;
        if (requiredFocusRootCanvas != null)
            requiredFocusRootCanvas.sortingOrder = previousFocusSortingOrder;
        requiredFocusRootCanvas = null;
        if (spotlightRenderer != null)
            spotlightRenderer.cullTransparentMesh = previousCullTransparentMesh;
        transform.SetSiblingIndex(previousFocusSiblingIndex);
        if (pointingSpotlight != null)
            pointingSpotlight.raycastTarget = previousSpotlightRaycastTarget;
    }

    public void StopClaimPointing()
    {
        if (isPointing && !pointingAtFocus)
            StopPointing();
    }

    public bool IsVisible =>
    fingerRoot != null &&
    fingerRoot.gameObject.activeSelf;

    private void Awake()
    {
        if (fingerRoot == null)
            return;

        baseScale = fingerRoot.localScale;
        baseFingerRotation = fingerRoot.localRotation;
        baseLocalPosition = fingerRoot.localPosition;

        if (fingerImage != null)
        {
            fingerImageRect = fingerImage.rectTransform;
            authoredImageSizeDelta = fingerImageRect.sizeDelta;
            authoredImageY = fingerImageRect.anchoredPosition.y;
        }

        fingerRoot.gameObject.SetActive(false);

        if (pointingSpotlight != null)
        {
            spotlightRect = pointingSpotlight.rectTransform;
            spotlightRenderer = pointingSpotlight.canvasRenderer;
            pointingSpotlight.gameObject.SetActive(false);
        }
    }

    private void OnDisable()
    {
        HideFocus();
        StopPointing();
        UnsubscribeFromInput();
    }

    private void OnDestroy()
    {
        if (spotlightMaterial != null)
            Destroy(spotlightMaterial);
    }

    public void Play()
    {
        Play(
            CircleDragInput.Instance,
            defaultFingerIndex
        );
    }

    public void Play(
        CircleDragInput dragInput,
        int fingerIndex)
    {
        if (requiredFocusActive)
            return;

        if (fingerRoot == null ||
            fingerImage == null ||
            movementRoot == null ||
            dragInput == null)
        {
            Debug.LogWarning(
                "[TutorialFingerHint] Missing required reference."
            );

            return;
        }

        StopPointing();
        StopRoutines();
        UnsubscribeFromInput();

        input = dragInput;

        ApplyFingerArt(
            fingerIndex
        );

        if (!CalculateMovementBounds())
        {
            Debug.LogWarning(
                "[TutorialFingerHint] Could not calculate movement bounds."
            );

            return;
        }

        ApplyImageLayout(ballDropWidth, ballDropHeight, ballDropY);

        input.ValidPointerDown +=
            HandleValidPointerDown;

        isShowing = true;

        fingerRoot.gameObject.SetActive(true);

        Vector3 position =
            baseLocalPosition;

        position.x = leftX;

        fingerRoot.localPosition =
            position;

        fingerRoot.localScale =
            Vector3.zero;

        movementRoutine =
            StartCoroutine(
                MovementRoutine()
            );
    }

    public void PointAt(Image target, RectTransform spotlightAccent = null)
    {
        if (requiredFocusActive || !isActiveAndEnabled || target == null || !target.isActiveAndEnabled ||
            movementRoot == null || fingerRoot == null || fingerImage == null || canvas == null)
            return;

        Canvas targetCanvas = target.canvas;
        if (targetCanvas == null)
            return;

        if (!TryGetPointingCameras(targetCanvas, out Camera sourceCamera, out Camera hintCamera))
            return;

        HideFocus();
        HideImmediate();
        Vector3 tipOffset = BeginPointing(claimWidth, claimHeight);
        pointingTarget = target;
        CoinCooldownWidget.ClaimAccepted += HandleClaimAccepted;
        movementRoutine = StartCoroutine(PointRoutine(target.rectTransform, spotlightAccent, sourceCamera, hintCamera,
            tipOffset, Mathf.Max(0.1f, pointDuration), default, claimOffset));
    }

    internal bool TryPointAtFocus(RectTransform target, Canvas source, float width, float height, Vector2 waveFootprint, Vector2? offset = null)
    {
        if (!standaloneFocus || !isActiveAndEnabled || isPointing || isShowing || target == null ||
            !target.gameObject.activeInHierarchy || movementRoot == null || fingerRoot == null || fingerImage == null ||
            !TryGetPointingCameras(source, out Camera sourceCamera, out Camera hintCamera))
            return false;

        pointingAtFocus = true;
        Vector3 tipOffset = BeginPointing(width, height);
        movementRoutine = StartCoroutine(PointRoutine(target, null, sourceCamera, hintCamera, tipOffset,
            float.PositiveInfinity, waveFootprint, offset ?? claimOffset));
        return true;
    }

    private Vector3 BeginPointing(float width, float height)
    {
        ApplyFingerArt(defaultFingerIndex);
        ApplyImageLayout(width, height, authoredImageY);

        fingerRoot.localRotation = requiredFocusFromAbove
            ? baseFingerRotation * Quaternion.Euler(0f, 0f, requiredFocusAboveRotation)
            : baseFingerRotation;
        fingerRoot.localScale = baseScale;
        Vector3 tipOffset = GetFingertipOffset();
        fingerRoot.localScale = Vector3.zero;
        previousRaycastTarget = fingerImage.raycastTarget;
        fingerImage.raycastTarget = false;
        isPointing = true;
        pointingDismissRequested = false;
        fingerRoot.gameObject.SetActive(true);
        if (requiredFocusActive)
        {
            previousRequiredFingerAlpha = fingerImage.canvasRenderer.GetAlpha();
            requiredFingerAlphaCaptured = true;
            fingerImage.canvasRenderer.SetAlpha(0f);
        }
        return tipOffset;
    }

    private bool TryGetPointingCameras(Canvas source, out Camera sourceCamera, out Camera hintCamera)
    {
        sourceCamera = null;
        hintCamera = null;
        if (source == null || canvas == null)
            return false;

        Canvas sourceCanvas = source.rootCanvas;
        Canvas hintCanvas = canvas.rootCanvas;
        sourceCamera = sourceCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : sourceCanvas.worldCamera;
        hintCamera = hintCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : hintCanvas.worldCamera;
        return (sourceCanvas.renderMode != RenderMode.ScreenSpaceCamera || sourceCamera != null) &&
               (hintCanvas.renderMode != RenderMode.ScreenSpaceCamera || hintCamera != null);
    }

    private bool standaloneFocus;

    public bool TryShowFocus(RectTransform target, Canvas source) =>
        TryShowFocusInternal(target, source, 1f);

    private bool TryShowFocusInternal(RectTransform target, Canvas source, float initialVisibility, bool required = false)
    {
        if (requiredFocusActive || !isActiveAndEnabled || (isPointing && !pointingAtFocus) || isShowing || target == null ||
            !target.gameObject.activeInHierarchy ||
            !TryGetPointingCameras(source, out Camera sourceCamera, out Camera hintCamera))
            return false;

        RectTransform boundsTarget = required && requiredFocusVisualTarget != null
            ? requiredFocusVisualTarget : target;
        UpdateSpotlight(boundsTarget, boundsTarget.rect, null, sourceCamera, hintCamera, initialVisibility, required);
        standaloneFocus = spotlightHasBounds;
        return standaloneFocus;
    }

    public void HideFocus()
    {
        ReleaseRequiredFocus();
        if (pointingAtFocus)
            StopPointing();

        if (!standaloneFocus)
            return;

        standaloneFocus = false;
        DisableSpotlight();
    }

    public void StopPointing()
    {
        if (isPointing)
            HideImmediate();
    }

    private void HandleClaimAccepted(Image target)
    {
        if (target == pointingTarget)
            pointingDismissRequested = true;
    }

    private void ApplyImageLayout(float width, float height, float y)
    {
        Vector2 sizeDelta = authoredImageSizeDelta;
        Vector2 stretch = fingerImageRect.rect.size - fingerImageRect.sizeDelta;
        if (width > 0f)
            sizeDelta.x = width - stretch.x;
        if (height > 0f)
            sizeDelta.y = height - stretch.y;

        if (fingerImageRect.sizeDelta != sizeDelta)
            fingerImageRect.sizeDelta = sizeDelta;

        Vector2 position = fingerImageRect.anchoredPosition;
        if (position.y != y)
        {
            position.y = y;
            fingerImageRect.anchoredPosition = position;
        }
    }

    private Vector3 GetFingertipOffset()
    {
        RectTransform imageRect = fingerImage.rectTransform;
        Rect rect = fingerImage.GetPixelAdjustedRect();
        Sprite sprite = fingerImage.overrideSprite;
        if (fingerImage.preserveAspect && sprite != null && rect.width > 0f && rect.height > 0f)
        {
            float aspect = sprite.rect.width / sprite.rect.height;
            Vector2 size = rect.width / rect.height > aspect
                ? new Vector2(rect.height * aspect, rect.height)
                : new Vector2(rect.width, rect.width / aspect);
            rect.position += Vector2.Scale(rect.size - size, imageRect.pivot);
            rect.size = size;
        }

        Vector3 tip = imageRect.TransformPoint(new Vector3(
            rect.xMin + rect.width * fingertip.x, rect.yMin + rect.height * fingertip.y, 0f));
        return fingerRoot.InverseTransformPoint(tip);
    }

    private IEnumerator PointRoutine(RectTransform target, RectTransform spotlightAccent, Camera sourceCamera, Camera hintCamera, Vector3 tipOffset, float duration, Vector2 waveFootprint, Vector2 offset)
    {
        bool drivesSpotlight = !pointingAtFocus;
        bool required = requiredFocusActive;
        float start = Time.unscaledTime;
        while (!pointingDismissRequested && target != null && target.gameObject.activeInHierarchy)
        {
            if (required && requiredFocusSuspended)
            {
                if (requiredFocusModal != null)
                {
                    yield return null;
                    continue;
                }

                ResumeRequiredFocusAfterModal();
                start = Time.unscaledTime;
            }

            float elapsed = Time.unscaledTime - start;
            if (elapsed >= duration)
                break;

            // Move the fingertip up and right into the lower-left of the target.
            Rect rect = target.rect;
            float waveTime = required
                ? Mathf.Max(0f, elapsed - requiredFingerEntryDelay - requiredFingerFadeInDuration)
                : elapsed;
            float phase = Mathf.PingPong(waveTime * 2f / Mathf.Max(0.1f, oneWayDuration), 1f);
            float reach = movementCurve != null ? movementCurve.Evaluate(phase) : phase;
            Vector2 reachSize = waveFootprint == Vector2.zero ? rect.size : waveFootprint;
            Vector3 targetPoint = target.TransformPoint(new Vector3(
                rect.xMin + reachSize.x * Mathf.Lerp(-0.16f, 0.18f, reach),
                required && requiredFocusFromAbove
                    ? rect.yMax - reachSize.y * Mathf.Lerp(0.02f, 0.36f, reach)
                    : rect.yMin + reachSize.y * Mathf.Lerp(0.02f, 0.36f, reach), 0f));
            Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(sourceCamera, targetPoint);

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(movementRoot, screenPoint, hintCamera, out Vector2 position))
            {
                float t = scaleInDuration > 0f ? Mathf.Clamp01(elapsed / scaleInDuration) : 1f;
                float visibility = t < 1f && scaleCurve != null ? scaleCurve.Evaluate(t) : t;
                float spotlightVisibility = drivesSpotlight ? visibility : 1f;

                if (required)
                {
                    float dimT = requiredFocusFadeInDuration > 0f
                        ? Mathf.Clamp01(elapsed / requiredFocusFadeInDuration) : 1f;
                    spotlightVisibility = Mathf.SmoothStep(0f, 1f, dimT);
                    float fingerT = requiredFingerFadeInDuration > 0f
                        ? Mathf.Clamp01((elapsed - requiredFingerEntryDelay) / requiredFingerFadeInDuration)
                        : (elapsed >= requiredFingerEntryDelay ? 1f : 0f);
                    float fingerEase = Mathf.SmoothStep(0f, 1f, fingerT);
                    visibility = Mathf.Lerp(requiredFingerStartScale, 1f, fingerEase);
                    float fingerAlpha = previousRequiredFingerAlpha * fingerEase;
                    if (fingerImage.canvasRenderer.GetAlpha() != fingerAlpha)
                        fingerImage.canvasRenderer.SetAlpha(fingerAlpha);
                }

                fingerRoot.localScale = baseScale * visibility;
                if (drivesSpotlight || standaloneFocus)
                {
                    RectTransform boundsTarget = required && requiredFocusVisualTarget != null
                        ? requiredFocusVisualTarget : target;
                    UpdateSpotlight(boundsTarget, boundsTarget.rect, spotlightAccent, sourceCamera, hintCamera, spotlightVisibility, required);
                }
                Vector3 tipInParent = movementRoot.InverseTransformVector(fingerRoot.TransformVector(tipOffset));
                position += offset;
                fingerRoot.localPosition = new Vector3(position.x - tipInParent.x, position.y - tipInParent.y, baseLocalPosition.z);
            }
            else
            {
                fingerRoot.localScale = Vector3.zero;
                if (drivesSpotlight && spotlightHasBounds)
                    spotlightRenderer.SetAlpha(0f);
            }

            yield return null;
        }

        // An accepted claim can hide its button before the next frame. Still play the exit.
        if ((required && pointingDismissRequested) ||
            (drivesSpotlight && (pointingDismissRequested || (target != null && target.gameObject.activeInHierarchy))))
            yield return HideRoutine();
        else
        {
            fingerRoot.localScale = Vector3.zero;
            fingerRoot.gameObject.SetActive(false);
        }

        EndPointing();
        movementRoutine = null;
    }

    private void UpdateSpotlight(RectTransform target, Rect targetRect, RectTransform accent, Camera sourceCamera, Camera hintCamera, float visibility, bool required = false)
    {
        if (spotlightRect == null)
            return;

        // Optional local-space visual adjustment; the required button's input bounds stay unchanged.
        if (required)
            targetRect.position += requiredFocusVisualOffset;

        Rect dimRect = spotlightRect.rect;
        Matrix4x4 targetMatrix = target.localToWorldMatrix;
        Matrix4x4 dimMatrix = spotlightRect.localToWorldMatrix;
        var screen = new Vector2Int(Screen.width, Screen.height);
        bool hasAccent = accent != null && accent.gameObject.activeInHierarchy;
        Rect accentRect = hasAccent ? accent.rect : default;
        Matrix4x4 accentMatrix = hasAccent ? accent.localToWorldMatrix : default;

        if (!spotlightHasBounds || required != previousSpotlightWasRequired || targetRect != previousTargetRect || dimRect != previousSpotlightRect ||
            targetMatrix != previousTargetMatrix || dimMatrix != previousSpotlightMatrix || screen != previousSpotlightScreen ||
            accentRect != previousAccentRect || accentMatrix != previousAccentMatrix)
        {
            float padding = required ? requiredFocusPadding : spotlightPadding;
            if (!TryProjectSpotlightBounds(targetRect, targetMatrix, sourceCamera, hintCamera, padding, out Vector4 focusBounds))
            {
                DisableSpotlight();
                return;
            }

            Vector4 accentBounds = Vector4.zero;
            if (hasAccent)
                TryProjectSpotlightBounds(accentRect, accentMatrix, sourceCamera, hintCamera, padding, out accentBounds);

            if (spotlightMaterial == null)
            {
                spotlightMaterial = new Material(pointingSpotlight.material);
                authoredSpotlightFeather = spotlightMaterial.GetFloat(FeatherId);
                pointingSpotlight.material = spotlightMaterial;
            }

            spotlightMaterial.SetFloat(FeatherId, required ? requiredFocusFeather : authoredSpotlightFeather);
            spotlightMaterial.SetVector(FocusRectId, focusBounds);
            previousSpotlightWasRequired = required;
            spotlightMaterial.SetVector(AccentEllipseId, accentBounds);
            spotlightMaterial.SetVector(DimRectId, new Vector4(dimRect.xMin, dimRect.yMin, dimRect.width, dimRect.height));

            previousTargetRect = targetRect;
            previousAccentRect = accentRect;
            previousSpotlightRect = dimRect;
            previousTargetMatrix = targetMatrix;
            previousAccentMatrix = accentMatrix;
            previousSpotlightMatrix = dimMatrix;
            previousSpotlightScreen = screen;
            if (!spotlightHasBounds)
            {
                spotlightHasBounds = true;
                pointingSpotlight.gameObject.SetActive(true);
            }
        }

        float alpha = Mathf.Clamp01(visibility);
        if (spotlightRenderer.GetAlpha() != alpha)
            spotlightRenderer.SetAlpha(alpha);
    }

    private bool TryProjectSpotlightBounds(Rect rect, Matrix4x4 matrix, Camera sourceCamera, Camera hintCamera, float padding, out Vector4 bounds)
    {
        bounds = Vector4.zero;
        if (rect.width <= 0f || rect.height <= 0f)
            return false;

        Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        for (int i = 0; i < 4; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? rect.xMin : rect.xMax, (i & 2) == 0 ? rect.yMin : rect.yMax, 0f);
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(sourceCamera, matrix.MultiplyPoint3x4(corner));
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(spotlightRect, screen, hintCamera, out Vector2 local))
                return false;

            min = Vector2.Min(min, local);
            max = Vector2.Max(max, local);
        }

        Vector2 center = (min + max) * 0.5f;
        Vector2 halfSize = (max - min) * 0.5f + Vector2.one * padding;
        bounds = new Vector4(center.x, center.y, halfSize.x, halfSize.y);
        return true;
    }

    private void DisableSpotlight()
    {
        if (!spotlightHasBounds)
            return;

        spotlightHasBounds = false;
        pointingSpotlight.gameObject.SetActive(false);
    }

    private void EndPointing()
    {
        if (!isPointing)
            return;

        isPointing = false;
        if (requiredFocusActive)
        {
            ReleaseRequiredFocus();
            standaloneFocus = false;
            DisableSpotlight();
        }

        if (!pointingAtFocus)
        {
            CoinCooldownWidget.ClaimAccepted -= HandleClaimAccepted;
            DisableSpotlight();
        }

        if (requiredFingerAlphaCaptured)
        {
            requiredFingerAlphaCaptured = false;
            if (fingerImage != null)
                fingerImage.canvasRenderer.SetAlpha(previousRequiredFingerAlpha);
        }

        pointingAtFocus = false;
        fingerRoot.localRotation = baseFingerRotation;
        pointingTarget = null;
        pointingDismissRequested = false;
        fingerImage.raycastTarget = previousRaycastTarget;
    }

    public void HideImmediate()
    {
        isShowing = false;
        EndPointing();

        StopRoutines();
        UnsubscribeFromInput();

        if (fingerRoot != null)
        {
            fingerRoot.localScale =
                Vector3.zero;

            fingerRoot.gameObject.SetActive(false);
        }
    }

    private void HandleValidPointerDown()
    {
        if (!isShowing)
            return;

        isShowing = false;

        UnsubscribeFromInput();

        if (movementRoutine != null)
        {
            StopCoroutine(
                movementRoutine
            );

            movementRoutine = null;
        }

        hideRoutine =
            StartCoroutine(
                HideRoutine()
            );
    }

    private IEnumerator MovementRoutine()
    {
        // --------------------------------
        // SCALE IN
        // --------------------------------

        float elapsed = 0f;

        while (elapsed < scaleInDuration)
        {
            elapsed += Time.unscaledDeltaTime;

            float normalized =
                scaleInDuration <= 0f
                    ? 1f
                    : Mathf.Clamp01(
                        elapsed /
                        scaleInDuration
                    );

            float t =
                scaleCurve != null
                    ? scaleCurve.Evaluate(
                        normalized
                    )
                    : normalized;

            fingerRoot.localScale =
                Vector3.LerpUnclamped(
                    Vector3.zero,
                    baseScale,
                    t
                );

            yield return null;
        }

        fingerRoot.localScale =
            baseScale;

        // --------------------------------
        // LEFT <-> RIGHT LOOP
        // --------------------------------

        elapsed = 0f;

        while (isShowing)
        {
            elapsed +=
                Time.unscaledDeltaTime;

            float normalized =
                Mathf.PingPong(
                    elapsed /
                    Mathf.Max(
                        0.01f,
                        oneWayDuration
                    ),
                    1f
                );

            float t =
                movementCurve != null
                    ? movementCurve.Evaluate(
                        normalized
                    )
                    : normalized;

            Vector3 position =
                baseLocalPosition;

            position.x =
                Mathf.LerpUnclamped(
                    leftX,
                    rightX,
                    t
                );

            fingerRoot.localPosition =
                position;

            yield return null;
        }

        movementRoutine = null;
    }

    private IEnumerator HideRoutine()
    {
        Vector3 startScale =
            fingerRoot.localScale;
        float startDimAlpha = spotlightHasBounds ? spotlightRenderer.GetAlpha() : 0f;

        float elapsed = 0f;

        while (elapsed < scaleOutDuration)
        {
            elapsed += Time.unscaledDeltaTime;

            float normalized =
                scaleOutDuration <= 0f
                    ? 1f
                    : Mathf.Clamp01(
                        elapsed /
                        scaleOutDuration
                    );

            float t =
                scaleCurve != null
                    ? scaleCurve.Evaluate(
                        normalized
                    )
                    : normalized;

            fingerRoot.localScale =
                Vector3.LerpUnclamped(
                    startScale,
                    Vector3.zero,
                    t
                );

            if (spotlightHasBounds)
                spotlightRenderer.SetAlpha(startDimAlpha * (1f - Mathf.Clamp01(t)));

            yield return null;
        }

        fingerRoot.localScale =
            Vector3.zero;

        fingerRoot.gameObject.SetActive(
            false
        );

        hideRoutine = null;
    }

    private bool CalculateMovementBounds()
    {
        if (input == null)
            return false;

        if (!input.TryGetHorizontalScreenBounds(
                out float leftScreenX,
                out float rightScreenX))
        {
            return false;
        }

        float width =
            rightScreenX -
            leftScreenX;

        float inset =
            width *
            horizontalInset;

        leftScreenX += inset;
        rightScreenX -= inset;

        if (!TryScreenXToLocalX(
                leftScreenX,
                out leftX))
        {
            return false;
        }

        if (!TryScreenXToLocalX(
                rightScreenX,
                out rightX))
        {
            return false;
        }

        return true;
    }

    private bool TryScreenXToLocalX(
        float screenX,
        out float localX)
    {
        localX = 0f;

        Camera uiCamera = null;

        if (canvas != null &&
            canvas.renderMode !=
            RenderMode.ScreenSpaceOverlay)
        {
            uiCamera =
                canvas.worldCamera;
        }

        bool success =
            RectTransformUtility
                .ScreenPointToLocalPointInRectangle(
                    movementRoot,
                    new Vector2(
                        screenX,
                        Screen.height * 0.5f
                    ),
                    uiCamera,
                    out Vector2 localPoint
                );

        if (!success)
            return false;

        localX = localPoint.x;

        return true;
    }

    private void ApplyFingerArt(
        int fingerIndex)
    {
        if (fingerArts == null ||
            fingerArts.Count == 0)
        {
            return;
        }

        int index =
            Mathf.Clamp(
                fingerIndex,
                0,
                fingerArts.Count - 1
            );

        Sprite sprite =
            fingerArts[index];

        if (sprite != null)
            fingerImage.sprite = sprite;
    }

    private void StopRoutines()
    {
        if (movementRoutine != null)
        {
            StopCoroutine(
                movementRoutine
            );

            movementRoutine = null;
        }

        if (hideRoutine != null)
        {
            StopCoroutine(
                hideRoutine
            );

            hideRoutine = null;
        }
    }

    private void UnsubscribeFromInput()
    {
        if (input == null)
            return;

        input.ValidPointerDown -=
            HandleValidPointerDown;

        input = null;
    }
}