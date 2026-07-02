using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Converts player gestures into the shared HumanBehaviour command surface.
/// Tap attacks, hold guards, horizontal swipe steps, and a fast flick dodges.
/// </summary>
public class PlayerController : HumanBehaviour
{
    public override HumanFaction Faction => HumanFaction.Player;
    protected override int AttackPresentationIndex => currentComboIndex;

    [Header("Combo")]
    [SerializeField, Min(1)] private int comboLength = 3;
    [SerializeField, Min(0.01f)] private float comboResetTime = 0.8f;

    [Header("Touch / pointer gestures")]
    [SerializeField, Min(0.05f)] private float maxTapDuration = 0.3f;
    [SerializeField, Min(0.05f)] private float holdDuration = 0.35f;
    [SerializeField, Min(0f)] private float tapMovementTolerance = 30f;
    [SerializeField, Min(0f)] private float minimumSwipeDistance = 80f;
    [SerializeField, Min(0f)] private float dodgeVelocityThreshold = 900f;
    [SerializeField, Range(0f, 1f)] private float horizontalSwipeDominance = 0.65f;

    private bool pointerActive;
    private bool pointerGuarding;
    private float pointerStartedAt;
    private Vector2 pointerStartPosition;
    private int nextComboIndex;
    private int currentComboIndex;
    private float comboExpiresAt;
    private bool comboAttackQueued;

    public int CurrentComboStep => currentComboIndex + 1;
    public int ComboLength => Mathf.Max(1, comboLength);
    public bool IsComboAttackQueued => comboAttackQueued;

    public event Action<int> ComboStepStarted;

    public bool IsMovingBetweenStates => stateMovementTween != null && stateMovementTween.IsActive();

    private Tween stateMovementTween;

    protected override void Update()
    {
        base.Update();

        if (IsDead)
            return;

        if (IsMovingBetweenStates)
            return;

        if (comboAttackQueued && CurrentState == HumanActionState.Idle)
            TryAttack();

        ReadPointer();
        ReadKeyboardFallback();
    }

    public override bool TryAttack()
    {
        if (CurrentState == HumanActionState.Attacking)
        {
            if (IsFinalComboAttack)
            {
                comboAttackQueued = false;
                return false;
            }

            comboAttackQueued = true;
            return true;
        }

        if (Time.time > comboExpiresAt)
            nextComboIndex = 0;

        currentComboIndex = Mathf.Clamp(nextComboIndex, 0, ComboLength - 1);
        if (!base.TryAttack())
            return false;

        comboAttackQueued = false;
        ComboStepStarted?.Invoke(currentComboIndex + 1);
        nextComboIndex = (currentComboIndex + 1) % ComboLength;
        comboExpiresAt = Time.time + Mathf.Max(0.01f, comboResetTime);
        return true;
    }

    private bool IsFinalComboAttack => currentComboIndex >= ComboLength - 1;

    public void ResetCombo()
    {
        comboAttackQueued = false;
        currentComboIndex = 0;
        nextComboIndex = 0;
        comboExpiresAt = 0f;
    }

    public void MoveToState(Transform destination, float speed, Action onComplete = null)
    {
        StopStateMovement();
        if (destination == null || IsDead)
            return;

        ResetCombo();
        Interrupt(HumanActionState.Idle);
        ForceResetPresentation();
        SetCombatTarget(null);

        Vector3 targetPosition = destination.position;
        targetPosition.y = transform.position.y;
        Vector3 offset = targetPosition - transform.position;
        float distance = offset.magnitude;

        if (distance <= 0.001f)
        {
            onComplete?.Invoke();
            return;
        }

        Vector3 direction = offset / distance;
        float travelledDistance = 0f;
        Tween tween = DOTween.To(
                () => travelledDistance,
                value =>
                {
                    float delta = value - travelledDistance;
                    travelledDistance = value;
                    Move(direction * delta);
                },
                distance,
                distance / Mathf.Max(0.01f, speed))
            .SetEase(Ease.Linear)
            .SetTarget(this)
            .Pause();

        tween.OnComplete(() =>
        {
            if (stateMovementTween != tween)
                return;

            stateMovementTween = null;
            onComplete?.Invoke();
        });

        stateMovementTween = tween;
        tween.Play();
    }

    public void StopStateMovement()
    {
        Tween tween = stateMovementTween;
        stateMovementTween = null;

        if (tween != null && tween.IsActive())
            tween.Kill(false);
    }

    protected override void OnDisable()
    {
        StopStateMovement();
        base.OnDisable();
    }

    private void OnDestroy()
    {
        StopStateMovement();
    }

    protected override void OnDamageTaken(HumanBehaviour source, int amount)
    {
        base.OnDamageTaken(source, amount);
        ResetCombo();
    }

    protected override void OnGuardChanged(bool active)
    {
        base.OnGuardChanged(active);

        if (active)
            ResetCombo();
    }

    protected override void OnSideStepStarted(LateralDirection direction)
    {
        base.OnSideStepStarted(direction);
        ResetCombo();
    }

    protected override void OnDodgeStarted(LateralDirection direction)
    {
        base.OnDodgeStarted(direction);
        ResetCombo();
    }

    private void ReadPointer()
    {
        Pointer pointer = Pointer.current;
        if (pointer == null)
            return;

        Vector2 position = pointer.position.ReadValue();

        if (pointer.press.wasPressedThisFrame)
        {
            pointerActive = true;
            pointerGuarding = false;
            pointerStartedAt = Time.unscaledTime;
            pointerStartPosition = position;
        }

        if (!pointerActive)
            return;

        Vector2 delta = position - pointerStartPosition;
        float elapsed = Time.unscaledTime - pointerStartedAt;

        if (pointer.press.isPressed && !pointerGuarding &&
            elapsed >= holdDuration && delta.magnitude <= tapMovementTolerance)
        {
            pointerGuarding = SetGuard(true);
        }

        if (!pointer.press.wasReleasedThisFrame)
            return;

        if (pointerGuarding)
        {
            SetGuard(false);
        }
        else
        {
            ResolveReleasedGesture(delta, elapsed);
        }

        pointerActive = false;
        pointerGuarding = false;
    }

    private void ResolveReleasedGesture(Vector2 delta, float duration)
    {
        float distance = delta.magnitude;
        float horizontalRatio = distance > 0f ? Mathf.Abs(delta.x) / distance : 0f;

        if (distance >= minimumSwipeDistance && horizontalRatio >= horizontalSwipeDominance)
        {
            LateralDirection direction = delta.x < 0f ? LateralDirection.Left : LateralDirection.Right;
            float velocity = Mathf.Abs(delta.x) / Mathf.Max(duration, 0.01f);

            if (velocity >= dodgeVelocityThreshold)
                TryDodge(direction);
            else
                TrySideStep(direction);

            return;
        }

        if (duration <= maxTapDuration && distance <= tapMovementTolerance)
            TryAttack();
    }

    private void ReadKeyboardFallback()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        if (keyboard.jKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame)
            TryAttack();

        if (keyboard.kKey.wasPressedThisFrame)
            SetGuard(true);
        if (keyboard.kKey.wasReleasedThisFrame)
            SetGuard(false);

        if (keyboard.aKey.wasPressedThisFrame)
            TrySideStep(LateralDirection.Left);
        if (keyboard.dKey.wasPressedThisFrame)
            TrySideStep(LateralDirection.Right);

        if (keyboard.qKey.wasPressedThisFrame)
            TryDodge(LateralDirection.Left);
        if (keyboard.eKey.wasPressedThisFrame)
            TryDodge(LateralDirection.Right);
    }
}
