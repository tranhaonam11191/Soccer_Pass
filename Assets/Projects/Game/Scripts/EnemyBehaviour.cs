using DG.Tweening;
using UnityEngine;

public enum EnemyAttackType
{
    Normal,
    Special,
    Charge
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
        currentAttackType == EnemyAttackType.Charge ? 4 :
        currentAttackType == EnemyAttackType.Special ? 3 : 0;
    protected override float CurrentAttackDuration =>
        currentAttackType == EnemyAttackType.Charge
            ? ChargeTotalDuration
            : currentAttackType == EnemyAttackType.Special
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
    protected override bool UsesAutomaticAttackHit =>
        currentAttackType != EnemyAttackType.Charge;
    protected override bool UsesColliderHitDetectionForCurrentAttack =>
        currentAttackType != EnemyAttackType.Special &&
        base.UsesColliderHitDetectionForCurrentAttack;

    public override int CurrentAttackDamage =>
        currentAttackType == EnemyAttackType.Charge
            ? ApplyWeaponAttackBonus(Mathf.Max(1, chargeAttackDamage))
            : currentAttackType == EnemyAttackType.Special
            ? ApplyWeaponAttackBonus(Mathf.Max(1, specialAttackDamage))
            : base.CurrentAttackDamage;
    public override bool CurrentAttackCanBeBlocked =>
        currentAttackType == EnemyAttackType.Normal;

    private float ChargeTotalDuration =>
        Mathf.Max(0.01f, chargeBackstepDuration) +
        Mathf.Max(0f, chargeWindupPause) +
        Mathf.Max(0.01f, chargeLungeDuration) + 0.05f;

    [Header("Target")]
    [SerializeField] private EnemyManager manager;
    [SerializeField] private bool autoAcquirePlayer = true;
    [SerializeField, Min(0f)] private float engagementRange = 4f;
    [SerializeField, Min(0f)] private float turnSpeed = 540f;
    [SerializeField, Min(0f)] private float facingLockAfterHit = 0.2f;

    [Header("Death")]
    [SerializeField, Min(0f)] private float disappearDelay = 2f;

    [Header("Approach")]
    [SerializeField, Min(0.01f)] private float approachSpeed = 3f;
    [SerializeField, Min(0f)] private float arrivalTolerance = 0.05f;

    [Header("Decision loop")]
    [SerializeField] private bool behaviourEnabled = true;
    [SerializeField] private Vector2 decisionInterval = new Vector2(0.55f, 1.1f);
    [SerializeField] private bool testBlockWhenNearTarget = true;
    [SerializeField] private Vector2 testBlockDurationRange = new Vector2(1f, 2f);

    [Header("Action weights")]
    [SerializeField, Min(0f)] private float attackWeight = 0.5f;

    [Header("Attack types")]
    [SerializeField, Range(0f, 1f)] private float specialAttackChance = 0.3f;
    [SerializeField, Min(0f)] private float normalAttackRange = 2.2f;
    [SerializeField, Min(1)] private int specialAttackDamage = 2;
    [SerializeField, Min(0f)] private float specialAttackRange = 2f;
    [SerializeField, Range(-1f, 1f)] private float specialMinimumDot = 0.9f;
    [SerializeField, Min(0.01f)] private float specialAttackDuration = 0.8f;
    [SerializeField, Min(0f)] private float specialHitDelay = 0.55f;

    [Header("Charge attack")]
    [SerializeField, Range(0f, 1f)] private float chargeAttackChance = 0.2f;
    [SerializeField, Min(1)] private int chargeAttackDamage = 3;
    [SerializeField, Min(0f)] private float chargeBackstepDistance = 1.5f;
    [SerializeField, Min(0.01f)] private float chargeBackstepDuration = 0.3f;
    [SerializeField, Min(0f)] private float chargeWindupPause = 0.15f;
    [SerializeField, Min(0.01f)] private float chargeLungeDuration = 0.35f;
    [SerializeField, Min(0f)] private float chargeOvershootDistance = 0.75f;
    [SerializeField, Min(0.01f)] private float chargeHitRadius = 1.05f;
    [SerializeField, Min(0f)] private float chargeKnockbackDistance = 2.5f;
    [SerializeField, Min(0.01f)] private float chargeKnockbackDuration = 0.25f;
    [SerializeField, Min(0f)] private float chargeDownDuration = 0.65f;
    [SerializeField, Min(0.01f)] private float chargeStandUpDuration = 0.35f;

    public HumanBehaviour Target => CombatTarget;
    public EnemyManager Manager => manager;
    public bool BehaviourEnabled => behaviourEnabled;
    public bool IsApproaching => approachTween != null && approachTween.IsActive();
    public EnemyAttackType CurrentAttackType => currentAttackType;

    private float nextDecisionAt;
    private float guardEndsAt;
    private float combatDistance = EnemyManager.DefaultHumanCombatDistance;
    private Tween approachTween;
    private Tween chargeTween;
    private EnemyAttackType currentAttackType;
    private float facingLockedUntil;
    private bool chargeHitResolved;
    private Tween disappearTween;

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
        StopDisappearTimer();
        StopChargeAttack();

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

        if (CombatTarget.IsRecoveringFromKnockdown)
        {
            StopApproach();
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
        float roll = Random.value;
        float safeChargeChance = Mathf.Clamp01(chargeAttackChance);
        float safeSpecialChance = Mathf.Min(
            Mathf.Clamp01(specialAttackChance),
            1f - safeChargeChance);

        currentAttackType = roll < safeChargeChance
            ? EnemyAttackType.Charge
            : roll < safeChargeChance + safeSpecialChance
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
        StopApproach();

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
        if (testBlockWhenNearTarget && TryGuardFor(RandomInRange(testBlockDurationRange)))
            return;

        if (attackWeight <= 0f)
            return;

        if (Random.value <= attackWeight)
            TryManagedAttack();
    }

    protected override void OnActionCompleted(HumanActionState completedAction)
    {
        base.OnActionCompleted(completedAction);

        if (completedAction == HumanActionState.Attacking)
        {
            StopChargeAttack();

            if (manager != null)
                manager.NotifyAttackFinished(this);
        }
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
        if (currentAttackType == EnemyAttackType.Charge)
            return null;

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
        StopChargeAttack();
        facingLockedUntil = Time.time + Mathf.Max(0f, facingLockAfterHit);
        base.OnDamageTaken(source, amount);
    }

    protected override void OnDied(HumanBehaviour killer)
    {
        base.OnDied(killer);
        StopApproach();
        StopChargeAttack();
        StopDisappearTimer();

        Tween tween = null;
        tween = DOVirtual.DelayedCall(Mathf.Max(0f, disappearDelay), () =>
        {
            if (disappearTween != tween)
                return;

            disappearTween = null;
            gameObject.SetActive(false);
        }).SetTarget(this);

        disappearTween = tween;
    }

    protected override void OnAttackBlocked(HumanBehaviour source)
    {
        facingLockedUntil = Time.time + Mathf.Max(0f, facingLockAfterHit);
        base.OnAttackBlocked(source);
    }

    protected override void OnAttackStarted()
    {
        base.OnAttackStarted();

        if (currentAttackType == EnemyAttackType.Charge)
            StartChargeAttack();
    }

    private void StartChargeAttack()
    {
        StopApproach();
        StopChargeAttack();
        chargeHitResolved = false;

        if (CombatTarget == null || CombatTarget.IsDead)
            return;

        Vector3 forward = transform.forward;
        forward.y = 0f;
        forward.Normalize();

        Vector3 predictedBackstepPosition = transform.position -
            forward * Mathf.Max(0f, chargeBackstepDistance);
        Vector3 lockedPlayerPosition = CombatTarget.transform.position;
        Vector3 lungeOffset = lockedPlayerPosition - predictedBackstepPosition;
        lungeOffset.y = 0f;
        Vector3 lungeDirection = lungeOffset.sqrMagnitude > 0.0001f
            ? lungeOffset.normalized
            : forward;
        float lungeDistance = lungeOffset.magnitude + Mathf.Max(0f, chargeOvershootDistance);

        float backstepTravelled = 0f;
        Tween backstep = DOTween.To(
                () => backstepTravelled,
                value =>
                {
                    float delta = value - backstepTravelled;
                    backstepTravelled = value;
                    Move(-forward * delta);
                },
                Mathf.Max(0f, chargeBackstepDistance),
                Mathf.Max(0.01f, chargeBackstepDuration))
            .SetEase(Ease.OutQuad);

        float lungeTravelled = 0f;
        Tween lunge = DOTween.To(
                () => lungeTravelled,
                value =>
                {
                    float delta = value - lungeTravelled;
                    lungeTravelled = value;

                    if (chargeHitResolved)
                        return;

                    Move(lungeDirection * delta);
                    TryResolveChargeHit(lungeDirection);
                },
                lungeDistance,
                Mathf.Max(0.01f, chargeLungeDuration))
            .SetEase(Ease.InQuad);

        Sequence sequence = DOTween.Sequence().Pause();
        sequence.SetTarget(this);
        sequence.Append(backstep);
        sequence.AppendInterval(Mathf.Max(0f, chargeWindupPause));
        sequence.Append(lunge);
        sequence.OnComplete(() =>
        {
            if (chargeTween == sequence)
                chargeTween = null;
        });

        chargeTween = sequence;
        sequence.Play();
    }

    private void TryResolveChargeHit(Vector3 lungeDirection)
    {
        HumanBehaviour target = CombatTarget;
        if (chargeHitResolved || target == null || target.IsDead)
            return;

        Vector3 offset = target.transform.position - transform.position;
        offset.y = 0f;
        float hitRadius = Mathf.Max(0.01f, chargeHitRadius);
        if (offset.sqrMagnitude > hitRadius * hitRadius)
            return;

        chargeHitResolved = true;
        if (!target.ReceiveAttack(this))
            return;

        PlayAttackHitEffect(target);

        Vector3 knockbackDirection = offset.sqrMagnitude > 0.0001f
            ? offset.normalized
            : lungeDirection;
        target.ApplyKnockback(
            knockbackDirection,
            chargeKnockbackDistance,
            chargeKnockbackDuration,
            chargeDownDuration,
            chargeStandUpDuration);
    }

    private void StopChargeAttack()
    {
        Tween tween = chargeTween;
        chargeTween = null;

        if (tween != null && tween.IsActive())
            tween.Kill(false);
    }

    private void StopDisappearTimer()
    {
        Tween tween = disappearTween;
        disappearTween = null;

        if (tween != null && tween.IsActive())
            tween.Kill(false);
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
        StopDisappearTimer();
        StopApproach();
        StopChargeAttack();
    }
}
