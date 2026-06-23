using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Instantiates Level prefabs and owns the lifetime of the loaded level.</summary>
public sealed class LevelLoader : MonoBehaviour
{
    [SerializeField] private List<Level> levelPrefabs = new List<Level>();
    [SerializeField] private Transform levelRoot;
    [SerializeField] private EnemyManager enemyManager;
    [SerializeField] private int startingLevelIndex;
    [SerializeField] private bool loadOnStart = true;

    public event Action<Level> LevelLoaded;
    public event Action<int> AllLevelsCompleted;

    public Level CurrentLevel => currentLevel;
    public int CurrentLevelIndex => currentLevelIndex;

    private Level currentLevel;
    private int currentLevelIndex = -1;

    private void Awake()
    {
        if (enemyManager == null)
            enemyManager = FindAnyObjectByType<EnemyManager>();
    }

    private void Start()
    {
        if (loadOnStart)
            LoadLevel(startingLevelIndex);
    }

    private void OnDestroy()
    {
        UnbindCurrentLevel();
    }

    public bool LoadLevel(int index)
    {
        if (index < 0 || index >= levelPrefabs.Count || levelPrefabs[index] == null)
            return false;

        UnloadCurrentLevel();
        currentLevelIndex = index;
        currentLevel = Instantiate(levelPrefabs[index], levelRoot != null ? levelRoot : transform);
        currentLevel.Initialize(enemyManager);
        currentLevel.Completed += HandleLevelCompleted;
        LevelLoaded?.Invoke(currentLevel);
        return true;
    }

    public bool ReloadCurrentLevel()
    {
        return LoadLevel(currentLevelIndex >= 0 ? currentLevelIndex : startingLevelIndex);
    }

    public void UnloadCurrentLevel()
    {
        if (currentLevel == null)
            return;

        UnbindCurrentLevel();
        currentLevel.gameObject.SetActive(false);
        Destroy(currentLevel.gameObject);
        currentLevel = null;
    }

    private void HandleLevelCompleted()
    {
        int nextLevelIndex = currentLevelIndex + 1;
        if (nextLevelIndex < levelPrefabs.Count)
        {
            LoadLevel(nextLevelIndex);
            return;
        }

        AllLevelsCompleted?.Invoke(currentLevelIndex);
    }

    private void UnbindCurrentLevel()
    {
        if (currentLevel != null)
            currentLevel.Completed -= HandleLevelCompleted;
    }
}
