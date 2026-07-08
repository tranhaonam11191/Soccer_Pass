using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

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
    [SerializeField] private Animator animator;

    [Header("Model animation clips")]
    [Tooltip("Looped while the model is not playing a one-shot action.")]
    [SerializeField] private AnimationClip idleAnimation;
    [Tooltip("Looped while the human is moving without a higher priority action.")]
    [SerializeField] private AnimationClip walkingAnimation;
    [Tooltip("Normal attack/combo clips. Combo index 0, 1, 2 maps to each entry.")]
    [SerializeField] private AnimationClip[] attackAnimations;
    [Tooltip("Hit reaction clips, played in sequence each time damage is taken.")]
    [SerializeField] private AnimationClip[] hitAnimations;
    [SerializeField, Min(0.01f)] private float modelAnimationSpeed = 1f;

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
    private PlayableGraph modelAnimationGraph;
    private Tween modelAnimationTimer;
    private int nextHitAnimationIndex;
    private bool moving;
    private AnimationClip currentLoopClip;

    private void Awake()
    {
        EnsureInitialized();

        animator = ResolveAnimator();

        PlayLocomotionAnimation();
    }

    public override void PlayAttack()
    {
        PlayAttack(0);
    }

    public override void SetWeapon(Weapon newWeapon)
    {
        StopModelAnimation();
        weapon = newWeapon;
        PlayLocomotionAnimation();
    }

    public override void PlayAttack(int comboStep)
    {
        EnsureInitialized();

        if (state == PresentationState.Dead)
            return;

        KillPresentationTween();
        RestoreDefaultPose();
        state = PresentationState.Attacking;

        AnimationClip attackClip = GetAttackAnimation(comboStep);
        if (PlayModelAnimation(attackClip, false, () =>
        {
            state = PresentationState.Idle;
            PlayLocomotionAnimation();
        }))
            return;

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
            PlayLocomotionAnimation();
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
        AnimationClip hitClip = GetNextHitAnimation();
        if (PlayModelAnimation(hitClip, false, () =>
        {
            state = PresentationState.Idle;
            PlayLocomotionAnimation();
        }))
            return;

        PlayReaction(
            -Vector3.forward * hitBackwardOffset,
            Quaternion.Euler(hitPitch, 0f, 0f),
            Vector3.one,
            hitDuration);
    }

    public override void PlayBlock()
    {
        if (PlayModelAnimation(weapon != null ? weapon.BlockAnimation : null, false, PlayLocomotionAnimation))
            return;

        PlayReaction(
            -Vector3.forward * (hitBackwardOffset * 0.5f),
            Quaternion.Euler(0f, 0f, 0f),
            Vector3.one * (1f + blockScalePunch),
            hitDuration * 0.75f);
    }

    public override void SetGuard(bool active)
    {
        if (!active)
        {
            StopModelAnimation();
            PlayLocomotionAnimation();
            return;
        }

        PlayModelAnimation(weapon != null ? weapon.GuardAnimation : null, true);
    }

    public override void SetMoving(bool active)
    {
        if (moving == active)
            return;

        moving = active;

        if (state != PresentationState.Idle)
            return;

        PlayLocomotionAnimation();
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
            PlayLocomotionAnimation();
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
        nextHitAnimationIndex = 0;
        PlayLocomotionAnimation();
    }

    public override bool IsPlayingHitReaction => state == PresentationState.Reacting;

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

    private Animator ResolveAnimator()
    {
        Animator[] animators = GetComponentsInChildren<Animator>(true);
        Animator fallbackAnimator = null;
        for (int i = 0; i < animators.Length; i++)
        {
            Animator candidate = animators[i];
            if (candidate != null && candidate.transform != transform)
                return candidate;

            if (candidate != null)
                fallbackAnimator = candidate;
        }

        if (fallbackAnimator == null)
            fallbackAnimator = animator;

        if (animatedTransform != null && animatedTransform.childCount > 0)
        {
            Transform modelRoot = animatedTransform.GetChild(0);
            Animator modelAnimator = modelRoot.GetComponent<Animator>();
            if (modelAnimator == null)
                modelAnimator = modelRoot.gameObject.AddComponent<Animator>();

            if (fallbackAnimator != null)
            {
                modelAnimator.avatar = fallbackAnimator.avatar;
                modelAnimator.applyRootMotion = fallbackAnimator.applyRootMotion;
                modelAnimator.cullingMode = fallbackAnimator.cullingMode;
                modelAnimator.updateMode = fallbackAnimator.updateMode;
            }

            return modelAnimator;
        }

        return fallbackAnimator;
    }

    private AnimationClip GetAttackAnimation(int comboStep)
    {
        AnimationClip weaponAttack = weapon != null
            ? weapon.GetAttackAnimation(comboStep)
            : null;
        if (weaponAttack != null)
            return weaponAttack;

        if (comboStep < 0 || attackAnimations == null || comboStep >= attackAnimations.Length)
            return null;

        return attackAnimations[comboStep];
    }

    private AnimationClip GetNextHitAnimation()
    {
        if (hitAnimations == null || hitAnimations.Length == 0)
            return null;

        int index = Mathf.Abs(nextHitAnimationIndex) % hitAnimations.Length;
        nextHitAnimationIndex++;
        return hitAnimations[index];
    }

    private void PlayLocomotionAnimation()
    {
        if (state == PresentationState.Dead)
            return;

        AnimationClip clip = moving && walkingAnimation != null
            ? walkingAnimation
            : idleAnimation;

        PlayLoopAnimation(clip);
    }

    private void PlayLoopAnimation(AnimationClip clip)
    {
        if (clip == currentLoopClip && modelAnimationGraph.IsValid() && modelAnimationTimer == null)
            return;

        if (PlayModelAnimation(clip, true))
            currentLoopClip = clip;
    }

    private bool PlayModelAnimation(AnimationClip clip, bool loop, Action onComplete = null)
    {
        if (clip == null || animator == null)
            return false;

        StopModelAnimation();
        currentLoopClip = loop ? clip : null;

        modelAnimationGraph = PlayableGraph.Create($"{name} Model Animation");
        modelAnimationGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);

        AnimationClipPlayable playable = AnimationClipPlayable.Create(modelAnimationGraph, clip);
        playable.SetApplyFootIK(false);
        playable.SetApplyPlayableIK(false);
        playable.SetSpeed(GetAnimationSpeed());

        AnimationPlayableOutput output = AnimationPlayableOutput.Create(
            modelAnimationGraph,
            "Model Animation",
            animator);
        output.SetSourcePlayable(playable);
        modelAnimationGraph.Play();

        if (!loop)
        {
            float duration = clip.length / GetAnimationSpeed();
            Tween timer = null;
            timer = DOVirtual.DelayedCall(Mathf.Max(0.01f, duration), () =>
            {
                if (modelAnimationTimer != timer)
                    return;

                modelAnimationTimer = null;
                DestroyModelAnimationGraph();
                onComplete?.Invoke();
            }).SetTarget(this);
            modelAnimationTimer = timer;
        }

        return true;
    }

    private float GetAnimationSpeed()
    {
        float weaponSpeed = weapon != null ? weapon.AttackAnimationSpeed : 1f;
        return Mathf.Max(0.01f, modelAnimationSpeed * weaponSpeed);
    }

    private void StopModelAnimation()
    {
        Tween timer = modelAnimationTimer;
        modelAnimationTimer = null;

        if (timer != null && timer.IsActive())
            timer.Kill(false);

        DestroyModelAnimationGraph();
    }

    private void DestroyModelAnimationGraph()
    {
        if (modelAnimationGraph.IsValid())
            modelAnimationGraph.Destroy();

        currentLoopClip = null;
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
            PlayLocomotionAnimation();
        });

        presentationTween = sequence;
        sequence.Play();
    }

    private void KillPresentationTween()
    {
        StopModelAnimation();

        Tween tween = presentationTween;
        presentationTween = null;

        if (tween != null && tween.IsActive())
            tween.Kill(false);
    }

    private void OnDisable()
    {
        StopModelAnimation();
        KillPresentationTween();

        if (!initialized)
            return;

        state = PresentationState.Idle;
        RestoreDefaultPose();
    }

    private void OnDestroy()
    {
        StopModelAnimation();
        KillPresentationTween();
    }
}
