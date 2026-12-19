using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class TutorialFingerHint : MonoBehaviour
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

    private CircleDragInput input;

    private Coroutine movementRoutine;
    private Coroutine hideRoutine;

    private Vector3 baseScale;
    private Vector3 baseLocalPosition;
    private RectTransform fingerImageRect;
    private Vector2 authoredImageSizeDelta;
    private float authoredImageY;

    private float leftX;
    private float rightX;

    private bool isShowing;
    private bool isPointing;
    private bool previousRaycastTarget;

    public bool IsVisible =>
    fingerRoot != null &&
    fingerRoot.gameObject.activeSelf;

    private void Awake()
    {
        if (fingerRoot == null)
            return;

        baseScale = fingerRoot.localScale;
        baseLocalPosition = fingerRoot.localPosition;

        if (fingerImage != null)
        {
            fingerImageRect = fingerImage.rectTransform;
            authoredImageSizeDelta = fingerImageRect.sizeDelta;
            authoredImageY = fingerImageRect.anchoredPosition.y;
        }

        fingerRoot.gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        UnsubscribeFromInput();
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

    public void PointAt(Image target)
    {
        if (!isActiveAndEnabled || target == null || !target.isActiveAndEnabled ||
            movementRoot == null || fingerRoot == null || fingerImage == null || canvas == null)
            return;

        Canvas targetCanvas = target.canvas;
        if (targetCanvas == null)
            return;

        Canvas sourceCanvas = targetCanvas.rootCanvas;
        Canvas hintCanvas = canvas.rootCanvas;
        Camera sourceCamera = sourceCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : sourceCanvas.worldCamera;
        Camera hintCamera = hintCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : hintCanvas.worldCamera;
        if ((sourceCanvas.renderMode == RenderMode.ScreenSpaceCamera && sourceCamera == null) ||
            (hintCanvas.renderMode == RenderMode.ScreenSpaceCamera && hintCamera == null))
            return;

        HideImmediate();
        ApplyFingerArt(defaultFingerIndex);
        ApplyImageLayout(claimWidth, claimHeight, authoredImageY);

        fingerRoot.localScale = baseScale;
        Vector3 tipOffset = GetFingertipOffset();
        fingerRoot.localScale = Vector3.zero;
        previousRaycastTarget = fingerImage.raycastTarget;
        fingerImage.raycastTarget = false;
        isPointing = true;
        fingerRoot.gameObject.SetActive(true);
        movementRoutine = StartCoroutine(PointRoutine(target.rectTransform, sourceCamera, hintCamera, tipOffset, Mathf.Max(0.1f, pointDuration)));
    }

    public void StopPointing()
    {
        if (isPointing)
            HideImmediate();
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

    private IEnumerator PointRoutine(RectTransform target, Camera sourceCamera, Camera hintCamera, Vector3 tipOffset, float duration)
    {
        float start = Time.unscaledTime;
        while (target != null && target.gameObject.activeInHierarchy)
        {
            float elapsed = Time.unscaledTime - start;
            if (elapsed >= duration)
                break;

            // Move the fingertip up and right into the lower-left of the target.
            Rect rect = target.rect;
            float phase = Mathf.PingPong(elapsed * 2f / Mathf.Max(0.1f, oneWayDuration), 1f);
            float reach = movementCurve != null ? movementCurve.Evaluate(phase) : phase;
            Vector3 targetPoint = target.TransformPoint(new Vector3(
                rect.xMin + rect.width * Mathf.Lerp(-0.16f, 0.18f, reach),
                rect.yMin + rect.height * Mathf.Lerp(0.02f, 0.36f, reach), 0f));
            Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(sourceCamera, targetPoint);

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(movementRoot, screenPoint, hintCamera, out Vector2 position))
            {
                float t = scaleInDuration > 0f ? Mathf.Clamp01(elapsed / scaleInDuration) : 1f;
                fingerRoot.localScale = baseScale * (t < 1f && scaleCurve != null ? scaleCurve.Evaluate(t) : t);
                Vector3 tipInParent = movementRoot.InverseTransformVector(fingerRoot.TransformVector(tipOffset));
                position += claimOffset;
                fingerRoot.localPosition = new Vector3(position.x - tipInParent.x, position.y - tipInParent.y, baseLocalPosition.z);
            }
            else
            {
                fingerRoot.localScale = Vector3.zero;
            }

            yield return null;
        }

        if (target != null && target.gameObject.activeInHierarchy)
            yield return HideRoutine();
        else
        {
            fingerRoot.localScale = Vector3.zero;
            fingerRoot.gameObject.SetActive(false);
        }

        EndPointing();
        movementRoutine = null;
    }

    private void EndPointing()
    {
        if (!isPointing)
            return;

        isPointing = false;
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