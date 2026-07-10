using System;
using DG.Tweening;
using UnityEngine;

public enum HumanActionState
{
    Idle,
    Attacking,
    Guarding,
    SideStepping,
    Dodging,
    Stunned,
    KnockedDown,
    Recovering,
    Disabled
}

public enum LateralDirection
{
    Left = -1,
    Right = 1
}

public enum HumanFaction
{
    Neutral,
    Player,
    Enemy
}

/// <summary>
/// Shared command surface for player, AI, replay, and network-controlled humans.
/// </summary>
public interface IHumanActions
{
    HumanActionState CurrentState { get; }
    bool TryAttack();
    bool SetGuard(bool active);
    bool TrySideStep(LateralDirection direction);
    bool TryDodge(LateralDirection direction);
    void Interrupt(HumanActionState nextState = HumanActionState.Idle);
}

/// <summary>
/// Reusable action and movement base for any human-like combatant.
/// Input and AI should only call IHumanActions commands; animation/gameplay details
/// can be extended through the virtual hooks below.
/// </summary>
public abstract class HumanBehaviour : MonoBehaviour, IHumanActions
{
    [Header("Optional scene references")]
    [SerializeField] private HumanModel humanModel;
    [SerializeField] private CharacterController characterController;
    [SerializeField] private HumanBehaviour combatTarget;

    [Header("Weapon (optional)")]
    [SerializeField] private Weapon equippedWeapon;

    [Header("Action timing")]
    [SerializeField, Min(0.01f)] private float attackDuration = 0.35f;
    [SerializeField, Min(0f)] private float attackCooldown = 0.15f;
    [SerializeField, Min(0.01f)] private float hitReactionDuration = 0.2f;
    [SerializeField, Min(0.01f)] private float sideStepDuration = 0.2f;
    [SerializeField, Min(0.01f)] private float dodgeDuration = 0.28f;

    [Header("Health")]
    [SerializeField, Min(1)] private int maxHealth = 10;
    [SerializeField] private bool resetHealthOnEnable = true;

    [Header("Attack hit")]
    [SerializeField, Min(1)] private int attackDamage = 1;
    [SerializeField, Min(0f)] private float attackRange = 2f;
    [SerializeField, Range(-1f, 1f)] private float minimumAttackDot = 0f;
    [SerializeField, Min(0f)] private float automaticHitDelay = 0.15f;
    [SerializeField] private bool useAutomaticAttackHit = true;
    [SerializeField] private bool useColliderHitDetection = true;

    [Header("Defence")]
    [SerializeField, Min(0)] private int defenceDamage = 1;

    [Header("Lateral movement")]
    [SerializeField, Min(0f)] private float sideStepDistance = 0.8f;
    [SerializeField, Min(0f)] private float dodgeDistance = 2.2f;

    public HumanActionState CurrentState { get; private set; } = HumanActionState.Idle;
    public virtual HumanFaction Faction => HumanFaction.Neutral;
    public int MaxHealth => Mathf.Max(1, maxHealth);
    public int CurrentHealth { get; private set; }
    public int AttackDamage => ApplyWeaponAttackBonus(Mathf.Max(1, attackDamage));
    public int DefenceDamage => Mathf.Max(0, defenceDamage);
    public virtual int CurrentAttackDamage => AttackDamage;
    public virtual bool CurrentAttackCanBeBlocked => true;
    public bool IsDead => CurrentHealth <= 0;
    public bool IsGuarding => CurrentState == HumanActionState.Guarding;
    public bool IsBusy => CurrentState != HumanActionState.Idle && CurrentState != HumanActionState.Guarding;
    public bool IsRecoveringFromKnockdown =>
        CurrentState == HumanActionState.KnockedDown ||
        CurrentState == HumanActionState.Recovering;
    public HumanBehaviour CombatTarget => combatTarget;
    public Weapon EquippedWeapon => equippedWeapon;
    public bool HasWeapon => equippedWeapon != null;

    protected virtual float CombatTurnSpeed => float.PositiveInfinity;
    protected virtual int AttackPresentationIndex => 0;
    protected virtual float CurrentAttackDuration => Mathf.Max(0.01f, attackDuration);
    protected virtual float CurrentAttackCooldown => Mathf.Max(0f, attackCooldown);
    protected virtual float CurrentAutomaticHitDelay => Mathf.Max(0f, automaticHitDelay);
    protected virtual bool CanFaceCombatTarget => true;
    protected virtual bool UsesAutomaticAttackHit => true;
    protected virtual bool UsesColliderHitDetectionForCurrentAttack => useColliderHitDetection;

    public event Action<HumanActionState> ActionStarted;
    public event Action<HumanActionState> ActionFinished;
    public event Action<int, int> HealthChanged;
    public event Action<HumanBehaviour, int> Damaged;
    public event Action<HumanBehaviour> AttackBlocked;
    public event Action Died;

    private float actionEndsAt;
    private float nextAttackAt;
    private Tween lateralTween;
    private Tween forcedMovementTween;
    private float automaticHitAt;
    private bool attackHitResolved;
    private Vector3 lastMovementSamplePosition;
    private bool movingPresentationActive;

    protected virtual void Awake()
    {
        CurrentHealth = MaxHealth;

        if (humanModel == null)
            humanModel = GetComponentInChildren<HumanModel>(true);

        if (characterController == null)
            characterController = GetComponent<CharacterController>();

        if (equippedWeapon == null)
            equippedWeapon = GetComponentInChildren<Weapon>(true);

        humanModel?.SetWeapon(equippedWeapon);
    }

    public virtual void EquipWeapon(Weapon weapon)
    {
        if (equippedWeapon == weapon)
            return;

        equippedWeapon = weapon;
        humanModel?.SetWeapon(equippedWeapon);
    }

    public virtual Weapon UnequipWeapon()
    {
        Weapon previousWeapon = equippedWeapon;
        equippedWeapon = null;
        humanModel?.SetWeapon(null);
        return previousWeapon;
    }

    protected virtual void Update()
    {
        TickBehaviour();
        FaceCombatTarget();
    }

    protected virtual void LateUpdate()
    {
        UpdateMovementPresentation();
    }

    public virtual void SetCombatTarget(HumanBehaviour newTarget)
    {
        if (combatTarget == newTarget)
            return;

        if (CurrentState == HumanActionState.SideStepping ||
            CurrentState == HumanActionState.Dodging)
        {
            KillLateralTween();
            FinishCurrentAction(HumanActionState.Idle);
        }

        combatTarget = newTarget;
        FaceCombatTarget();
    }

    public virtual bool TryAttack()
    {
        if (!CanStartAction() || Time.time < nextAttackAt)
            return false;

        float duration = CurrentAttackDuration;
        nextAttackAt = Time.time + duration + CurrentAttackCooldown;
        BeginTimedAction(HumanActionState.Attacking, duration);
        attackHitResolved = false;
        automaticHitAt = Time.time + Mathf.Min(duration, CurrentAutomaticHitDelay);
        humanModel?.PlayAttack(AttackPresentationIndex);
        Debug.Log($"[TEMP][HumanBehaviour] {name}: Attack started", this);
        OnAttackStarted();
        return true;
    }

    public virtual bool TakeDamage(
        int amount = 1,
        HumanBehaviour source = null,
        bool canBeBlocked = true)
    {
        return TakeDamage(amount, source, canBeBlocked, HitRegion.Body);
    }

    public virtual bool TakeDamage(
        int amount,
        HumanBehaviour source,
        bool canBeBlocked,
        HitRegion hitRegion)
    {
        amount = Mathf.Max(0, amount);
        if (IsDead)
            return false;

        bool wasBlocked = IsGuarding && canBeBlocked;
        int appliedDamage = amount;
        if (wasBlocked)
        {
            AttackBlocked?.Invoke(source);
            OnAttackBlocked(source);
            humanModel?.PlayBlock();
            return false;
        }

        if (equippedWeapon != null)
            appliedDamage = equippedWeapon.ModifyIncomingDamage(appliedDamage, false);

        if (appliedDamage <= 0)
            return false;

        CurrentHealth = Mathf.Max(0, CurrentHealth - appliedDamage);
        HealthChanged?.Invoke(CurrentHealth, MaxHealth);
        Damaged?.Invoke(source, appliedDamage);
        OnDamageTaken(source, appliedDamage);

        if (CurrentHealth == 0)
        {
            attackHitResolved = true;
            Interrupt(HumanActionState.Disabled);
            humanModel?.PlayDeath();
            Died?.Invoke();
            OnDied(source);
        }
        else if (!wasBlocked)
        {
            BeginHitReaction();
            humanModel?.PlayHit(hitRegion);
        }

        return true;
    }

    /// <summary>
    /// Resolves a combat hit from another human. The attacker supplies normal
    /// damage; this human supplies guarded damage through DefenceDamage.
    /// </summary>
    public virtual bool ReceiveAttack(HumanBehaviour attacker)
    {
        return ReceiveAttack(attacker, HitRegion.Body);
    }

    public virtual bool ReceiveAttack(HumanBehaviour attacker, HitRegion hitRegion)
    {
        if (attacker == null || attacker == this || attacker.IsDead || IsDead)
            return false;

        return TakeDamage(
            attacker.CurrentAttackDamage,
            attacker,
            attacker.CurrentAttackCanBeBlocked,
            hitRegion);
    }

    public bool ReceiveColliderHit(HumanBehaviour attacker, HitRegion hitRegion)
    {
        if (attacker == null || attacker == this || attacker.IsDead || IsDead)
            return false;

        if (attacker.CurrentState != HumanActionState.Attacking)
            return false;

        bool willBlock = IsGuarding && attacker.CurrentAttackCanBeBlocked;
        bool damaged = ReceiveAttack(attacker, hitRegion);
        attacker.NotifyColliderAttackResolved(this, damaged);
        return damaged || willBlock;
    }

    public bool ReceiveColliderHit(HumanHitCollider hitCollider, HitRegion hitRegion)
    {
        if (hitCollider == null || !hitCollider.IsActive)
            return false;

        HumanBehaviour attacker = hitCollider.Owner;
        if (attacker == null || attacker == this || attacker.IsDead || IsDead)
            return false;

        if (attacker.attackHitResolved)
            return false;

        bool willBlock = IsGuarding && attacker.CurrentAttackCanBeBlocked;
        bool damaged = ReceiveAttack(attacker, hitRegion);
        attacker.NotifyColliderAttackResolved(this, damaged);
        return damaged || willBlock;
    }

    /// <summary>Restores health. Damage must go through ReceiveAttack or TakeDamage.</summary>
    public virtual int Heal(int amount)
    {
        if (amount <= 0 || IsDead)
            return 0;

        int previousHealth = CurrentHealth;
        CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + amount);

        if (CurrentHealth != previousHealth)
            HealthChanged?.Invoke(CurrentHealth, MaxHealth);

        return CurrentHealth - previousHealth;
    }

    public void ResetHealth()
    {
        CurrentHealth = MaxHealth;
        attackHitResolved = true;
        humanModel?.ResetPresentation();

        if (CurrentState == HumanActionState.Disabled)
            CurrentState = HumanActionState.Idle;

        HealthChanged?.Invoke(CurrentHealth, MaxHealth);
    }

    protected void ForceResetPresentation()
    {
        movingPresentationActive = false;
        lastMovementSamplePosition = transform.position;
        humanModel?.ResetPresentation();
    }

    /// <summary>
    /// Can be called by an animation event on the exact impact frame. Disable
    /// useAutomaticAttackHit when animation events become the source of truth.
    /// </summary>
    public bool ApplyAttackHit()
    {
        if (CurrentState != HumanActionState.Attacking || attackHitResolved)
            return false;

        attackHitResolved = true;
        HumanBehaviour target = FindAttackTarget();

        if (target == null)
            return false;

        bool damaged = target.ReceiveAttack(this);
        if (damaged || (target.IsGuarding && CurrentAttackCanBeBlocked))
            PlayAttackHitEffect(target);

        OnAttackResolved(target, damaged);
        return damaged;
    }

    public virtual bool SetGuard(bool active)
    {
        if (active)
        {
            if (!CanStartAction())
                return false;

            BeginAction(HumanActionState.Guarding);
            humanModel?.SetGuard(true);
            Debug.Log($"[TEMP][HumanBehaviour] {name}: Guard started", this);
            OnGuardChanged(true);
            return true;
        }

        if (CurrentState != HumanActionState.Guarding)
            return false;

        humanModel?.SetGuard(false);
        Debug.Log($"[TEMP][HumanBehaviour] {name}: Guard ended", this);
        OnGuardChanged(false);
        FinishCurrentAction(HumanActionState.Idle);
        return true;
    }

    public virtual bool TrySideStep(LateralDirection direction)
    {
        if (!CanStartAction())
            return false;

        BeginLateralAction(HumanActionState.SideStepping, direction, sideStepDistance, sideStepDuration);
        humanModel?.PlaySideStep(direction);
        OnSideStepStarted(direction);
        return true;
    }

    public virtual bool TryDodge(LateralDirection direction)
    {
        if (!CanStartAction())
            return false;

        BeginLateralAction(HumanActionState.Dodging, direction, dodgeDistance, dodgeDuration);
        humanModel?.PlayDodge(direction);
        OnDodgeStarted(direction);
        return true;
    }

    public virtual bool ApplyKnockback(
        Vector3 direction,
        float distance,
        float moveDuration,
        float downDuration,
        float standUpDuration)
    {
        if (IsDead || !isActiveAndEnabled)
            return false;

        direction.y = 0f;
        if (direction.sqrMagnitude <= 0.0001f)
            direction = -transform.forward;
        direction.Normalize();

        Interrupt(HumanActionState.Idle);
        BeginAction(HumanActionState.KnockedDown);
        humanModel?.PlayKnockDown();

        KillForcedMovementTween();
        float travelledDistance = 0f;
        Tween movement = DOTween.To(
                () => travelledDistance,
                value =>
                {
                    float delta = value - travelledDistance;
                    travelledDistance = value;
                    Move(direction * delta);
                },
                Mathf.Max(0f, distance),
                Mathf.Max(0.01f, moveDuration))
            .SetEase(Ease.OutQuad);

        Sequence sequence = DOTween.Sequence().Pause();
        sequence.SetTarget(this);
        sequence.Append(movement);
        sequence.AppendInterval(Mathf.Max(0f, downDuration));
        sequence.AppendCallback(() =>
        {
            if (forcedMovementTween != sequence || IsDead)
                return;

            FinishCurrentAction(HumanActionState.Idle);
            BeginAction(HumanActionState.Recovering);
            humanModel?.PlayStandUp();
        });
        sequence.AppendInterval(Mathf.Max(0.01f, standUpDuration));
        sequence.OnComplete(() =>
        {
            if (forcedMovementTween != sequence)
                return;

            forcedMovementTween = null;
            FinishCurrentAction(HumanActionState.Idle);
        });

        forcedMovementTween = sequence;
        sequence.Play();
        return true;
    }

    public virtual void Interrupt(HumanActionState nextState = HumanActionState.Idle)
    {
        if (CurrentState == HumanActionState.Guarding)
        {
            humanModel?.SetGuard(false);
            OnGuardChanged(false);
        }

        KillLateralTween();
        KillForcedMovementTween();
        FinishCurrentAction(nextState);
    }

    protected virtual bool CanStartAction()
    {
        return isActiveAndEnabled &&
            !IsDead &&
            CurrentState == HumanActionState.Idle &&
            (humanModel == null || !humanModel.IsPlayingBlockReaction);
    }

    protected int ApplyWeaponAttackBonus(int baseDamage)
    {
        return equippedWeapon != null
            ? equippedWeapon.ModifyAttackDamage(baseDamage)
            : Mathf.Max(0, baseDamage);
    }

    protected virtual void OnAttackStarted() { }
    protected virtual void OnGuardChanged(bool active) { }
    protected virtual void OnSideStepStarted(LateralDirection direction) { }
    protected virtual void OnDodgeStarted(LateralDirection direction) { }
    protected virtual void OnActionCompleted(HumanActionState completedAction) { }
    protected virtual void OnDamageTaken(HumanBehaviour source, int amount) { }
    protected virtual void OnAttackBlocked(HumanBehaviour source) { }
    protected virtual void OnAttackResolved(HumanBehaviour target, bool damaged) { }
    protected virtual void OnDied(HumanBehaviour killer) { }

    protected void PlayAttackHitEffect(HumanBehaviour target)
    {
        if (target == null)
            return;

        Vector3 sourcePoint = GetImpactCenter();
        Vector3 targetPoint = target.GetImpactCenter();
        Vector3 position = (sourcePoint + targetPoint) * 0.5f;

        Vector3 direction = targetPoint - sourcePoint;
        direction.y = 0f;
        if (direction.sqrMagnitude <= 0.0001f)
        {
            direction = target.transform.position - transform.position;
            direction.y = 0f;
        }

        Quaternion rotation = direction.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(direction.normalized, Vector3.up)
            : transform.rotation;

        VfxManager.Instance.PlayHit(position, rotation);
    }

    private Vector3 GetImpactCenter()
    {
        if (characterController != null)
            return characterController.bounds.center;

        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] != null && colliders[i].enabled)
                return colliders[i].bounds.center;
        }

        return transform.position + Vector3.up;
    }

    protected virtual HumanBehaviour FindAttackTarget()
    {
        if (IsValidAttackTarget(combatTarget))
            return combatTarget;

        HumanBehaviour[] humans = FindObjectsByType<HumanBehaviour>();
        HumanBehaviour closest = null;
        float closestDistance = float.PositiveInfinity;

        for (int i = 0; i < humans.Length; i++)
        {
            HumanBehaviour candidate = humans[i];
            if (!IsValidAttackTarget(candidate))
                continue;

            float distance = (candidate.transform.position - transform.position).sqrMagnitude;
            if (distance >= closestDistance)
                continue;

            closest = candidate;
            closestDistance = distance;
        }

        return closest;
    }

    protected bool IsValidAttackTarget(HumanBehaviour candidate)
    {
        return IsValidAttackTarget(candidate, attackRange, minimumAttackDot);
    }

    protected bool IsValidAttackTarget(
        HumanBehaviour candidate,
        float range,
        float minimumDot)
    {
        if (candidate == null || candidate == this || candidate.IsDead || !candidate.isActiveAndEnabled)
            return false;

        if (Faction != HumanFaction.Neutral && candidate.Faction == Faction)
            return false;

        Vector3 direction = candidate.transform.position - transform.position;
        direction.y = 0f;

        range = Mathf.Max(0f, range);
        if (direction.sqrMagnitude > range * range)
            return false;

        if (direction.sqrMagnitude <= 0.0001f)
            return true;

        return Vector3.Dot(transform.forward, direction.normalized) >= Mathf.Clamp(minimumDot, -1f, 1f);
    }

    private void TickBehaviour()
    {
        if (IsDead)
            return;

        if (useAutomaticAttackHit &&
            UsesAutomaticAttackHit &&
            !UsesColliderHitDetectionForCurrentAttack &&
            CurrentState == HumanActionState.Attacking &&
            !attackHitResolved &&
            Time.time >= automaticHitAt)
        {
            ApplyAttackHit();
        }

        bool timedOut = CurrentState != HumanActionState.Idle &&
                        CurrentState != HumanActionState.Guarding &&
                        CurrentState != HumanActionState.SideStepping &&
                        CurrentState != HumanActionState.Dodging &&
                        CurrentState != HumanActionState.KnockedDown &&
                        CurrentState != HumanActionState.Recovering &&
                        Time.time >= actionEndsAt;

        if (timedOut)
            FinishCurrentAction(HumanActionState.Idle, CurrentState != HumanActionState.Attacking);
    }

    private void NotifyColliderAttackResolved(HumanBehaviour target, bool damaged)
    {
        attackHitResolved = true;
        OnAttackResolved(target, damaged);
    }

    protected void Move(Vector3 motion)
    {
        if (IsHitReactionMovementLocked)
            return;

        if (characterController != null && characterController.enabled)
            characterController.Move(motion);
        else
            transform.position += motion;
    }

    protected void FaceCombatTarget()
    {
        if (!CanFaceCombatTarget || combatTarget == null || combatTarget.IsDead || IsDead)
            return;

        Vector3 direction = combatTarget.transform.position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude <= 0.0001f)
            return;

        Quaternion desiredRotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        float turnSpeed = CombatTurnSpeed;
        transform.rotation = float.IsPositiveInfinity(turnSpeed)
            ? desiredRotation
            : Quaternion.RotateTowards(
                transform.rotation,
                desiredRotation,
                Mathf.Max(0f, turnSpeed) * Time.deltaTime);
    }

    private void BeginTimedAction(HumanActionState state, float duration)
    {
        BeginAction(state);
        actionEndsAt = Time.time + duration;
    }

    private void BeginHitReaction()
    {
        if (CurrentState == HumanActionState.Disabled)
            return;

        KillLateralTween();
        KillForcedMovementTween();
        movingPresentationActive = false;
        humanModel?.SetMoving(false);

        if (CurrentState != HumanActionState.Idle)
            Interrupt(HumanActionState.Idle);

        BeginTimedAction(HumanActionState.Stunned, hitReactionDuration);
    }

    private bool IsHitReactionMovementLocked =>
        CurrentState == HumanActionState.Stunned ||
        (humanModel != null && humanModel.IsPlayingHitReaction);

    private void BeginLateralAction(HumanActionState state, LateralDirection direction, float distance, float duration)
    {
        KillLateralTween();
        BeginAction(state);

        float safeDuration = Mathf.Max(0.01f, duration);
        HumanBehaviour movementTarget = combatTarget;
        Vector3 initialOffset = movementTarget != null
            ? transform.position - movementTarget.transform.position
            : Vector3.zero;
        initialOffset.y = 0f;
        float orbitRadius = initialOffset.magnitude;

        if (movementTarget != null && orbitRadius > 0.0001f)
        {
            // Positive Y rotation moves toward the human's left while it faces the orbit centre.
            float targetAngle = -(int)direction * Mathf.Rad2Deg * Mathf.Max(0f, distance) / orbitRadius;
            Tween orbitTween = DOTween.To(
                    () => 0f,
                    angle =>
                    {
                        if (movementTarget == null)
                            return;

                        Vector3 rotatedOffset = Quaternion.AngleAxis(angle, Vector3.up) * initialOffset;
                        Vector3 desiredPosition = movementTarget.transform.position + rotatedOffset;
                        desiredPosition.y = transform.position.y;
                        Move(desiredPosition - transform.position);
                        FaceCombatTarget();
                    },
                    targetAngle,
                    safeDuration)
                .SetEase(Ease.Linear)
                .SetTarget(this)
                .Pause();

            CompleteLateralTween(orbitTween);
            return;
        }

        float travelledDistance = 0f;
        Tween tween = DOTween.To(
                () => travelledDistance,
                value =>
                {
                    float delta = value - travelledDistance;
                    travelledDistance = value;
                    Move(transform.right * ((int)direction * delta));
                },
                Mathf.Max(0f, distance),
                safeDuration)
            .SetEase(Ease.Linear)
            .SetTarget(this)
            .Pause();

        CompleteLateralTween(tween);
    }

    private void CompleteLateralTween(Tween tween)
    {
        tween.OnComplete(() =>
        {
            if (lateralTween != tween)
                return;

            lateralTween = null;
            FinishCurrentAction(HumanActionState.Idle);
        });

        lateralTween = tween;
        tween.Play();
    }

    private void KillLateralTween()
    {
        Tween tween = lateralTween;
        lateralTween = null;

        if (tween != null && tween.IsActive())
            tween.Kill(false);
    }

    private void KillForcedMovementTween()
    {
        Tween tween = forcedMovementTween;
        forcedMovementTween = null;

        if (tween != null && tween.IsActive())
            tween.Kill(false);
    }

    private void BeginAction(HumanActionState state)
    {
        CurrentState = state;
        ActionStarted?.Invoke(state);
    }

    private void FinishCurrentAction(HumanActionState nextState, bool resolveAttackHit = true)
    {
        HumanActionState completed = CurrentState;
        if (resolveAttackHit)
            attackHitResolved = true;

        CurrentState = nextState;
        ActionFinished?.Invoke(completed);
        OnActionCompleted(completed);
    }

    private void UpdateMovementPresentation()
    {
        Vector3 currentPosition = transform.position;
        bool canShowMovement =
            !IsDead &&
            isActiveAndEnabled &&
            (CurrentState == HumanActionState.Idle ||
             CurrentState == HumanActionState.Attacking ||
             CurrentState == HumanActionState.Guarding ||
             CurrentState == HumanActionState.SideStepping ||
             CurrentState == HumanActionState.Dodging);
        bool isMoving = canShowMovement &&
            (currentPosition - lastMovementSamplePosition).sqrMagnitude > 0.000001f;

        lastMovementSamplePosition = currentPosition;

        if (movingPresentationActive == isMoving)
            return;

        movingPresentationActive = isMoving;
        humanModel?.SetMoving(isMoving);
    }

    protected virtual void OnDisable()
    {
        if (CurrentState == HumanActionState.Guarding)
            humanModel?.SetGuard(false);

        KillLateralTween();
        KillForcedMovementTween();
        movingPresentationActive = false;
        humanModel?.SetMoving(false);
        CurrentState = HumanActionState.Disabled;
    }

    protected virtual void OnEnable()
    {
        CurrentState = HumanActionState.Idle;
        lastMovementSamplePosition = transform.position;
        movingPresentationActive = false;

        if (resetHealthOnEnable || CurrentHealth <= 0)
            ResetHealth();
    }
}
