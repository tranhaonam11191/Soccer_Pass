using DG.Tweening;
using UnityEngine;

/// <summary>
/// Lightweight procedural presentation used by the temporary capsule model.
/// </summary>
public sealed class CapsuleHumanModel : HumanModel
{
    private enum PresentationState
    {
        Idle,
        Attacking,
        Reacting,
        KnockedDown,
        Dead
    }

    [SerializeField] private Transform animatedTransform;

    [Header("Attack effect")]
    [SerializeField, Min(0.01f)] private float attackDuration = 0.2f;
    [SerializeField, Min(0f)] private float attackForwardOffset = 0.18f;
    [SerializeField, Range(-45f, 45f)] private float attackPitch = -12f;
    [SerializeField, Range(0f, 0.5f)] private float attackScalePunch = 0.08f;

    [Header("Hit reaction")]
    [SerializeField, Min(0.01f)] private float hitDuration = 0.18f;
    [SerializeField, Min(0f)] private float hitBackwardOffset = 0.14f;
    [SerializeField, Range(-45f, 45f)] private float hitPitch = 10f;
    [SerializeField, Range(0f, 0.5f)] private float blockScalePunch = 0.06f;

    [Header("Knockdown effect")]
    [SerializeField, Min(0.01f)] private float knockDownDuration = 0.25f;
    [SerializeField, Min(0.01f)] private float standUpDuration = 0.35f;
    [SerializeField, Range(-180f, 180f)] private float knockDownFallAngle = 75f;

    [Header("Death effect")]
    [SerializeField, Min(0f)] private float deathDuration = 0.45f;
    [SerializeField, Range(-180f, 180f)] private float deathFallAngle = 90f;

    private PresentationState state;
    private Vector3 defaultLocalPosition;
    private Quaternion defaultLocalRotation;
    private Vector3 defaultLocalScale;
    private Tween presentationTween;
    private bool initialized;
    private Weapon weapon;

    private void Awake()
    {
        EnsureInitialized();
    }

    public override void PlayAttack()
    {
        PlayAttack(0);
    }

    public override void SetWeapon(Weapon newWeapon)
    {
        weapon = newWeapon;
    }

    public override void PlayAttack(int comboStep)
    {
        EnsureInitialized();

        if (state == PresentationState.Dead)
            return;

        KillPresentationTween();
        RestoreDefaultPose();
        state = PresentationState.Attacking;

        bool isSpecialAttack = comboStep == 3;
        int variant = isSpecialAttack ? 3 : Mathf.Abs(comboStep) % 3;
        float baseStrength = isSpecialAttack ? 1.8f : variant == 2 ? 1.45f : 1f;
        float strength = baseStrength * (weapon != null ? weapon.AttackAnimationStrength : 1f);
        float lateralOffset = variant == 1 ? attackForwardOffset * 0.65f :
            variant == 2 ? -attackForwardOffset * 0.45f : 0f;
        float yaw = variant == 1 ? -28f : variant == 2 ? 32f : 0f;
        float roll = variant == 1 ? -10f : variant == 2 ? 12f : 0f;

        float visualDuration = isSpecialAttack ? attackDuration * 3f : attackDuration;
        if (weapon != null)
            visualDuration /= weapon.AttackAnimationSpeed;
        float halfDuration = visualDuration * 0.5f;
        Vector3 attackPosition = defaultLocalPosition +
            Vector3.forward * (attackForwardOffset * strength) +
            Vector3.right * lateralOffset;
        Quaternion attackRotation = defaultLocalRotation *
            Quaternion.Euler(attackPitch * strength, yaw, roll);
        Vector3 attackScale = defaultLocalScale * (1f + attackScalePunch * strength);

        Sequence sequence = DOTween.Sequence().Pause();
        sequence.SetTarget(this);
        sequence.Append(animatedTransform.DOLocalMove(attackPosition, halfDuration).SetEase(Ease.OutSine));
        sequence.Join(animatedTransform.DOLocalRotateQuaternion(attackRotation, halfDuration).SetEase(Ease.OutSine));
        sequence.Join(animatedTransform.DOScale(attackScale, halfDuration).SetEase(Ease.OutSine));
        sequence.Append(animatedTransform.DOLocalMove(defaultLocalPosition, halfDuration).SetEase(Ease.InSine));
        sequence.Join(animatedTransform.DOLocalRotateQuaternion(defaultLocalRotation, halfDuration).SetEase(Ease.InSine));
        sequence.Join(animatedTransform.DOScale(defaultLocalScale, halfDuration).SetEase(Ease.InSine));
        sequence.OnComplete(() =>
        {
            if (presentationTween != sequence)
                return;

            presentationTween = null;
            state = PresentationState.Idle;
            RestoreDefaultPose();
        });

        presentationTween = sequence;
        sequence.Play();
    }

    public override void PlayDeath()
    {
        EnsureInitialized();
        KillPresentationTween();
        state = PresentationState.Dead;

        Quaternion targetRotation = defaultLocalRotation * Quaternion.Euler(0f, 0f, deathFallAngle);
        Sequence sequence = DOTween.Sequence().Pause();
        sequence.SetTarget(this);
        sequence.Append(animatedTransform.DOLocalMove(defaultLocalPosition, deathDuration).SetEase(Ease.InOutSine));
        sequence.Join(animatedTransform.DOLocalRotateQuaternion(targetRotation, deathDuration).SetEase(Ease.InOutSine));
        sequence.Join(animatedTransform.DOScale(defaultLocalScale, deathDuration).SetEase(Ease.InOutSine));
        sequence.OnComplete(() =>
        {
            if (presentationTween == sequence)
                presentationTween = null;
        });

        presentationTween = sequence;
        sequence.Play();
    }

    public override void PlayHit()
    {
        PlayReaction(
            -Vector3.forward * hitBackwardOffset,
            Quaternion.Euler(hitPitch, 0f, 0f),
            Vector3.one,
            hitDuration);
    }

    public override void PlayBlock()
    {
        PlayReaction(
            -Vector3.forward * (hitBackwardOffset * 0.5f),
            Quaternion.Euler(0f, 0f, 0f),
            Vector3.one * (1f + blockScalePunch),
            hitDuration * 0.75f);
    }

    public override void PlayKnockDown()
    {
        EnsureInitialized();

        if (state == PresentationState.Dead)
            return;

        KillPresentationTween();
        RestoreDefaultPose();
        state = PresentationState.KnockedDown;

        Quaternion fallenRotation = defaultLocalRotation *
            Quaternion.Euler(0f, 0f, knockDownFallAngle);
        Tween tween = animatedTransform
            .DOLocalRotateQuaternion(fallenRotation, knockDownDuration)
            .SetEase(Ease.OutQuad)
            .SetTarget(this)
            .Pause();
        tween.OnComplete(() =>
        {
            if (presentationTween == tween)
                presentationTween = null;
        });

        presentationTween = tween;
        tween.Play();
    }

    public override void PlayStandUp()
    {
        EnsureInitialized();

        if (state == PresentationState.Dead)
            return;

        KillPresentationTween();
        state = PresentationState.Reacting;

        Sequence sequence = DOTween.Sequence().Pause();
        sequence.SetTarget(this);
        sequence.Append(animatedTransform.DOLocalMove(defaultLocalPosition, standUpDuration).SetEase(Ease.InOutQuad));
        sequence.Join(animatedTransform.DOLocalRotateQuaternion(defaultLocalRotation, standUpDuration).SetEase(Ease.InOutQuad));
        sequence.Join(animatedTransform.DOScale(defaultLocalScale, standUpDuration).SetEase(Ease.InOutQuad));
        sequence.OnComplete(() =>
        {
            if (presentationTween != sequence)
                return;

            presentationTween = null;
            state = PresentationState.Idle;
            RestoreDefaultPose();
        });

        presentationTween = sequence;
        sequence.Play();
    }

    public override void ResetPresentation()
    {
        EnsureInitialized();
        KillPresentationTween();
        state = PresentationState.Idle;
        RestoreDefaultPose();
    }

    private void EnsureInitialized()
    {
        if (initialized)
            return;

        if (animatedTransform == null)
            animatedTransform = transform;

        defaultLocalPosition = animatedTransform.localPosition;
        defaultLocalRotation = animatedTransform.localRotation;
        defaultLocalScale = animatedTransform.localScale;
        initialized = true;
    }

    private void RestoreDefaultPose()
    {
        animatedTransform.localPosition = defaultLocalPosition;
        animatedTransform.localRotation = defaultLocalRotation;
        animatedTransform.localScale = defaultLocalScale;
    }

    private void PlayReaction(
        Vector3 localPositionOffset,
        Quaternion localRotationOffset,
        Vector3 scaleMultiplier,
        float duration)
    {
        EnsureInitialized();

        if (state == PresentationState.Dead)
            return;

        KillPresentationTween();
        RestoreDefaultPose();
        state = PresentationState.Reacting;

        float halfDuration = Mathf.Max(0.01f, duration) * 0.5f;
        Vector3 reactionPosition = defaultLocalPosition + localPositionOffset;
        Quaternion reactionRotation = defaultLocalRotation * localRotationOffset;
        Vector3 reactionScale = Vector3.Scale(defaultLocalScale, scaleMultiplier);

        Sequence sequence = DOTween.Sequence().Pause();
        sequence.SetTarget(this);
        sequence.Append(animatedTransform.DOLocalMove(reactionPosition, halfDuration).SetEase(Ease.OutQuad));
        sequence.Join(animatedTransform.DOLocalRotateQuaternion(reactionRotation, halfDuration).SetEase(Ease.OutQuad));
        sequence.Join(animatedTransform.DOScale(reactionScale, halfDuration).SetEase(Ease.OutQuad));
        sequence.Append(animatedTransform.DOLocalMove(defaultLocalPosition, halfDuration).SetEase(Ease.InQuad));
        sequence.Join(animatedTransform.DOLocalRotateQuaternion(defaultLocalRotation, halfDuration).SetEase(Ease.InQuad));
        sequence.Join(animatedTransform.DOScale(defaultLocalScale, halfDuration).SetEase(Ease.InQuad));
        sequence.OnComplete(() =>
        {
            if (presentationTween != sequence)
                return;

            presentationTween = null;
            state = PresentationState.Idle;
            RestoreDefaultPose();
        });

        presentationTween = sequence;
        sequence.Play();
    }

    private void KillPresentationTween()
    {
        Tween tween = presentationTween;
        presentationTween = null;

        if (tween != null && tween.IsActive())
            tween.Kill(false);
    }

    private void OnDisable()
    {
        KillPresentationTween();

        if (!initialized)
            return;

        state = PresentationState.Idle;
        RestoreDefaultPose();
    }

    private void OnDestroy()
    {
        KillPresentationTween();
    }
}
