using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A level is an ordered collection of state roots. State objects stay active;
/// only the enemies belonging to the current state receive AI control.
/// </summary>
public sealed class Level : MonoBehaviour
{
    [Tooltip("Ordered state roots. When empty, direct children are used in hierarchy order.")]
    [SerializeField] private List<Transform> states = new List<Transform>();
    [SerializeField] private EnemyManager enemyManager;
    [SerializeField] private PlayerController player;
    [SerializeField] private bool playOnStart = true;
    [SerializeField, Min(0.01f)] private float playerMoveSpeed = 4f;

    [Header("Enemy difficulty")]
    [SerializeField, Min(0f)] private float enemyAttackInterval = 1.5f;
    [SerializeField, Range(0f, 1f)] private float enemyBlockChanceOnPlayerAttack = 0.2f;
    [SerializeField] private Vector2 enemyBlockDurationRange = new Vector2(1f, 2f);

    public event Action<int> StateStarted;
    public event Action Completed;

    public int CurrentStateIndex => currentStateIndex;
    public int StateCount => states.Count;
    public bool IsCompleted => isCompleted;

    private readonly List<EnemyBehaviour> currentEnemies = new List<EnemyBehaviour>();
    private int currentStateIndex = -1;
    private bool isCompleted;
    private bool initialized;
    private bool isTransitioning;

    private void Awake()
    {
        CacheStates();
        DisableAllEnemyBehaviours();

        if (enemyManager == null)
            enemyManager = FindAnyObjectByType<EnemyManager>();

        if (player == null)
            player = FindAnyObjectByType<PlayerController>();
    }

    private void Start()
    {
        if (playOnStart)
            Play();
    }

    private void OnDisable()
    {
        UnsubscribeCurrentEnemies();
        isTransitioning = false;

        if (player != null)
            player.StopStateMovement();

        if (enemyManager != null)
            enemyManager.ClearEnemyGroup();

        initialized = false;
    }

    public void Initialize(EnemyManager manager)
    {
        enemyManager = manager;
        ApplyEnemyDifficulty();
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
        if (isCompleted || isTransitioning)
            return;

        ReleaseCurrentState();

        int nextStateIndex = FindNextStateIndex(currentStateIndex + 1);
        if (nextStateIndex < 0)
        {
            CompleteLevel();
            return;
        }

        if (currentStateIndex < 0 || player == null)
        {
            ActivateState(nextStateIndex);
            return;
        }

        isTransitioning = true;
        Transform destination = states[nextStateIndex];
        player.MoveToState(destination, playerMoveSpeed, () =>
        {
            if (!isTransitioning || isCompleted)
                return;

            isTransitioning = false;
            ActivateState(nextStateIndex);
        });
    }

    private void ActivateState(int stateIndex)
    {
        currentStateIndex = stateIndex;
        Transform state = states[currentStateIndex];
        CollectCurrentEnemies(state);

        if (enemyManager != null)
        {
            ApplyEnemyDifficulty();
            enemyManager.SetEnemyGroup(currentEnemies);
        }

        SubscribeCurrentEnemies();
        StateStarted?.Invoke(currentStateIndex);

        if (!HasLivingCurrentEnemy())
            MoveToNextState();
    }

    private int FindNextStateIndex(int startIndex)
    {
        for (int i = Mathf.Max(0, startIndex); i < states.Count; i++)
        {
            if (states[i] != null)
                return i;
        }

        return -1;
    }

    private void CacheStates()
    {
        states.RemoveAll(state => state == null);
        if (states.Count > 0)
            return;

        for (int i = 0; i < transform.childCount; i++)
            states.Add(transform.GetChild(i));
    }

    private void DisableAllEnemyBehaviours()
    {
        for (int i = 0; i < states.Count; i++)
        {
            if (states[i] == null)
                continue;

            EnemyBehaviour[] enemies = states[i].GetComponentsInChildren<EnemyBehaviour>(true);
            for (int enemyIndex = 0; enemyIndex < enemies.Length; enemyIndex++)
                enemies[enemyIndex].SetBehaviourEnabled(false);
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

    private void ApplyEnemyDifficulty()
    {
        if (enemyManager == null)
            return;

        enemyManager.ConfigureDifficulty(
            enemyAttackInterval,
            enemyBlockChanceOnPlayerAttack,
            enemyBlockDurationRange);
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

    private void ReleaseCurrentState()
    {
        UnsubscribeCurrentEnemies();

        if (enemyManager != null)
            enemyManager.ClearEnemyGroup();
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
        isTransitioning = false;
        currentStateIndex = states.Count;
        Completed?.Invoke();
    }
}
