using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A level is an ordered collection of state roots. Only the current state is
/// active; its children provide the enemies controlled by EnemyManager.
/// </summary>
public sealed class Level : MonoBehaviour
{
    [Tooltip("Ordered state roots. When empty, direct children are used in hierarchy order.")]
    [SerializeField] private List<Transform> states = new List<Transform>();
    [SerializeField] private EnemyManager enemyManager;
    [SerializeField] private bool playOnStart = true;

    public event Action<int> StateStarted;
    public event Action Completed;

    public int CurrentStateIndex => currentStateIndex;
    public int StateCount => states.Count;
    public bool IsCompleted => isCompleted;

    private readonly List<EnemyBehaviour> currentEnemies = new List<EnemyBehaviour>();
    private int currentStateIndex = -1;
    private bool isCompleted;
    private bool initialized;

    private void Awake()
    {
        CacheStates();
        SetAllStatesActive(false);

        if (enemyManager == null)
            enemyManager = FindAnyObjectByType<EnemyManager>();
    }

    private void Start()
    {
        if (playOnStart)
            Play();
    }

    private void OnDisable()
    {
        UnsubscribeCurrentEnemies();

        if (enemyManager != null)
            enemyManager.ClearEnemyGroup();

        initialized = false;
    }

    public void Initialize(EnemyManager manager)
    {
        enemyManager = manager;
    }

    public void Play()
    {
        if (initialized)
            return;

        initialized = true;
        isCompleted = false;
        currentStateIndex = -1;
        MoveToNextState();
    }

    public void MoveToNextState()
    {
        if (isCompleted)
            return;

        DeactivateCurrentState();

        while (++currentStateIndex < states.Count)
        {
            Transform state = states[currentStateIndex];
            if (state == null)
                continue;

            state.gameObject.SetActive(true);
            CollectCurrentEnemies(state);

            if (enemyManager != null)
                enemyManager.SetEnemyGroup(currentEnemies);

            SubscribeCurrentEnemies();

            StateStarted?.Invoke(currentStateIndex);

            if (HasLivingCurrentEnemy())
                return;

            DeactivateCurrentState();
        }

        CompleteLevel();
    }

    private void CacheStates()
    {
        states.RemoveAll(state => state == null);
        if (states.Count > 0)
            return;

        for (int i = 0; i < transform.childCount; i++)
            states.Add(transform.GetChild(i));
    }

    private void SetAllStatesActive(bool active)
    {
        for (int i = 0; i < states.Count; i++)
        {
            if (states[i] != null)
                states[i].gameObject.SetActive(active);
        }
    }

    private void CollectCurrentEnemies(Transform state)
    {
        UnsubscribeCurrentEnemies();
        state.GetComponentsInChildren(true, currentEnemies);

        for (int i = currentEnemies.Count - 1; i >= 0; i--)
        {
            EnemyBehaviour enemy = currentEnemies[i];
            if (enemy == null || enemy.IsDead)
            {
                currentEnemies.RemoveAt(i);
            }
        }
    }

    private void SubscribeCurrentEnemies()
    {
        // EnemyManager subscribes first. Its death callback can safely release the
        // old combat target before this callback advances to the next state.
        for (int i = 0; i < currentEnemies.Count; i++)
            currentEnemies[i].Died += HandleEnemyDied;
    }

    private void HandleEnemyDied()
    {
        if (!HasLivingCurrentEnemy())
            MoveToNextState();
    }

    private bool HasLivingCurrentEnemy()
    {
        for (int i = 0; i < currentEnemies.Count; i++)
        {
            if (currentEnemies[i] != null && !currentEnemies[i].IsDead)
                return true;
        }

        return false;
    }

    private void DeactivateCurrentState()
    {
        UnsubscribeCurrentEnemies();

        if (enemyManager != null)
            enemyManager.ClearEnemyGroup();

        if (currentStateIndex >= 0 && currentStateIndex < states.Count && states[currentStateIndex] != null)
            states[currentStateIndex].gameObject.SetActive(false);
    }

    private void UnsubscribeCurrentEnemies()
    {
        for (int i = 0; i < currentEnemies.Count; i++)
        {
            if (currentEnemies[i] != null)
                currentEnemies[i].Died -= HandleEnemyDied;
        }

        currentEnemies.Clear();
    }

    private void CompleteLevel()
    {
        isCompleted = true;
        currentStateIndex = states.Count;
        Completed?.Invoke();
    }
}
