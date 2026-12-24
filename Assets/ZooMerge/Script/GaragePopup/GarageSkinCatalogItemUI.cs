using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Serialization;

public class GarageSkinCatalogItemUI : SfxBehaviourTirgger
{
    [Header("Refs")]
    [SerializeField] private Image spaceshipImage;
    [SerializeField] private Button selectButton;
    [SerializeField] private TextMeshProUGUI unlockLevelText;
    [SerializeField] private GameObject lockObject;

    [Header("Carousel Visual")]
    [SerializeField] private RectTransform cardRect;
    [SerializeField] private GameObject equippedCheck;
    [SerializeField] private GameObject normalScrollGlow;
    [SerializeField] private GameObject equippedScrollGlow;

    public RectTransform CardRect => cardRect;

    public void SetCarouselScale(float value)
    {
        if (cardRect != null && !Mathf.Approximately(cardRect.localScale.x, value))
            cardRect.localScale = Vector3.one * value;
    }

    public void RefreshEquippedState(string equippedSkinId)
    {
        bool equipped = SpaceshipSkinProgress.IsUnlocked(SkinId) && SkinId == equippedSkinId;
        if (equippedCheck != null) equippedCheck.SetActive(equipped);
        if (normalScrollGlow != null) normalScrollGlow.SetActive(!equipped);
        if (equippedScrollGlow != null) equippedScrollGlow.SetActive(equipped);
    }

    [Header("Locked Visual")]
    [FormerlySerializedAs("lockedSpaceshipMaterial")]
    [SerializeField] private Material lockedCardMaterial;
    [Tooltip("Scroll paper, rollers, glow and lock artwork to desaturate with the spaceship.")]
    [SerializeField] private Image[] lockedCardImages;
    [SerializeField] private Material lockedLabelMaterial;

    private Material unlockedLabelMaterial;

    public string SkinId { get; private set; }

    public event Action<string> Selected;

    private void Awake()
    {
        if (unlockLevelText != null)
            unlockedLabelMaterial = unlockLevelText.fontSharedMaterial;

        if (selectButton != null)
            selectButton.onClick.AddListener(HandlePressed);
    }

    private void OnDestroy()
    {
        if (selectButton != null)
            selectButton.onClick.RemoveListener(HandlePressed);
    }

    public void Initialize(
        string skinId,
        Sprite spaceshipSprite)
    {
        SkinId = skinId;

        if (spaceshipImage != null)
        {
            spaceshipImage.sprite = spaceshipSprite;
            spaceshipImage.enabled = spaceshipSprite != null;
        }

        RefreshVisualState();
        RefreshUnlockLevelText();

        gameObject.name = $"Skin_{skinId}";
    }

    public void RefreshVisualState()
    {
        bool unlocked =
            SpaceshipSkinProgress.IsUnlocked(SkinId);

        // Lock icon
        if (lockObject != null)
            lockObject.SetActive(!unlocked);

        // All owned cards keep their original colors, regardless of carousel focus.
        // Locked cards share a single UI material; no per-card instances or texture copies.
        Material cardMaterial = unlocked ? null : lockedCardMaterial;
        if (spaceshipImage != null)
            spaceshipImage.material = cardMaterial;

        if (lockedCardImages != null)
        {
            foreach (Image image in lockedCardImages)
            {
                if (image != null)
                    image.material = cardMaterial;
            }
        }

        if (unlockLevelText != null && unlockedLabelMaterial != null)
        {
            Material labelMaterial = !unlocked && lockedLabelMaterial != null
                ? lockedLabelMaterial : unlockedLabelMaterial;
            if (unlockLevelText.fontSharedMaterial != labelMaterial)
                unlockLevelText.fontSharedMaterial = labelMaterial;
        }

        RefreshEquippedState(SpaceshipSkinProgress.CurrentSkinId);
        RefreshUnlockLevelText();
    }

    private void RefreshUnlockLevelText()
    {
        if (unlockLevelText == null)
            return;

        // Default spaceship is owned from the beginning.
        if (SkinId == SpaceshipSkinProgress.DefaultSkinId)
        {
            unlockLevelText.text = "DEFAULT";
            return;
        }

        // Already owned.
        if (SpaceshipSkinProgress.IsUnlocked(SkinId))
        {
            unlockLevelText.text = "UNLOCKED";
            return;
        }

        if (TryGetUnlockLevel(
                SkinId,
                out int galaxyId,
                out int levelIndex))
        {
            unlockLevelText.text =
                $"GALAXY {galaxyId} - LEVEL {levelIndex}";

            return;
        }

        // No reward entry found in Remote Config.
        unlockLevelText.text =
            string.Empty;

        Debug.LogWarning(
            $"[GarageSkinCatalogItemUI] " +
            $"No unlock level found for skin '{SkinId}'."
        );
    }

    private bool TryGetUnlockLevel(
        string skinId,
        out int galaxyId,
        out int levelIndex)
    {
        galaxyId = 0;
        levelIndex = 0;

        MergeLevelData data =
            FirebaseInitializer.MergeScoreData;

        if (data == null ||
            data.galaxies == null)
        {
            return false;
        }

        foreach (GalaxyData galaxy in data.galaxies)
        {
            if (galaxy == null ||
                galaxy.levels == null)
            {
                continue;
            }

            foreach (MergeLevel level in galaxy.levels)
            {
                if (level == null ||
                    level.completionReward == null)
                {
                    continue;
                }

                LevelCompletionReward reward =
                    level.completionReward;

                if ((reward.rewardType &
                     LevelRewardType.SpaceshipSkin) == 0)
                {
                    continue;
                }

                if (!string.Equals(
                        reward.spaceshipSkinId,
                        skinId,
                        StringComparison.Ordinal))
                {
                    continue;
                }

                galaxyId =
                    galaxy.galaxyId;

                levelIndex =
                    level.index;

                return true;
            }
        }

        return false;
    }

    private void HandlePressed()
    {
        if (string.IsNullOrWhiteSpace(SkinId))
            return;

        bool unlocked =
            SpaceshipSkinProgress.IsUnlocked(SkinId);

        // A locked print is still a browseable carousel item.
        PlayUiSfx(unlocked ? SfxCue.ButtonClick : SfxCue.ButtonClickNegative);
        Selected?.Invoke(SkinId);
    }
}