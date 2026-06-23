using DG.Tweening;
using UnityEngine;

public enum EnemyAttackType
{
    Normal,
    Special
}

/// <summary>
/// Basic AI controller for a human-like enemy. It reuses every action, state,
/// movement rule, and animation hook provided by HumanBehaviour.
/// </summary>
public class EnemyBehaviour : HumanBehaviour
{
    public override HumanFaction Faction => HumanFaction.Enemy;
    protected override float CombatTurnSpeed => turnSpeed;
    protected override int AttackPresentationIndex =>
        currentAttackType == EnemyAttackType.Special ? 3 : 0;
    protected override float CurrentAttackDuration =>
        currentAttackType == EnemyAttackType.Special
            ? Mathf.Max(0.01f, specialAttackDuration)
            : base.CurrentAttackDuration;
    protected override float CurrentAutomaticHitDelay =>
        currentAttackType == EnemyAttackType.Special
            ? Mathf.Max(0f, specialHitDelay)
            : base.CurrentAutomaticHitDelay;
    protected override bool CanFaceCombatTarget =>
        CurrentState != HumanActionState.Attacking &&
        CurrentState != HumanActionState.Stunned &&
        Time.time >= facingLockedUntil;

    public override int CurrentAttackDamage =>
        currentAttackType == EnemyAttackType.Special
            ? Mathf.Max(1, specialAttackDamage)
            : base.CurrentAttackDamage;
    public override bool CurrentAttackCanBeBlocked =>
        currentAttackType != EnemyAttackType.Special;

    [Header("Target")]
    [SerializeField] private EnemyManager manager;
    [SerializeField] private bool autoAcquirePlayer = true;
    [SerializeField, Min(0f)] private float engagementRange = 4f;
    [SerializeField, Min(0f)] private float turnSpeed = 540f;
    [SerializeField, Min(0f)] private float facingLockAfterHit = 0.2f;

    [Header("Approach")]
    [SerializeField, Min(0.01f)] private float approachSpeed = 3f;
    [SerializeField, Min(0f)] private float arrivalTolerance = 0.05f;

    [Header("Decision loop")]
    [SerializeField] private bool behaviourEnabled = true;
    [SerializeField] private Vector2 decisionInterval = new Vector2(0.55f, 1.1f);
    [SerializeField] private Vector2 guardDuration = new Vector2(0.35f, 0.8f);

    [Header("Action weights")]
    [SerializeField, Min(0f)] private float attackWeight = 0.5f;
    [SerializeField, Min(0f)] private float guardWeight = 0.25f;

    [Header("Attack types")]
    [SerializeField, Range(0f, 1f)] private float specialAttackChance = 0.3f;
    [SerializeField, Min(0f)] private float normalAttackRange = 2.2f;
    [SerializeField, Min(1)] private int specialAttackDamage = 2;
    [SerializeField, Min(0f)] private float specialAttackRange = 2f;
    [SerializeField, Range(-1f, 1f)] private float specialMinimumDot = 0.9f;
    [SerializeField, Min(0.01f)] private float specialAttackDuration = 0.8f;
    [SerializeField, Min(0f)] private float specialHitDelay = 0.55f;

    public HumanBehaviour Target => CombatTarget;
    public EnemyManager Manager => manager;
    public bool BehaviourEnabled => behaviourEnabled;
    public bool IsApproaching => approachTween != null && approachTween.IsActive();
    public EnemyAttackType CurrentAttackType => currentAttackType;

    private float nextDecisionAt;
    private float guardEndsAt;
    private float combatDistance = EnemyManager.HumanCombatDistance;
    private Tween approachTween;
    private EnemyAttackType currentAttackType;
    private float facingLockedUntil;

    protected override void Awake()
    {
        base.Awake();

        if (CombatTarget == null && autoAcquirePlayer)
            AcquireTarget();
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        if (manager == null)
            manager = FindAnyObjectByType<EnemyManager>();

        if (manager != null)
            manager.RegisterEnemy(this);

        ScheduleNextDecision();
    }

    protected override void OnDisable()
    {
        if (manager != null)
            manager.UnregisterEnemy(this);

        base.OnDisable();
    }

    protected override void Update()
    {
        base.Update();

        if (IsDead || !behaviourEnabled)
            return;

        if (CombatTarget == null)
        {
            if (autoAcquirePlayer)
                AcquireTarget();

            if (CombatTarget == null)
                return;
        }

        if (IsApproaching)
            return;

        if (CurrentState == HumanActionState.Guarding)
        {
            if (Time.time >= guardEndsAt)
            {
                SetGuard(false);
                ScheduleNextDecision();
            }

            return;
        }

        if (CurrentState != HumanActionState.Idle ||
            Time.time < nextDecisionAt ||
            !IsTargetInEngagementRange())
        {
            return;
        }

        ChooseNextAction();
        ScheduleNextDecision();
    }

    public void SetTarget(HumanBehaviour newTarget)
    {
        if (CombatTarget != newTarget)
            StopApproach();

        SetCombatTarget(newTarget);
    }

    public bool MoveToCombatRange(HumanBehaviour newTarget, float desiredDistance)
    {
        if (newTarget == null || newTarget.IsDead || IsDead)
        {
            StopApproach();
            return false;
        }

        SetTarget(newTarget);
        combatDistance = Mathf.Max(0f, desiredDistance);

        Vector3 offset = transform.position - CombatTarget.transform.position;
        offset.y = 0f;
        float currentDistance = offset.magnitude;

        if (currentDistance <= combatDistance + arrivalTolerance)
        {
            StopApproach();
            return true;
        }

        if (IsApproaching || CurrentState != HumanActionState.Idle)
            return false;

        Vector3 directionFromTarget = currentDistance > 0.0001f
            ? offset / currentDistance
            : -CombatTarget.transform.forward;
        directionFromTarget.y = 0f;
        directionFromTarget.Normalize();

        Vector3 destination = CombatTarget.transform.position + directionFromTarget * combatDistance;
        destination.y = transform.position.y;
        Vector3 travel = destination - transform.position;
        float travelDistance = travel.magnitude;

        if (travelDistance <= arrivalTolerance)
            return true;

        Vector3 travelDirection = travel / travelDistance;
        float travelledDistance = 0f;
        float duration = travelDistance / Mathf.Max(0.01f, approachSpeed);
        Tween tween = DOTween.To(
                () => travelledDistance,
                value =>
                {
                    float delta = value - travelledDistance;
                    travelledDistance = value;
                    Move(travelDirection * delta);
                },
                travelDistance,
                duration)
            .SetEase(Ease.Linear)
            .SetTarget(this)
            .Pause();

        tween.OnComplete(() =>
        {
            if (approachTween != tween)
                return;

            approachTween = null;
            ScheduleNextDecision();
        });

        approachTween = tween;
        tween.Play();
        return false;
    }

    public void StopApproach()
    {
        Tween tween = approachTween;
        approachTween = null;

        if (tween != null && tween.IsActive())
            tween.Kill(false);
    }

    public bool TryManagedAttack()
    {
        if (manager != null)
            return manager.TryBeginAttack(this);

        return TryAttack();
    }

    public override bool TryAttack()
    {
        EnemyAttackType previousAttackType = currentAttackType;
        currentAttackType = Random.value < specialAttackChance
            ? EnemyAttackType.Special
            : EnemyAttackType.Normal;

        if (base.TryAttack())
            return true;

        currentAttackType = previousAttackType;
        return false;
    }

    public override bool TrySideStep(LateralDirection direction)
    {
        return false;
    }

    public override bool TryDodge(LateralDirection direction)
    {
        return false;
    }

    public bool TryGuardFor(float duration)
    {
        if (!SetGuard(true))
            return false;

        guardEndsAt = Time.time + Mathf.Max(0.01f, duration);
        return true;
    }

    public void SetBehaviourEnabled(bool active)
    {
        behaviourEnabled = active;

        if (!active)
            StopApproach();

        if (!active && CurrentState == HumanActionState.Guarding)
            SetGuard(false);

        if (active)
            ScheduleNextDecision();
    }

    protected virtual void AcquireTarget()
    {
        SetTarget(FindAnyObjectByType<PlayerController>());
    }

    protected virtual bool IsTargetInEngagementRange()
    {
        Vector3 offset = CombatTarget.transform.position - transform.position;
        offset.y = 0f;
        float allowedRange = Mathf.Min(engagementRange, combatDistance + arrivalTolerance);
        return offset.sqrMagnitude <= allowedRange * allowedRange;
    }

    protected virtual void ChooseNextAction()
    {
        float totalWeight = attackWeight + guardWeight;
        if (totalWeight <= 0f)
            return;

        float roll = Random.value * totalWeight;

        if (roll < attackWeight)
        {
            TryManagedAttack();
            return;
        }

        roll -= attackWeight;
        if (roll < guardWeight)
        {
            TryGuardFor(RandomInRange(guardDuration));
        }
    }

    protected override void OnActionCompleted(HumanActionState completedAction)
    {
        base.OnActionCompleted(completedAction);

        if (completedAction == HumanActionState.Attacking && manager != null)
            manager.NotifyAttackFinished(this);
    }

    internal void AssignManager(EnemyManager newManager)
    {
        manager = newManager;
    }

    internal void ClearManager(EnemyManager currentManager)
    {
        if (manager == currentManager)
            manager = null;
    }

    protected override HumanBehaviour FindAttackTarget()
    {
        float range = currentAttackType == EnemyAttackType.Special
            ? specialAttackRange
            : normalAttackRange;
        float minimumDot = currentAttackType == EnemyAttackType.Special
            ? specialMinimumDot
            : -1f;

        if (IsValidAttackTarget(CombatTarget, range, minimumDot))
            return CombatTarget;

        return null;
    }

    protected override void OnDamageTaken(HumanBehaviour source, int amount)
    {
        StopApproach();
        facingLockedUntil = Time.time + Mathf.Max(0f, facingLockAfterHit);
        base.OnDamageTaken(source, amount);
    }

    protected override void OnAttackBlocked(HumanBehaviour source)
    {
        facingLockedUntil = Time.time + Mathf.Max(0f, facingLockAfterHit);
        base.OnAttackBlocked(source);
    }

    private void ScheduleNextDecision()
    {
        nextDecisionAt = Time.time + RandomInRange(decisionInterval);
    }

    private static float RandomInRange(Vector2 range)
    {
        float minimum = Mathf.Max(0f, Mathf.Min(range.x, range.y));
        float maximum = Mathf.Max(minimum, Mathf.Max(range.x, range.y));
        return Random.Range(minimum, maximum);
    }

    protected virtual void OnDestroy()
    {
        StopApproach();
    }
}
