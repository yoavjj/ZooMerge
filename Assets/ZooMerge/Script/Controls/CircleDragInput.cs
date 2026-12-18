using UnityEngine;
using UnityEngine.EventSystems;
using System.Collections;

public class CircleDragInput : MonoBehaviour,
    IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerUpHandler
{
    #region Singleton
    public static CircleDragInput Instance { get; private set; }
    #endregion

    #region Inspector Fields

    [Header("Movement Target")]
    [SerializeField] public Transform spawnContainer;     // Holds the CURRENT draggable prefab while dragging
    [SerializeField] public Transform droppedContainer;   // Where prefabs go AFTER drop (optional)

    [Header("Refs")]
    public BallSpawner spawner;
    public SceneLineMarker dragBounds;
    [SerializeField] private Transform exemptSpawnChild;
    [SerializeField] ShipRayMarker shipRayMarker;

    [Header("Fallback Movement Limits (used if dragBounds is null)")]
    public float minX = -2.5f;
    public float maxX = 2.5f;

    [Header("Drag Settings")]
    [SerializeField] private float minPressTimeBeforeDrop = 0.05f; // seconds
    private DragSmoother dragSmoother = new DragSmoother(0.05f);

    [Header("Auto Centering (Optional)")]
    [SerializeField] private bool recenterOnSessionStart = true;
    [SerializeField] private float recenterX = 0f;

    private bool hasMovedSincePointerDown;
    private float pointerDownX;

    [Header("Spawn Settings")]
    [SerializeField] private float spawnDelay = 0.5f; // seconds between drop and next spawn
    [SerializeField] private Transform entryAnchor;   // move this up/down in Scene view
    [SerializeField] private float entryGap = 0f;     // extra gap above the line
    [SerializeField] private float entryLineWidth = 6f;   // line length in world units
    [SerializeField] private bool centerLineOnSpawnX = true; // center the line on spawnContainer.x

    [Header("Input Blocker (Optional)")]
    [SerializeField] private GameObject screenBlocker; // full-screen UI panel (raycast target ON)
    [SerializeField] private bool blockOnSessionEnd = true;

    [SerializeField] private float minTimeBetweenDrops = 0.12f; // tweak (0.08–0.15 feels good)
    private float nextAllowedDropTime = 0f;
    private bool pendingDrop = false;

    #endregion

    #region Runtime State

    private Camera cam;
    private CircleDropController activeBall;

    private float pointerDownTime;
    private int pointerDownFrame;
    private int activePointerId = int.MinValue;
    private bool spawnedAfterThisPress;
    private bool inputEnabled = true;

    // Bounds cache
    private float cachedMinX;
    private float cachedMaxX;
    private bool hasCachedBounds;

    // Cached buffer zone for quick lookup
    private Rect cachedBufferZone;
    private bool hasCachedBufferZone = false;

    // Next spawn position memory
    private float lastDropX;
    private bool hasLastDropX;

    // Cooldown/spawn coroutine
    private Coroutine spawnDelayRoutine;

    [SerializeField, Min(0f)] private float tutorialWinRecenterExtraDelay = 0.3f;
    private Coroutine recenterAfterEndRoutine;

    // The actual prefab root for the current active ball (never a container)
    private Transform currentPrefabRoot;

    #endregion

    #region Unity Lifecycle

    private void OnEnable()
    {
        BallEventManager.OnEnemySessionEnded += HandleSessionEndedBlock;
        BallEventManager.OnSessionStarted += HandleSessionStartedUnblock;

        BallEventManager.OnSessionPaused += CancelActivePress;
        BallEventManager.OnGameOverAnimation += CancelActivePress;
        BallEventManager.OnReturnToMainMenu += CancelActivePress;
    }

    private void OnDisable()
    {
        CancelPendingRecenter();
        BallEventManager.OnEnemySessionEnded -= HandleSessionEndedBlock;
        BallEventManager.OnSessionStarted -= HandleSessionStartedUnblock;

        BallEventManager.OnSessionPaused -= CancelActivePress;
        BallEventManager.OnGameOverAnimation -= CancelActivePress;
        BallEventManager.OnReturnToMainMenu -= CancelActivePress;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    private void Start()
    {
        cam = Camera.main;
        CacheBounds();
        CacheBufferZone();
    }

    private void HandleSessionEndedBlock()
    {
        CancelActivePress();

        if (!blockOnSessionEnd) return;

        if (screenBlocker != null)
            screenBlocker.SetActive(true);

        float delay = TutorialController.IsActive ? 3f + tutorialWinRecenterExtraDelay : 3f;
        if (recenterAfterEndRoutine != null) StopCoroutine(recenterAfterEndRoutine);
        recenterAfterEndRoutine = StartCoroutine(RecenterAfterDelay(delay));
    }

    private void CancelPendingRecenter()
    {
        if (recenterAfterEndRoutine == null) return;
        StopCoroutine(recenterAfterEndRoutine);
        recenterAfterEndRoutine = null;
    }

    private IEnumerator RecenterAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);
        RecenterPlayerToZero();
        recenterAfterEndRoutine = null;
    }

    private void HandleSessionStartedUnblock()
    {
        CancelPendingRecenter();
        if (screenBlocker != null)
            screenBlocker.SetActive(false);

        if (recenterOnSessionStart)
            RecenterPlayerToZero();
    }

    private void RecenterPlayerToZero()
    {
        if (spawnContainer == null) return;

        var pos = spawnContainer.position;
        pos.x = recenterX;
        spawnContainer.position = pos;

        // keep tracking consistent
        pointerDownX = pos.x;
        hasMovedSincePointerDown = false;
    }

    public bool HasActiveBall() => activeBall != null;

    public Transform SpawnContainer => spawnContainer;

    #endregion

    #region Public API

    public event System.Action ValidPointerDown;

    /// <summary>Re-calc movement bounds (e.g., after resize/orientation change).</summary>
    public void RefreshBounds() => CacheBounds();

    public bool TryGetHorizontalScreenBounds(
    out float leftScreenX,
    out float rightScreenX)
    {
        leftScreenX = 0f;
        rightScreenX = Screen.width;

        if (cam == null)
            cam = Camera.main;

        if (cam == null)
            return false;

        if (!hasCachedBounds)
            CacheBounds();

        Vector3 referencePosition =
            spawnContainer != null
                ? spawnContainer.position
                : transform.position;

        Vector3 leftWorld = referencePosition;
        Vector3 rightWorld = referencePosition;

        leftWorld.x = cachedMinX;
        rightWorld.x = cachedMaxX;

        float a =
            cam.WorldToScreenPoint(leftWorld).x;

        float b =
            cam.WorldToScreenPoint(rightWorld).x;

        leftScreenX = Mathf.Min(a, b);
        rightScreenX = Mathf.Max(a, b);

        return rightScreenX > leftScreenX;
    }

    /// <summary>
    /// Called when a new draggable ball becomes active.
    /// Parents its prefab root under the spawnContainer so moving the container moves the ball.
    /// </summary>
    public void SetActiveBall(CircleDropController ball)
    {
        if (ball == null) { Debug.LogWarning("SetActiveBall: null"); return; }

        // Resolve prefab root to parent
        var prefabRoot = ResolvePrefabRoot(ball.transform);

        // Make sure there are no leftovers before we assign
        EnsureSpawnContainerHasSingleChild(prefabRoot);

        activeBall = ball;
        currentPrefabRoot = prefabRoot;

        // Align and parent
        spawnContainer.position = new Vector3(
            currentPrefabRoot.position.x,
            spawnContainer.position.y,
            spawnContainer.position.z
        );

        if (currentPrefabRoot.parent != spawnContainer)
            currentPrefabRoot.SetParent(spawnContainer, true);

        AlignActiveToEntryAnchor();
    }

    private void AlignActiveToEntryAnchor()
    {
        if (entryAnchor == null || currentPrefabRoot == null) return;

        // Try get the collider
        var controller = activeBall;
        var circle = controller != null ? controller.Collider : null;
        if (circle == null) return;

        float targetTopY = entryAnchor.position.y + entryGap;

        float radius = circle.radius;
        float scaleY = circle.transform.lossyScale.y; // account for scale
        float ballTopY = currentPrefabRoot.position.y + (radius * scaleY);

        float dy = targetTopY - ballTopY;
        currentPrefabRoot.position += new Vector3(0f, dy, 0f);
    }

    /// <summary>Clears the active ball if it matches.</summary>
    public void ClearActiveBall(CircleDropController ball)
    {
        if (activeBall == ball) activeBall = null;
    }

    #endregion

    #region EventSystem Handlers

    public void OnPointerDown(PointerEventData eventData)
    {
        if (!inputEnabled) return;
        //if (isSpawnCooldown) return;

        // 🔹 Check if pointer is inside buffer zone (optional early return)
        if (hasCachedBufferZone)
        {
            Vector3 worldPos =
                cam.ScreenToWorldPoint(
                    eventData.position
                );

            Vector2 worldPoint =
                new Vector2(
                    worldPos.x,
                    worldPos.y
                );

            if (cachedBufferZone.Contains(worldPoint))
            {
                Debug.Log(
                    "👋 Touch is inside buffer zone. Ignoring."
                );

                return;
            }
        }

        // A valid gameplay press happened.
        ValidPointerDown?.Invoke();

        spawnedAfterThisPress = false;
        activePointerId = eventData.pointerId;
        eventData.useDragThreshold = false;

        pointerDownTime = Time.unscaledTime;
        pointerDownFrame = Time.frameCount;

        // ✅ NEW — reset movement tracking
        hasMovedSincePointerDown = false;
        pointerDownX = spawnContainer.position.x;

        if (!hasCachedBounds) CacheBounds();

        // This may already move the container → must be tracked later
        MoveActiveBallTo(eventData.position, instant: true);

        // 🛸 Try casting ray from ShipRayMarker
        if (shipRayMarker != null && shipRayMarker.TryGetBallHit(out var hit))
        {
            // optional visuals
        }
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (!inputEnabled) return;

        if (eventData.pointerId != activePointerId) return;

        if (shipRayMarker != null)
        {
            shipRayMarker.TryGetBallHit(out _);
        }
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!inputEnabled) return;
        //if (isSpawnCooldown) return;
        if (eventData.pointerId != activePointerId) return;
        if (activeBall == null || !activeBall.IsDraggable()) return;

        var worldPos = cam.ScreenToWorldPoint(new Vector3(eventData.position.x, eventData.position.y, 0f));
        float ballRadius = GetActiveBallWorldRadius();
        float min = hasCachedBounds ? cachedMinX + ballRadius : minX + ballRadius;
        float max = hasCachedBounds ? cachedMaxX - ballRadius : maxX - ballRadius;

        var t = GetMoveTarget();
        if (t == null) return;

        var pos = t.position;
        pos.x = Mathf.Clamp(worldPos.x, min, max);
        t.position = new Vector3(pos.x, pos.y, t.position.z);

        if (Mathf.Abs(spawnContainer.position.x - pointerDownX) > 0.01f)
        {
            hasMovedSincePointerDown = true;
        }

        if (shipRayMarker != null)
        {
            shipRayMarker.TryGetBallHit(out _);
        }
    }

    // Do not drop on end drag; drop only on pointer up
    public void OnEndDrag(PointerEventData eventData)
    {
        if (eventData.pointerId != activePointerId) return;

        if (shipRayMarker != null)
        {
            shipRayMarker.TryGetBallHit(out _);
        }
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!inputEnabled) return;
        //if (isSpawnCooldown) return;
        if (eventData.pointerId != activePointerId) return;
        if (BallEventManager.PauseBlocked || BallEventManager.IsGameOver)
        {
            activePointerId = int.MinValue;
            return;
        }

        // Ignore if released outside the window
        if (!IsWithinScreen(eventData.position))
        {
            activePointerId = int.MinValue;
            return;
        }

        // ✨ Fade out the spotlight on release
        if (shipRayMarker != null)
        {
            shipRayMarker.DisableHighlight();           // 👈 Trigger spotlight fade-out
        }

        // 🚨 FORCE DROP if movement happened
        if (hasMovedSincePointerDown)
        {
            dragSmoother.Reset();
            DropAndSpawn();
            return;
        }

        // fallback logic (pure taps)
        if (Time.frameCount == pointerDownFrame) return;
        if (Time.unscaledTime - pointerDownTime < minPressTimeBeforeDrop) return;

        dragSmoother.Reset();
        RequestDrop();
    }

    #endregion

    #region Core Logic

    /// <summary>Move the spawn container horizontally to match a screen position.</summary>
    private void MoveActiveBallTo(Vector2 screenPos, bool instant = false)
    {
        if (activeBall == null || !activeBall.IsDraggable()) return;

        var t = GetMoveTarget();
        if (t == null) return;

        float edgePadding = 90f; // ← adjust for more or less sensitivity

        float virtualX = Mathf.InverseLerp(0, Screen.width, screenPos.x);
        virtualX = Mathf.Lerp(-edgePadding, Screen.width + edgePadding, virtualX);

        var worldPos = cam.ScreenToWorldPoint(new Vector3(virtualX, screenPos.y, 0f));
        float ballRadius = GetActiveBallWorldRadius();
        float min = hasCachedBounds ? cachedMinX + ballRadius : minX + ballRadius;
        float max = hasCachedBounds ? cachedMaxX - ballRadius : maxX - ballRadius;

        float targetX = Mathf.Clamp(worldPos.x, min, max);

        float finalX = instant ? targetX : dragSmoother.Smooth(t.position.x, targetX);

        t.position = new Vector3(finalX, t.position.y, t.position.z);

        if (Mathf.Abs(t.position.x - pointerDownX) > 0.01f)
        {
            hasMovedSincePointerDown = true;
        }
    }

    /// <summary>
    /// Record last X, reparent the prefab root out of the spawn container,
    /// call Drop() on the ball, and start the spawn delay.
    /// </summary>
    private void DropAndSpawn()
    {
        if (spawnedAfterThisPress) return;
        spawnedAfterThisPress = true;

        var t = GetMoveTarget();
        if (t != null)
        {
            lastDropX = t.position.x;
            hasLastDropX = true;
        }

        if (activeBall != null && activeBall.IsDraggable())
        {
            // Move ONLY the cached prefab root under droppedContainer (not containers)
            if (currentPrefabRoot != null)
            {
                if (droppedContainer != null)
                    currentPrefabRoot.SetParent(droppedContainer, worldPositionStays: true);
                else
                    currentPrefabRoot.SetParent(null, worldPositionStays: true);
            }

            EnsureSpawnContainerHasSingleChild(null);

            activeBall.Drop();
        }

        activePointerId = int.MinValue;
        activeBall = null;
        currentPrefabRoot = null;

        if (spawner != null)
        {
            if (spawnDelayRoutine != null) StopCoroutine(spawnDelayRoutine);
            //isSpawnCooldown = true;
            spawnDelayRoutine = StartCoroutine(SpawnAfterDelay());
        }
    }

    #endregion

    #region Coroutines

    private System.Collections.IEnumerator SpawnAfterDelay()
    {
        if (spawnDelay > 0f)
            yield return new WaitForSeconds(spawnDelay);

        if (hasLastDropX)
            spawner.PromoteFromPreviewAtX(lastDropX);
        else
            spawner.PromoteFromPreview();

        //isSpawnCooldown = false;
        spawnDelayRoutine = null;
    }

    #endregion

    #region Helpers

    public void DisableInput()
    {
        inputEnabled = false;
        activePointerId = int.MinValue;
        spawnedAfterThisPress = false;
        hasMovedSincePointerDown = false;
    }

    public void EnableInput()
    {
        inputEnabled = true;
    }

    public void ClearSpawnContainer()
    {
        if (spawnContainer == null) return;

        for (int i = spawnContainer.childCount - 1; i >= 0; i--)
        {
            var child = spawnContainer.GetChild(i);
            if (child == exemptSpawnChild) continue;

            Object.Destroy(child.gameObject);
        }

        activePointerId = int.MinValue;
        activeBall = null;
        currentPrefabRoot = null;
    }

    private float GetActiveBallWorldRadius()
    {
        if (currentPrefabRoot == null) return 0f;

        var controller = activeBall;
        var circle = controller != null ? controller.Collider : null;
        if (circle == null) return 0f;

        float radius = circle.radius;
        float scale = circle.transform.lossyScale.x; // Assuming uniform scale on X

        return radius * scale;
    }

    private void EnsureSpawnContainerHasSingleChild(Transform keepThis = null)
    {
        if (spawnContainer == null) return;

        // Walk all children; keep only the requested one and the exempt art child
        for (int i = spawnContainer.childCount - 1; i >= 0; i--)
        {
            var child = spawnContainer.GetChild(i);

            if (keepThis != null && child == keepThis) continue;                  // keep the active prefab root
            if (exemptSpawnChild != null && child == exemptSpawnChild) continue;  // keep the art/marker

#if UNITY_EDITOR
            Debug.LogWarning($"[CircleDragInput] Removing stray child under spawnContainer: {child.name}");
#endif

            if (droppedContainer != null)
                child.SetParent(droppedContainer, true);
            else
                child.SetParent(null, true);
        }
    }


    private void CacheBounds()
    {
        if (dragBounds != null)
        {
            cachedMinX = dragBounds.MinX;
            cachedMaxX = dragBounds.MaxX;
        }
        else
        {
            cachedMinX = minX;
            cachedMaxX = maxX;
        }
        hasCachedBounds = true;
    }

    private void CacheBufferZone()
    {
        if (dragBounds != null)
        {
            cachedBufferZone = dragBounds.BufferZoneWorldRect;
            hasCachedBufferZone = true;
        }
        else
        {
            hasCachedBufferZone = false;
        }
    }

    private Transform GetMoveTarget() => spawnContainer;

    /// <summary>
    /// Starting from a leaf (e.g., the controller on a child), climb up until the next parent would be
    /// a container; stop there. Ensures we always return the prefab root, never a container.
    /// </summary>
    private Transform ResolvePrefabRoot(Transform leaf)
    {
        var cur = leaf;
        while (cur.parent != null &&
               cur.parent != spawnContainer &&
               cur.parent != droppedContainer)
        {
            cur = cur.parent;
        }
        return cur; // Prefab_Bug_X(Clone)
    }

    private static bool IsWithinScreen(Vector2 p)
        => p.x >= 0 && p.x <= Screen.width && p.y >= 0 && p.y <= Screen.height;

    private void OnDrawGizmosSelected()
    {
        if (entryAnchor == null) return;

        float xCenter = centerLineOnSpawnX && spawnContainer != null
            ? spawnContainer.position.x
            : entryAnchor.position.x;

        float anchorY = entryAnchor.position.y;
        float lineY = anchorY + entryGap; // <-- line follows entryGap

        Vector3 a = new Vector3(xCenter - entryLineWidth * 0.5f, lineY, 0f);
        Vector3 b = new Vector3(xCenter + entryLineWidth * 0.5f, lineY, 0f);

        Gizmos.color = new Color(0f, 0.8f, 1f, 0.9f);
        Gizmos.DrawLine(a, b);
        Gizmos.DrawSphere(a, 0.04f);
        Gizmos.DrawSphere(b, 0.04f);

        // show the offset from anchor to line
        Gizmos.DrawLine(new Vector3(xCenter, anchorY, 0f),
                        new Vector3(xCenter, lineY, 0f));
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (entryAnchor == null) return;

        float xCenter = centerLineOnSpawnX && spawnContainer != null
            ? spawnContainer.position.x
            : entryAnchor.position.x;

        var anchorPos = entryAnchor.position;
        var linePos = new Vector3(xCenter, anchorPos.y + entryGap, anchorPos.z);

        // vertical slider placed on the line; dragging updates entryGap
        var newLinePos = UnityEditor.Handles.Slider(
            linePos, Vector3.up,
            UnityEditor.HandleUtility.GetHandleSize(linePos) * 0.2f,
            UnityEditor.Handles.ConeHandleCap, 0f);

        if (!Mathf.Approximately(newLinePos.y, linePos.y))
        {
            entryGap += newLinePos.y - linePos.y;           // <-- edit the gap
            if (!Application.isPlaying) UnityEditor.EditorUtility.SetDirty(this);
        }

        // also draw the line
        OnDrawGizmosSelected();
    }
#endif

    #endregion

    #region App Focus/Pause

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
        {
            activePointerId = int.MinValue;   // cancel without drop
            spawnedAfterThisPress = false;
        }
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused)
        {
            activePointerId = int.MinValue;   // cancel without drop
            spawnedAfterThisPress = false;
        }
    }

    #endregion

    private void CancelActivePress()
    {
        activePointerId = int.MinValue;   // cancels the current pointer
        spawnedAfterThisPress = false;
        hasMovedSincePointerDown = false;

        // optional: clear hover visuals
        shipRayMarker?.DisableHighlight();
    }

    private void RequestDrop()
    {
        // If we’re still within the “too fast” window, queue it (no re-press needed)
        if (Time.unscaledTime < nextAllowedDropTime)
        {
            pendingDrop = true;
            return;
        }

        DoDropNow();
    }

    private void DoDropNow()
    {
        nextAllowedDropTime = Time.unscaledTime + minTimeBetweenDrops;
        pendingDrop = false;

        DropAndSpawn();
    }
}
