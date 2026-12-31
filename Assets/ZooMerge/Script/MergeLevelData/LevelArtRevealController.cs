using System.Collections;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;

[ExecuteAlways]
public class LevelArtRevealController : SfxBehaviourTirgger
{
    [Header("Database")]
    [SerializeField] private LevelArtDatabase levelArtDatabase;
    [SerializeField] LevelProgressBarSlider progressBarSlider; // optional, just to trigger slider update when reveal happens

    [Header("Containers")]
    [SerializeField] private Transform currentLevelContainer;
    [SerializeField] private Transform nextLevelContainer;

    

    [Header("Optional Reveal Animator")]
    [SerializeField] private Animator revealAnimator;
    [SerializeField] private Graphic targetGraphic;
    [SerializeField] private Material sourceMaterial;          // ✅ material asset to use
    [SerializeField] private bool overrideMaterial = true;     // ✅ if true, always apply sourceMaterial
    [SerializeField] private string verticalDissolveProp = "_VerticalDissolve";
    [SerializeField] private float dissolveAmount = 0f;
    [SerializeField] private string revealTrigger = "Reveal";
    [SerializeField] private string revealOutTrigger = "Out";

    private DissolveAnimatorDriver currentInstance;
    private DissolveAnimatorDriver nextInstance;

    [Header("Galaxy Art (Reveal)")]
    [SerializeField] private Transform galaxyArtContainer;          // where to spawn galaxy prefab inside this reveal
    [SerializeField] private bool showGalaxyArtInReveal = true;

    [Header("Galaxy Progress (Reveal)")]
    [SerializeField] private GalaxyProgressSlider galaxyProgress;   // your helper component
    [Tooltip("When enabled, call AE_AnimateGalaxyProgress from an animation event. Otherwise, fill when the reveal opens.")]
    [SerializeField] private bool animateGalaxyProgressOnEvent = true;
    private bool galaxyProgressPrepared;
    private bool galaxyProgressAnimated;

    private GalaxyColorAnimator currentGalaxyAnimator;

    private GameObject currentGalaxyInstance;
    private int currentGalaxyShown = -1;

    // cached progress for animation event
    private int cachedFromCompleted = 0;
    private int cachedToCompleted = 0;
    private int cachedTotalLevels = 1;



    // We keep an instance so we don't edit a shared material asset.
    private Material runtimeMat;

    [Header("Hidden Entrance Warmup")]
    [Tooltip("Optional root CanvasGroup. Keeps the reveal invisible while activating and preparing its artwork.")]
    [SerializeField] private CanvasGroup revealWarmupGroup;
    [SerializeField, Range(1, 4)] private int revealWarmupFrames = 2;
    private bool warmingUp;
    public bool SupportsHiddenWarmup => !useLegacyWorldReveal && revealWarmupGroup != null;
    public bool IsWarmingUp => warmingUp;

    private static readonly ProfilerMarker ActivateMarker = new("LevelReveal.Warmup.Activate");
    private static readonly ProfilerMarker PrepareMarker = new("LevelReveal.Warmup.Prepare");
    private static readonly ProfilerMarker LayoutMarker = new("LevelReveal.Warmup.Layout");

    [Header("Reveal Presentation")]
    [SerializeField] private bool useLegacyWorldReveal = true;
    [SerializeField, Min(0f)] private float minimumRevealDuration;
    public float MinimumRevealDuration => minimumRevealDuration;
    [SerializeField, Min(0f)] private float minimumHealedPlanetHold;
    public bool ReadyForRevealOut
    {
        get
        {
            if (minimumHealedPlanetHold <= 0f || revealAnimator == null)
                return true;

            var state = revealAnimator.GetCurrentAnimatorStateInfo(0);
            return !revealAnimator.IsInTransition(0) &&
                   state.IsTag("RevealReady") &&
                   state.normalizedTime * state.length >= minimumHealedPlanetHold;
        }
    }
    [SerializeField] private TopBarMenu revealTopBar;
    [Header("World Materialization")]
    [SerializeField] private Image currentPlanetImage;
    [SerializeField] private Image nextPlanetImage;
    [SerializeField] private Material planetMaterializationMaterial;
    [SerializeField, Range(0f, 1f)] private float worldHealingProgress;
    private Material currentPlanetMaterial;
    private Material nextPlanetMaterial;
    private static readonly int PlanetDissolve = Shader.PropertyToID("_DissolveAmount");
    private static readonly int PlanetFlipVertical = Shader.PropertyToID("_FlipVertical");
    private static readonly int PlanetReverse = Shader.PropertyToID("_Reverse");
    private bool revealFinished;
    public bool RevealFinished => revealFinished;

    private void OnEnable()
    {
        EnsureMaterialInstance();
        Apply();
    }

    private void OnDisable()
    {
        if (warmingUp)
            FinishHiddenWarmup();
        ReleasePlanetMaterial(ref currentPlanetMaterial, currentPlanetImage);
        ReleasePlanetMaterial(ref nextPlanetMaterial, nextPlanetImage);
        galaxyProgressPrepared = false;
        galaxyProgressAnimated = false;
        if (galaxyProgress != null) galaxyProgress.OnAnimationComplete = null;
    }

    private void OnValidate()
    {
        EnsureMaterialInstance();
        Apply();
    }

    private void OnDidApplyAnimationProperties()
    {
        Apply();
    }

    private void Update()
    {
        // In edit mode, keep preview responsive while scrubbing animation
        if (!Application.isPlaying)
            Apply();
    }

    public IEnumerator WarmupBeforeReveal(int currentLevel, bool afterCompletion)
    {
        // The Win popup stays visible. Do not fire the Reveal trigger or start
        // the progress animation until activation, layout and data are ready.
        warmingUp = true;
        revealWarmupGroup.alpha = 0f;
        revealWarmupGroup.interactable = false;
        revealWarmupGroup.blocksRaycasts = true;

        using (ActivateMarker.Auto())
        {
            gameObject.SetActive(true);
            if (revealAnimator != null && revealAnimator.isActiveAndEnabled)
                revealAnimator.Update(0f);
        }
        yield return null;

        using (PrepareMarker.Auto())
            Prepare(currentLevel, afterCompletion);

        using (LayoutMarker.Auto())
        {
            if (transform is RectTransform rect)
                LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
            Canvas.ForceUpdateCanvases();
        }

        // Give the live Spine/UI components and deferred canvas work time
        // to settle without advancing the visible reveal animation.
        for (int i = 0; i < Mathf.Clamp(revealWarmupFrames, 1, 4); i++)
            yield return null;
    }

    private void FinishHiddenWarmup()
    {
        warmingUp = false;
        if (revealWarmupGroup == null)
            return;

        revealWarmupGroup.alpha = 1f;
        revealWarmupGroup.interactable = true;
        revealWarmupGroup.blocksRaycasts = true;
    }

    public void PlayRevealAndSwap()
    {
        if (revealAnimator != null && !string.IsNullOrEmpty(revealTrigger))
        {
            revealAnimator.ResetTrigger(revealTrigger);
            revealAnimator.SetTrigger(revealTrigger);

            // Evaluate the actual entrance's first pose before uncovering it.
            // No clip, state speed, transition offset or animation time changes.
            if (warmingUp && revealAnimator.isActiveAndEnabled)
                revealAnimator.Update(0f);
        }

        if (warmingUp)
            FinishHiddenWarmup();

        if (!animateGalaxyProgressOnEvent)
            AE_AnimateGalaxyProgress();
    }

    // Animation Event #1
    public void AE_CurrentOut()
    {
        if (currentInstance != null)
            currentInstance.PlayOut();
    }

    // Animation Event #2
    public void AE_NextIn()
    {
        if (nextInstance != null)
            nextInstance.PlayIn();
    }

    // Animation Event: call this from the reveal timeline when you want the bar to fill
    public void AE_AnimateGalaxyProgress()
    {
        if (!Application.isPlaying || galaxyProgress == null || !galaxyProgressPrepared ||
            galaxyProgressAnimated || !galaxyProgress.isActiveAndEnabled)
            return;

        galaxyProgressAnimated = true;
        galaxyProgress.OnAnimationComplete = OnGalaxyProgressFinished;
        galaxyProgress.SetCompletedProgress(cachedToCompleted, cachedTotalLevels, animate: true);
    }

    public void AE_OnRevealFinished()
    {
        if (revealFinished)
            return;

        revealFinished = true;
        PopupManager.Instance?.BeginSessionDeferred(isNewLevel: true);
    }
    
    private void OnGalaxyProgressFinished()
    {
        // Only trigger if fully completed
        if (cachedToCompleted >= cachedTotalLevels)
        {
            if (currentGalaxyAnimator != null)
                currentGalaxyAnimator.PlayDone();
        }
    }

    private void EnsureMaterialInstance()
    {
        if (targetGraphic == null) return;

        // Decide what base material we should clone
        Material baseMat = null;

        if (overrideMaterial && sourceMaterial != null)
            baseMat = sourceMaterial;
        else
            baseMat = targetGraphic.material;

        if (baseMat == null) return;

        // If we already created and assigned an instance, keep it.
        if (runtimeMat != null && targetGraphic.material == runtimeMat) return;

        // Create a per-object material instance (prevents affecting other UI using same asset).
        runtimeMat = Instantiate(baseMat);
        targetGraphic.material = runtimeMat;
    }

    private void Apply()
    {
        ApplyWorldHealing();
        if (targetGraphic == null) return;
        if (targetGraphic.material == null) return;
        if (!targetGraphic.material.HasProperty(verticalDissolveProp)) return;

        targetGraphic.material.SetFloat(verticalDissolveProp, dissolveAmount);
    }

    public void Prepare(int currentLevel, bool afterCompletion)
    {
        revealFinished = false;
        galaxyProgressPrepared = false;
        galaxyProgressAnimated = false;
        if (!useLegacyWorldReveal)
        {
            // Cache both stage sprites before WinLosePopup advances progression.
            // Static Images avoid spawning the legacy planet animators and particles.
            PrepareWorldMaterialization();
            PrepareGalaxyArtAndProgress(afterCompletion);
            if (revealTopBar != null)
            {
                revealTopBar.BuildCoinUI();
                revealTopBar.BuildAllBallTypesUI();
            }
            return;
        }

        ClearContainer(currentLevelContainer, ref currentInstance);
        ClearContainer(nextLevelContainer, ref nextInstance);

        if (levelArtDatabase == null)
        {
            Debug.LogWarning("[LevelArtRevealController] Missing LevelArtDatabase.");
            return;
        }

        // ✅ Get CURRENT stageId (offset 0)
        int currentStageId = MergeLevelManager.GetStageIdAtOffset(0);

        var curPrefab = levelArtDatabase.GetPrefabForLevel(currentStageId);
        if (curPrefab != null && currentLevelContainer != null)
        {
            currentInstance = Instantiate(curPrefab, currentLevelContainer);
            ResetLocal(currentInstance.transform);

            currentInstance.PrimeAsOut();
        }
        else
        {
            Debug.LogWarning($"[LevelArtRevealController] No art prefab found for stageId {currentStageId}.");
        }

        // ✅ Get NEXT stageId (offset 1)
        int nextStageId = MergeLevelManager.GetStageIdAtOffset(1);

        var nextPrefab = levelArtDatabase.GetPrefabForLevel(nextStageId);
        if (nextPrefab != null && nextLevelContainer != null)
        {
            nextInstance = Instantiate(nextPrefab, nextLevelContainer);
            ResetLocal(nextInstance.transform);

            nextInstance.PrimeAsIn();
        }
        else
        {
            Debug.LogWarning($"[LevelArtRevealController] No art prefab found for stageId {nextStageId}.");
        }

        PrepareGalaxyArtAndProgress(afterCompletion);
    }

    private void PrepareWorldMaterialization()
    {
        if (currentPlanetImage == null || nextPlanetImage == null ||
            planetMaterializationMaterial == null || levelArtDatabase == null)
            return;

        // The existing stage lookup handles configured/non-consecutive stage IDs.
        var current = levelArtDatabase.GetPrefabForLevel(MergeLevelManager.GetStageIdAtOffset(0));
        var next = levelArtDatabase.GetPrefabForLevel(MergeLevelManager.GetStageIdAtOffset(1));
        Sprite currentSprite = current != null ? current.ArtSprite : null;
        Sprite nextSprite = next != null ? next.ArtSprite : null;
        currentPlanetImage.sprite = currentSprite != null ? currentSprite : nextSprite;
        nextPlanetImage.sprite = nextSprite != null ? nextSprite : currentSprite;

        ReleasePlanetMaterial(ref currentPlanetMaterial, currentPlanetImage);
        ReleasePlanetMaterial(ref nextPlanetMaterial, nextPlanetImage);

        if (currentPlanetImage.sprite == null || nextPlanetImage.sprite == null)
        {
            currentPlanetImage.enabled = false;
            nextPlanetImage.enabled = false;
            return;
        }

        currentPlanetMaterial = new Material(planetMaterializationMaterial);
        nextPlanetMaterial = new Material(planetMaterializationMaterial);
        currentPlanetMaterial.SetFloat(PlanetReverse, 0f);
        nextPlanetMaterial.SetFloat(PlanetReverse, 0f);
        currentPlanetMaterial.SetFloat(PlanetFlipVertical, 0f);
        nextPlanetMaterial.SetFloat(PlanetFlipVertical, 1f);
        // The incoming planet supplies the glowing/fog boundary; avoid
        // drawing a second glow from the departing stage.
        currentPlanetMaterial.SetFloat("_FogAlpha", 0f);
        currentPlanetMaterial.SetFloat("_EdgeIntensity", 0f);
        currentPlanetMaterial.SetFloat("_ScanIntensity", 0f);
        currentPlanetMaterial.SetFloat("_SparkleIntensity", 0f);
        currentPlanetImage.material = currentPlanetMaterial;
        nextPlanetImage.material = nextPlanetMaterial;
        worldHealingProgress = 0f;
        ApplyWorldHealing();
    }

    private void ApplyWorldHealing()
    {
        if (currentPlanetMaterial == null || nextPlanetMaterial == null)
            return;

        float progress = Mathf.Clamp01(worldHealingProgress);
        // Keep a slightly overlapping edge to avoid exposing the space
        // background between the two softly blended planet silhouettes.
        currentPlanetMaterial.SetFloat(PlanetDissolve, Mathf.Clamp01((progress - .035f) / .965f));
        nextPlanetMaterial.SetFloat(PlanetDissolve, 1f - progress);

        currentPlanetImage.enabled = progress < 1f;
        nextPlanetImage.enabled = progress > 0f;
    }

    private static void ReleasePlanetMaterial(ref Material material, Image image)
    {
        if (material == null)
            return;

        if (image != null && image.material == material)
            image.material = null;
        if (Application.isPlaying) Destroy(material);
        else DestroyImmediate(material);
        material = null;
    }

    private void PrepareGalaxyArtAndProgress(bool afterCompletion)
    {
        int total = MergeLevelManager.LevelsInCurrentGalaxy;        // e.g. 3
        int levelInGalaxy = MergeLevelManager.CurrentLevelInGalaxy; // 1..N (CURRENT)

        cachedTotalLevels = Mathf.Max(1, total);

        // ✅ completed levels for display:
        // afterCompletion=true  -> just finished current level => completed = levelInGalaxy (1 -> "1/3")
        // afterCompletion=false -> not completed yet => completed = levelInGalaxy - 1 (1 -> "0/3")
        int toCompleted = afterCompletion ? levelInGalaxy : Mathf.Max(0, levelInGalaxy - 1);
        int fromCompleted = afterCompletion ? Mathf.Max(0, toCompleted - 1) : toCompleted;

        // ✅ cache ints so AE_AnimateGalaxyProgress does NOT read updated level state later
        cachedFromCompleted = Mathf.Clamp(fromCompleted, 0, cachedTotalLevels);
        cachedToCompleted = Mathf.Clamp(toCompleted, 0, cachedTotalLevels);

        // ✅ Set slider/text to FROM so the animation event goes from FROM -> TO
        if (galaxyProgress != null)
        {
            galaxyProgress.OnAnimationComplete = null;
            galaxyProgress.SetCompletedProgress(cachedFromCompleted, cachedTotalLevels, animate: false);
            galaxyProgressPrepared = true;
        }

        // ---- Galaxy art prefab spawning (unchanged) ----
        if (!showGalaxyArtInReveal) return;
        if (galaxyArtContainer == null || levelArtDatabase == null) return;

        int galaxyId = MergeLevelManager.CurrentGalaxyId;
        if (currentGalaxyShown == galaxyId) return;

        currentGalaxyShown = galaxyId;

        if (currentGalaxyInstance != null)
            Destroy(currentGalaxyInstance);

        var galaxyPrefab = levelArtDatabase.GetPrefabForGalaxy(galaxyId);
        if (galaxyPrefab == null)
        {
            Debug.LogWarning($"[LevelArtRevealController] No galaxy prefab found for galaxyId {galaxyId}.");
            return;
        }

        currentGalaxyInstance = Instantiate(galaxyPrefab, galaxyArtContainer);

        // ✅ NO GetComponent — use serialized reference on prefab root
        currentGalaxyAnimator = currentGalaxyInstance.GetComponent<GalaxyColorAnimator>();
        if (currentGalaxyAnimator != null)
            currentGalaxyAnimator.PlayIdle();

        var rt = currentGalaxyInstance.transform as RectTransform;
        if (rt != null)
        {
            rt.anchoredPosition3D = Vector3.zero;
            rt.localRotation = Quaternion.identity;
            rt.localScale = Vector3.one;
        }
        else
        {
            currentGalaxyInstance.transform.localPosition = Vector3.zero;
            currentGalaxyInstance.transform.localRotation = Quaternion.identity;
            currentGalaxyInstance.transform.localScale = Vector3.one;
        }
    }

    private void ClearContainer(Transform container, ref DissolveAnimatorDriver instance)
    {
        if (instance != null)
        {
            Destroy(instance.gameObject);
            instance = null;
        }

        if (container == null) return;

        for (int i = container.childCount - 1; i >= 0; i--)
            Destroy(container.GetChild(i).gameObject);
    }

    private void ResetLocal(Transform t)
    {
        t.localPosition = Vector3.zero;
        t.localRotation = Quaternion.identity;
        t.localScale = Vector3.one;
    }

    public void PlayRevealOut()
    {
        if (revealAnimator == null || string.IsNullOrEmpty(revealOutTrigger))
            return;

        revealAnimator.ResetTrigger(revealOutTrigger);
        revealAnimator.SetTrigger(revealOutTrigger);
    }

    public void updateProgressBarSlider()
    {
        progressBarSlider?.InitializeCurrentLevel();
    }
}
