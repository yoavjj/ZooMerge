using UnityEngine;
using UnityEngine.UI;
using TMPro;
using static BallEventManager;
using System.Collections;

public class GameHealthManager : MonoBehaviour
{
    [SerializeField] private Slider healthSlider;
    [SerializeField] private TextMeshProUGUI healthText;
    [SerializeField] private AnimationCurve sliderEase = AnimationCurve.Linear(0, 0, 1, 1);

    [Header("DEBUG (Editor Only)")]
    [SerializeField] private bool debugOverrideHealth = false;
    [SerializeField] private int debugHealthValue = 1;

    private GameObject activeMissZoneInstance;

    private HealthTween healthTween;
    private int currentHealth;
    private bool sessionEnded = false;
    private bool isAnimatingToZero = false; // guard flag

    private void Start()
    {
        FirebaseInitializer.WaitForFirebase(
            onReady: InitializeHealth,
            onError: err => Debug.LogError($"Firebase error in GameHealthManager: {err}")
        );
    }

    private void InitializeHealth()
    {
        // ✅ Use current level data instead of global enemy_health
        var currentLevel = MergeLevelManager.GetCurrentLevel();
        currentHealth = GetEnemyMaxHealth();

#if UNITY_EDITOR
        if (debugOverrideHealth &&
            !TutorialController.IsActive)
        {
            currentHealth = Mathf.Max(0, debugHealthValue);
        }
#endif

        // ✅ Setup UI slider
        healthSlider.minValue = 0f;
        healthSlider.maxValue = 1f;
        healthSlider.value = 1f;

        healthTween = new HealthTween(this);
        UpdateHealthText();

        BallEventManager.OnEnemyHitWithScore += OnEnemyHitWithScore;
        OnSessionStarted += ResetHealth;
        OnEnemyAdvanced += ResetHealth;

        Debug.Log($"❤️ Initialized with {currentHealth} HP for Galaxy {MergeLevelManager.CurrentGalaxyId} Level {MergeLevelManager.CurrentLevelInGalaxy}");
    }

    private void OnDestroy()
    {
        BallEventManager.OnEnemyHitWithScore -= OnEnemyHitWithScore;
        OnSessionStarted -= ResetHealth;
        OnEnemyAdvanced -= ResetHealth;
        //BallEventManager.OnEnemyAdvanced -= () => StartCoroutine(DelayedResetHealth(10f)); // or however many seconds you want

    }

    private void OnEnemyHitWithScore(
        GameObject enemy,
        int damage)
    {
        HandleEnemyHit(enemy, damage);
    }


    private void HandleEnemyHit(
        GameObject enemy,
        int damage)
    {
        if (sessionEnded ||
            isAnimatingToZero ||
            BallEventManager.IsGameOver)
        {
            return;
        }

        int previousHealth = currentHealth;
        float previousSlider = healthSlider.value;

        currentHealth -= damage;
        currentHealth = Mathf.Max(0, currentHealth);

        float toSlider =
            NormalizeHealthToSlider(currentHealth);

        bool isTutorial =
            TutorialController.IsActive;

        // ============================================================
        // ENEMY REACHED ZERO HP
        // ============================================================

        if (currentHealth <= 0)
        {
            isAnimatingToZero = true;

            if (isTutorial)
            {
                TutorialController.Instance?
                    .PrepareTutorialVictory(enemy);
            }
        }

        healthTween.AnimateSliderAndText(
            healthSlider,
            healthText,
            previousSlider,
            toSlider,
            previousHealth,
            currentHealth,
            sliderEase,
            0.35f,
            onComplete: () =>
            {
                if (currentHealth > 0 || sessionEnded)
                    return;

                sessionEnded = true;
                isAnimatingToZero = false;

                if (BallEventManager.IsGameOver)
                    return;

                StartCoroutine(
                    StopAndDestroyGameOverBallsAfterWin(3f)
                );

                // ====================================================
                // TUTORIAL VICTORY
                // ====================================================

                if (isTutorial)
                {
                    Debug.Log(
                        "[GameHealthManager] " +
                        "Tutorial enemy defeated."
                    );

                    // Preserve the existing end-of-enemy lifecycle.
                    BallEventManager.RaiseEnemySessionEnded();

                    BallEventManager.RaiseGameOver(
                        null,
                        GameOverReason.Won
                    );

                    BallEventManager.RaiseSessionWonAnimation();

                    // Wait for the enemy's death animation,
                    // then open TutorialWinPopup.
                    TutorialController.Instance?
                        .PlayTutorialVictory();

                    // IMPORTANT:
                    // Do not advance normal level progression.
                    // Do not grant normal level rewards.
                    return;
                }

                // ====================================================
                // NORMAL GAMEPLAY
                // ====================================================

                if (MergeLevelManager.TryAdvanceEnemy())
                {
                    PlayerProgress.CaptureFromManagers();

                    AnalyticsEvents.MidLevelComplete(
                        MergeLevelManager.CurrentEnemyIndex - 1
                    );

                    Debug.Log(
                        "Enemy defeated! Preparing next enemy..."
                    );

                    ShowEnemyTransitionMessage();
                }
                else
                {
                    Debug.Log(
                        "All enemies defeated! Level complete."
                    );

                    PlayerProgress.CaptureFromManagers();

                    if (BallEventManager.IsGameOver)
                        return;

                    SavePendingHeartReward();
                    SavePendingSpaceshipSkinReward();

                    UnlockCoinCooldownFeatureReward();
                    UnlockBallUnlockFeatureReward();

                    RetryRefillPricingRuntime.ResetPurchaseCount();

                    AnalyticsEvents.GalaxyLevelComplete();

                    CloudSaveManager.AddGalaxyLevelComplete();

                    PlayerProgress.OnLevelCompleted(
                        MergeLevelManager.CurrentGalaxyId,
                        MergeLevelManager.CurrentLevelInGalaxy
                    );

                    MergeLevelManager.MarkLevelCompletePending();

                    BallEventManager.RaiseEnemySessionEnded();

                    BallEventManager.RaiseGameOver(
                        null,
                        GameOverReason.Won
                    );

                    BallEventManager.RaiseSessionWonAnimation();
                }
            }
        );
    }

    private void UnlockCoinCooldownFeatureReward()
    {
        LevelCompletionReward reward =
            MergeLevelManager.CurrentLevelCompletionReward;

        if (reward == null)
            return;

        if ((reward.rewardType &
             LevelRewardType.CoinCooldownFeature) == 0)
        {
            return;
        }

        CooldownRewardProgress.UnlockFeature();

        Debug.Log(
            "[GameHealthManager] " +
            "Coin Cooldown feature unlocked."
        );
    }

    private IEnumerator StopAndDestroyGameOverBallsAfterWin(float delay)
    {
        // 1) stop countdown immediately
        var toDestroy = new System.Collections.Generic.List<BallInfo>();

        foreach (var ball in BallRegistry.ActiveBalls)
        {
            if (ball == null) continue;

            var dc = ball.DropController;
            if (dc != null && dc.IsTouchingGameOver)
            {
                dc.CancelGameOverCountdown();
                toDestroy.Add(ball);
            }
        }

        // 2) wait (so win popup/anim can play)
        yield return new WaitForSeconds(delay);

        // 3) destroy them
        foreach (var ball in toDestroy)
        {
            if (ball == null) continue;
            BallRegistry.Unregister(ball);
            Destroy(ball.gameObject);
        }
    }

    private void UnlockBallUnlockFeatureReward()
    {
        LevelCompletionReward reward = MergeLevelManager.CurrentLevelCompletionReward;

        if (reward == null)
            return;

        if ((reward.rewardType & LevelRewardType.BallUnlockFeature) == 0)
            return;

        BallUnlockFeatureProgress.UnlockFeature();

        Debug.Log("[GameHealthManager] Ball Unlock feature unlocked.");
    }

    private void SavePendingHeartReward()
    {
        LevelCompletionReward reward = MergeLevelManager.CurrentLevelCompletionReward;

        if (reward == null)
            return;

        if ((reward.rewardType & LevelRewardType.Heart) == 0)
            return;

        int amount = Mathf.Max(1, reward.amount);

        // Keep retries unlimited through the first kit flight, wherever it is configured.
        bool keepUnlimitedUntilCollected = !HeartFeatureProgress.HasShownFtue ||
            PlayerProgress.IsTutorialUnlimited(
                MergeLevelManager.CurrentGalaxyId,
                MergeLevelManager.CurrentLevelInGalaxy
            );

        // First Heart reward also unlocks the Heart feature.
        HeartFeatureProgress.UnlockFeature();

        PlayerProgress.SetPendingHeartReward(
            amount,
            keepUnlimitedUntilCollected
        );

        Debug.Log($"[GameHealthManager] Pending heart reward saved: {amount}");
    }

    private void ShowEnemyTransitionMessage()
    {
        // 1. ONLY tracked enemy destroys
        BallEventManager.RaiseEnemySessionEnded();

        // 2. show popup
        //PopupManager.Instance?.ShowEnemyDefeatedMessage();

        // 3. delay then spawn next
        Invoke(nameof(StartNextEnemy), 1.5f);
    }

    private void StartNextEnemy()
    {
        // Off‐subscribe or guard to prevent multiple calls
        CancelInvoke(nameof(StartNextEnemy));  // just in case

        int nextEnemyId = MergeLevelManager.GetCurrentEnemyId();
    }

    private void UpdateHealthText()
    {
        if (healthText != null)
            healthText.text = currentHealth.ToString();
    }


    private IEnumerator DelayedResetHealth(float delay)
    {
        yield return new WaitForSeconds(delay);
        ResetHealth();
    }

    private void ResetHealth()
    {
        sessionEnded = false;
        isAnimatingToZero = false;

        // ✅ Get current enemy health
        var currentLevel = MergeLevelManager.GetCurrentLevel();
        currentHealth = GetEnemyMaxHealth();

#if UNITY_EDITOR
        if (debugOverrideHealth &&
            !TutorialController.IsActive)
        {
            currentHealth = Mathf.Max(0, debugHealthValue);
        }
#endif

        // ✅ Hardcode the slider to always animate from 0.2 to 1
        float fromSlider = 0f;
        int fromHealth = Mathf.RoundToInt(currentHealth * fromSlider); // optional, could be 0

        float toSlider = 1f; // always fill to full

        healthTween.AnimateSliderAndText(
            healthSlider,
            healthText,
            fromSlider,
            toSlider,
            fromHealth,
            currentHealth,
            sliderEase,
            1.2f, // 👈 slower refill animation
                onComplete: () =>
    {
        // ✅ Destroy miss zone once slider finishes animating back to full
        if (activeMissZoneInstance != null)
        {
            Destroy(activeMissZoneInstance);
            activeMissZoneInstance = null;
            //Debug.Log("[GameHealthManager] MissZone prefab destroyed after health reset.");
        }
    }
        );

        Debug.Log($"🔄 Health reset for Galaxy {MergeLevelManager.CurrentGalaxyId} Level {MergeLevelManager.CurrentLevelInGalaxy} ({currentHealth} HP)");
    }

    private void SavePendingSpaceshipSkinReward()
    {
        LevelCompletionReward reward =
            MergeLevelManager.CurrentLevelCompletionReward;

        if (reward == null)
            return;

        if ((reward.rewardType &
             LevelRewardType.SpaceshipSkin) == 0)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(
                reward.spaceshipSkinId))
        {
            return;
        }

        SpaceshipSkinProgress.SetPendingSkinReward(
            reward.spaceshipSkinId,
            reward.allowReject
        );

        Debug.Log(
            $"[GameHealthManager] Pending spaceship skin saved: " +
            $"{reward.spaceshipSkinId}, " +
            $"AllowReject={reward.allowReject}"
        );
    }

    private float NormalizeHealthToSlider(int health)
    {
        float minVisual = 0.2f;

        float normalized =
            Mathf.Clamp01(
                (float)health / GetEnemyMaxHealth()
            );

        return Mathf.Lerp(
            minVisual,
            1f,
            normalized
        );
    }

    public void Debug_SetHpNow()
    {
        currentHealth = Mathf.Max(0, debugHealthValue);
        isAnimatingToZero = false;
        sessionEnded = false;

        UpdateHealthText();
        if (healthSlider != null)
            healthSlider.value = NormalizeHealthToSlider(currentHealth);
    }

    private int GetEnemyMaxHealth()
    {
        // TUTORIAL HEALTH
        if (TutorialController.IsActive &&
            TutorialController.Instance != null)
        {
            return TutorialController.Instance.TutorialEnemyHealth;
        }

        // NORMAL GAMEPLAY HEALTH
        return Mathf.Max(
            1,
            MergeLevelManager.GetCurrentEnemyHealth()
        );
    }
}
