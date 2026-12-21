using UnityEngine;

public static class CooldownRewardProgress
{
    private const string KEY_STEP_INDEX =
        "CooldownReward_StepIndex";

    private const string KEY_FEATURE_UNLOCKED =
        "CooldownReward_FeatureUnlocked";

    // Saved as 0 = unseen, 1 = intro shown, 2 = reopen reminder shown.
    private const string KEY_FTUE_SHOWN =
        "CooldownReward_FtueShown";

    private const string KEY_FTUE_AWAITING_CLAIM = "CooldownReward_FtueAwaitingClaim";

    private static bool ftueShownThisLaunch;
    private static bool claimHintPending;

    public static bool HasPendingClaimHint => claimHintPending;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetLaunchState()
    {
        ftueShownThisLaunch = false;
        claimHintPending = false;
    }

    public static int StepIndex
    {
        get =>
            PlayerPrefs.GetInt(
                KEY_STEP_INDEX,
                0
            );

        set =>
            PlayerPrefs.SetInt(
                KEY_STEP_INDEX,
                Mathf.Max(0, value)
            );
    }

    public static bool IsFeatureUnlocked =>
        PlayerPrefs.GetInt(
            KEY_FEATURE_UNLOCKED,
            0
        ) == 1;

    private static int FtueShowCount => PlayerPrefs.GetInt(KEY_FTUE_SHOWN, 0);

    public static bool ShouldShowFtue
    {
        get
        {
            if (!IsFeatureUnlocked || ftueShownThisLaunch)
                return false;

            int shown = FtueShowCount;
            return shown == 0 ||
                   (shown == 1 && PlayerPrefs.GetInt(KEY_FTUE_AWAITING_CLAIM, 0) == 1);
        }
    }

    public static void UnlockFeature()
    {
        if (IsFeatureUnlocked)
            return;

        PlayerPrefs.SetInt(
            KEY_FEATURE_UNLOCKED,
            1
        );

        PlayerPrefs.SetInt(
            KEY_FTUE_SHOWN,
            0
        );

        PlayerPrefs.Save();

        Debug.Log(
            "[CooldownRewardProgress] " +
            "Coin cooldown feature unlocked."
        );
    }

    public static void MarkFtueShown()
    {
        if (!ShouldShowFtue)
            return;

        ftueShownThisLaunch = true;
        PlayerPrefs.SetInt(KEY_FTUE_SHOWN, FtueShowCount + 1);
        PlayerPrefs.SetInt(KEY_FTUE_AWAITING_CLAIM, 1);
        PlayerPrefs.Save();
    }

    public static void QueueClaimHint()
    {
        if (IsFeatureUnlocked && PlayerPrefs.GetInt(KEY_FTUE_AWAITING_CLAIM, 0) == 1)
            claimHintPending = true;
    }

    public static void MarkClaimHintShown() => claimHintPending = false;

    // Saved together with the existing cooldown restart; no extra save or network call.
    public static void MarkClaimed()
    {
        claimHintPending = false;
        if (!IsFeatureUnlocked)
            return;

        if (FtueShowCount == 0)
            PlayerPrefs.SetInt(KEY_FTUE_SHOWN, 1);

        PlayerPrefs.DeleteKey(KEY_FTUE_AWAITING_CLAIM);
    }

    public static void ResetFeature()
    {
        ResetLaunchState();
        PlayerPrefs.DeleteKey(KEY_FEATURE_UNLOCKED);
        PlayerPrefs.DeleteKey(KEY_FTUE_SHOWN);
        PlayerPrefs.DeleteKey(KEY_FTUE_AWAITING_CLAIM);
        PlayerPrefs.DeleteKey(KEY_STEP_INDEX);
        PlayerPrefs.Save();
    }

    public static void AdvanceStepLoop(
        int stepCount)
    {
        if (stepCount <= 0)
        {
            StepIndex = 0;

            PlayerPrefs.Save();
            return;
        }

        StepIndex =
            (StepIndex + 1) %
            stepCount;

        PlayerPrefs.Save();
    }

    public static void ResetSteps()
    {
        StepIndex = 0;

        PlayerPrefs.Save();
    }

#if UNITY_EDITOR

    public static void DebugResetFeature()
    {
        ResetFeature();

        Debug.Log(
            "[CooldownRewardProgress] " +
            "Feature progress reset."
        );
    }

#endif
}