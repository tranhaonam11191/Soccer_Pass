using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

public sealed class YBotHumanModel : HumanModel
{
    private enum PresentationState
    {
        Idle,
        Attacking,
        Reacting,
        Dead
    }

    [SerializeField] private Transform animatedTransform;
    [SerializeField] private Animator animator;

    [Header("Animation clips")]
    [SerializeField] private AnimationClip idleAnimation;
    [SerializeField] private AnimationClip walkingAnimation;
    [SerializeField] private AnimationClip[] attackAnimations;
    [SerializeField] private AnimationClip[] hitAnimations;
    [SerializeField, Min(0.01f)] private float animationSpeed = 1f;

    private PresentationState state;
    private Weapon weapon;
    private PlayableGraph animationGraph;
    private Tween animationTimer;
    private AnimationClip currentLoopClip;
    private bool moving;
    private int nextHitAnimationIndex;

    private void Awake()
    {
        if (animatedTransform == null)
            animatedTransform = transform;

        animator = ResolveAnimator();
        PlayLocomotionAnimation();
    }

    public override void SetWeapon(Weapon weapon)
    {
        StopAnimation();
        this.weapon = weapon;
        PlayLocomotionAnimation();
    }

    public override void PlayAttack()
    {
        PlayAttack(0);
    }

    public override void PlayAttack(int comboStep)
    {
        if (state == PresentationState.Dead)
            return;

        state = PresentationState.Attacking;
        AnimationClip clip = GetAttackAnimation(comboStep);
        if (!PlayAnimation(clip, false, CompleteAction))
            CompleteAction();
    }

    public override void PlayHit()
    {
        if (state == PresentationState.Dead)
            return;

        state = PresentationState.Reacting;
        AnimationClip clip = GetNextHitAnimation();
        if (!PlayAnimation(clip, false, CompleteAction))
            CompleteAction();
    }

    public override void PlayBlock()
    {
        if (weapon != null && PlayAnimation(weapon.BlockAnimation, false, CompleteAction))
            return;

        PlayHit();
    }

    public override void SetGuard(bool active)
    {
        if (state == PresentationState.Dead)
            return;

        if (active && weapon != null && weapon.GuardAnimation != null)
        {
            PlayAnimation(weapon.GuardAnimation, true);
            return;
        }

        PlayLocomotionAnimation();
    }

    public override void SetMoving(bool active)
    {
        if (moving == active)
            return;

        moving = active;

        if (state == PresentationState.Idle)
            PlayLocomotionAnimation();
    }

    public override void PlayDeath()
    {
        state = PresentationState.Dead;
        StopAnimation();
    }

    public override void ResetPresentation()
    {
        state = PresentationState.Idle;
        moving = false;
        nextHitAnimationIndex = 0;
        PlayLocomotionAnimation();
    }

    private Animator ResolveAnimator()
    {
        if (animator != null && animator.transform != transform)
            return animator;

        Animator childAnimator = GetComponentInChildren<Animator>(true);
        if (childAnimator != null && childAnimator.transform != transform)
            return childAnimator;

        if (animatedTransform == null || animatedTransform.childCount == 0)
            return animator != null ? animator : GetComponent<Animator>();

        Transform modelRoot = animatedTransform.GetChild(0);
        Animator modelAnimator = modelRoot.GetComponent<Animator>();
        if (modelAnimator == null)
            modelAnimator = modelRoot.gameObject.AddComponent<Animator>();

        Animator fallback = animator != null ? animator : GetComponent<Animator>();
        if (fallback != null)
        {
            modelAnimator.avatar = fallback.avatar;
            modelAnimator.applyRootMotion = fallback.applyRootMotion;
            modelAnimator.cullingMode = fallback.cullingMode;
            modelAnimator.updateMode = fallback.updateMode;
        }

        return modelAnimator;
    }

    private AnimationClip GetAttackAnimation(int comboStep)
    {
        AnimationClip weaponClip = weapon != null ? weapon.GetAttackAnimation(comboStep) : null;
        if (weaponClip != null)
            return weaponClip;

        if (attackAnimations == null || attackAnimations.Length == 0)
            return null;

        int index = Mathf.Abs(comboStep) % attackAnimations.Length;
        return attackAnimations[index];
    }

    private AnimationClip GetNextHitAnimation()
    {
        if (hitAnimations == null || hitAnimations.Length == 0)
            return null;

        int index = Mathf.Abs(nextHitAnimationIndex) % hitAnimations.Length;
        nextHitAnimationIndex++;
        return hitAnimations[index];
    }

    private void CompleteAction()
    {
        if (state == PresentationState.Dead)
            return;

        state = PresentationState.Idle;
        PlayLocomotionAnimation();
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
        if (clip == currentLoopClip && animationGraph.IsValid() && animationTimer == null)
            return;

        PlayAnimation(clip, true);
    }

    private bool PlayAnimation(AnimationClip clip, bool loop, Action onComplete = null)
    {
        if (clip == null || animator == null)
            return false;

        StopAnimation();
        currentLoopClip = loop ? clip : null;

        animationGraph = PlayableGraph.Create($"{name} Animation");
        animationGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);

        AnimationClipPlayable playable = AnimationClipPlayable.Create(animationGraph, clip);
        playable.SetApplyFootIK(false);
        playable.SetApplyPlayableIK(false);
        playable.SetSpeed(GetSpeed());

        AnimationPlayableOutput output = AnimationPlayableOutput.Create(
            animationGraph,
            "YBot Animation",
            animator);
        output.SetSourcePlayable(playable);
        animationGraph.Play();

        if (!loop)
        {
            float duration = clip.length / GetSpeed();
            Tween timer = null;
            timer = DOVirtual.DelayedCall(Mathf.Max(0.01f, duration), () =>
            {
                if (animationTimer != timer)
                    return;

                animationTimer = null;
                DestroyGraph();
                onComplete?.Invoke();
            }).SetTarget(this);
            animationTimer = timer;
        }

        return true;
    }

    private float GetSpeed()
    {
        float weaponSpeed = weapon != null ? weapon.AttackAnimationSpeed : 1f;
        return Mathf.Max(0.01f, animationSpeed * weaponSpeed);
    }

    private void StopAnimation()
    {
        Tween timer = animationTimer;
        animationTimer = null;

        if (timer != null && timer.IsActive())
            timer.Kill(false);

        DestroyGraph();
    }

    private void DestroyGraph()
    {
        if (animationGraph.IsValid())
            animationGraph.Destroy();

        currentLoopClip = null;
    }

    private void OnDisable()
    {
        StopAnimation();
    }

    private void OnDestroy()
    {
        StopAnimation();
    }
}
