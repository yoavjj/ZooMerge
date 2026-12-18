using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.UI;

[RequireComponent(typeof(Animator))]
public class TutorialSkipTransition : MonoBehaviour
{
    [SerializeField] private Animator animator;
    [SerializeField] private AnimationClip clip;
    [SerializeField] private GraphicRaycaster inputBlocker;

    private PlayableGraph graph;
    private AnimationClipPlayable playback;
    [SerializeField] private Canvas curtainCanvas;
    private Action covered;
    private Action coveredHandoff;
    private Action finished;

    private static TutorialSkipTransition splashHandoff;
    internal static bool IsSplashHandoffActive => splashHandoff != null;
    private GameObject splashHost;
    private AsyncOperation splashLoad;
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

    internal static bool TryStartSplashHandoff(TutorialSkipTransition prefab, AsyncOperation load)
    {
        if (splashHandoff != null || prefab == null || load == null || prefab.clip == null ||
            prefab.animator == null || prefab.curtainCanvas == null || prefab.inputBlocker == null)
            return false;

        // Use the existing clip's actual covered marker. Do not modify its skip timing.
        float coveredAt = -1f;
        float menuHandoffAt = -1f;
        foreach (AnimationEvent marker in prefab.clip.events)
        {
            if (marker.functionName == nameof(AE_Covered) && coveredAt < 0f)
                coveredAt = marker.time;
            else if (marker.functionName == nameof(AE_CoveredHandoff) && menuHandoffAt < 0f)
                menuHandoffAt = marker.time;
        }
        if (coveredAt <= 0f || coveredAt >= prefab.clip.length)
            return false;
        if (menuHandoffAt < coveredAt || menuHandoffAt >= prefab.clip.length)
            menuHandoffAt = coveredAt;

        // The prefab normally lives under a popup Canvas. For this one run, provide
        // a screen-space Canvas that stays visible across single-scene activation.
        var host = new GameObject("Splash Curtain", typeof(RectTransform));
        var canvas = host.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;
        DontDestroyOnLoad(host);

        var instance = Instantiate(prefab, host.transform, false);
        instance.splashHost = host;
        instance.splashLoad = load;
        instance.curtainCanvas.sortingOrder = canvas.sortingOrder;
        splashHandoff = instance;
        instance.StartCoroutine(instance.PlaySplashHandoff(coveredAt, menuHandoffAt));
        return true;
    }

    private IEnumerator PlaySplashHandoff(float coveredAt, float menuHandoffAt)
    {
        // The regular clip's callbacks control tutorial Skip, not this scene handoff.
        animator.fireEvents = false;
        playback = AnimationPlayableUtilities.PlayClip(animator, clip, out graph);
        graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        SampleSplashCurtain(0f);

        float clock = 0f;
        while (clock < coveredAt)
        {
            yield return null;
            clock = Mathf.Min(coveredAt, clock + Time.unscaledDeltaTime);
            SampleSplashCurtain(clock);
        }

        // Let a fully covered frame draw before allowing the other scene to activate.
        yield return null;
        stagingSplashDestination = true;
        splashLoad.allowSceneActivation = true;
        yield return splashLoad;

        // Hold the opaque frame while Main prepares the destination popup.
        double readyDeadline = Time.realtimeSinceStartupAsDouble + SplashReadinessTimeout;
        while (!splashDestinationReady && Time.realtimeSinceStartupAsDouble < readyDeadline)
            yield return null;

        stagingSplashDestination = false;
        if (!splashDestinationReady)
            Debug.LogWarning("[Splash] Destination popup readiness timed out. Revealing Main to avoid trapping startup.");

        // Let Main draw the staged popup under the fully covered frame.
        yield return null;

        while (clock < clip.length)
        {
            clock = Mathf.Min(clip.length, clock + Time.unscaledDeltaTime);
            // Match Win Skip and keep this frame covered even if a slow frame
            // would otherwise step past both the cue and the start of the reveal.
            if (splashMenuAnimator != null && clock >= menuHandoffAt)
            {
                clock = menuHandoffAt;
                ReleaseSplashMainMenu();
            }

            SampleSplashCurtain(clock);
            yield return null;
        }

        Destroy(splashHost);
    }

    private void SampleSplashCurtain(float time)
    {
        playback.SetTime(time);
        graph.Evaluate(0f);
    }

    public void Play(Action onCovered, Action onFinished, Action onCoveredHandoff = null, int? sortingOrder = null)
    {
        covered = onCovered;
        coveredHandoff = onCoveredHandoff;
        if (sortingOrder.HasValue && curtainCanvas != null)
            curtainCanvas.sortingOrder = sortingOrder.Value;
        finished = onFinished;
        if (clip == null || clip.length <= 0f || animator == null || inputBlocker == null)
        {
            EndTransition();
            return;
        }

        playback = AnimationPlayableUtilities.PlayClip(animator, clip, out graph);
        graph.SetTimeUpdateMode(DirectorUpdateMode.UnscaledGameTime);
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

    private void LateUpdate()
    {
        if (splashLoad == null && graph.IsValid() && playback.GetTime() >= clip.length)
            EndTransition();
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

        if (graph.IsValid())
            graph.Destroy();
    }
}
