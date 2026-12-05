using UnityEngine;
using UnityEngine.AddressableAssets;
using static BallFactoryAddressables;
using System.Collections;

public class BallSpawner : MonoBehaviour
{
    [Header("Refs")]
    [SerializeField] private AddressableInstantiator instantiator;
    [SerializeField] private Transform spawnPoint;                 // where active ball appears
    [SerializeField] private Transform previewContainer;           // shows the "next" ball
    [SerializeField] private BallPicker picker;
    [SerializeField] private Transform ignoredSpawnChild;

    [SerializeField] private float previewScale = 1.0f; // constant scale for all previews

    private SpawnedBall previewBall;

    private GameObject previewGo;
    private BallSet.Entry queuedEntry;
    private string lastPickWhy;

    private bool useForcedEntry;
    private BallSet.Entry forcedEntry;

    private bool warmedUp = false;

    private SpawnedBall standbyBall;
    private GameObject standbyGo;
    private BallSet.Entry standbyEntry;

    public bool IsSessionWarm =>
    IsPrepared(previewBall, queuedEntry) &&
    IsPrepared(standbyBall, standbyEntry); 

    public void WarmupPreview()
    {
        warmedUp = true;

        // Make sure the visible preview matches
        // the player's CURRENT selection.
        if (!IsPrepared(previewBall, queuedEntry))
        {
            ClearPreview();
            PrepareNextPreview();
        }

        // Also create the next preview now,
        // while the Main Menu is still open.
        if (!IsPrepared(standbyBall, standbyEntry))
        {
            ClearStandbyPreview();
            PrepareStandbyPreview();
        }
    }

    public void EnsureSessionWarm()
    {
        WarmupPreview();
    }

    private void PrepareStandbyPreview()
    {
        if (IsPrepared(standbyBall, standbyEntry))
            return;

        ClearStandbyPreview();

        if ((!useForcedEntry && picker == null) ||
            previewContainer == null ||
            BallFactoryAddressables.Instance == null)
        {
            return;
        }

        if (!TryGetNextEntry(
            out BallSet.Entry entry,
            out string why))
        {
            Debug.LogWarning(
                $"[BallSpawner] Could not prepare standby preview: {why}"
            );

            return;
        }

        standbyEntry = entry;

        standbyBall =
            BallFactoryAddressables.Instance.SpawnEntryWithRefs(
                standbyEntry,
                previewContainer.position,
                previewContainer
            );

        standbyGo = standbyBall.root;

        if (!standbyBall.IsValid ||
            standbyGo == null)
        {
            Debug.LogWarning(
                "[BallSpawner] Standby preview spawn failed."
            );

            ClearStandbyPreview();
            return;
        }

        SetPreviewMode(
            standbyBall,
            true
        );

        standbyGo.transform.localScale =
            Vector3.one * previewScale;

        // Keep it instantiated so Spine data/materials/etc.
        // stay warm, but don't render it yet.
        standbyGo.SetActive(false);

        Debug.Log(
            $"[BallSpawner] Standby preview warmed: " +
            $"{standbyEntry.type} L{standbyEntry.level}"
        );
    }

    private void ClearStandbyPreview()
    {
        if (standbyGo != null &&
            BallFactoryAddressables.Instance != null)
        {
            BallFactoryAddressables.Instance.Despawn(
                standbyGo
            );
        }

        standbyGo = null;
        standbyBall = default;
        standbyEntry = null;
    }

    private bool PromoteStandbyToPreview()
    {
        if (!IsPrepared(
            standbyBall,
            standbyEntry))
        {
            return false;
        }

        previewBall = standbyBall;
        previewGo = standbyGo;
        queuedEntry = standbyEntry;

        standbyBall = default;
        standbyGo = null;
        standbyEntry = null;

        previewGo.transform.SetParent(
            previewContainer,
            worldPositionStays: true
        );

        previewGo.transform.position =
            previewContainer.position;

        previewGo.transform.localScale =
            Vector3.one * previewScale;

        previewGo.SetActive(true);

        SetPreviewMode(
            previewBall,
            true
        );

        previewBall.animator?.SetTrigger(
            "New"
        );

        return true;
    }

    public void BeginSession()
    {
        warmedUp = true;

        // The preview may have been generated before the player completed
        // or changed their selection. Rebuild it when it is no longer valid.
        if (!previewBall.IsValid ||
            queuedEntry == null ||
            !IsEntryAllowedForCurrentMode(queuedEntry))
        {
            ClearPreview();
            PrepareNextPreview();
        }

        if (!previewBall.IsValid || queuedEntry == null)
        {
            Debug.LogError(
                "[BallSpawner] Cannot begin session because no valid " +
                "selected ball entry could be prepared."
            );

            return;
        }

        bool promoted = PromotePreviewToActive(null);

        if (!promoted)
            return;

        // Use the ball we already warmed instead of spawning another one.
        if (!PromoteStandbyToPreview())
        {
            Debug.LogWarning(
                "[BallSpawner] No warmed standby available at session start. " +
                "Creating fallback preview."
            );

            PrepareNextPreview();
        }
    }

    private void ClearPreview()
    {
        if (previewGo != null &&
            BallFactoryAddressables.Instance != null)
        {
            BallFactoryAddressables.Instance.Despawn(previewGo);
        }

        previewGo = null;
        previewBall = default;
        queuedEntry = null;
    }

    // called by input after a drop (optionally with X override)
    public void PromoteFromPreview() => PromotePreviewAndQueueNext(null);
    public void PromoteFromPreviewAtX(float x) => PromotePreviewAndQueueNext(x);

    // ---------- preview helpers ----------

    private void PrepareNextPreview()
    {
        ClearPreview();

        if (!useForcedEntry && picker == null)
        {
            Debug.LogError(
                "[BallSpawner] Cannot prepare preview: picker is null."
            );
            return;
        }

        if (previewContainer == null)
        {
            Debug.LogError(
                "[BallSpawner] Cannot prepare preview: previewContainer is null."
            );
            return;
        }

        if (BallFactoryAddressables.Instance == null)
        {
            Debug.LogError(
                "[BallSpawner] Cannot prepare preview: " +
                "BallFactoryAddressables.Instance is null."
            );
            return;
        }

        if (!TryGetNextEntry(
            out BallSet.Entry entry,
            out lastPickWhy))
        {
            Debug.LogWarning(
                $"[BallSpawner] Could not prepare preview: {lastPickWhy}"
            );
            return;
        }

        queuedEntry = entry;

        Vector3 pos = previewContainer.position;

        previewBall =
            BallFactoryAddressables.Instance.SpawnEntryWithRefs(
                queuedEntry,
                pos,
                previewContainer
            );

        previewGo = previewBall.root;

        if (!previewBall.IsValid || previewGo == null)
        {
            Debug.LogWarning(
                $"[BallSpawner] Preview spawn failed for " +
                $"{queuedEntry.type}, level {queuedEntry.level}."
            );

            ClearPreview();
            return;
        }

        SetPreviewMode(previewBall, true);

        previewGo.transform.localScale =
            Vector3.one * previewScale;

        previewBall.animator?.SetTrigger("New");
    }

    private void PromotePreviewAndQueueNext(float? overrideX)
    {
        bool promoted =
            PromotePreviewToActive(overrideX);

        if (!promoted)
            return;

        // Move the already-warmed standby into the visible preview slot.
        if (!PromoteStandbyToPreview())
        {
            PrepareNextPreview();
        }

        // Prepare the NEXT standby so the chain never runs dry.
        PrepareStandbyPreview();
    }


    private bool PromotePreviewToActive(float? overrideX)
    {
        if (!CanSpawnActiveBall())
            return false;

        if (previewGo == null ||
            !previewBall.IsValid ||
            queuedEntry == null ||
            !IsEntryAllowedForCurrentMode(queuedEntry))
        {
            Debug.LogWarning(
                "[BallSpawner] Invalid or no-longer-selected " +
                "preview; attempting filtered fallback."
            );

            ClearPreview();

            return SpawnCircleInternal(overrideX);
        }

        // ========================================================
        // CALCULATE ACTIVE BALL POSITION
        // ========================================================

        Vector3 pos =
            spawnPoint != null
                ? spawnPoint.position
                : transform.position;

        if (overrideX.HasValue)
            pos.x = overrideX.Value;

        Transform spawnContainer =
            CircleDragInput.Instance?.spawnContainer;

        // ========================================================
        // MOVE BEFORE ACTIVATING
        // ========================================================

        if (spawnContainer != null)
        {
            previewGo.transform.SetParent(
                spawnContainer,
                worldPositionStays: true
            );
        }

        previewGo.transform.position = pos;

        float scale =
            picker.GetScaleForEntry(queuedEntry);

        previewGo.transform.localScale =
            Vector3.one * scale;

        // ========================================================
        // ACTIVATE ONLY AT THE FINAL POSITION
        // ========================================================

        if (!previewGo.activeSelf)
        {
            previewGo.SetActive(true);
        }

        SetPreviewMode(previewBall, false);

        // ========================================================
        // ACTIVE BALL ANIMATION
        // ========================================================

        Animator anim = previewBall.animator;

        if (anim != null)
        {
            anim.ResetTrigger("Merged");
            anim.ResetTrigger("New");

            anim.SetTrigger("Hover");
        }

        var controller = previewBall.controller;

        if (controller != null)
        {
            controller.PrepareForDrag();

            CircleDragInput.Instance?
                .SetActiveBall(controller);

            controller.PlayIntroNew();
        }

        // ========================================================
        // CLEAR PREVIEW REFERENCES
        // ========================================================

        previewGo = null;
        previewBall = default;
        queuedEntry = null;

        return true;
    }


    private void SetPreviewMode(SpawnedBall ball, bool on)
    {
        // Unity Physics
        if (ball.allRigidbodies != null)
            foreach (var rb2 in ball.allRigidbodies)
                rb2.simulated = !on;

        if (ball.allColliders != null)
            foreach (var col in ball.allColliders)
                col.enabled = !on;

        // ✅ Force idle pose + freeze / unfreeze
        if (ball.controller != null)
            ball.controller.SetPreviewFreeze(on);

        // ✅ Spine Physics Constraints (you can keep this)
        if (ball.controller != null && ball.controller.Spine != null)
        {
            var skeleton = ball.controller.Spine.Skeleton;
            if (skeleton != null && skeleton.PhysicsConstraints != null)
            {
                for (int i = 0; i < skeleton.PhysicsConstraints.Count; i++)
                    skeleton.PhysicsConstraints.Items[i].Mix = on ? 0f : 1f;
            }
        }
    }

    // ---------- legacy spawn (used as fallback) ----------

    public void SpawnCircle() => SpawnCircleInternal(null);
    public void SpawnCircleAtX(float x) => SpawnCircleInternal(x);

    private bool SpawnCircleInternal(float? overrideX)
    {
        if (!CanSpawnActiveBall())
            return false;

        if (instantiator == null)
        {
            Debug.LogError(
                "[BallSpawner] No AddressableInstantiator assigned."
            );
            return false;
        }

        if (!useForcedEntry && picker == null)
        {
            Debug.LogError(
                "[BallSpawner] No BallPicker assigned."
            );
            return false;
        }

        if (BallFactoryAddressables.Instance == null)
        {
            Debug.LogError(
                "[BallSpawner] BallFactoryAddressables.Instance is null."
            );
            return false;
        }

        Vector3 pos = spawnPoint != null
            ? spawnPoint.position
            : transform.position;

        if (overrideX.HasValue)
            pos.x = overrideX.Value;

        if (!TryGetNextEntry(
            out BallSet.Entry entry,
            out lastPickWhy))
        {
            Debug.LogError(
                $"[BallSpawner] Could not pick a ball entry. Reason: {lastPickWhy}"
            );
            return false;
        }

        SpawnedBall spawned =
            BallFactoryAddressables.Instance.SpawnEntryWithRefs(
                entry,
                pos,
                CircleDragInput.Instance?.spawnContainer
            );

        if (!spawned.IsValid)
        {
            Debug.LogWarning(
                $"[BallSpawner] Failed to spawn {entry.type}, level {entry.level}."
            );
            return false;
        }

        if (spawned.controller == null)
        {
            Debug.LogWarning(
                $"[BallSpawner] Spawned ball {entry.type}, level {entry.level}, " +
                "but its controller is missing."
            );
            return false;
        }

        CircleDragInput.Instance?.SetActiveBall(spawned.controller);
        spawned.controller.PlayIntroNew();

        return true;
    }

    private bool CanSpawnActiveBall()
    {
        var input = CircleDragInput.Instance;
        if (input == null) return true;

        var sc = input.spawnContainer;
        if (sc == null) return true;

        for (int i = 0; i < sc.childCount; i++)
        {
            var child = sc.GetChild(i);
            if (ignoredSpawnChild != null && child == ignoredSpawnChild) continue;
            return false; // anything else means “already have an active ball”
        }
        return true;
    }

    public void SetPreviewVisible(bool visible)
    {
        if (previewContainer != null)
            previewContainer.gameObject.SetActive(visible);
    }

    private bool IsPrepared(
        SpawnedBall ball,
        BallSet.Entry entry)
    {
        return
            ball.IsValid &&
            IsEntryAllowedForCurrentMode(entry);
    }

    public void SetForcedEntry(BallSet.Entry entry)
    {
        useForcedEntry = entry != null;
        forcedEntry = entry;

        ClearPreview();
        ClearStandbyPreview();

        if (forcedEntry != null)
        {
            Debug.Log(
                $"[BallSpawner] Forced spawn entry enabled: " +
                $"{forcedEntry.type} L{forcedEntry.level}"
            );
        }
    }

    public void ClearForcedEntry()
    {
        useForcedEntry = false;
        forcedEntry = null;

        ClearPreview();
        ClearStandbyPreview();

        Debug.Log(
            "[BallSpawner] Forced spawn entry disabled."
        );
    }

    private bool TryGetNextEntry(
    out BallSet.Entry entry,
    out string why)
    {
        if (useForcedEntry)
        {
            entry = forcedEntry;

            if (entry == null)
            {
                why = "Forced entry is null.";
                return false;
            }

            why = "Forced entry.";
            return true;
        }

        if (picker == null)
        {
            entry = null;
            why = "BallPicker is null.";
            return false;
        }

        return picker.TryPickRandomEntry(
            out entry,
            out why
        );
    }

    private bool IsEntryAllowedForCurrentMode(
    BallSet.Entry entry)
    {
        if (entry == null)
            return false;

        if (useForcedEntry)
            return entry == forcedEntry;

        return
            picker != null &&
            picker.IsEntryAllowed(entry);
    }



    private IEnumerator PrepareNextPreviewAsync()
    {
        ClearPreview();

        if (previewContainer == null ||
            BallFactoryAddressables.Instance == null)
        {
            yield break;
        }

        if (!TryGetNextEntry(
                out BallSet.Entry entry,
                out lastPickWhy))
        {
            yield break;
        }

        SpawnedBall result = default;

        yield return BallFactoryAddressables.Instance
            .PrewarmBall(
                entry,
                previewContainer.position,
                previewContainer,
                ball => result = ball
            );

        if (!result.IsValid)
        {
            Debug.LogError(
                "[BallSpawner] Async preview failed."
            );

            yield break;
        }

        previewBall = result;
        previewGo = result.root;
        queuedEntry = entry;

        SetPreviewMode(previewBall, true);

        previewGo.transform.localScale =
            Vector3.one * previewScale;

        // PREWARM ONLY.
        // Do not display or animate the ball yet.
        previewGo.SetActive(false);
    }



    private IEnumerator PrepareStandbyPreviewAsync()
    {
        if (IsPrepared(standbyBall, standbyEntry))
            yield break;

        ClearStandbyPreview();

        if (previewContainer == null ||
            BallFactoryAddressables.Instance == null)
        {
            yield break;
        }

        if (!TryGetNextEntry(
                out BallSet.Entry entry,
                out string why))
        {
            Debug.LogWarning(
                $"[BallSpawner] Standby failed: {why}"
            );

            yield break;
        }

        SpawnedBall result = default;

        yield return BallFactoryAddressables.Instance
            .PrewarmBall(
                entry,
                previewContainer.position,
                previewContainer,
                ball => result = ball
            );

        if (!result.IsValid)
        {
            Debug.LogError(
                "[BallSpawner] Async standby failed."
            );

            yield break;
        }

        standbyBall = result;
        standbyGo = result.root;
        standbyEntry = entry;

        SetPreviewMode(standbyBall, true);

        standbyGo.transform.localScale =
            Vector3.one * previewScale;

        standbyGo.SetActive(false);
    }


    public IEnumerator EnsureSessionWarmAsync()
    {
        warmedUp = true;

        // ========================================================
        // FRAME A — PREVIEW
        // ========================================================

        if (!IsPrepared(previewBall, queuedEntry))
        {
            yield return PrepareNextPreviewAsync();
        }

        // Allow a rendered frame between the two operations.
        yield return null;

        // ========================================================
        // FRAME B — STANDBY
        // ========================================================

        if (!IsPrepared(standbyBall, standbyEntry))
        {
            yield return PrepareStandbyPreviewAsync();
        }

        yield return null;

        Debug.Log(
            $"[BallSpawner] Async warmup finished. " +
            $"Session ready: {IsSessionWarm}"
        );
    }
}
