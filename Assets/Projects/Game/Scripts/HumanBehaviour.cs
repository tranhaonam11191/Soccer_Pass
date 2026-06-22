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
    public bool IsGuarding => CurrentState == HumanActionState.Guarding;
    public bool IsBusy => CurrentState != HumanActionState.Idle && CurrentState != HumanActionState.Guarding;

    public event Action<HumanActionState> ActionStarted;
    public event Action<HumanActionState> ActionFinished;

    private float actionEndsAt;
    private float nextAttackAt;
    private float remainingLateralDistance;
    private float lateralSpeed;
    private LateralDirection lateralDirection;

    protected virtual void Awake()
    {
        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        if (characterController == null)
            characterController = GetComponent<CharacterController>();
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
        SetAnimatorTrigger(attackTrigger);
        Debug.Log($"[TEMP][HumanBehaviour] {name}: Attack started", this);
        OnAttackStarted();
        return true;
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
        return isActiveAndEnabled && CurrentState == HumanActionState.Idle;
    }

    protected virtual void OnAttackStarted() { }
    protected virtual void OnGuardChanged(bool active) { }
    protected virtual void OnSideStepStarted(LateralDirection direction) { }
    protected virtual void OnDodgeStarted(LateralDirection direction) { }
    protected virtual void OnActionCompleted(HumanActionState completedAction) { }

    private void TickBehaviour(float deltaTime)
    {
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
    }
}
