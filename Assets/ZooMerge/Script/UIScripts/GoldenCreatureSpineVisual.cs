using UnityEngine;
using Spine.Unity;

/// <summary>Samples the Spine pose at the main Animator's time; opacity is animated directly on SkeletonGraphic.</summary>
[ExecuteAlways]
[DefaultExecutionOrder(-50)]
public sealed class GoldenCreatureSpineVisual : MonoBehaviour
{
    [SerializeField] private SkeletonGraphic visual;
    [SerializeField, Min(0f)] private float spinePlaybackTime;

    private float lastTime = -1f;
    private Color lastColor;
    private Spine.Skeleton lastSkeleton;

    private void OnEnable()
    {
        lastTime = -1f;
        Sync();
    }

    private void LateUpdate() => Sync();

    private void Sync()
    {
        if (visual == null) return;

        // Keep the renderer alive: toggling it during the gold flash reset the pose and flickered.
        visual.freeze = true;
        if (!visual.enabled) visual.enabled = true;
        visual.Initialize(false);
        if (!visual.IsValid) return;

        Color tint = visual.color;
        float time = Mathf.Max(0f, spinePlaybackTime);
        var skeleton = visual.Skeleton;
        if (lastSkeleton == skeleton && lastTime == time && lastColor == tint) return;

        var track = visual.AnimationState.GetCurrent(0);
        if (track == null) track = visual.AnimationState.SetAnimation(0, visual.startingAnimation, true);
        // Sample the same pose for the same timeline frame in Play Mode and Edit Mode.
        // At time zero this is the actual first animation frame, not the setup pose.
        skeleton.SetToSetupPose();
        track.TrackTime = time;
        visual.UpdateMode = UpdateMode.FullUpdate;
        visual.Update(0f);
        visual.UpdateMesh();

        lastSkeleton = skeleton;
        lastTime = time;
        lastColor = tint;
    }
}
