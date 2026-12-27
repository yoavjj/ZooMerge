using System.Collections;
using Spine.Unity;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

#if UNITY_IOS
using Unity.Advertisement.IosSupport;
#endif

public class SplashScreenController : MonoBehaviour
{
    [Header("Splash Visual Warmup")]
    [SerializeField] private GameObject startupBlackCover;
    [SerializeField] private CanvasRenderer startupBlackCoverRenderer;
    [SerializeField, Min(0f)] private float startupCoverFadeDuration = 1f;
    [SerializeField] private SkeletonGraphic[] splashCharacters;

    private static readonly ProfilerMarker SplashSpineActivation =
        new ProfilerMarker("LittleArk.Splash.ActivateSpine");
    private static readonly ProfilerMarker SplashReveal =
        new ProfilerMarker("LittleArk.Splash.Reveal");

    [Header("Shader Preload")]
    [SerializeField]
    private ShaderPreloader shaderPreloader;

    private Coroutine shaderWarmupRoutine;

    [Header("Connection Lost Popup")]
    [SerializeField] private PrefabLibrary prefabLibrary;
    [SerializeField] private Transform popupContainer;

    private const string CONNECTION_LOST_POPUP =
        "ConnectionLostPopup";

    private GameObject connectionLostInstance;

    [Header("Scene To Load")]
    [SerializeField] private string mainSceneName = "Main";

    [Header("Splash To Tutorial")]
    [SerializeField] private TutorialSkipTransition splashTutorialCurtain;
    [SerializeField] private Camera splashTransitionCamera;
    [SerializeField, Min(0f)] private float tutorialCurtainDelay = 0.25f;
#if UNITY_EDITOR
    [SerializeField] private bool previewTutorialCurtainInEditor = true;
#endif

    [Header("Managers To Preload")]
    [SerializeField] private AdManager adManagerPrefab;

    [Header("UI")]
    [SerializeField] private Slider progressSlider;
    [SerializeField] private TextMeshProUGUI progressText;

    [Header("User Persona UI")]
    [SerializeField] private TextMeshProUGUI userIdText;

    [Header("Optional")]
    [SerializeField] private float minSplashTime = 1.0f;
    [SerializeField] private float maxWaitTime = 8.0f;

    [Header("Step Timing")]
    [SerializeField] private float attMaxWaitTime = 6.0f;
    [SerializeField] private float stepLerpTime = 0.25f;

    [Header("Startup Delay")]
    [SerializeField] private float startDelay = 0.3f;

    private bool firebaseDone = false;
    private bool adManagerCreated = false;
    private bool attDone = false;
    private bool progressSynced = false;

    private float startTime;
    private float displayed = 0f;

    private float _currentTarget = 0f;
    private float _stepFrom = 0f;
    private float _stepTo = 0f;
    private float _stepT = 1f; // 1 = finished

    private int tutorialBoot;

    private IEnumerator Start()
    {
        // Let the already-active black cover render before any warmup work.
        if (startupBlackCover != null)
            yield return null;

        tutorialBoot = TutorialTracking.Begin();
        AnalyticsEvents.SessionStart();

        startTime = Time.time;
        SetProgress(0f);

        // --------------------------------
        // 1. LOCAL FAST RESUME
        // --------------------------------

        GameInventory.Instance.LoadFromPrefs();

        int g =
            PlayerPrefs.GetInt(
                "PROG_LastGalaxyId",
                1
            );

        int l =
            PlayerPrefs.GetInt(
                "PROG_LastLevelInGalaxy",
                1
            );

        MergeLevelManager.SetProgress(
            g,
            l
        );

        UserIdUIHelper.RefreshText(
            userIdText
        );

        if (startupBlackCover != null)
        {
            yield return WarmSplashVisuals();
            startTime = Time.time;
            yield return FadeStartupCover();
        }

        // Count the reveal toward the existing delay rather than adding to it.
        float remainingStartDelay = startDelay - (Time.time - startTime);
        if (remainingStartDelay > 0f)
            yield return new WaitForSeconds(remainingStartDelay);

        // --------------------------------
        // 3. LEGACY SHADER PREWARM (no black cover assigned)
        // --------------------------------

        if (startupBlackCover == null && shaderPreloader != null)
        {
            shaderWarmupRoutine =
                StartCoroutine(
                    shaderPreloader.Prewarm()
                );
        }

        // --------------------------------
        // 4. INTERNET CHECK FIRST
        // --------------------------------
        //
        // Boot stops here while offline.
        // The popup stays active until the user
        // successfully reconnects and continues.

        yield return StartCoroutine(
            EnsureInternetConnection()
        );

        Debug.Log(
            "[Splash] Startup connection check finished."
        );

        // --------------------------------
        // 5. CREATE AD MANAGER
        // --------------------------------
        //
        // Only create network-dependent services
        // after internet has been confirmed.

        if (adManagerPrefab != null &&
            AdManager.Instance == null)
        {
            Instantiate(
                adManagerPrefab
            );
        }

        // --------------------------------
        // 6. SESSION MUSIC PREWARM
        // --------------------------------

        if (AudioManager.Instance != null)
        {
            StartCoroutine(
                AudioManager.Instance
                    .PrewarmSessionMusic()
            );
        }

        // --------------------------------
        // 7. FIREBASE + REMOTE CONFIG
        // --------------------------------

        FirebaseInitializer.WaitForFirebase(
            onReady: () =>
            {
                // Sync progress first.
                CloudSaveManager.SyncProgressFromCloud(
                    () =>
                    {
                        // Then sync economy.
                        CloudSaveManager.SyncEconomyFromCloud(
                            () =>
                            {
                                progressSynced = true;
                                firebaseDone = true;
                            }
                        );
                    }, tutorialBoot
                );
            },
            onError: error =>
            {
                Debug.LogError(
                    $"[Splash] Firebase failed: {error}"
                );

                // Continue using local data if Firebase
                // still fails after internet was confirmed.
                progressSynced = true;
                firebaseDone = true;
            }
        );

        // --------------------------------
        // 8. CONTINUE NORMAL BOOT FLOW
        // --------------------------------

        yield return StartCoroutine(
            BootRoutine()
        );
    }

    private IEnumerator WarmSplashVisuals()
    {
        if (shaderPreloader != null)
            yield return shaderPreloader.Prewarm();

        int count = splashCharacters != null ? splashCharacters.Length : 0;
        float[] playbackSpeeds = count > 0 ? new float[count] : null;

        for (int i = 0; i < count; i++)
        {
            SkeletonGraphic character = splashCharacters[i];
            if (character == null)
                continue;

            // Build the real UI mesh at the first pose, without advancing the idle.
            using (SplashSpineActivation.Auto())
            {
                playbackSpeeds[i] = character.timeScale;
                character.timeScale = 0f;
                character.gameObject.SetActive(true);
                character.Update(0f);
            }

            // Spread initialization and first render across frames on mobile.
            yield return null;
        }

        // The final character has rendered behind the cover. Resume the idles for the fade.
        for (int i = 0; i < count; i++)
        {
            SkeletonGraphic character = splashCharacters[i];
            if (character != null)
                character.timeScale = playbackSpeeds[i];
        }
    }

    private IEnumerator FadeStartupCover()
    {
        if (startupBlackCoverRenderer != null)
        {
            if (startupCoverFadeDuration > 0f)
            {
                startupBlackCoverRenderer.SetAlpha(1f);
                float fadeStartedAt = Time.unscaledTime;
                yield return null;

                float elapsed = Time.unscaledTime - fadeStartedAt;
                while (elapsed < startupCoverFadeDuration)
                {
                    startupBlackCoverRenderer.SetAlpha(1f - elapsed / startupCoverFadeDuration);
                    yield return null;
                    elapsed = Time.unscaledTime - fadeStartedAt;
                }
            }

            startupBlackCoverRenderer.SetAlpha(0f);
        }

        using (SplashReveal.Auto())
            startupBlackCover.SetActive(false);
    }

    private IEnumerator BootRoutine()
    {
        float phaseStart = Time.time;

#if UNITY_IOS
        float attStartTime = -1f;   // start timing ATT once we know we're waiting for it
        bool attTimedOut = false;
#else
        bool attTimedOut = true;    // non-iOS: treat as done
#endif

        while (true)
        {
            // Step checks
            if (!adManagerCreated && AdManager.Instance != null)
                adManagerCreated = true;

#if UNITY_IOS
            // Start ATT timer once AdManager exists
            if (adManagerCreated && attStartTime < 0f)
                attStartTime = Time.time;

            if (!attDone)
                attDone = CheckATTDone();

            // If ATT is taking too long, stop waiting for it
            if (!attDone && attStartTime >= 0f && (Time.time - attStartTime) >= attMaxWaitTime)
                attTimedOut = true;
#endif

            // We check if the JSON is actually parsed!
            bool isJsonParsed = FirebaseInitializer.MergeScoreData != null && FirebaseInitializer.MergeScoreData.galaxies != null;

            // Stop waiting if it takes too long (e.g., bad internet connection)
            bool firebaseTimedOut = (!firebaseDone || !isJsonParsed) && (Time.time - phaseStart) >= maxWaitTime;

            if (firebaseTimedOut && TutorialTracking.Enabled && !TutorialTracking.Sealed)
                TutorialTracking.Seal(tutorialBoot);

            // Require BOTH the SDK to be done AND the JSON to be parsed AND the progress to be synced
            bool isDataFullyLoaded = (firebaseDone && isJsonParsed && progressSynced);

            // Progress target
            float target = 0f;
            if (isDataFullyLoaded || firebaseTimedOut) target = 0.5f;
            if (adManagerCreated) target = 0.75f;

            // Creep upward if waiting on Firebase download
            if (adManagerCreated && !(isDataFullyLoaded || firebaseTimedOut))
                target = Mathf.Max(target, 0.85f);

#if UNITY_IOS
            if (attDone || attTimedOut) target = 0.9f;
#else
            target = 0.9f;
#endif

            // Smooth step transitions
            if (!Mathf.Approximately(target, _currentTarget))
            {
                _currentTarget = target;
                _stepFrom = displayed;
                _stepTo = target;
                _stepT = 0f;
            }

            _stepT += Time.deltaTime / Mathf.Max(0.0001f, stepLerpTime);
            displayed = Mathf.Lerp(_stepFrom, _stepTo, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_stepT)));
            SetProgress(displayed);

            // The moment Firebase grabs the real ID, update the UI (replaces "Connecting..." for new players)
            if (!string.IsNullOrEmpty(
                FirebaseInitializer.UserId))
            {
                UserIdUIHelper.RefreshText(userIdText);
            }

#if UNITY_IOS
            bool canProceed = (attDone || attTimedOut);
#else
            bool canProceed = true;
#endif

            // PART 3: Only break the loop when the data is fully loaded!
            if ((isDataFullyLoaded || firebaseTimedOut) && canProceed && displayed >= 0.9f - 0.0001f)
                break;

            yield return null;
        }

        if (userIdText != null)
        {
            UserIdUIHelper.RefreshText(userIdText);
        }

        // Ensure minimum splash time
        float elapsed = Time.time - startTime;
        if (elapsed < minSplashTime)
            yield return new WaitForSeconds(minSplashTime - elapsed);

        TutorialTracking.Seal(tutorialBoot);
        FirebaseInitializer.BootComplete = true;

        // ========================================================
        // MAKE SURE SHADERS ARE READY
        // ========================================================

        if (shaderWarmupRoutine != null)
        {
            yield return shaderWarmupRoutine;

            shaderWarmupRoutine = null;
        }

        FirebaseInitializer.BootComplete =
            true;

        // Now load Main.
        yield return StartCoroutine(
            LoadMainSceneWithProgress()
        );

        // Do not enter Main until the future gameplay music
        // has been initialized by Unity/FMOD.
        if (AudioManager.Instance != null)
        {
            yield return new WaitUntil(
                () => AudioManager.Instance.IsSessionMusicPrewarmed
            );
        }
    }

    private IEnumerator LoadMainSceneWithProgress()
    {
        var op = SceneManager.LoadSceneAsync(mainSceneName);
        op.allowSceneActivation = false;

        // Unity async progress usually goes 0..0.9 until activation
        while (op.progress < 0.9f)
        {
            float t = Mathf.InverseLerp(0f, 0.9f, op.progress);   // 0..1
            float target = Mathf.Lerp(0.9f, 0.99f, t);            // 0.9..0.99

            displayed = Mathf.MoveTowards(displayed, target, Time.deltaTime * 1.2f);
            SetProgress(displayed);

            yield return null;
        }

        displayed = .99f;
        SetProgress(displayed);

        if (splashTutorialCurtain != null && UsesSplashCurtain())
        {
            if (TutorialSkipTransition.TryStartSplashHandoff(splashTutorialCurtain, op,
                splashTransitionCamera, progressSlider, progressText, tutorialCurtainDelay))
            {
                // The curtain owns activation and lives through the single-scene load.
                yield return op;
                yield break;
            }
        }

        // Fallback when the doors are not configured or are disabled in Editor.
        displayed = 1f;
        SetProgress(displayed);
        yield return null;
        op.allowSceneActivation = true;
    }

    private bool UsesSplashCurtain()
    {
#if UNITY_EDITOR
        // Only a Play run that actually starts from Splash reaches this controller.
        return previewTutorialCurtainInEditor;
#else
        return true;
#endif
    }

    private void SetProgress(float value01)
    {
        value01 = Mathf.Clamp01(value01);

        if (progressSlider != null)
            progressSlider.value = value01;

        if (progressText != null)
            progressText.text = Mathf.RoundToInt(value01 * 100f) + "%";
    }

    private bool CheckATTDone()
    {
#if UNITY_IOS
        var status = ATTrackingStatusBinding.GetAuthorizationTrackingStatus();
        return status != ATTrackingStatusBinding.AuthorizationTrackingStatus.NOT_DETERMINED;
#else
        return true; // Android/Editor
#endif
    }

    public void CopyUserIdToClipboard()
    {
        if (!UserIdUIHelper.TryCopyToClipboard())
            return;

        StartCoroutine(
            UserIdUIHelper.FlashCopiedFeedback(
                userIdText
            )
        );
    }

    private IEnumerator EnsureInternetConnection()
    {
        bool connected = false;

        yield return InternetConnectionChecker.Check(
            result => connected = result
        );

        if (connected)
            yield break;
        if (TutorialTracking.Enabled)
        {
            TutorialTracking.Seal(tutorialBoot);
            yield break;
        }

        Debug.LogWarning(
            "[Splash] No internet connection."
        );

        if (prefabLibrary == null ||
            popupContainer == null)
        {
            Debug.LogError(
                "[Splash] Missing PrefabLibrary or popup container."
            );

            yield break;
        }

        GameObject prefab =
            prefabLibrary.GetRaw(
                CONNECTION_LOST_POPUP
            );

        if (prefab == null)
        {
            Debug.LogError(
                "[Splash] ConnectionLostPopup not found."
            );

            yield break;
        }

        connectionLostInstance =
            Instantiate(
                prefab,
                popupContainer
            );

        ConnectionLostPopup popup =
            connectionLostInstance.GetComponent<
                ConnectionLostPopup
            >();

        if (popup == null)
        {
            Debug.LogError(
                "[Splash] ConnectionLostPopup component missing."
            );

            Destroy(connectionLostInstance);
            connectionLostInstance = null;

            yield break;
        }

        bool restored = false;

        popup.Initialize(
            () => restored = true
        );

        while (!restored)
            yield return null;

        connectionLostInstance = null;

        Debug.Log(
            "[Splash] Internet connection restored."
        );
    }
}
