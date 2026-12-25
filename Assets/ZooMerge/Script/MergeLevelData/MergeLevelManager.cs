using System;
using UnityEngine;

public static class MergeLevelManager
{
    // Optional: keep old signature, but now passes "global" level number
    public static event Action<int> OnLevelChanged;

    private static MergeLevelData data;

    private static int currentGalaxyIndex = 0; // index into data.galaxies
    private static int currentLevelIndex = 0;  // index into galaxy.levels
    private static int currentEnemyIndex = 0;
    private static int pendingEnemyCoins = 0;

    private static bool hasPendingProgress;
    private static int pendingGalaxyId = 1;
    private static int pendingLevelInGalaxy = 1;
    private static int pendingEnemyIndex = 0;

    public static bool LevelCompletePending { get; private set; } = false;
    public static int LevelsInCurrentGalaxy => GetCurrentGalaxy().levels?.Count ?? 0;

    public static void Initialize(MergeLevelData newData)
    {
        data = newData;

        currentGalaxyIndex = 0;
        currentLevelIndex = 0;
        currentEnemyIndex = 0;
        LevelCompletePending = false;

        // ✅ apply queued progress if Splash/Cloud set it early
        if (hasPendingProgress)
        {
            hasPendingProgress = false;

            SetProgressByIds(pendingGalaxyId, pendingLevelInGalaxy);

            // Restore enemy index after level set
            int maxEnemy = Mathf.Max(0, TotalEnemiesInLevel - 1);
            currentEnemyIndex = Mathf.Clamp(pendingEnemyIndex, 0, maxEnemy);

            RaiseLevelChanged();
            return;
        }

        RaiseLevelChanged();
    }

    public static int GetBallUnlockFeatureUnlockLevelNumber()
        => GetBallUnlockFeatureUnlockLevelNumber(data);

    internal static int GetBallUnlockFeatureUnlockLevelNumber(MergeLevelData config)
    {
        if (config == null || config.galaxies == null)
            return -1;

        int globalLevelNumber = 0;

        for (int g = 0; g < config.galaxies.Count; g++)
        {
            GalaxyData galaxy = config.galaxies[g];

            if (galaxy == null || galaxy.levels == null)
                continue;

            for (int l = 0; l < galaxy.levels.Count; l++)
            {
                globalLevelNumber++;

                MergeLevel level = galaxy.levels[l];

                if (level == null || level.completionReward == null)
                    continue;

                if ((level.completionReward.rewardType & LevelRewardType.BallUnlockFeature) != 0)
                    return globalLevelNumber;
            }
        }

        return -1;
    }

    // Debug refresh changes configuration only, not saved progression, reward state
    // or current enemy. Reject incompatible snapshots instead of silently clamping.
    internal static bool CanPreserveProgress(MergeLevelData refreshed)
    {
        return data != null && data.galaxies != null && data.galaxies.Count > 0 &&
            ContainsPosition(refreshed, CurrentGalaxyId, currentLevelIndex, currentEnemyIndex) &&
            ContainsPosition(refreshed, PlayerProgress.LastGalaxyId,
                PlayerProgress.LastLevelInGalaxy - 1, PlayerProgress.LastEnemyIndex);
    }

    private static bool ContainsPosition(MergeLevelData config, int galaxyId, int levelIndex, int enemyIndex)
    {
        if (config == null || config.galaxies == null)
            return false;
        var galaxy = config.galaxies.Find(g => g != null && g.galaxyId == galaxyId);
        if (galaxy == null || galaxy.levels == null || levelIndex < 0 || levelIndex >= galaxy.levels.Count)
            return false;
        var level = galaxy.levels[levelIndex];
        return level != null && level.enemy_data != null &&
            enemyIndex >= 0 && enemyIndex < level.enemy_data.Count;
    }

    internal static bool TryRefreshDataPreservingProgress(MergeLevelData refreshed)
    {
        if (hasPendingProgress || LevelCompletePending || !CanPreserveProgress(refreshed))
            return false;

        int galaxyId = CurrentGalaxyId;
        int galaxyIndex = refreshed.galaxies.FindIndex(g => g != null && g.galaxyId == galaxyId);
        data = refreshed;
        currentGalaxyIndex = galaxyIndex;
        // The existing row and enemy indices remain untouched.
        RaiseLevelChanged();
        return true;
    }

    public static void SetProgress(int galaxyId, int levelInGalaxy, int enemyIndex)
    {
        // If data not ready yet, store and apply later (extend your pending system)
        if (data == null || data.galaxies == null || data.galaxies.Count == 0)
        {
            hasPendingProgress = true;
            pendingGalaxyId = Mathf.Max(1, galaxyId);
            pendingLevelInGalaxy = Mathf.Max(1, levelInGalaxy);

            // NEW pending enemy
            pendingEnemyIndex = Mathf.Max(0, enemyIndex);
            return;
        }

        // Apply galaxy + level first
        SetProgressByIds(galaxyId, levelInGalaxy);

        // Then restore enemy progress INSIDE the level
        int maxEnemy = Mathf.Max(0, TotalEnemiesInLevel - 1);
        currentEnemyIndex = Mathf.Clamp(enemyIndex, 0, maxEnemy);

        // Also clear “pending” states (safe resume)
        pendingEnemyCoins = 0;
        LevelCompletePending = false;

        RaiseLevelChanged();
    }

    public static void SetEnemyIndex(int enemyIndex)
    {
        // Clamp to valid range for the current level
        int max = Mathf.Max(0, TotalEnemiesInLevel - 1); // or however you compute enemies count
        currentEnemyIndex = Mathf.Clamp(enemyIndex, 0, max);

        RaiseLevelChanged(); // if you need UI refresh
    }

    private static void RaiseLevelChanged()
    {
        OnLevelChanged?.Invoke(CurrentLevelNumber);
    }

    // ---------- Galaxy / Level getters ----------
    public static GalaxyData GetCurrentGalaxy()
    {
        if (data == null || data.galaxies == null || data.galaxies.Count == 0)
            throw new Exception("Galaxy data not initialized.");

        currentGalaxyIndex = Mathf.Clamp(currentGalaxyIndex, 0, data.galaxies.Count - 1);
        return data.galaxies[currentGalaxyIndex];
    }

    public static MergeLevel GetCurrentLevel()
    {
        var galaxy = GetCurrentGalaxy();

        if (galaxy.levels == null || galaxy.levels.Count == 0)
            throw new Exception("Current galaxy has no levels.");

        currentLevelIndex = Mathf.Clamp(currentLevelIndex, 0, galaxy.levels.Count - 1);
        return galaxy.levels[currentLevelIndex];
    }

    // Public read-only
    public static int CurrentGalaxyId => GetCurrentGalaxy().galaxyId;
    public static string CurrentGalaxyName => GetCurrentGalaxy().name;
    public static int CurrentLevelInGalaxy => currentLevelIndex + 1; // 1..N from JSON

    /// <summary>
    /// "Global" level number for UI if you still want Level 1..∞ across galaxies.
    /// This assumes global numbering = sum of previous galaxy levels + current index.
    /// </summary>
    public static int CurrentLevelNumber
    {
        get
        {
            if (data == null || data.galaxies == null) return 1;

            int total = 0;
            for (int g = 0; g < currentGalaxyIndex; g++)
                total += data.galaxies[g].levels?.Count ?? 0;

            // current levelIndex is 0-based, display is +1
            return total + currentLevelIndex + 1;
        }
    }

    // ---------- Setting a level ----------
    /// <summary>
    /// Backwards compatible: set by GLOBAL level number.
    /// If you still call SetLevel(CurrentLevelNumber) from main menu, this will work.
    /// </summary>

    public static void SetProgressByIds(int galaxyId, int levelInGalaxy1Based)
    {
        if (data == null || data.galaxies == null || data.galaxies.Count == 0)
        {
            Debug.LogWarning("[MergeLevelManager] SetProgressByIds called before data initialized.");
            return;
        }

        // Find galaxy index by galaxyId
        int gIndex = data.galaxies.FindIndex(g => g.galaxyId == galaxyId);
        if (gIndex < 0) gIndex = 0;

        currentGalaxyIndex = gIndex;

        int levelsCount = data.galaxies[currentGalaxyIndex].levels?.Count ?? 0;
        if (levelsCount <= 0)
        {
            currentLevelIndex = 0;
        }
        else
        {
            int lvlIndex0 = Mathf.Clamp(levelInGalaxy1Based - 1, 0, levelsCount - 1);
            currentLevelIndex = lvlIndex0;
        }

        // Reset enemy/session state safely
        currentEnemyIndex = 0;
        pendingEnemyCoins = 0;
        LevelCompletePending = false;

        RaiseLevelChanged();
    }

    public static void SetProgress(int galaxyId, int levelInGalaxy)
    {
        // If data not ready yet, store and apply later
        if (data == null || data.galaxies == null || data.galaxies.Count == 0)
        {
            hasPendingProgress = true;
            pendingGalaxyId = Mathf.Max(1, galaxyId);
            pendingLevelInGalaxy = Mathf.Max(1, levelInGalaxy);
            return;
        }

        // Data is ready -> apply now
        SetProgressByIds(galaxyId, levelInGalaxy);
    }

    public static void SetLevel(int globalLevelNumber)
    {
        if (data == null || data.galaxies == null || data.galaxies.Count == 0)
            throw new Exception("Level data not initialized.");

        int target = Mathf.Max(1, globalLevelNumber);
        int running = 0;

        for (int g = 0; g < data.galaxies.Count; g++)
        {
            int count = data.galaxies[g].levels?.Count ?? 0;
            if (target <= running + count)
            {
                currentGalaxyIndex = g;
                currentLevelIndex = (target - running) - 1; // to 0-based
                currentEnemyIndex = 0;
                pendingEnemyCoins = 0;
                LevelCompletePending = false;
                RaiseLevelChanged();
                return;
            }
            running += count;
        }

        // fallback to first level
        Debug.LogWarning($"⚠️ Global Level {globalLevelNumber} not found. Defaulting to Galaxy 1 Level 1.");
        currentGalaxyIndex = 0;
        currentLevelIndex = 0;
        currentEnemyIndex = 0;
        pendingEnemyCoins = 0;
        LevelCompletePending = false;
        RaiseLevelChanged();
    }

    /// <summary>
    /// New: set by galaxyId + levelIndex inside galaxy (1-based).
    /// </summary>
    public static void SetLevel(int galaxyId, int levelIndexInGalaxy)
    {
        if (data == null || data.galaxies == null || data.galaxies.Count == 0)
            throw new Exception("Level data not initialized.");

        int gIndex = data.galaxies.FindIndex(g => g.galaxyId == galaxyId);
        if (gIndex < 0)
        {
            Debug.LogWarning($"⚠️ Galaxy {galaxyId} not found. Defaulting to Galaxy 1.");
            gIndex = 0;
        }

        var galaxy = data.galaxies[gIndex];
        int lIndex = Mathf.Clamp(levelIndexInGalaxy - 1, 0, Mathf.Max(0, (galaxy.levels?.Count ?? 1) - 1));

        currentGalaxyIndex = gIndex;
        currentLevelIndex = lIndex;

        currentEnemyIndex = 0;
        pendingEnemyCoins = 0;
        LevelCompletePending = false;

        RaiseLevelChanged();
    }

    public static int CurrentStageId
    {
        get
        {
            var level = GetCurrentLevel();
            return level.stageId > 0 ? level.stageId : level.index;
        }
    }

    public static int GetStageIdAtOffset(int offset)
    {
        var galaxy = GetCurrentGalaxy();

        int targetIndex = currentLevelIndex + offset;

        if (galaxy.levels == null || galaxy.levels.Count == 0)
            return -1;

        // Clamp inside galaxy
        targetIndex = Mathf.Clamp(targetIndex, 0, galaxy.levels.Count - 1);

        var level = galaxy.levels[targetIndex];

        return level.stageId > 0 ? level.stageId : level.index;
    }

    public static bool IsLastLevelInCurrentGalaxy
    {
        get
        {
            var galaxy = GetCurrentGalaxy();
            int count = galaxy.levels?.Count ?? 0;
            if (count <= 0) return true; // defensive: treat empty as "last"
            return currentLevelIndex >= count - 1;
        }
    }

    public static int GetGalaxyIdAtOffset(int offset)
    {
        if (data == null || data.galaxies == null || data.galaxies.Count == 0)
            return -1;

        int idx = Mathf.Clamp(currentGalaxyIndex + offset, 0, data.galaxies.Count - 1);
        return data.galaxies[idx].galaxyId;
    }

    public static string GetGalaxyNameById(int galaxyId)
    {
        if (data == null || data.galaxies == null) return string.Empty;

        var g = data.galaxies.Find(x => x.galaxyId == galaxyId);
        return g != null ? g.name : string.Empty;
    }

    public static bool PreviousCompletedLevelWasLastInGalaxy
    {
        get
        {
            if (data == null || data.galaxies == null || data.galaxies.Count == 0)
                return false;

            // If current level is not the first level, previous level is inside same galaxy.
            if (currentLevelIndex > 0)
                return false;

            // If current level is the first level of a galaxy,
            // then the previous completed level was the last level of the previous galaxy.
            return currentGalaxyIndex > 0;
        }
    }

    public static LevelCompletionReward CurrentLevelCompletionReward
    {
        get
        {
            try
            {
                MergeLevel level = GetCurrentLevel();

                if (level == null)
                    return null;

                return level.completionReward;
            }
            catch
            {
                return null;
            }
        }
    }

    public static LevelCompletionReward PreviousCompletedLevelReward
    {
        get
        {
            MergeLevel previousLevel = GetPreviousCompletedLevel();

            if (previousLevel == null)
                return null;

            return previousLevel.completionReward;
        }
    }

    private static MergeLevel GetPreviousCompletedLevel()
    {
        if (data == null || data.galaxies == null || data.galaxies.Count == 0)
            return null;

        // Previous level inside the same galaxy
        if (currentLevelIndex > 0)
        {
            var currentGalaxy = data.galaxies[currentGalaxyIndex];

            if (currentGalaxy.levels == null || currentGalaxy.levels.Count == 0)
                return null;

            int previousLevelIndex = currentLevelIndex - 1;
            previousLevelIndex = Mathf.Clamp(previousLevelIndex, 0, currentGalaxy.levels.Count - 1);

            return currentGalaxy.levels[previousLevelIndex];
        }

        // Current level is level 1.
        // Previous completed level was the last level of the previous galaxy.
        if (currentGalaxyIndex > 0)
        {
            var previousGalaxy = data.galaxies[currentGalaxyIndex - 1];

            if (previousGalaxy.levels == null || previousGalaxy.levels.Count == 0)
                return null;

            return previousGalaxy.levels[previousGalaxy.levels.Count - 1];
        }

        // No previous completed level, probably starting Galaxy 1 Level 1.
        return null;
    }

    // ---------- Advancing ----------
    public static void AdvanceLevel()
    {
        var galaxy = GetCurrentGalaxy();

        currentEnemyIndex = 0;
        pendingEnemyCoins = 0;
        LevelCompletePending = false;

        // next level inside this galaxy?
        if (currentLevelIndex + 1 < (galaxy.levels?.Count ?? 0))
        {
            currentLevelIndex++;
            RaiseLevelChanged();
            return;
        }

        // move to next galaxy if exists, else clamp to last level
        if (currentGalaxyIndex + 1 < data.galaxies.Count)
        {
            currentGalaxyIndex++;
            currentLevelIndex = 0;
            RaiseLevelChanged();
            return;
        }

        // already at final galaxy final level
        // ✅ already at final galaxy final level -> LOOP back to start
        
        AnalyticsEvents.GameLoopCompleted();

        // ☁️ CLOUD SAVE: Permanently record the loop completion!
        CloudSaveManager.AddGameLoop();

        ResetLevel();

        RaiseLevelChanged();
    }

    public static void PeekNextProgress(out int nextGalaxyId, out int nextLevelInGalaxy)
    {
        // Default: go to next level in same galaxy
        nextGalaxyId = CurrentGalaxyId;
        nextLevelInGalaxy = CurrentLevelInGalaxy + 1;

        // If last level in galaxy, move to next galaxy level 1
        if (IsLastLevelInCurrentGalaxy)
        {
            int curIndex = currentGalaxyIndex; // whatever your internal index is called
            int nextIndex = Mathf.Min(curIndex + 1, data.galaxies.Count - 1);

            nextGalaxyId = data.galaxies[nextIndex].galaxyId;
            nextLevelInGalaxy = 1;
        }
        else
        {
            // clamp to galaxy length
            nextLevelInGalaxy = Mathf.Min(nextLevelInGalaxy, LevelsInCurrentGalaxy);
        }
    }

    public static void ResetLevel()
    {
        currentGalaxyIndex = 0;
        currentLevelIndex = 0;
        currentEnemyIndex = 0;
        pendingEnemyCoins = 0;
        LevelCompletePending = false;

        RaiseLevelChanged();
    }

    // ---------- Enemy management (unchanged logic, but uses current level) ----------
    public static int GetCurrentEnemyId()
    {
        var level = GetCurrentLevel();
        if (level.enemy_data == null || level.enemy_data.Count == 0) return -1;
        if (currentEnemyIndex < 0 || currentEnemyIndex >= level.enemy_data.Count) return -1;
        return level.enemy_data[currentEnemyIndex].id;
    }

    public static bool TryAdvanceEnemy()
    {
        var level = GetCurrentLevel();
        if (level.enemy_data == null || level.enemy_data.Count == 0) return false;
        if (currentEnemyIndex < 0 || currentEnemyIndex >= level.enemy_data.Count) return false;

        pendingEnemyCoins = level.enemy_data[currentEnemyIndex].coins;

        if (currentEnemyIndex + 1 < level.enemy_data.Count)
        {
            currentEnemyIndex++;
            Debug.Log($"[MergeLevelManager] Advancing to enemy {currentEnemyIndex + 1}/{level.enemy_data.Count} for Galaxy {CurrentGalaxyId} Level {CurrentLevelInGalaxy}");
            return true;
        }

        Debug.Log($"[MergeLevelManager] All enemies defeated for Galaxy {CurrentGalaxyId} Level {CurrentLevelInGalaxy}");
        return false;
    }

    public static int ConsumePendingEnemyCoins()
    {
        int coins = pendingEnemyCoins;
        pendingEnemyCoins = 0;
        return coins;
    }

    public static int GetCurrentEnemyCoins()
    {
        var level = GetCurrentLevel();
        if (level.enemy_data == null || level.enemy_data.Count == 0) return 0;
        if (currentEnemyIndex < 0 || currentEnemyIndex >= level.enemy_data.Count) return 0;
        return level.enemy_data[currentEnemyIndex].coins;
    }

    public static int GetCurrentEnemyHealth()
    {
        var level = GetCurrentLevel();
        if (level.enemy_data == null || level.enemy_data.Count == 0) return -1;
        if (currentEnemyIndex < 0 || currentEnemyIndex >= level.enemy_data.Count) return -1;
        return level.enemy_data[currentEnemyIndex].health;
    }

    public static void ResetEnemyProgress() => currentEnemyIndex = 0;

    public static int CurrentEnemyIndex => currentEnemyIndex;

    public static int TotalEnemiesInLevel => GetCurrentLevel().enemy_data?.Count ?? 0;

    public static void MarkLevelCompletePending() => LevelCompletePending = true;
    public static void ClearLevelCompletePending() => LevelCompletePending = false;
}