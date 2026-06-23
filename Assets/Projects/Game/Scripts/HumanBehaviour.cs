using System;
using UnityEngine;

public enum HumanActionState
{
    Idle,
    Attacking,
    Guarding,
    SideStepping,
    Dodging,
    Stunned,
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
    [SerializeField] private Animator animator;
    [SerializeField] private CharacterController characterController;

    [Header("Action timing")]
    [SerializeField, Min(0.01f)] private float attackDuration = 0.35f;
    [SerializeField, Min(0f)] private float attackCooldown = 0.15f;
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

    [Header("Death")]
    [SerializeField] private Transform fallTransform;
    [SerializeField] private string deathTrigger = "Die";
    [SerializeField] private bool proceduralFallWithoutAnimator = true;
    [SerializeField, Min(0f)] private float deathFallDuration = 0.45f;
    [SerializeField, Range(-180f, 180f)] private float deathFallAngle = 90f;

    [Header("Lateral movement")]
    [SerializeField, Min(0f)] private float sideStepDistance = 0.8f;
    [SerializeField, Min(0f)] private float dodgeDistance = 2.2f;

    [Header("Animator parameters")]
    [SerializeField] private string attackTrigger = "Attack";
    [SerializeField] private string guardBool = "Guard";
    [SerializeField] private string sideStepTrigger = "SideStep";
    [SerializeField] private string dodgeTrigger = "Dodge";
    [SerializeField] private string lateralDirectionFloat = "LateralDirection";

    public HumanActionState CurrentState { get; private set; } = HumanActionState.Idle;
    public virtual HumanFaction Faction => HumanFaction.Neutral;
    public int MaxHealth => Mathf.Max(1, maxHealth);
    public int CurrentHealth { get; private set; }
    public bool IsDead => CurrentHealth <= 0;
    public bool IsGuarding => CurrentState == HumanActionState.Guarding;
    public bool IsBusy => CurrentState != HumanActionState.Idle && CurrentState != HumanActionState.Guarding;

    public event Action<HumanActionState> ActionStarted;
    public event Action<HumanActionState> ActionFinished;
    public event Action<int, int> HealthChanged;
    public event Action<HumanBehaviour, int> Damaged;
    public event Action<HumanBehaviour> AttackBlocked;
    public event Action Died;

    private float actionEndsAt;
    private float nextAttackAt;
    private float remainingLateralDistance;
    private float lateralSpeed;
    private LateralDirection lateralDirection;
    private float automaticHitAt;
    private bool attackHitResolved;
    private float deathFallStartedAt;
    private bool deathFalling;
    private Quaternion standingLocalRotation;
    private Quaternion deathStartRotation;
    private Quaternion deathTargetRotation;

    protected virtual void Awake()
    {
        CurrentHealth = MaxHealth;

        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        if (characterController == null)
            characterController = GetComponent<CharacterController>();

        if (fallTransform == null)
        {
            Transform model = transform.Find("Model");
            fallTransform = model != null ? model : transform;
        }

        standingLocalRotation = fallTransform.localRotation;
    }

    protected virtual void Update()
    {
        TickBehaviour(Time.deltaTime);
    }

    public virtual bool TryAttack()
    {
        if (!CanStartAction() || Time.time < nextAttackAt)
            return false;

        nextAttackAt = Time.time + attackDuration + attackCooldown;
        BeginTimedAction(HumanActionState.Attacking, attackDuration);
        attackHitResolved = false;
        automaticHitAt = Time.time + automaticHitDelay;
        SetAnimatorTrigger(attackTrigger);
        Debug.Log($"[TEMP][HumanBehaviour] {name}: Attack started", this);
        OnAttackStarted();
        return true;
    }

    public virtual bool TakeDamage(int amount = 1, HumanBehaviour source = null)
    {
        amount = Mathf.Max(0, amount);
        if (amount == 0 || IsDead)
            return false;

        if (IsGuarding)
        {
            AttackBlocked?.Invoke(source);
            OnAttackBlocked(source);
            return false;
        }

        CurrentHealth = Mathf.Max(0, CurrentHealth - amount);
        HealthChanged?.Invoke(CurrentHealth, MaxHealth);
        Damaged?.Invoke(source, amount);
        OnDamageTaken(source, amount);

        if (CurrentHealth == 0)
        {
            attackHitResolved = true;
            Interrupt(HumanActionState.Disabled);
            StartDeathPresentation();
            Died?.Invoke();
            OnDied(source);
        }

        return true;
    }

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
        deathFalling = false;

        if (fallTransform != null)
            fallTransform.localRotation = standingLocalRotation;

        if (CurrentState == HumanActionState.Disabled)
            CurrentState = HumanActionState.Idle;

        HealthChanged?.Invoke(CurrentHealth, MaxHealth);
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

        bool damaged = target.TakeDamage(attackDamage, this);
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
            SetAnimatorBool(guardBool, true);
            Debug.Log($"[TEMP][HumanBehaviour] {name}: Guard started", this);
            OnGuardChanged(true);
            return true;
        }

        if (CurrentState != HumanActionState.Guarding)
            return false;

        SetAnimatorBool(guardBool, false);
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
        SetAnimatorDirection(direction);
        SetAnimatorTrigger(sideStepTrigger);
        OnSideStepStarted(direction);
        return true;
    }

    public virtual bool TryDodge(LateralDirection direction)
    {
        if (!CanStartAction())
            return false;

        BeginLateralAction(HumanActionState.Dodging, direction, dodgeDistance, dodgeDuration);
        SetAnimatorDirection(direction);
        SetAnimatorTrigger(dodgeTrigger);
        OnDodgeStarted(direction);
        return true;
    }

    public virtual void Interrupt(HumanActionState nextState = HumanActionState.Idle)
    {
        if (CurrentState == HumanActionState.Guarding)
        {
            SetAnimatorBool(guardBool, false);
            OnGuardChanged(false);
        }

        remainingLateralDistance = 0f;
        FinishCurrentAction(nextState);
    }

    protected virtual bool CanStartAction()
    {
        return isActiveAndEnabled && !IsDead && CurrentState == HumanActionState.Idle;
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

    protected virtual HumanBehaviour FindAttackTarget()
    {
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
        if (candidate == null || candidate == this || candidate.IsDead || !candidate.isActiveAndEnabled)
            return false;

        if (Faction != HumanFaction.Neutral && candidate.Faction == Faction)
            return false;

        Vector3 direction = candidate.transform.position - transform.position;
        direction.y = 0f;

        float range = Mathf.Max(0f, attackRange);
        if (direction.sqrMagnitude > range * range)
            return false;

        if (direction.sqrMagnitude <= 0.0001f)
            return true;

        return Vector3.Dot(transform.forward, direction.normalized) >= minimumAttackDot;
    }

    private void TickBehaviour(float deltaTime)
    {
        TickDeathFall();

        if (IsDead)
            return;

        if (useAutomaticAttackHit &&
            CurrentState == HumanActionState.Attacking &&
            !attackHitResolved &&
            Time.time >= automaticHitAt)
        {
            ApplyAttackHit();
        }

        if (remainingLateralDistance > 0f)
        {
            float distanceThisFrame = Mathf.Min(remainingLateralDistance, lateralSpeed * deltaTime);
            Move(transform.right * ((int)lateralDirection * distanceThisFrame));
            remainingLateralDistance -= distanceThisFrame;
        }

        bool timedOut = CurrentState != HumanActionState.Idle &&
                        CurrentState != HumanActionState.Guarding &&
                        Time.time >= actionEndsAt;

        if (timedOut)
            FinishCurrentAction(HumanActionState.Idle);
    }

    private void StartDeathPresentation()
    {
        SetAnimatorTrigger(deathTrigger);

        if (!proceduralFallWithoutAnimator || animator != null || fallTransform == null)
            return;

        deathFallStartedAt = Time.time;
        deathStartRotation = fallTransform.localRotation;
        deathTargetRotation = deathStartRotation * Quaternion.Euler(0f, 0f, deathFallAngle);
        deathFalling = true;
    }

    private void TickDeathFall()
    {
        if (!deathFalling || fallTransform == null)
            return;

        float duration = Mathf.Max(0f, deathFallDuration);
        float progress = duration <= 0f
            ? 1f
            : Mathf.Clamp01((Time.time - deathFallStartedAt) / duration);

        progress = progress * progress * (3f - 2f * progress);
        fallTransform.localRotation = Quaternion.Slerp(
            deathStartRotation,
            deathTargetRotation,
            progress);

        if (progress >= 1f)
            deathFalling = false;
    }

    private void Move(Vector3 motion)
    {
        if (characterController != null && characterController.enabled)
            characterController.Move(motion);
        else
            transform.position += motion;
    }

    private void BeginTimedAction(HumanActionState state, float duration)
    {
        BeginAction(state);
        actionEndsAt = Time.time + duration;
    }

    private void BeginLateralAction(HumanActionState state, LateralDirection direction, float distance, float duration)
    {
        lateralDirection = direction;
        remainingLateralDistance = distance;
        lateralSpeed = duration > 0f ? distance / duration : 0f;
        BeginTimedAction(state, duration);
    }

    private void BeginAction(HumanActionState state)
    {
        CurrentState = state;
        ActionStarted?.Invoke(state);
    }

    private void FinishCurrentAction(HumanActionState nextState)
    {
        HumanActionState completed = CurrentState;
        attackHitResolved = true;
        CurrentState = nextState;
        ActionFinished?.Invoke(completed);
        OnActionCompleted(completed);
    }

    private void SetAnimatorTrigger(string parameter)
    {
        if (animator != null && !string.IsNullOrEmpty(parameter))
            animator.SetTrigger(parameter);
    }

    private void SetAnimatorBool(string parameter, bool value)
    {
        if (animator != null && !string.IsNullOrEmpty(parameter))
            animator.SetBool(parameter, value);
    }

    private void SetAnimatorDirection(LateralDirection direction)
    {
        if (animator != null && !string.IsNullOrEmpty(lateralDirectionFloat))
            animator.SetFloat(lateralDirectionFloat, (int)direction);
    }

    protected virtual void OnDisable()
    {
        if (CurrentState == HumanActionState.Guarding)
            SetAnimatorBool(guardBool, false);

        remainingLateralDistance = 0f;
        CurrentState = HumanActionState.Disabled;
    }

    protected virtual void OnEnable()
    {
        CurrentState = HumanActionState.Idle;

        if (resetHealthOnEnable || CurrentHealth <= 0)
            ResetHealth();
    }
}
