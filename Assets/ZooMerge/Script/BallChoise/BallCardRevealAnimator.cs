using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

[ExecuteAlways]
public class BallCardRevealAnimator : MonoBehaviour
{
    [Header("Animator")]
    [SerializeField] private Animator revealAnimator;
    [SerializeField] private string revealTrigger = "Reveal";

    [Header("Shader Target")]
    [SerializeField] private Graphic targetGraphic;

    [Header("Material")]
    [SerializeField] private Material sourceMaterial;
    [SerializeField] private bool overrideMaterial = true;

    [Header("Shader Property")]
    [SerializeField] private string sweepProperty = "_Sweep01";

    [Header("Animated Value")]
    [Tooltip("Keyframe this value in the Reveal animation.")]
    [Range(0f, 1f)]
    [SerializeField] private float sweep01;

    private static readonly int IntroState =
        Animator.StringToHash("Base Layer.HeroCardRavealAnimation_Intro");
    private static readonly int TutorialState =
        Animator.StringToHash("Base Layer.heroCard_tutorial");
    private static readonly int LockedIdleState =
        Animator.StringToHash("Base Layer.heroCard_locked_Idle");

    [Header("Feature Unlock Bounce")]
    [SerializeField, Min(0f)] private float featureBounceUpDuration = 0.28f;
    [SerializeField, Min(0f)] private float featureBounceSettleDuration = 0.34f;
    [SerializeField, Range(1f, 1.3f)] private float featureBouncePeak = 1.15f;
    [SerializeField, Range(0.9f, 1f)] private float featureBounceUndershoot = 0.98f;
    [SerializeField] private AnimationCurve featureBounceCurve =
        AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    private Coroutine featureBounceRoutine;
    private Vector3 featureBounceBaseScale;
    private Vector3 featureBounceVisualScale;
    private bool featureBounceActive;

    internal float FeatureBounceDuration =>
        featureBounceUpDuration + featureBounceSettleDuration;
    internal bool IsFeatureBouncePlaying => featureBounceActive;

    // Apply the short root-scale pulse after the Animator has evaluated its own clip.
    // Subscribe only for the transition; no always-running animation logic.
    internal bool TryPlayFeatureBounce(Action atPeak)
    {
        if (!Application.isPlaying || !isActiveAndEnabled || revealAnimator == null ||
            !revealAnimator.isActiveAndEnabled || featureBounceActive ||
            FeatureBounceDuration <= 0f)
            return false;

        featureBounceBaseScale = transform.localScale;
        featureBounceVisualScale = featureBounceBaseScale;
        featureBounceActive = true;
        Canvas.willRenderCanvases += ApplyFeatureBounceScale;
        featureBounceRoutine = StartCoroutine(FeatureBounceRoutine(atPeak));
        return true;
    }

    private IEnumerator FeatureBounceRoutine(Action atPeak)
    {
        float start = Time.unscaledTime;
        float up = featureBounceUpDuration;
        float settle = featureBounceSettleDuration;

        // Keep the old state on the way up.
        while (up > 0f && Time.unscaledTime - start < up)
        {
            float t = Mathf.Clamp01((Time.unscaledTime - start) / up);
            SetFeatureBounceScale(Mathf.LerpUnclamped(1f, featureBouncePeak, BounceEase(t)));
            yield return null;
        }

        // Apply the new Animator state at exactly the maximum size.
        SetFeatureBounceScale(featureBouncePeak);
        atPeak?.Invoke();
        if (revealAnimator != null && revealAnimator.isActiveAndEnabled)
            revealAnimator.Update(0f);
        ApplyFeatureBounceScale();
        yield return null;

        // Finish smoothly with a tiny undershoot rather than a hard landing.
        start = Time.unscaledTime;
        const float landingPoint = 0.77f;
        while (settle > 0f && Time.unscaledTime - start < settle)
        {
            float t = Mathf.Clamp01((Time.unscaledTime - start) / settle);
            float factor = t < landingPoint
                ? Mathf.LerpUnclamped(featureBouncePeak, featureBounceUndershoot,
                    BounceEase(t / landingPoint))
                : Mathf.LerpUnclamped(featureBounceUndershoot, 1f,
                    BounceEase((t - landingPoint) / (1f - landingPoint)));
            SetFeatureBounceScale(factor);
            yield return null;
        }

        featureBounceRoutine = null;
        FinishFeatureBounce();
    }

    private float BounceEase(float t) =>
        featureBounceCurve != null ? featureBounceCurve.Evaluate(t) : Mathf.SmoothStep(0f, 1f, t);

    private void SetFeatureBounceScale(float multiplier)
    {
        featureBounceVisualScale = featureBounceBaseScale * multiplier;
        ApplyFeatureBounceScale();
    }

    private void ApplyFeatureBounceScale()
    {
        if (featureBounceActive)
            transform.localScale = featureBounceVisualScale;
    }

    internal void CancelFeatureBounce()
    {
        if (featureBounceRoutine != null)
        {
            StopCoroutine(featureBounceRoutine);
            featureBounceRoutine = null;
        }
        FinishFeatureBounce();
    }

    private void FinishFeatureBounce()
    {
        if (!featureBounceActive)
            return;
        featureBounceActive = false;
        Canvas.willRenderCanvases -= ApplyFeatureBounceScale;
        transform.localScale = featureBounceBaseScale;
    }

    private Material runtimeMaterial;
    private Material originalMaterial;

    public event Action RevealFinished;

    private void Reset()
    {
        if (targetGraphic == null)
            targetGraphic = GetComponent<Graphic>();

        if (revealAnimator == null)
            revealAnimator = GetComponent<Animator>();
    }

    private void OnEnable()
    {
        EnsureMaterialInstance();
        Apply();
    }

    private void OnValidate()
    {
        EnsureMaterialInstance();
        Apply();
    }

    private void Update()
    {
        if (!Application.isPlaying)
            Apply();
    }

    private void OnDidApplyAnimationProperties()
    {
        Apply();
    }

    internal void PlayIntro() => PlayCardState(IntroState);
    internal void PlayTutorial() => PlayCardState(TutorialState);
    internal void PlayLockedIdle() => PlayCardState(LockedIdleState);

    private void PlayCardState(int state)
    {
        if (revealAnimator != null && revealAnimator.isActiveAndEnabled)
            revealAnimator.Play(state, 0, 0f);
    }

    public void PlayReveal()
    {
        EnsureMaterialInstance();
        Apply();

        if (revealAnimator == null ||
            string.IsNullOrEmpty(revealTrigger))
        {
            return;
        }

        revealAnimator.ResetTrigger(revealTrigger);
        revealAnimator.SetTrigger(revealTrigger);
    }

    public void SetSweep(float value)
    {
        sweep01 = Mathf.Clamp01(value);

        EnsureMaterialInstance();
        Apply();
    }

    public void ResetSweep(float value = 0f)
    {
        sweep01 = Mathf.Clamp01(value);

        EnsureMaterialInstance();
        Apply();
    }

    private void EnsureMaterialInstance()
    {
        if (targetGraphic == null)
            return;

        if (originalMaterial == null)
            originalMaterial = targetGraphic.material;

        Material baseMaterial =
            overrideMaterial && sourceMaterial != null
                ? sourceMaterial
                : targetGraphic.material;

        if (baseMaterial == null)
            return;

        if (runtimeMaterial != null &&
            targetGraphic.material == runtimeMaterial)
        {
            return;
        }

        CleanupRuntimeMaterial();

        runtimeMaterial = Instantiate(baseMaterial);
        runtimeMaterial.name =
            $"{baseMaterial.name}_{gameObject.name}_Runtime";

        targetGraphic.material = runtimeMaterial;
        targetGraphic.SetMaterialDirty();
    }

    private void Apply()
    {
        if (targetGraphic == null)
            return;

        Material material = targetGraphic.material;

        if (material == null)
            return;

        if (!material.HasProperty(sweepProperty))
            return;

        material.SetFloat(
            sweepProperty,
            sweep01
        );

        targetGraphic.SetMaterialDirty();
    }

    private void OnDisable()
    {
        CancelFeatureBounce();
        CleanupRuntimeMaterial();
    }

    private void OnDestroy()
    {
        CancelFeatureBounce();
        CleanupRuntimeMaterial();
    }

    private void CleanupRuntimeMaterial()
    {
        if (runtimeMaterial == null)
            return;

        if (targetGraphic != null &&
            targetGraphic.material == runtimeMaterial)
        {
            targetGraphic.material = originalMaterial;
            targetGraphic.SetMaterialDirty();
        }

        if (Application.isPlaying)
            Destroy(runtimeMaterial);
        else
            DestroyImmediate(runtimeMaterial);

        runtimeMaterial = null;
    }

    public void AE_RevealFinished()
    {
        RevealFinished?.Invoke();
    }
}