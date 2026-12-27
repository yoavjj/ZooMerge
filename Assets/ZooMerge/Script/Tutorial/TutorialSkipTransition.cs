using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;
using TMPro;

public class TutorialSkipTransition : MonoBehaviour
{
    [SerializeField] private Animator animator;
    [SerializeField] private GraphicRaycaster inputBlocker;
    [SerializeField] private RectTransform doorDesignRoot;
    [SerializeField] private Vector2 doorDesignSize = new Vector2(1170f, 2532f);

    private void FitDoorVisual()
    {
        if (doorDesignRoot == null || curtainCanvas == null ||
            !(curtainCanvas.transform is RectTransform canvasRect) ||
            doorDesignSize.x <= 0f || doorDesignSize.y <= 0f)
            return;

        Canvas.ForceUpdateCanvases();
        Vector2 size = canvasRect.rect.size;
        float scale = Mathf.Max(size.x / doorDesignSize.x, size.y / doorDesignSize.y);
        if (scale > 0f)
            doorDesignRoot.localScale = Vector3.one * (scale * 1.015f);
    }

    [SerializeField] private Image opaqueBacking;
    [SerializeField] private GameObject particleHolder;
    [SerializeField] private UIParticleMeshRenderer particleOverlay;
    [SerializeField, Min(0f)] private float closedPause = 0.25f;
    [SerializeField, Min(0f)] private float particleCleanupMaxDelay = 3.5f;
    [SerializeField, Range(0f, 1f)] private float outHandoffNormalized = 0.24545f;
    private static readonly int InTrigger = Animator.StringToHash("In");
    private static readonly int OutTrigger = Animator.StringToHash("Out");
    private static readonly int InState = Animator.StringToHash("Base Layer.TransitionDoor_In");
    private static readonly int OutState = Animator.StringToHash("Base Layer.TransitionDoor_Out");
    private const float AnimationTimeout = 12f;
    private bool playing;
    [SerializeField] private Canvas curtainCanvas;
    [SerializeField] private int defaultSortingOrder = 72;
    private Action covered;
    private Action coveredHandoff;
    private Action finished;

    private static TutorialSkipTransition splashHandoff;
    internal static bool IsSplashHandoffActive => splashHandoff != null;
    private AsyncOperation splashLoad;
    private GameObject splashPresentation;
    private RenderTexture splashSnapshot;
    private Slider splashProgressSlider;
    private TMP_Text splashProgressText;
    private float splashReadyDelay;
    private bool measureStaging;
    private bool measureDoors;
    private float stagingLongestFrame;
    private float doorLongestFrame;
    private bool splashDestinationReady;
    private bool stagingSplashDestination;
    private MainMenuUI splashMainMenu;
    private Animator splashMenuAnimator;
    private float splashMenuAnimatorSpeed;
    private const float SplashReadinessTimeout = 8f;

    internal static void SignalSplashDestinationReady()
    {
        if (splashHandoff != null)
            splashHandoff.splashDestinationReady = true;
    }

    internal static void StageSplashMainMenu(MainMenuUI menu, Animator menuAnimator)
    {
        var handoff = splashHandoff;
        if (handoff == null || !handoff.stagingSplashDestination ||
            handoff.splashDestinationReady || handoff.splashMainMenu != null ||
            TutorialController.IsActive)
            return;

        handoff.splashMainMenu = menu;
        handoff.splashMenuAnimator = menuAnimator;
        if (menuAnimator == null) return;

        handoff.splashMenuAnimatorSpeed = menuAnimator.speed;
        menuAnimator.speed = 0f;
    }

    internal static void SignalSplashMainMenuReady(MainMenuUI menu)
    {
        if (splashHandoff != null && splashHandoff.splashMainMenu == menu)
            splashHandoff.splashDestinationReady = true;
    }

    private void ReleaseSplashMainMenu()
    {
        if (splashMenuAnimator != null)
            splashMenuAnimator.speed = splashMenuAnimatorSpeed;
        splashMenuAnimator = null;
    }

    private bool IsConfigured => animator != null && animator.runtimeAnimatorController != null &&
        curtainCanvas != null && inputBlocker != null && opaqueBacking != null;

    internal static bool TryStartSplashHandoff(TutorialSkipTransition prefab, AsyncOperation load,
        Camera splashCamera = null, Slider progressSlider = null, TMP_Text progressText = null, float readyDelay = 0f)
    {
        if (splashHandoff != null || prefab == null || load == null || !prefab.IsConfigured)
            return false;

        // Instantiate the door prefab itself; its Canvas survives the scene load.
        var instance = Instantiate(prefab);
        DontDestroyOnLoad(instance.gameObject);
        instance.splashLoad = load;
        instance.splashReadyDelay = Mathf.Max(0f, readyDelay);
        instance.splashProgressSlider = progressSlider;
        instance.splashProgressText = progressText;
        instance.curtainCanvas.sortingOrder = 1000;
        splashHandoff = instance;
        instance.playing = true;
        // The door Animator/particles do not run until the Main scene is ready.
        if (instance.doorDesignRoot != null)
            instance.doorDesignRoot.gameObject.SetActive(false);
        instance.CaptureSplashPresentation(splashCamera);
        instance.StartCoroutine(instance.PlaySplashHandoff());
        return true;
    }

    private void Prepare()
    {
        // Root overlay canvases size themselves. Nested popup canvases must
        // stretch to the parent (the prefab is also valid as a standalone overlay).
        if (!curtainCanvas.isRootCanvas && curtainCanvas.transform is RectTransform rootRect)
        {
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.pivot = new Vector2(.5f, .5f);
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;
            rootRect.localScale = Vector3.one;
        }
        FitDoorVisual();
        inputBlocker.enabled = true;
        // The native emitters are rendered through the door Canvas.
        if (particleHolder != null)
            particleHolder.SetActive(true);
        if (particleOverlay != null)
            particleOverlay.RestartActiveEmitters();
        animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.ResetTrigger(OutTrigger);
        animator.ResetTrigger(InTrigger);
    }

    private IEnumerator WaitForStateProgress(int stateHash, float progress)
    {
        double deadline = Time.realtimeSinceStartupAsDouble + AnimationTimeout;
        while (animator != null && Time.realtimeSinceStartupAsDouble < deadline)
        {
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            if (state.fullPathHash == stateHash && !animator.IsInTransition(0) &&
                state.normalizedTime >= progress)
                yield break;
            yield return null;
        }
        Debug.LogWarning("[Door Transition] Animator state did not reach its expected progress.");
        // Avoid exposing the previous scene if a controller is misconfigured.
        if (stateHash == InState && opaqueBacking != null)
            opaqueBacking.color = new Color(opaqueBacking.color.r, opaqueBacking.color.g, opaqueBacking.color.b, 1f);
    }

    private IEnumerator CloseDoors()
    {
        Prepare();
        animator.SetTrigger(InTrigger);
        yield return WaitForStateProgress(InState, 1f);
        // A fully covered frame must draw before the handoff.
        yield return null;
    }

    private IEnumerator OpenDoors(Action handoff)
    {
        if (closedPause > 0f)
            yield return new WaitForSecondsRealtime(closedPause);
        animator.SetTrigger(OutTrigger);
        yield return WaitForStateProgress(OutState, outHandoffNormalized);
        handoff?.Invoke();
        yield return WaitForStateProgress(OutState, 1f);
    }

    private void CaptureSplashPresentation(Camera camera)
    {
        if (camera == null || splashProgressSlider == null ||
            splashProgressText == null || !splashProgressSlider.gameObject.activeInHierarchy)
            return;

        var sliderRect = (RectTransform)splashProgressSlider.transform;
        // Save the original slider position and apparent size before the camera
        // is redirected. The real slider/text are retained, not duplicated.
        Canvas.ForceUpdateCanvases();
        Vector3[] corners = new Vector3[4];
        sliderRect.GetWorldCorners(corners);
        Vector2 bottomLeft = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
        Vector2 topRight = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
        Vector2 pivotPosition = RectTransformUtility.WorldToScreenPoint(camera, sliderRect.position);
        Vector2 sourceSize = sliderRect.rect.size;
        Vector2 screenSize = topRight - bottomLeft;
        if (sourceSize.x <= 0f || sourceSize.y <= 0f || screenSize.x <= 0f || screenSize.y <= 0f)
            return;

        // One GPU render of the real Splash background, without its loading bar.
        // It avoids keeping the old scene/camera alive or doing a CPU readback.
        int screenWidth = Mathf.Max(1, camera.pixelWidth);
        int screenHeight = Mathf.Max(1, camera.pixelHeight);
        float resolutionScale = Mathf.Min(1f, Mathf.Min(1170f / screenWidth, 2532f / screenHeight));
        var snapshot = new RenderTexture(
            Mathf.Max(1, Mathf.RoundToInt(screenWidth * resolutionScale)),
            Mathf.Max(1, Mathf.RoundToInt(screenHeight * resolutionScale)), 24, RenderTextureFormat.ARGB32)
        {
            name = "Splash Transition Snapshot",
            useMipMap = false,
            autoGenerateMips = false,
            antiAliasing = 1,
            filterMode = FilterMode.Bilinear
        };
        var request = new RenderPipeline.StandardRequest { destination = snapshot };
        if (!snapshot.Create() || !RenderPipeline.SupportsRenderRequest(camera, request))
        {
            Destroy(snapshot);
            return;
        }

        RenderTexture previousTarget = camera.targetTexture;
        bool captured = false;
        try
        {
            splashProgressSlider.gameObject.SetActive(false);
            camera.targetTexture = snapshot;
            Canvas.ForceUpdateCanvases();
            RenderPipeline.SubmitRenderRequest(camera, request);
            captured = true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[Splash] Snapshot unavailable; using the existing covered handoff. " + exception.Message);
        }
        finally
        {
            camera.targetTexture = previousTarget;
            splashProgressSlider.gameObject.SetActive(true);
            Canvas.ForceUpdateCanvases();
        }

        if (!captured)
        {
            snapshot.Release();
            Destroy(snapshot);
            return;
        }

        // Keep only the color surface while Main loads. Its temporary depth
        // attachment is released before the Main scene's memory peak.
        var colorOnly = new RenderTexture(snapshot.width, snapshot.height, 0, RenderTextureFormat.ARGB32)
        {
            name = "Splash Transition Color",
            useMipMap = false,
            autoGenerateMips = false,
            antiAliasing = 1,
            filterMode = FilterMode.Bilinear
        };
        if (colorOnly.Create())
        {
            Graphics.Blit(snapshot, colorOnly);
            snapshot.Release();
            Destroy(snapshot);
            splashSnapshot = colorOnly;
        }
        else
        {
            Destroy(colorOnly);
            splashSnapshot = snapshot;
        }
        splashPresentation = new GameObject("Splash Presentation", typeof(RectTransform));
        var imageRect = (RectTransform)splashPresentation.transform;
        imageRect.SetParent(transform, false);
        imageRect.SetAsFirstSibling();
        imageRect.anchorMin = Vector2.zero;
        imageRect.anchorMax = Vector2.one;
        imageRect.offsetMin = Vector2.zero;
        imageRect.offsetMax = Vector2.zero;
        var image = splashPresentation.AddComponent<RawImage>();
        image.texture = splashSnapshot;
        image.raycastTarget = true;

        // Move the actual slider out of Splash before its Single-scene unload.
        // Overlay Canvas units are screen pixels; retain the original UI scale.
        sliderRect.SetParent(imageRect, false);
        sliderRect.anchorMin = Vector2.zero;
        sliderRect.anchorMax = Vector2.zero;
        sliderRect.sizeDelta = sourceSize;
        sliderRect.anchoredPosition = pivotPosition;
        sliderRect.localScale = new Vector3(screenSize.x / sourceSize.x, screenSize.y / sourceSize.y, 1f);
        Canvas.ForceUpdateCanvases();
    }

    private void SetSplashProgressComplete()
    {
        if (splashProgressSlider != null) splashProgressSlider.value = 1f;
        if (splashProgressText != null) splashProgressText.text = "100%";
    }

    private IEnumerator WaitForStableStartupFrames()
    {
        int stableFrames = 0;
        float expected = Application.targetFrameRate > 0 ? 1f / Application.targetFrameRate : 1f / 60f;
        float threshold = Mathf.Clamp(expected * 1.5f, .025f, .1f);
        double deadline = Time.realtimeSinceStartupAsDouble + .5f;
        while (stableFrames < 3 && Time.realtimeSinceStartupAsDouble < deadline)
        {
            yield return null;
            stableFrames = Time.unscaledDeltaTime <= threshold ? stableFrames + 1 : 0;
        }
    }

    private void Update()
    {
        if (measureStaging) stagingLongestFrame = Mathf.Max(stagingLongestFrame, Time.unscaledDeltaTime);
        if (measureDoors) doorLongestFrame = Mathf.Max(doorLongestFrame, Time.unscaledDeltaTime);
    }

    private IEnumerator PlaySplashHandoff()
    {
        bool staged = splashPresentation != null;
        if (staged)
        {
            // Draw the retained Splash visual first, then allow all expensive
            // Single-scene integration/cleanup and destination startup to finish.
            measureStaging = true;
            yield return null;
        }
        else
        {
            // Preserve the legacy covered handoff if a GPU snapshot is unavailable.
            SetSplashProgressComplete();
            if (splashReadyDelay > 0f) yield return new WaitForSecondsRealtime(splashReadyDelay);
            if (doorDesignRoot != null) doorDesignRoot.gameObject.SetActive(true);
            measureDoors = true;
            yield return CloseDoors();
        }

        stagingSplashDestination = true;
        splashLoad.allowSceneActivation = true;
        yield return splashLoad;

        double readyDeadline = Time.realtimeSinceStartupAsDouble + SplashReadinessTimeout;
        while (!splashDestinationReady && Time.realtimeSinceStartupAsDouble < readyDeadline)
            yield return null;
        stagingSplashDestination = false;
        if (!splashDestinationReady)
            Debug.LogWarning("[Splash] Destination popup readiness timed out. Revealing Main to avoid trapping startup.");

        if (staged)
        {
            // Present 100% only once Main has signaled readiness. Let its first
            // rendered frames settle underneath the retained Splash picture.
            SetSplashProgressComplete();
            yield return WaitForStableStartupFrames();
            if (splashReadyDelay > 0f) yield return new WaitForSecondsRealtime(splashReadyDelay);

            measureStaging = false;
            if (doorDesignRoot != null) doorDesignRoot.gameObject.SetActive(true);
            measureDoors = true;
            yield return CloseDoors();
            // The doors are now opaque. Remove the outgoing visual including
            // the original loading bar; keep the RT until transition teardown.
            splashPresentation.SetActive(false);
        }

        yield return null;
        yield return OpenDoors(ReleaseSplashMainMenu);
        measureDoors = false;
        Debug.Log($"[Splash] Door staging={staged}, preparation longest frame={stagingLongestFrame * 1000f:F1} ms, transition longest frame={doorLongestFrame * 1000f:F1} ms.");
        yield return FinishWithParticleTail();
    }

    private void OnDestroy()
    {
        if (splashSnapshot != null)
        {
            splashSnapshot.Release();
            Destroy(splashSnapshot);
        }
    }

    public void Play(Action onCovered, Action onFinished, Action onCoveredHandoff = null, int? sortingOrder = null)
    {
        if (playing) return;
        playing = true;
        covered = onCovered;
        coveredHandoff = onCoveredHandoff;
        finished = onFinished;
        if (curtainCanvas != null)
        {
            curtainCanvas.overrideSorting = true;
            curtainCanvas.sortingOrder = sortingOrder ?? defaultSortingOrder;
        }
        if (!IsConfigured)
        {
            EndTransition();
            return;
        }
        StartCoroutine(PlaySkipHandoff());
    }

    private IEnumerator PlaySkipHandoff()
    {
        yield return CloseDoors();
        AE_Covered();
        yield return OpenDoors(AE_CoveredHandoff);
        yield return FinishWithParticleTail();
    }

    private IEnumerator FinishWithParticleTail()
    {
        // The door is open: gameplay/tutorial handoff and input release must not
        // wait for decorative particles. Only cleanup of this prefab is delayed.
        AE_OutFinished();
        if (ReferenceEquals(splashHandoff, this))
            splashHandoff = null;

        if (particleOverlay != null && particleCleanupMaxDelay > 0f)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + particleCleanupMaxDelay;
            // Allow the last Out animation frame to activate its final bursts.
            yield return null;
            while (particleOverlay != null && particleOverlay.HasLiveParticles &&
                   Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;
        }

        Destroy(gameObject);
    }

    public void AE_Covered()
    {
        var callback = covered;
        covered = null;
        callback?.Invoke();
    }

    public void AE_CoveredHandoff()
    {
        if (coveredHandoff == null) return;
        AE_Covered();
        var callback = coveredHandoff;
        coveredHandoff = null;
        callback.Invoke();
    }

    public void AE_OutFinished()
    {
        AE_Covered();
        AE_CoveredHandoff();
        if (inputBlocker != null)
            inputBlocker.enabled = false;

        var callback = finished;
        finished = null;
        callback?.Invoke();
    }

    private void EndTransition()
    {
        AE_OutFinished();
        Destroy(gameObject);
    }

    private void OnDisable()
    {
        if (splashLoad != null)
        {
            ReleaseSplashMainMenu();
            if (!splashLoad.isDone)
                splashLoad.allowSceneActivation = true;
            if (ReferenceEquals(splashHandoff, this))
                splashHandoff = null;
        }
        else
        {
            AE_OutFinished();
        }

    }
}
