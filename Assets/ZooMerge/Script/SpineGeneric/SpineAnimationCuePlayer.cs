
using System;
using System.Collections.Generic;
using UnityEngine;
using Spine.Unity;

[DisallowMultipleComponent]
public class SpineAnimationCuePlayer : MonoBehaviour
{
    // ============================================================
    // QUEUED ANIMATION
    // ============================================================

    [Serializable]
    private class QueuedAnimation
    {
        public string animationName;

        public bool loop;

        [Min(0.01f)]
        public float playbackSpeed = 1f;

        [Header("Transition")]
        public bool overrideMixDuration;

        [Min(0f)]
        public float mixDuration = 0.15f;
    }

    // ============================================================
    // ANIMATION CUE
    // ============================================================

    [Serializable]
    private class AnimationCue
    {
        [Header("ID")]
        public string id;

        [Header("Target")]
        public SkeletonGraphic skeletonGraphic;

        [Header("Animation")]
        public string animationName;

        public bool loop;

        [Min(0)]
        public int trackIndex = 0;

        [Min(0.01f)]
        public float playbackSpeed = 1f;

        [Header("Transition")]
        public bool overrideMixDuration;

        [Min(0f)]
        public float mixDuration = 0.15f;

        [Header("Queued Animations")]
        [Tooltip(
            "Animations played automatically after " +
            "the main animation, in list order."
        )]
        public List<QueuedAnimation> queuedAnimations =
            new();
    }

    [Header("Spine Animation Cues")]
    [SerializeField]
    private List<AnimationCue> cues = new();

    private readonly Dictionary<string, AnimationCue>
        cueCache = new();

    // ============================================================
    // INITIALIZATION
    // ============================================================

    private void Awake()
    {
        BuildCache();
    }

    private void BuildCache()
    {
        cueCache.Clear();

        foreach (AnimationCue cue in cues)
        {
            if (cue == null ||
                string.IsNullOrWhiteSpace(cue.id))
            {
                continue;
            }

            if (cueCache.ContainsKey(cue.id))
            {
                Debug.LogWarning(
                    $"[SpineAnimationCuePlayer] " +
                    $"Duplicate cue ID: '{cue.id}'.",
                    this
                );
            }

            cueCache[cue.id] = cue;
        }
    }

    // ============================================================
    // PLAY ANIMATION CUE
    // ============================================================

    public void PlayCue(string cueId)
    {
        if (string.IsNullOrEmpty(cueId))
            return;

        if (!cueCache.TryGetValue(
                cueId,
                out AnimationCue cue))
        {
            Debug.LogWarning(
                $"[SpineAnimationCuePlayer] " +
                $"Cue '{cueId}' was not found.",
                this
            );

            return;
        }

        if (cue.skeletonGraphic == null)
        {
            Debug.LogWarning(
                $"[SpineAnimationCuePlayer] " +
                $"SkeletonGraphic missing for '{cueId}'.",
                this
            );

            return;
        }

        var state =
            cue.skeletonGraphic.AnimationState;

        var skeleton =
            cue.skeletonGraphic.Skeleton;

        if (state == null || skeleton == null)
        {
            Debug.LogWarning(
                $"[SpineAnimationCuePlayer] " +
                $"Skeleton is not initialized for '{cueId}'.",
                this
            );

            return;
        }

        var animation =
            skeleton.Data.FindAnimation(
                cue.animationName
            );

        if (animation == null)
        {
            Debug.LogWarning(
                $"[SpineAnimationCuePlayer] " +
                $"Animation '{cue.animationName}' was not found.",
                this
            );

            return;
        }

        // --------------------------------------------
        // PLAY MAIN ANIMATION
        // --------------------------------------------

        var entry =
            state.SetAnimation(
                cue.trackIndex,
                animation,
                cue.loop
            );

        entry.TimeScale =
            cue.playbackSpeed;

        if (cue.overrideMixDuration)
        {
            entry.MixDuration =
                cue.mixDuration;
        }

        // --------------------------------------------
        // QUEUE FOLLOW-UP ANIMATIONS
        // --------------------------------------------

        if (cue.queuedAnimations == null ||
            cue.queuedAnimations.Count == 0)
        {
            return;
        }

        Spine.TrackEntry previousEntry = entry;

        foreach (
            QueuedAnimation queued
            in cue.queuedAnimations)
        {
            if (queued == null ||
                string.IsNullOrWhiteSpace(
                    queued.animationName))
            {
                continue;
            }

            var nextAnimation =
                skeleton.Data.FindAnimation(
                    queued.animationName
                );

            if (nextAnimation == null)
            {
                Debug.LogWarning(
                    $"[SpineAnimationCuePlayer] " +
                    $"Queued animation " +
                    $"'{queued.animationName}' " +
                    $"was not found in cue '{cueId}'.",
                    this
                );

                continue;
            }

            var queuedEntry =
                state.AddAnimation(
                    cue.trackIndex,
                    nextAnimation,
                    queued.loop,
                    0f
                );

            queuedEntry.TimeScale =
                queued.playbackSpeed;

            if (queued.overrideMixDuration)
            {
                queuedEntry.MixDuration =
                    queued.mixDuration;
            }

            // Start after the previous animation
            // reaches its end.
            queuedEntry.Delay =
                previousEntry.TrackComplete;

            previousEntry = queuedEntry;
        }
    }

    // ============================================================
    // ANIMATION EVENT
    // ============================================================

    public void AE_PlaySpineCue(string cueId)
    {
        PlayCue(cueId);
    }
}
