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

    [Header("Death effect")]
    [SerializeField, Min(0f)] private float deathDuration = 0.45f;
    [SerializeField, Range(-180f, 180f)] private float deathFallAngle = 90f;

    private PresentationState state;
    private Vector3 defaultLocalPosition;
    private Quaternion defaultLocalRotation;
    private Vector3 defaultLocalScale;
    private Tween presentationTween;
    private bool initialized;

    private void Awake()
    {
        EnsureInitialized();
    }

    public override void PlayAttack()
    {
        EnsureInitialized();

        if (state == PresentationState.Dead)
            return;

        KillPresentationTween();
        RestoreDefaultPose();
        state = PresentationState.Attacking;

        float halfDuration = attackDuration * 0.5f;
        Vector3 attackPosition = defaultLocalPosition + Vector3.forward * attackForwardOffset;
        Quaternion attackRotation = defaultLocalRotation * Quaternion.Euler(attackPitch, 0f, 0f);
        Vector3 attackScale = defaultLocalScale * (1f + attackScalePunch);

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
