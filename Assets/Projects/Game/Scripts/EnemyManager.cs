using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class EnemyDifficultySettings
{
    [SerializeField, Min(0f)] private float enemyAttackInterval = 1.5f;
    [SerializeField, Range(0f, 1f)] private float blockChanceOnPlayerAttack = 0.2f;
    [SerializeField] private Vector2 blockDurationRange = new Vector2(1f, 2f);

    public float EnemyAttackInterval => Mathf.Max(0f, enemyAttackInterval);
    public float BlockChanceOnPlayerAttack => Mathf.Clamp01(blockChanceOnPlayerAttack);
    public float GetBlockDuration()
    {
        float min = Mathf.Max(0.01f, Mathf.Min(blockDurationRange.x, blockDurationRange.y));
        float max = Mathf.Max(min, Mathf.Max(blockDurationRange.x, blockDurationRange.y));
        return UnityEngine.Random.Range(min, max);
    }

    public void Configure(float attackInterval, int attacksBeforeGuard, float defenceDuration)
    {
        enemyAttackInterval = Mathf.Max(0f, attackInterval);
        blockChanceOnPlayerAttack = attacksBeforeGuard <= 0
            ? 0f
            : Mathf.Clamp01(1f / attacksBeforeGuard);
        blockDurationRange = new Vector2(
            Mathf.Max(0.01f, defenceDuration),
            Mathf.Max(0.01f, defenceDuration));
    }

    public void Configure(float attackInterval, float blockChance, float defenceDuration)
    {
        enemyAttackInterval = Mathf.Max(0f, attackInterval);
        blockChanceOnPlayerAttack = Mathf.Clamp01(blockChance);
        blockDurationRange = new Vector2(
            Mathf.Max(0.01f, defenceDuration),
            Mathf.Max(0.01f, defenceDuration));
    }

    public void Configure(float attackInterval, float blockChance, Vector2 durationRange)
    {
        enemyAttackInterval = Mathf.Max(0f, attackInterval);
        blockChanceOnPlayerAttack = Mathf.Clamp01(blockChance);
        blockDurationRange = new Vector2(
            Mathf.Max(0.01f, durationRange.x),
            Mathf.Max(0.01f, durationRange.y));
    }
}

/// <summary>
/// Coordinates every enemy fighting the player. It limits simultaneous attackers
/// and translates difficulty values into attack cadence and defensive reactions.
/// </summary>
public sealed class EnemyManager : MonoBehaviour
{
    public const float DefaultHumanCombatDistance = Const.HumanCombatDistance;

    [SerializeField, Min(1)] private int maxConcurrentAttackers = 1;
    [SerializeField, Min(0f)] private float targetSwitchAdvantage = 0.1f;
    [SerializeField] private EnemyDifficultySettings difficulty = new EnemyDifficultySettings();
    [SerializeField] private PlayerController player;

    public int MaxConcurrentAttackers => Mathf.Max(1, maxConcurrentAttackers);
    public float HumanCombatDistance => Const.HumanCombatDistance;
    public int ActiveAttackerCount => activeAttackers.Count;
    public EnemyDifficultySettings Difficulty => difficulty;
    public EnemyBehaviour ActiveEnemy => activeEnemy;

    private readonly List<EnemyBehaviour> enemies = new List<EnemyBehaviour>();
    private readonly HashSet<EnemyBehaviour> activeAttackers = new HashSet<EnemyBehaviour>();
    private readonly Dictionary<EnemyBehaviour, float> nextAttackAllowedAt =
        new Dictionary<EnemyBehaviour, float>();

    private PlayerController subscribedPlayer;
    private EnemyBehaviour activeEnemy;
    private bool hasStarted;
    private bool usesExplicitEnemyGroup;

    private void Awake()
    {
        if (player == null)
            player = FindAnyObjectByType<PlayerController>();

        RegisterExistingEnemies();
    }

    private void OnEnable()
    {
        BindPlayer();
        RegisterExistingEnemies();
    }

    private void OnDisable()
    {
        UnbindPlayer();
        ReleaseActiveEnemy();
        activeAttackers.Clear();
    }

    private void Start()
    {
        hasStarted = true;
        SelectClosestLivingEnemy();
    }

    private void Update()
    {
        if (player == null || player.IsDead)
            return;

        if (!IsLivingEnemy(activeEnemy))
        {
            SelectClosestLivingEnemy();
            return;
        }

        if (player.IsRecoveringFromKnockdown)
        {
            activeEnemy.StopApproach();
            return;
        }

        EnemyBehaviour closest = FindClosestLivingEnemy(out float closestDistance);
        if (closest != null && closest != activeEnemy)
        {
            float activeDistance = HorizontalDistance(activeEnemy.transform.position, player.transform.position);
            if (closestDistance + targetSwitchAdvantage < activeDistance)
                SetActiveEnemy(closest);
        }

        activeEnemy.MoveToCombatRange(player, HumanCombatDistance);
    }

    public void ConfigureDifficulty(
        float enemyAttackInterval,
        int playerAttacksBeforeGuard,
        float guardDuration)
    {
        if (difficulty == null)
            difficulty = new EnemyDifficultySettings();

        difficulty.Configure(enemyAttackInterval, playerAttacksBeforeGuard, guardDuration);
    }

    public void ConfigureDifficulty(
        float enemyAttackInterval,
        float blockChanceOnPlayerAttack,
        float blockDuration)
    {
        if (difficulty == null)
            difficulty = new EnemyDifficultySettings();

        difficulty.Configure(enemyAttackInterval, blockChanceOnPlayerAttack, blockDuration);
    }

    public void ConfigureDifficulty(
        float enemyAttackInterval,
        float blockChanceOnPlayerAttack,
        Vector2 blockDurationRange)
    {
        if (difficulty == null)
            difficulty = new EnemyDifficultySettings();

        difficulty.Configure(enemyAttackInterval, blockChanceOnPlayerAttack, blockDurationRange);
    }

    public void SetMaxConcurrentAttackers(int count)
    {
        maxConcurrentAttackers = Mathf.Max(1, count);
    }

    public void SetPlayer(PlayerController newPlayer)
    {
        UnbindPlayer();

        if (player != null)
            player.SetCombatTarget(null);

        player = newPlayer;
        BindPlayer();

        for (int i = 0; i < enemies.Count; i++)
        {
            if (enemies[i] != null)
                enemies[i].SetTarget(player);
        }

        if (player != null)
            player.SetCombatTarget(activeEnemy);
    }

    public void RegisterEnemy(EnemyBehaviour enemy)
    {
        if (enemy == null)
            return;

        if (!enemies.Contains(enemy))
            enemies.Add(enemy);

        enemy.AssignManager(this);

        if (player != null)
            enemy.SetTarget(player);

        if (hasStarted)
        {
            if (activeEnemy == null)
                SelectClosestLivingEnemy();
            else if (enemy != activeEnemy)
                enemy.SetBehaviourEnabled(false);
        }
    }

    public void SetEnemyGroup(IReadOnlyList<EnemyBehaviour> newEnemies)
    {
        usesExplicitEnemyGroup = true;
        ClearRegisteredEnemies();

        if (newEnemies != null)
        {
            for (int i = 0; i < newEnemies.Count; i++)
            {
                EnemyBehaviour enemy = newEnemies[i];
                if (enemy == null || enemy.IsDead)
                    continue;

                RegisterEnemy(enemy);
            }
        }

        if (hasStarted && isActiveAndEnabled)
            SelectClosestLivingEnemy();
    }

    public void ClearEnemyGroup()
    {
        if (!usesExplicitEnemyGroup)
            return;

        ClearRegisteredEnemies();
    }

    public void UnregisterEnemy(EnemyBehaviour enemy)
    {
        if (enemy == null)
            return;

        bool wasActive = enemy == activeEnemy;
        enemies.Remove(enemy);
        activeAttackers.Remove(enemy);
        nextAttackAllowedAt.Remove(enemy);
        enemy.ClearManager(this);

        if (wasActive)
        {
            ReleaseActiveEnemy();

            if (hasStarted && isActiveAndEnabled)
                SelectClosestLivingEnemy();
        }
    }

    public bool TryBeginAttack(EnemyBehaviour enemy)
    {
        if (!isActiveAndEnabled || enemy == null)
            return false;

        RegisterEnemy(enemy);
        CleanupAttackers();

        if (activeAttackers.Contains(enemy) ||
            activeAttackers.Count >= MaxConcurrentAttackers)
        {
            return false;
        }

        float allowedAt;
        if (nextAttackAllowedAt.TryGetValue(enemy, out allowedAt) && Time.time < allowedAt)
            return false;

        activeAttackers.Add(enemy);

        if (enemy.TryAttack())
            return true;

        activeAttackers.Remove(enemy);
        return false;
    }

    public void NotifyAttackFinished(EnemyBehaviour enemy)
    {
        if (enemy == null)
            return;

        activeAttackers.Remove(enemy);
        nextAttackAllowedAt[enemy] = Time.time + GetDifficulty().EnemyAttackInterval;
    }

    public void NotifyPlayerAttack()
    {
        EnemyDifficultySettings settings = GetDifficulty();
        if (UnityEngine.Random.value > settings.BlockChanceOnPlayerAttack)
            return;

        EnemyBehaviour defender = FindClosestGuardCandidate();

        if (defender != null)
            defender.TryGuardFor(settings.GetBlockDuration());
    }

    private void BindPlayer()
    {
        if (player == null)
            player = FindAnyObjectByType<PlayerController>();

        if (subscribedPlayer == player)
            return;

        UnbindPlayer();
        subscribedPlayer = player;

        if (subscribedPlayer != null)
            subscribedPlayer.ActionStarted += HandlePlayerActionStarted;
    }

    private void UnbindPlayer()
    {
        if (subscribedPlayer != null)
            subscribedPlayer.ActionStarted -= HandlePlayerActionStarted;

        subscribedPlayer = null;
    }

    private void HandlePlayerActionStarted(HumanActionState action)
    {
        if (action != HumanActionState.Attacking)
            return;

        NotifyPlayerAttack();
    }

    private EnemyBehaviour FindClosestGuardCandidate()
    {
        if (IsGuardCandidate(activeEnemy))
            return activeEnemy;

        EnemyBehaviour closest = null;
        float closestDistance = float.PositiveInfinity;
        Vector3 origin = player != null ? player.transform.position : Vector3.zero;

        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            EnemyBehaviour enemy = enemies[i];

            if (enemy == null)
            {
                enemies.RemoveAt(i);
                continue;
            }

            if (!IsGuardCandidate(enemy))
                continue;

            float distance = (enemy.transform.position - origin).sqrMagnitude;
            if (distance >= closestDistance)
                continue;

            closest = enemy;
            closestDistance = distance;
        }

        return closest;
    }

    private bool IsGuardCandidate(EnemyBehaviour enemy)
    {
        if (!IsLivingEnemy(enemy) || player == null)
            return false;

        if (enemy.CurrentState != HumanActionState.Idle || enemy.IsRecoveringFromKnockdown)
            return false;

        float allowedDistance = HumanCombatDistance + 0.8f;
        return HorizontalDistance(enemy.transform.position, player.transform.position) <= allowedDistance;
    }

    private void RegisterExistingEnemies()
    {
        if (usesExplicitEnemyGroup)
            return;

        EnemyBehaviour[] existingEnemies = FindObjectsByType<EnemyBehaviour>();

        for (int i = 0; i < existingEnemies.Length; i++)
            RegisterEnemy(existingEnemies[i]);
    }

    private void ClearRegisteredEnemies()
    {
        ReleaseActiveEnemy();

        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyBehaviour enemy = enemies[i];
            if (enemy == null)
                continue;

            enemy.SetBehaviourEnabled(false);
            enemy.ClearManager(this);
        }

        enemies.Clear();
        activeAttackers.Clear();
        nextAttackAllowedAt.Clear();
    }

    private void CleanupAttackers()
    {
        activeAttackers.RemoveWhere(
            enemy => enemy == null || enemy.CurrentState != HumanActionState.Attacking);
    }

    private void SelectClosestLivingEnemy()
    {
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            EnemyBehaviour enemy = enemies[i];
            if (enemy == null)
            {
                enemies.RemoveAt(i);
                continue;
            }

            enemy.SetBehaviourEnabled(false);
        }

        SetActiveEnemy(FindClosestLivingEnemy(out _));
    }

    private void SetActiveEnemy(EnemyBehaviour newActiveEnemy)
    {
        if (activeEnemy == newActiveEnemy)
            return;

        ReleaseActiveEnemy();
        activeEnemy = newActiveEnemy;
        if (activeEnemy == null)
            return;

        activeEnemy.Died += HandleActiveEnemyDied;
        activeEnemy.SetTarget(player);
        activeEnemy.SetBehaviourEnabled(true);
        activeEnemy.MoveToCombatRange(player, HumanCombatDistance);

        if (player != null)
            player.SetCombatTarget(activeEnemy);
    }

    private void ReleaseActiveEnemy()
    {
        if (activeEnemy == null)
            return;

        EnemyBehaviour releasedEnemy = activeEnemy;
        releasedEnemy.Died -= HandleActiveEnemyDied;
        releasedEnemy.SetBehaviourEnabled(false);

        if (player != null && player.CombatTarget == releasedEnemy)
            player.SetCombatTarget(null);

        activeEnemy = null;
    }

    private void HandleActiveEnemyDied()
    {
        ReleaseActiveEnemy();
        SelectClosestLivingEnemy();
    }

    private static bool IsLivingEnemy(EnemyBehaviour enemy)
    {
        return enemy != null && enemy.isActiveAndEnabled && !enemy.IsDead;
    }

    private EnemyBehaviour FindClosestLivingEnemy(out float closestDistance)
    {
        EnemyBehaviour closest = null;
        closestDistance = float.PositiveInfinity;
        Vector3 playerPosition = player != null ? player.transform.position : Vector3.zero;

        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            EnemyBehaviour enemy = enemies[i];
            if (enemy == null)
            {
                enemies.RemoveAt(i);
                continue;
            }

            if (!IsLivingEnemy(enemy))
                continue;

            float distance = HorizontalDistance(enemy.transform.position, playerPosition);
            if (distance >= closestDistance)
                continue;

            closest = enemy;
            closestDistance = distance;
        }

        return closest;
    }

    private static float HorizontalDistance(Vector3 first, Vector3 second)
    {
        Vector3 offset = first - second;
        offset.y = 0f;
        return offset.magnitude;
    }

    private EnemyDifficultySettings GetDifficulty()
    {
        if (difficulty == null)
            difficulty = new EnemyDifficultySettings();

        return difficulty;
    }
}
