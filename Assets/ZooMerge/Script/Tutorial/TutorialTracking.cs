using System;
using System.Collections.Generic;
using Firebase.Auth;
using UnityEngine;
using Attempt = TutorialTrackingStore.Attempt;
using Tap = TutorialTrackingStore.Tap;

internal static class TutorialTracking
{
    // Configure an approved UTC Unix millisecond cutoff to enable the cohort.
    // Zero preserves the legacy tutorial and performs no tracking.
    internal static readonly long RolloutUtcMs = 1L;
    internal static bool Enabled => RolloutUtcMs > 0;
    internal static bool Sealed { get; private set; }
    internal static int Boot { get; private set; }
    private static bool eligible;
    private static string owner;
    private static Attempt attempt;
    private static readonly List<AnimatorClipInfo> clips = new List<AnimatorClipInfo>(2);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        Begin();
        if (Enabled) FirebaseInitializer.BootComplete = false;
    }

    internal static int Begin()
    {
        Boot++;
        Sealed = eligible = false;
        owner = null;
        attempt = null;
        return Boot;
    }

    internal static void Seal(int boot)
    {
        if (boot == Boot) Sealed = true;
    }

    internal static bool Matches(string uid) => !string.IsNullOrEmpty(uid) &&
        FirebaseInitializer.IsReady && FirebaseAuth.DefaultInstance.CurrentUser?.UserId == uid;

    internal static void Observe(int boot, string uid, bool completed)
    {
        if (TutorialReplayBoot.SuppressTracking || !Enabled || boot != Boot || Sealed || !Matches(uid)) return;
        owner = uid;
        TutorialTrackingStore.RecoverInterrupted(uid);
        if (completed) TutorialTrackingStore.Acknowledge(uid);
        var pending = TutorialTrackingStore.Read(uid, "pending");
        if (!completed && pending != null) CloudSaveManager.SaveTutorialOutcome(uid, pending);
        var metadata = FirebaseAuth.DefaultInstance.CurrentUser.Metadata;
        eligible = !completed && pending == null && !TutorialTrackingStore.Acknowledged(uid)
            && metadata != null && metadata.CreationTimestamp >= (ulong)RolloutUtcMs;
    }

    internal static bool CanStart => !Enabled || (eligible && Matches(owner));
    internal static void StartAttempt()
    {
        if (TutorialReplayBoot.SuppressTracking || !Enabled || !CanStart) return;
        if (attempt?.intro != null) TutorialTrackingStore.RecoverInterrupted(owner);
        attempt = new Attempt { id = Guid.NewGuid().ToString("N") };
    }

    private static bool Active => attempt != null && attempt.route == null && Matches(owner);
    private static Tap NewTap(double opened) => new Tap {
        elapsedMs = Math.Max(0L, (long)((Time.realtimeSinceStartupAsDouble - opened) * 1000)),
        utcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
    };

    private static AnimationClip Sample(Animator animator, bool next, out int frame, out float weight)
    {
        frame = 0;
        weight = 0;
        if (next) animator.GetNextAnimatorClipInfo(0, clips);
        else animator.GetCurrentAnimatorClipInfo(0, clips);
        AnimationClip clip = null;
        foreach (var item in clips)
            if (item.clip != null && (clip == null || item.weight > weight))
            {
                clip = item.clip;
                weight = item.weight;
            }
        if (clip == null) return null;
        var state = next ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
        float fraction = state.loop ? Mathf.Repeat(state.normalizedTime, 1f) : Mathf.Clamp01(state.normalizedTime);
        frame = Mathf.FloorToInt(fraction * clip.length * clip.frameRate);
        return clip;
    }

    internal static void IntroTap(Animator animator, double opened)
    {
        if (!Active || attempt.intro != null) return;
        var tap = NewTap(opened);
        tap.stage = "intro_unknown";
        if (animator != null && animator.isActiveAndEnabled && animator.layerCount > 0)
        {
            tap.clip = Sample(animator, false, out tap.frame, out _)?.name;
            if (animator.IsInTransition(0))
                tap.blendClip = Sample(animator, true, out tap.blendFrame, out tap.blendWeight)?.name;
            const string prefix = "OpeningTutorialPopupAnimation_";
            if (tap.clip != null && tap.clip.StartsWith(prefix, StringComparison.Ordinal))
                tap.stage = "intro_" + tap.clip.Substring(prefix.Length).ToLowerInvariant();
            if (tap.stage == "intro_in" && tap.frame >= 283) tap.stage = "intro_in_prefilled_line_2";
        }
        attempt.intro = tap;
        TutorialTrackingStore.Put(owner, "open", attempt);
        PlayerPrefs.Save();
    }

    internal static void WinTap(double opened)
    {
        if (!Active || attempt.win != null) return;
        attempt.win = NewTap(opened);
        attempt.win.stage = "win_before_welcome";
    }

    internal static void Complete()
    {
        if (!Active) return;
        eligible = false;
        attempt.route = attempt.win == null ? "continue" : "win_skip";
        TutorialTrackingStore.Put(owner, "pending", attempt);
        TutorialTrackingStore.Put(owner, "open", null);
        PlayerPrefs.Save();
        CloudSaveManager.SaveTutorialOutcome(owner, attempt);
    }
}
