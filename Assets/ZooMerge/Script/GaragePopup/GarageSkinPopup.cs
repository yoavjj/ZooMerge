using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class GarageSkinPopup : MonoBehaviour
{
    [Header("Catalog")]
    [SerializeField] private SpaceshipSkinCatalogSO skinCatalog;

    [Header("Scroll Rect")]
    [SerializeField] private ScrollRect skinScrollRect;

    [Header("Carousel")]
    [SerializeField] private MobileHorizontalScrollFeel scrollFeel;
    [SerializeField] private HorizontalLayoutGroup carouselLayout;
    [SerializeField] private Button previousArrow;
    [SerializeField] private Button nextArrow;
    [SerializeField, Min(0.1f)] private float centeredScale = 1.10f;
    [SerializeField, Min(0.1f)] private float sideScale = 0.88f;
    [SerializeField, Min(0f)] private float snapDuration = 0.28f;
    [SerializeField, Min(0f)] private float swipeProjection = 0.12f;

    private Coroutine snapRoutine;
    private int targetIndex;
    private float layoutWidth;
    private float visualIndex;

    [Header("Catalog Item")]
    [SerializeField] private GarageSkinCatalogItemUI skinItemPrefab;

    [Header("Main Spaceship Preview")]
    [SerializeField] private Image mainSpaceshipImage;
    private string currentPreviewSkinId;

    [SerializeField]
    private SpaceshipSkinRevealAnimator
    mainSpaceshipRevealAnimator;

    private bool isSkinRevealPlaying;
    private string revealingSkinId;


    private readonly List<GarageSkinCatalogItemUI> spawnedItems = new();

    private void Start()
    {
        BuildSkinCatalog();

        currentPreviewSkinId =
            SpaceshipSkinProgress.CurrentSkinId;

        RefreshMainSpaceship();
        CenterOnEquipped();
    }

    private void OnEnable()
    {
        SpaceshipSkinController.SkinSelected += HandleSkinSelected;
        SpaceshipSkinProgress.SkinProgressChanged += HandleSkinProgressChanged;
        if (skinScrollRect != null) skinScrollRect.onValueChanged.AddListener(HandleScrollChanged);
        if (scrollFeel != null)
        {
            scrollFeel.DragStarted += CancelSnap;
            scrollFeel.DragEnded += SnapAfterDrag;
        }
        if (previousArrow != null) previousArrow.onClick.AddListener(ShowPrevious);
        if (nextArrow != null) nextArrow.onClick.AddListener(ShowNext);
        if (spawnedItems.Count > 0)
        {
            RefreshEquippedCards();
            RefreshMainSpaceship();
            CenterOnEquipped();
        }
    }

    private void OnDisable()
    {
        SpaceshipSkinController.SkinSelected -= HandleSkinSelected;
        SpaceshipSkinProgress.SkinProgressChanged -= HandleSkinProgressChanged;
        if (skinScrollRect != null) skinScrollRect.onValueChanged.RemoveListener(HandleScrollChanged);
        if (scrollFeel != null)
        {
            scrollFeel.DragStarted -= CancelSnap;
            scrollFeel.DragEnded -= SnapAfterDrag;
        }
        if (previousArrow != null) previousArrow.onClick.RemoveListener(ShowPrevious);
        if (nextArrow != null) nextArrow.onClick.RemoveListener(ShowNext);
        CancelSnap();
    }

    private void HandleSkinProgressChanged()
    {
        // Refresh every catalog item's locked/unlocked visual.
        foreach (GarageSkinCatalogItemUI item in spawnedItems)
        {
            if (item != null)
                item.RefreshVisualState();
        }

        // Sync the main Garage preview back to the saved skin.
        string currentSkinId =
            SpaceshipSkinProgress.CurrentSkinId;

        currentPreviewSkinId =
            currentSkinId;

        isSkinRevealPlaying = false;
        revealingSkinId = null;

        SetMainSpaceship(
            currentSkinId
        );

        Debug.Log(
            $"[GarageSkinPopup] Skin progress refreshed. " +
            $"Current={currentSkinId}"
        );
    }

    private void BuildSkinCatalog()
    {
        if (skinCatalog == null)
        {
            Debug.LogError(
                "[GarageSkinPopup] SpaceshipSkinCatalog is missing."
            );

            return;
        }

        if (skinScrollRect == null ||
            skinScrollRect.content == null)
        {
            Debug.LogError(
                "[GarageSkinPopup] ScrollRect or Content is missing."
            );

            return;
        }

        if (skinItemPrefab == null)
        {
            Debug.LogError(
                "[GarageSkinPopup] Skin item prefab is missing."
            );

            return;
        }

        ClearCatalog();

        // Any authoring-only sample cards in the scene are replaced by the live catalog.
        foreach (Transform child in skinScrollRect.content)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }

        for (int i = 0; i < skinCatalog.Skins.Count; i++)
        {
            SpaceshipSkinCatalogSO.SkinDefinition definition =
                skinCatalog.Skins[i];

            if (definition == null)
                continue;

            GarageSkinCatalogItemUI item =
                Instantiate(
                    skinItemPrefab,
                    skinScrollRect.content
                );

            item.Initialize(
                definition.skinId,
                definition.spaceshipSprite
            );

            item.Selected += HandleCatalogItemSelected;

            spawnedItems.Add(item);
        }

        RefreshCarouselLayout();
    }

    private void RefreshCarouselLayout()
    {
        if (spawnedItems.Count == 0 || carouselLayout == null || skinScrollRect.viewport == null)
            return;

        layoutWidth = skinScrollRect.viewport.rect.width;
        // Keep the authored edge padding instead of leaving half a viewport empty.
        // Clamping also prevents a swipe from pulling the row away from either edge.
        skinScrollRect.movementType = ScrollRect.MovementType.Clamped;
        LayoutRebuilder.ForceRebuildLayoutImmediate(skinScrollRect.content);
        Canvas.ForceUpdateCanvases();
    }

    private void OnRectTransformDimensionsChange()
    {
        if (!isActiveAndEnabled || spawnedItems.Count == 0 || skinScrollRect == null ||
            skinScrollRect.viewport == null || Mathf.Approximately(layoutWidth, skinScrollRect.viewport.rect.width))
            return;

        CancelSnap();
        RefreshCarouselLayout();
        SetCenteredIndex(targetIndex, false);
    }

    private void RefreshEquippedCards()
    {
        string equipped = SpaceshipSkinProgress.CurrentSkinId;
        foreach (GarageSkinCatalogItemUI item in spawnedItems)
            if (item != null) item.RefreshEquippedState(equipped);
    }

    private void CenterOnEquipped()
    {
        int index = spawnedItems.FindIndex(item => item.SkinId == SpaceshipSkinProgress.CurrentSkinId);
        SetCenteredIndex(Mathf.Max(0, index), false);
    }

    private float ScrollTravel => Mathf.Max(0f, skinScrollRect.content.rect.width - skinScrollRect.viewport.rect.width);

    private float GetSnapPosition(int index)
    {
        if (spawnedItems.Count <= 1 || ScrollTravel <= 0.01f) return 0f;
        float width = spawnedItems[0].CardRect.rect.width;
        float centerOffset = carouselLayout.padding.left + width * 0.5f +
            index * (width + carouselLayout.spacing) - skinScrollRect.viewport.rect.width * 0.5f;
        return Mathf.Clamp01(centerOffset / ScrollTravel);
    }

    private float IndexAtPosition(float normalizedPosition)
    {
        if (spawnedItems.Count <= 1) return 0f;
        if (ScrollTravel <= 0.01f) return targetIndex;
        float position = Mathf.Clamp01(normalizedPosition);
        // On wide viewports several cards can share a clamped edge position.
        // Preserve the chosen card instead of jumping to a different one.
        if (Mathf.Approximately(position, GetSnapPosition(targetIndex))) return targetIndex;

        for (int i = 1; i < spawnedItems.Count; i++)
        {
            float from = GetSnapPosition(i - 1);
            float to = GetSnapPosition(i);
            if (to > from && position <= to)
                return i - 1 + Mathf.InverseLerp(from, to, position);
        }
        return spawnedItems.Count - 1;
    }

    private void HandleScrollChanged(Vector2 position)
    {
        if (spawnedItems.Count == 0 || snapRoutine != null) return;
        ApplyCarouselFocus(IndexAtPosition(skinScrollRect.horizontalNormalizedPosition));
    }

    private void ApplyCarouselFocus(float center)
    {
        visualIndex = center;
        for (int i = 0; i < spawnedItems.Count; i++)
        {
            float distance = Mathf.Clamp01(Mathf.Abs(i - center));
            float scale = Mathf.Lerp(centeredScale, sideScale, Mathf.SmoothStep(0f, 1f, distance));
            spawnedItems[i].SetCarouselScale(scale);
        }

        int nearest = Mathf.RoundToInt(center);
        if (previousArrow != null) previousArrow.gameObject.SetActive(nearest > 0);
        if (nextArrow != null) nextArrow.gameObject.SetActive(nearest < spawnedItems.Count - 1);
    }

    private void ShowPrevious() => ScrollOne(-1);
    private void ShowNext() => ScrollOne(1);

    private void ScrollOne(int direction)
    {
        int from = snapRoutine != null ? targetIndex : Mathf.RoundToInt(visualIndex);
        SetCenteredIndex(from + direction, true);
    }

    private void SnapAfterDrag()
    {
        if (spawnedItems.Count == 0) return;
        float travel = ScrollTravel;
        if (travel <= 0.01f)
        {
            SetCenteredIndex(Mathf.RoundToInt(visualIndex), true);
            return;
        }
        float projected = skinScrollRect.horizontalNormalizedPosition -
            skinScrollRect.velocity.x * swipeProjection / travel;
        SetCenteredIndex(Mathf.RoundToInt(IndexAtPosition(projected)), true);
    }

    private void CancelSnap()
    {
        if (snapRoutine != null)
        {
            StopCoroutine(snapRoutine);
            snapRoutine = null;
        }
    }

    private void SetCenteredIndex(int index, bool animated)
    {
        if (spawnedItems.Count == 0 || skinScrollRect == null) return;
        CancelSnap();
        skinScrollRect.StopMovement();
        targetIndex = Mathf.Clamp(index, 0, spawnedItems.Count - 1);
        float destination = GetSnapPosition(targetIndex);
        if (!animated || snapDuration <= 0f)
        {
            skinScrollRect.horizontalNormalizedPosition = destination;
            ApplyCarouselFocus(targetIndex);
            return;
        }

        snapRoutine = StartCoroutine(SnapTo(destination));
    }

    private IEnumerator SnapTo(float destination)
    {
        float start = Mathf.Clamp01(skinScrollRect.horizontalNormalizedPosition);
        float startIndex = visualIndex;
        for (float elapsed = 0f; elapsed < snapDuration; elapsed += Time.unscaledDeltaTime)
        {
            float t = Mathf.SmoothStep(0f, 1f, elapsed / snapDuration);
            skinScrollRect.horizontalNormalizedPosition = Mathf.Lerp(start, destination, t);
            // Scale independently of translation, including when the row is already at an edge.
            ApplyCarouselFocus(Mathf.Lerp(startIndex, targetIndex, t));
            yield return null;
        }

        skinScrollRect.horizontalNormalizedPosition = destination;
        ApplyCarouselFocus(targetIndex);
        snapRoutine = null;
    }

    private void HandleCatalogItemSelected(string skinId)
    {
        // Focus every pressed card, independent of ownership.
        int index = spawnedItems.FindIndex(item => item.SkinId == skinId);
        if (index < 0) return;
        SetCenteredIndex(index, true);

        if (skinCatalog == null || mainSpaceshipImage == null)
            return;

        // Locked skins can be focused, but never equipped or revealed.
        if (!SpaceshipSkinProgress.IsUnlocked(skinId))
        {
            Debug.Log($"[GarageSkinPopup] Skin is locked: {skinId}");
            return;
        }

        SpaceshipSkinCatalogSO.SkinDefinition definition =
            skinCatalog.GetDefinition(skinId);

        if (definition == null ||
            definition.spaceshipSprite == null)
        {
            return;
        }

        // Already previewing this skin.
        if (currentPreviewSkinId == skinId)
            return;

        SpaceshipSkinCatalogSO.SkinDefinition oldDefinition =
            skinCatalog.GetDefinition(currentPreviewSkinId);

        Sprite oldSprite =
            oldDefinition != null
                ? oldDefinition.spaceshipSprite
                : mainSpaceshipImage.sprite;

        Sprite newSprite =
            definition.spaceshipSprite;

        // From this point onward this IS the Garage preview.
        currentPreviewSkinId = skinId;

        // Mark before the synchronous selection event, then play the existing reveal.
        isSkinRevealPlaying = true;
        revealingSkinId = skinId;
        if (SpaceshipSkinController.Instance != null)
            SpaceshipSkinController.Instance.SelectSkin(skinId);

        RefreshEquippedCards();

        if (mainSpaceshipRevealAnimator != null)
        {
            mainSpaceshipRevealAnimator.PlayReveal(
                oldSprite,
                newSprite,
                () => FinishGarageSkinReveal(skinId, newSprite)
            );

            return;
        }

        FinishGarageSkinReveal(skinId, newSprite);
    }

    private void FinishGarageSkinReveal(
    string skinId,
    Sprite finalSprite)
    {
        if (revealingSkinId != skinId) return;
        if (mainSpaceshipImage != null)
            mainSpaceshipImage.sprite =
                finalSprite;

        isSkinRevealPlaying = false;
        revealingSkinId = null;

        Debug.Log(
            $"[GarageSkinPopup] " +
            $"Skin preview reveal finished: {skinId}"
        );
    }

    private void HandleSkinSelected(
        string skinId)
    {
        RefreshEquippedCards();
        // Our own Garage selection is currently
        // being animated. Don't snap the sprite.
        if (isSkinRevealPlaying &&
            skinId == revealingSkinId)
        {
            return;
        }

        // Skin was changed externally while
        // the Garage is open.
        currentPreviewSkinId = skinId;
        SetMainSpaceship(skinId);
    }

    private void RefreshMainSpaceship()
    {
        SetMainSpaceship(
            SpaceshipSkinProgress.CurrentSkinId
        );
    }

    private void SetMainSpaceship(string skinId)
    {
        if (mainSpaceshipImage == null ||
            skinCatalog == null)
        {
            return;
        }

        SpaceshipSkinCatalogSO.SkinDefinition definition =
            skinCatalog.GetDefinition(skinId);

        if (definition == null ||
            definition.spaceshipSprite == null)
        {
            return;
        }

        mainSpaceshipImage.sprite =
            definition.spaceshipSprite;

        mainSpaceshipImage.enabled = true;
    }

    private void ClearCatalog()
    {
        foreach (
            GarageSkinCatalogItemUI item
            in spawnedItems)
        {
            if (item == null)
                continue;

            item.Selected -=
                HandleCatalogItemSelected;

            Destroy(
                item.gameObject
            );
        }

        spawnedItems.Clear();
    }
}