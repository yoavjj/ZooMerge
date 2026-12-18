using UnityEngine;

internal static class TutorialReplayBoot
{
    private const string NextLaunchKey = "Debug.TutorialReplay.NextLaunch";
#if !UNITY_EDITOR && (UNITY_IOS || UNITY_ANDROID)
    internal static readonly bool ControlAvailable = true;
#else
    internal static readonly bool ControlAvailable = false;
#endif
    internal static bool Armed => ControlAvailable && PlayerPrefs.GetInt(NextLaunchKey, 0) == 1;
    internal static bool MobileReplayLaunch { get; private set; }
    internal static bool Playing { get; private set; }
    private static bool claimed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        Playing = claimed = false;
        MobileReplayLaunch = Armed;
        if (MobileReplayLaunch) SetArmed(false);
    }

    internal static void SetArmed(bool armed)
    {
        if (!ControlAvailable || armed == Armed) return;
        if (armed) PlayerPrefs.SetInt(NextLaunchKey, 1);
        else PlayerPrefs.DeleteKey(NextLaunchKey);
        PlayerPrefs.Save();
    }

    internal static bool SuppressTracking
    {
        get
        {
#if UNITY_EDITOR
            return true;
#else
            return MobileReplayLaunch;
#endif
        }
    }

    internal static bool StartInMain(bool inspectorStart)
    {
#if UNITY_EDITOR
        Playing = inspectorStart;
        return Playing;
#else
        Playing = MobileReplayLaunch && !claimed;
        claimed |= Playing;
        if (MobileReplayLaunch) return Playing;
        return inspectorStart && (!TutorialTracking.Sealed || TutorialTracking.CanStart);
#endif
    }

    internal static void Finish() => Playing = false;
}
