using System;
using System.Collections;
using Spine.Unity;
using UnityEngine;
using UnityEngine.UI;

// A temporary, reusable presentation. The real card and ownership stay in BallChoiceMenu.
public sealed class BallCardUnlockIntro : MonoBehaviour
{
    [SerializeField] private RectTransform viewport;
    [SerializeField] private Image colorBackground;
    [SerializeField] private SkeletonGraphic spine;
    [SerializeField] private RectTransform spineStage;
    [SerializeField] private RectTransform finalCardFrame;
    [SerializeField] private RectTransform flightHolder;
    [SerializeField] private BallChoiceItemUI heroCardPrefab;
    [SerializeField] private string introAnimation = "cat_hatch_reveal";
    [Header("Hatch Timing")]
    [SerializeField, Range(0.5f, 1.2f)] private float hatchPlaybackSpeed = 0.82f;
    [Tooltip("Egg animation time before the fullscreen colors begin fading in.")]
    [SerializeField, Min(0f)] private float eggFirstDelay = 0.22f;
    [SerializeField, Min(0f)] private float backgroundIn = 0.55f;
    [Tooltip("Begin the glide during the settled tail of the animation, then finish the track while moving.")]
    [SerializeField, Min(0f)] private float glideLeadIn = 0.32f;

    [Header("Flight and Landing")]
    [SerializeField, Min(0f)] private float flightDuration = 1.15f;
    [SerializeField, Range(0f, 0.15f)] private float flightArc = 0.055f;
    [SerializeField, Min(0f)] private float landingBounceDuration = 0.42f;
    [SerializeField, Range(0f, 0.3f)] private float landingBounceScale = 0.16f;
    [SerializeField, Min(0f)] private float landingBounceHeight = 30f;
    [Tooltip("Keep input blocked briefly after the solid card lands.")]
    [SerializeField, Min(0f)] private float landingDuration = 0.12f;
    [SerializeField, Range(0.5f, 1.4f)] private float stageWidthFraction = 1f;

    [Header("Navigation Return")]
    [Tooltip("Seconds relative to first touchdown: 0 = touchdown, negative = earlier during flight, positive = later during the bounce. Clamped to the flight and bounce durations.")]
    [SerializeField] private float navigationReturnOffset = 0f;

    private BallChoiceItemUI hiddenTarget;
    private float savedTargetAlpha = 1f;
    private BallChoiceItemUI flyingCard;

    internal bool IsConfigured => viewport != null && colorBackground != null &&
        spine != null && spineStage != null && finalCardFrame != null &&
        flightHolder != null && heroCardPrefab != null && spine.SkeletonDataAsset != null;

    public IEnumerator Play(BallType type, Sprite profile, BallChoiceItemUI destination,
        IEnumerator closePurchasePanelWhileCovered, Action onNavigationReturn = null)
    {
        // The existing popup may have a menu-only Y offset. The caller compensates it.
        SetBackgroundAlpha(0f);
        Canvas.ForceUpdateCanvases();
        spineStage.localScale = Vector3.one * (viewport.rect.width / 940f * stageWidthFraction);
        spine.Initialize(false);
        var state = spine.AnimationState;
        var animation = spine.SkeletonData?.FindAnimation(introAnimation);
        if (state == null || animation == null)
        {
            Debug.LogWarning("[BallCardUnlockIntro] Missing Spine animation: " + introAnimation);
            yield break;
        }

        // Initialize the first frame before showing the background; no flash of the setup card.
        var track = state.SetAnimation(0, animation, false);
        track.MixDuration = 0f;
        track.TimeScale = 0f;
        spine.Update(0f);
        spine.UpdateMesh();

        // Hide the newly selected live card before revealing the scene. The selection
        // and its layout stay intact, and the card will appear when the flight lands.
        if (destination != null && destination.gameObject.activeInHierarchy)
        {
            hiddenTarget = destination;
            savedTargetAlpha = destination.RevealFlightAlpha;
            destination.SetRevealFlightAlpha(0f);
        }

        // The egg first appears over the still-open purchase popup. Once the
        // fullscreen background is fully opaque, close that popup underneath it.
        track.TimeScale = Mathf.Max(0.01f, hatchPlaybackSpeed);
        while (track.TrackTime < Mathf.Min(eggFirstDelay, animation.Duration) && !track.IsComplete)
            yield return null;
        yield return FadeBackground(0f, 1f, backgroundIn);
        // Spine keeps advancing while the existing purchase Out animation runs.
        // The scene underneath must be ready before the flight reveals it.
        if (closePurchasePanelWhileCovered != null)
            yield return closePurchasePanelWhileCovered;

        // The final pose is already settled in the last part of this authored clip.
        // Use that tail for takeoff instead of holding a motionless full-size card.
        float glideStart = Mathf.Max(0f, animation.Duration - glideLeadIn);
        while (track.TrackTime < glideStart && !track.IsComplete)
            yield return null;

        flyingCard = Instantiate(heroCardPrefab, flightHolder);
        flyingCard.Initialize(type, profile);
        flyingCard.SetDisplayOnly(showFullColor: true, showLockedOverlay: false);
        flyingCard.SetRevealSelectionMarker(BallSelectionManager.Instance != null
            ? BallSelectionManager.Instance.GetSelectionNumber(type) : 0);
        flyingCard.SetRevealFlightAlpha(0f);
        Canvas.ForceUpdateCanvases();
        // Give the existing Intro Animator one evaluation while the Spine tail finishes.
        yield return null;
        Canvas.ForceUpdateCanvases();

        RectTransform visual = flyingCard.RequiredFocusVisual;
        if (visual == null) visual = (RectTransform)flyingCard.transform;
        flightHolder.localScale = Vector3.one;
        flightHolder.anchoredPosition = Vector2.zero;
        Vector2 baseCenter = LocalCenter(visual);
        float baseWidth = Mathf.Max(0.01f, LocalWidth(visual));

        Vector2 startCenter = LocalCenter(finalCardFrame);
        float startScale = LocalWidth(finalCardFrame) / baseWidth;
        SetPose(startCenter, startScale, baseCenter);

        // Align the two visuals, but display only one at a time. Keep the Spine
        // artwork through most of the shrinking flight so the replacement is small
        // and moving; blending differing artwork caused doubled faces and text.
        Vector3 initialSpineScale = spineStage.localScale;
        Vector2 initialSpinePosition = spineStage.anchoredPosition;
        Vector2 markerOffset = startCenter - (Vector2)viewport.InverseTransformPoint(spineStage.position);

        RectTransform targetVisual = destination != null ? destination.RequiredFocusVisual : null;
        if (targetVisual == null && destination != null)
            targetVisual = destination.transform as RectTransform;
        bool hasTarget = targetVisual != null && destination.gameObject.activeInHierarchy;
        Vector2 endCenter = hasTarget ? LocalCenter(targetVisual) : startCenter;
        float endScale = hasTarget ? LocalWidth(targetVisual) / baseWidth : startScale * 0.75f;
        if (hasTarget && hiddenTarget != destination)
        {
            hiddenTarget = destination;
            savedTargetAlpha = destination.RevealFlightAlpha;
            destination.SetRevealFlightAlpha(0f);
        }

        float returnOffset = Mathf.Clamp(navigationReturnOffset, -Mathf.Max(0f, flightDuration),
            hasTarget ? Mathf.Max(0f, landingBounceDuration) : 0f);
        float elapsed = 0f;
        while (elapsed < flightDuration)
        {
            float t = Mathf.Clamp01(elapsed / flightDuration);
            float eased = Mathf.SmoothStep(0f, 1f, t);
            // Re-read the live layout so an orientation/layout update cannot miss the slot.
            if (targetVisual != null && destination != null && destination.gameObject.activeInHierarchy)
            {
                endCenter = LocalCenter(targetVisual);
                endScale = LocalWidth(targetVisual) / baseWidth;
            }
            Vector2 center = Vector2.LerpUnclamped(startCenter, endCenter, eased);
            // Arc has zero velocity at takeoff and touchdown, giving a connected motion.
            center.y += 4f * eased * (1f - eased) * viewport.rect.height * flightArc;
            float launch = Mathf.Clamp01(t / 0.30f);
            float lift = 1f + 0.055f * Mathf.Sin(launch * Mathf.PI);
            float scale = Mathf.LerpUnclamped(startScale, endScale, eased) * lift;
            SetPose(center, scale, baseCenter);

            if (spine.gameObject.activeSelf)
            {
                float factor = scale / Mathf.Max(0.01f, startScale);
                spineStage.localScale = initialSpineScale * factor;
                spineStage.anchoredPosition = initialSpinePosition +
                    center - startCenter + markerOffset * (1f - factor);

                // The replacement happens within a single rendered frame, after the
                // authored track is complete and the card has shrunk substantially.
                // Both versions use the same pose, but never render over each other.
                if (track.IsComplete && t >= 0.68f)
                {
                    spine.gameObject.SetActive(false);
                    flyingCard.SetRevealFlightAlpha(1f);
                }
            }
            SetBackgroundAlpha(1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.82f)));
            TryReturnNavigation(ref onNavigationReturn, elapsed - flightDuration, returnOffset);
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        spine.gameObject.SetActive(false);
        flyingCard.SetRevealFlightAlpha(1f);
        SetPose(endCenter, endScale, baseCenter);
        SetBackgroundAlpha(0f);
        // The real slot has been reached, before any landing squash or bounce.
        TryReturnNavigation(ref onNavigationReturn, 0f, returnOffset);

        // Touch down, squash, spring upward and settle exactly into the real slot.
        // Animate the temporary card, not the real layout/Animator, so no competing
        // scale writer or input can disturb the selected crew card.
        if (hasTarget)
        {
            elapsed = 0f;
            while (elapsed < landingBounceDuration)
            {
                float t = Mathf.Clamp01(elapsed / landingBounceDuration);
                if (targetVisual != null && destination != null && destination.gameObject.activeInHierarchy)
                {
                    endCenter = LocalCenter(targetVisual);
                    endScale = LocalWidth(targetVisual) / baseWidth;
                }

                float spring = BounceShape(t);
                Vector2 squashStretch = new Vector2(
                    1f + spring * landingBounceScale * 0.48f,
                    1f - spring * landingBounceScale);
                Vector2 bounceCenter = endCenter + Vector2.up *
                    Mathf.Max(0f, -spring) * landingBounceHeight;
                SetPose(bounceCenter, squashStretch * endScale, baseCenter);
                TryReturnNavigation(ref onNavigationReturn, elapsed, returnOffset);
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            SetPose(endCenter, endScale, baseCenter);
            TryReturnNavigation(ref onNavigationReturn, landingBounceDuration, returnOffset);
        }

        // At the end of the bounce, replace the temporary card with the real selected
        // card in the same rendered frame. No partial alpha on either card, and no
        // duplicate graphic. The dedicated reveal group must end fully visible.
        flyingCard.SetRevealFlightAlpha(0f);
        if (hiddenTarget != null)
            hiddenTarget.SetRevealFlightAlpha(1f);
        hiddenTarget = null;

        // Preserve the existing short input lock, without fading either card.
        if (landingDuration > 0f)
            yield return new WaitForSecondsRealtime(landingDuration);
    }

    private static void TryReturnNavigation(ref Action callback, float secondsFromTouchdown, float offset)
    {
        if (callback == null || secondsFromTouchdown < offset)
            return;

        Action returnNavigation = callback;
        callback = null; // Only one return trigger, including large frame deltas.
        returnNavigation();
    }

    private Vector2 LocalCenter(RectTransform rect)
        => viewport.InverseTransformPoint(rect.TransformPoint(rect.rect.center));

    private float LocalWidth(RectTransform rect)
    {
        Vector3 left = viewport.InverseTransformPoint(rect.TransformPoint(
            new Vector3(rect.rect.xMin, rect.rect.center.y)));
        Vector3 right = viewport.InverseTransformPoint(rect.TransformPoint(
            new Vector3(rect.rect.xMax, rect.rect.center.y)));
        return Vector2.Distance(left, right);
    }

    private void SetPose(Vector2 center, float scale, Vector2 baseCenter)
        => SetPose(center, Vector2.one * scale, baseCenter);

    private void SetPose(Vector2 center, Vector2 scale, Vector2 baseCenter)
    {
        flightHolder.localScale = new Vector3(scale.x, scale.y, (scale.x + scale.y) * 0.5f);
        flightHolder.anchoredPosition = center - Vector2.Scale(baseCenter, scale);
    }

    private static float BounceShape(float t)
    {
        // Compression, rebound, tiny second compression, neutral.
        if (t < 0.18f) return Mathf.Lerp(0f, 1f, Mathf.SmoothStep(0f, 1f, t / 0.18f));
        if (t < 0.48f) return Mathf.Lerp(1f, -1f, Mathf.SmoothStep(0f, 1f, (t - 0.18f) / 0.30f));
        if (t < 0.75f) return Mathf.Lerp(-1f, 0.26f, Mathf.SmoothStep(0f, 1f, (t - 0.48f) / 0.27f));
        return Mathf.Lerp(0.26f, 0f, Mathf.SmoothStep(0f, 1f, (t - 0.75f) / 0.25f));
    }

    private IEnumerator FadeBackground(float from, float to, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            SetBackgroundAlpha(Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, elapsed / duration)));
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        SetBackgroundAlpha(to);
    }

    private void SetBackgroundAlpha(float value)
    {
        Color c = colorBackground.color; c.a = value; colorBackground.color = c;
    }

    private void RestoreTarget()
    {
        if (hiddenTarget != null) hiddenTarget.SetRevealFlightAlpha(savedTargetAlpha);
        hiddenTarget = null;
    }

    private void OnDisable() => RestoreTarget();
}
