using UnityEngine;
using UnityEngine.UI;

[ExecuteAlways]
public class WinTutorialRevealAnimator :
    MonoBehaviour
{
    // ============================================================
    // RAINBOW
    // ============================================================

    [Header("Rainbow Target")]
    [SerializeField]
    private Image rainbowImage;

    [Header("Rainbow Material")]
    [SerializeField]
    private Material rainbowSourceMaterial;

    [Header("Rainbow Shader")]
    [SerializeField]
    private string rainbowRevealProperty =
        "_Reveal";

    [Header("Rainbow Reveal - Keyframe This")]
    [Range(0f, 1f)]
    [SerializeField]
    private float rainbowReveal;

    // ============================================================
    // TRANSITION
    // ============================================================

    [Header("Transition Target")]
    [SerializeField]
    private Image transitionImage;

    [Header("Transition Material")]
    [SerializeField]
    private Material transitionSourceMaterial;

    [Header("Transition Shader")]
    [SerializeField]
    private string transitionRevealInProperty =
        "_Reveal";

    [SerializeField]
    private string transitionRevealOutProperty =
        "_OutReveal";

    [Header("Transition Reveal In - Keyframe This")]
    [Range(0f, 1f)]
    [SerializeField]
    private float transitionRevealIn;

    [Header("Transition Reveal Out - Keyframe This")]
    [Range(0f, 1f)]
    [SerializeField]
    private float transitionRevealOut;

    // ============================================================
    // ANIMATOR
    // ============================================================

    [Header("Animator")]
    [SerializeField]
    private Animator animator;

    [SerializeField]
    private string revealTrigger =
        "Reveal";

    // ============================================================
    // RUNTIME MATERIALS
    // ============================================================

    private Material runtimeRainbowMaterial;
    private Material runtimeTransitionMaterial;

    private Material runtimePlanetMaterial;

    private Material originalPlanetMaterial;
    private Material lastPlanetSourceMaterial;
    private Image runtimePlanetTarget;

    // ============================================================
    // PLANET MATERIALIZATION
    // ============================================================

    [Header("Planet Target")]
    [SerializeField]
    private Image planetImage;

    [Header("Planet Material")]
    [SerializeField]
    private Material planetSourceMaterial;

    [Header("Planet Shader")]
    [SerializeField]
    private string planetDissolveProperty =
        "_DissolveAmount";

    [Header("Planet Dissolve - Keyframe This")]
    [Range(0f, 1f)]
    [SerializeField]
    private float planetDissolveAmount;

    // ============================================================
    // UNITY
    // ============================================================

    private void OnEnable()
    {
        EnsureRainbowMaterialInstance();
        EnsureTransitionMaterialInstance();
        EnsurePlanetMaterialInstance();

        Apply();
    }

    private void OnValidate()
    {
        EnsureRainbowMaterialInstance();
        EnsureTransitionMaterialInstance();
        EnsurePlanetMaterialInstance();

        Apply();
    }

    private void Update()
    {
        if (!Application.isPlaying)
        {
            Apply();
        }
    }

    private void OnDidApplyAnimationProperties()
    {
        Apply();
    }

    private void OnDisable()
    {
        DisposeRainbowMaterial();
        DisposeTransitionMaterial();
        DisposePlanetMaterial();
    }

    // ============================================================
    // PLANET MATERIAL
    // ============================================================

    private void EnsurePlanetMaterialInstance()
    {
        if (planetImage == null)
        {
            DisposePlanetMaterial();
            return;
        }

        Material baseMaterial =
            planetSourceMaterial != null
                ? planetSourceMaterial
                : planetImage.material;

        // Avoid cloning our own runtime material.
        if (baseMaterial == runtimePlanetMaterial)
        {
            baseMaterial = lastPlanetSourceMaterial;
        }

        if (baseMaterial == null)
            return;

        if (runtimePlanetMaterial != null &&
            runtimePlanetTarget == planetImage &&
            planetImage.material == runtimePlanetMaterial &&
            lastPlanetSourceMaterial == baseMaterial)
        {
            return;
        }

        DisposePlanetMaterial();

        originalPlanetMaterial =
            planetImage.material;

        lastPlanetSourceMaterial =
            baseMaterial;

        runtimePlanetTarget =
            planetImage;

        runtimePlanetMaterial =
            Instantiate(baseMaterial);

        runtimePlanetMaterial.name =
            baseMaterial.name +
            " (Runtime)";

        runtimePlanetMaterial.hideFlags =
            HideFlags.DontSave;

        planetImage.material =
            runtimePlanetMaterial;
    }

    private void DisposePlanetMaterial()
    {
        if (runtimePlanetMaterial == null)
            return;

        if (runtimePlanetTarget != null &&
            runtimePlanetTarget.material ==
            runtimePlanetMaterial)
        {
            runtimePlanetTarget.material =
                originalPlanetMaterial;
        }

        if (Application.isPlaying)
        {
            Destroy(runtimePlanetMaterial);
        }
        else
        {
            DestroyImmediate(runtimePlanetMaterial);
        }

        runtimePlanetMaterial = null;
        originalPlanetMaterial = null;
        lastPlanetSourceMaterial = null;
        runtimePlanetTarget = null;
    }

    // ============================================================
    // RAINBOW MATERIAL
    // ============================================================

    private void EnsureRainbowMaterialInstance()
    {
        if (rainbowImage == null)
            return;

        Material baseMaterial =
            rainbowSourceMaterial != null
                ? rainbowSourceMaterial
                : rainbowImage.material;

        if (baseMaterial == null)
            return;

        if (runtimeRainbowMaterial != null &&
            rainbowImage.material ==
            runtimeRainbowMaterial)
        {
            return;
        }

        DisposeRainbowMaterial();

        runtimeRainbowMaterial =
            Instantiate(
                baseMaterial
            );

        runtimeRainbowMaterial.name =
            baseMaterial.name +
            " (Runtime)";

        rainbowImage.material =
            runtimeRainbowMaterial;
    }

    private void DisposeRainbowMaterial()
    {
        if (runtimeRainbowMaterial == null)
            return;

        if (rainbowImage != null &&
            rainbowSourceMaterial != null)
        {
            rainbowImage.material =
                rainbowSourceMaterial;
        }

        if (Application.isPlaying)
        {
            Destroy(
                runtimeRainbowMaterial
            );
        }
        else
        {
            DestroyImmediate(
                runtimeRainbowMaterial
            );
        }

        runtimeRainbowMaterial =
            null;
    }

    // ============================================================
    // TRANSITION MATERIAL
    // ============================================================

    private void EnsureTransitionMaterialInstance()
    {
        if (transitionImage == null)
            return;

        Material baseMaterial =
            transitionSourceMaterial != null
                ? transitionSourceMaterial
                : transitionImage.material;

        if (baseMaterial == null)
            return;

        if (runtimeTransitionMaterial != null &&
            transitionImage.material ==
            runtimeTransitionMaterial)
        {
            return;
        }

        DisposeTransitionMaterial();

        runtimeTransitionMaterial =
            Instantiate(
                baseMaterial
            );

        runtimeTransitionMaterial.name =
            baseMaterial.name +
            " (Runtime)";

        transitionImage.material =
            runtimeTransitionMaterial;
    }

    private void DisposeTransitionMaterial()
    {
        if (runtimeTransitionMaterial == null)
            return;

        if (transitionImage != null &&
            transitionSourceMaterial != null)
        {
            transitionImage.material =
                transitionSourceMaterial;
        }

        if (Application.isPlaying)
        {
            Destroy(
                runtimeTransitionMaterial
            );
        }
        else
        {
            DestroyImmediate(
                runtimeTransitionMaterial
            );
        }

        runtimeTransitionMaterial =
            null;
    }

    // ============================================================
    // APPLY
    // ============================================================

    private void Apply()
    {
        ApplyRainbow();
        ApplyTransition();
        ApplyPlanet();
    }

    private void ApplyPlanet()
    {
        if (runtimePlanetMaterial == null)
            return;

        if (!runtimePlanetMaterial.HasProperty(
                planetDissolveProperty))
        {
            return;
        }

        runtimePlanetMaterial.SetFloat(
            planetDissolveProperty,
            planetDissolveAmount
        );
    }

    private void ApplyRainbow()
    {
        if (runtimeRainbowMaterial == null)
            return;

        if (!runtimeRainbowMaterial.HasProperty(
                rainbowRevealProperty))
        {
            return;
        }

        runtimeRainbowMaterial.SetFloat(
            rainbowRevealProperty,
            rainbowReveal
        );
    }

    private void ApplyTransition()
    {
        if (runtimeTransitionMaterial == null)
            return;

        if (runtimeTransitionMaterial.HasProperty(
                transitionRevealInProperty))
        {
            runtimeTransitionMaterial.SetFloat(
                transitionRevealInProperty,
                transitionRevealIn
            );
        }

        if (runtimeTransitionMaterial.HasProperty(
                transitionRevealOutProperty))
        {
            runtimeTransitionMaterial.SetFloat(
                transitionRevealOutProperty,
                transitionRevealOut
            );
        }
    }

    // ============================================================
    // RAINBOW API
    // ============================================================

    public void SetRainbowReveal(
        float value)
    {
        rainbowReveal =
            Mathf.Clamp01(
                value
            );

        EnsureRainbowMaterialInstance();
        ApplyRainbow();
    }

    public void ResetRainbow()
    {
        rainbowReveal = 0f;

        EnsureRainbowMaterialInstance();
        ApplyRainbow();
    }

    public void ShowRainbowFully()
    {
        rainbowReveal = 1f;

        EnsureRainbowMaterialInstance();
        ApplyRainbow();
    }

    // ============================================================
    // TRANSITION API
    // ============================================================

    public void SetTransitionRevealIn(
        float value)
    {
        transitionRevealIn =
            Mathf.Clamp01(
                value
            );

        EnsureTransitionMaterialInstance();
        ApplyTransition();
    }

    public void SetTransitionRevealOut(
        float value)
    {
        transitionRevealOut =
            Mathf.Clamp01(
                value
            );

        EnsureTransitionMaterialInstance();
        ApplyTransition();
    }

    public void ResetTransition()
    {
        transitionRevealIn = 0f;
        transitionRevealOut = 0f;

        EnsureTransitionMaterialInstance();
        ApplyTransition();
    }

    // ============================================================
    // RESET ALL
    // ============================================================

    public void ResetAll()
    {
        rainbowReveal = 0f;

        transitionRevealIn = 0f;
        transitionRevealOut = 0f;

        planetDissolveAmount = 0f;

        EnsureRainbowMaterialInstance();
        EnsureTransitionMaterialInstance();
        EnsurePlanetMaterialInstance();

        Apply();
    }

    // ============================================================
    // ANIMATOR
    // ============================================================

    public void PlayReveal()
    {
        if (animator == null)
            return;

        animator.ResetTrigger(
            revealTrigger
        );

        animator.SetTrigger(
            revealTrigger
        );
    }
}