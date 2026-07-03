using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
#if UNITY_EDITOR
using UnityEditor;
#endif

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
    [SerializeField] private AnimationClip deathAnimation;
    [SerializeField] private AvatarMask upperBodyActionMask;
    [SerializeField, Min(0.01f)] private float animationSpeed = 1f;
    [SerializeField, Min(0.01f)] private float attackAnimationSpeedMultiplier = 1.25f;
    [SerializeField, Min(0.01f)] private float actionBlendDuration = 0.05f;
    [SerializeField, Min(0.01f)] private float locomotionBlendDuration = 0.08f;

    private PresentationState state;
    private Weapon weapon;
    private PlayableGraph animationGraph;
    private AnimationClipPlayable currentPlayable;
    private AnimationMixerPlayable currentMixer;
    private Tween animationTimer;
    private Tween transitionTween;
    private AnimationClip currentClip;
    private AnimationClip currentLoopClip;
    private bool moving;
    private int nextHitAnimationIndex;

    private void Awake()
    {
        if (animatedTransform == null)
            animatedTransform = transform;

        EnsureAnimationReferences();
        animator = ResolveAnimator();
        PlayLocomotionAnimation();
    }

    private void OnValidate()
    {
        if (animatedTransform == null)
            animatedTransform = transform;

        EnsureAnimationReferences();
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

        EnsureRuntimeReady();
        state = PresentationState.Attacking;
        AnimationClip clip = GetAttackAnimation(comboStep);
        if (!PlayAnimation(
                clip,
                false,
                CompleteAction,
                -1f,
                true,
                ShouldUseUpperBodyMask(comboStep),
                false,
                attackAnimationSpeedMultiplier))
        {
            CompleteAction();
        }
    }

    public override void PlayHit()
    {
        if (state == PresentationState.Dead)
            return;

        EnsureRuntimeReady();
        state = PresentationState.Reacting;
        AnimationClip clip = GetNextHitAnimation();
        if (!PlayAnimation(clip, false, CompleteAction, -1f, true, true))
            CompleteAction();
    }

    public override void PlayBlock()
    {
        if (weapon != null && PlayAnimation(weapon.BlockAnimation, false, CompleteAction, -1f, true, true))
            return;

        PlayHit();
    }

    public override void SetGuard(bool active)
    {
        if (state == PresentationState.Dead)
            return;

        if (active && weapon != null && weapon.GuardAnimation != null)
        {
            PlayAnimation(weapon.GuardAnimation, true, null, -1f, true, true);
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
        moving = false;
        EnsureRuntimeReady();

        if (!PlayAnimation(deathAnimation, false, null, -1f, false, false, true))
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
        Animator fallback = animator != null ? animator : GetComponent<Animator>();
        Transform targetRoot = GetAnimationTargetRoot();
        Animator targetAnimator = targetRoot.GetComponent<Animator>();
        if (targetAnimator == null)
            targetAnimator = targetRoot.gameObject.AddComponent<Animator>();

        if (fallback != null)
        {
            if (targetAnimator.avatar == null)
                targetAnimator.avatar = fallback.avatar;

            targetAnimator.applyRootMotion = fallback.applyRootMotion;
            targetAnimator.cullingMode = fallback.cullingMode;
            targetAnimator.updateMode = fallback.updateMode;
        }

        if (targetAnimator.avatar == null)
            targetAnimator.avatar = LoadIdleAvatar();

        targetAnimator.enabled = true;
        targetAnimator.Rebind();
        targetAnimator.Update(0f);
        return targetAnimator;
    }

    private Transform GetAnimationTargetRoot()
    {
        Transform root = animatedTransform != null ? animatedTransform : transform;
        return root.childCount > 0 ? root.GetChild(0) : root;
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

        EnsureRuntimeReady();
        AnimationClip clip = moving && walkingAnimation != null
            ? walkingAnimation
            : idleAnimation;

        PlayLoopAnimation(clip);
    }

    private void PlayLoopAnimation(AnimationClip clip)
    {
        if (clip == currentLoopClip && animationGraph.IsValid() && animationTimer == null)
            return;

        PlayAnimation(clip, true, null, locomotionBlendDuration, false, false);
    }

    private bool PlayAnimation(
        AnimationClip clip,
        bool loop,
        Action onComplete = null,
        float blendDuration = -1f,
        bool actionLayer = true,
        bool useUpperBodyMask = true,
        bool holdFinalPose = false,
        float speedMultiplier = 1f)
    {
        EnsureRuntimeReady();

        if (clip == null || animator == null)
            return false;

        StopTimers();
        AnimationClip previousClip = currentClip;
        double previousTime = currentPlayable.IsValid() ? currentPlayable.GetTime() : 0d;
        float previousSpeed = currentPlayable.IsValid() ? (float)currentPlayable.GetSpeed() : GetSpeed();
        DestroyGraph();

        currentLoopClip = loop ? clip : null;
        currentClip = clip;
        float speed = GetSpeed(speedMultiplier);
        float transitionDuration = Mathf.Max(
            0.01f,
            blendDuration >= 0f ? blendDuration : actionBlendDuration);

        animationGraph = PlayableGraph.Create($"{name} Animation");
        animationGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);

        AnimationClipPlayable playable = AnimationClipPlayable.Create(animationGraph, clip);
        playable.SetApplyFootIK(false);
        playable.SetApplyPlayableIK(false);
        playable.SetSpeed(speed);
        currentPlayable = playable;

        bool canBlend = previousClip != null && previousClip != clip && transitionDuration > 0.01f;
        Playable clipRoot = playable;
        if (canBlend)
        {
            AnimationClipPlayable previousPlayable =
                AnimationClipPlayable.Create(animationGraph, previousClip);
            previousPlayable.SetApplyFootIK(false);
            previousPlayable.SetApplyPlayableIK(false);
            previousPlayable.SetSpeed(previousSpeed);
            previousPlayable.SetTime(WrapClipTime(previousClip, previousTime));

            currentMixer = AnimationMixerPlayable.Create(animationGraph, 2);
            animationGraph.Connect(previousPlayable, 0, currentMixer, 0);
            animationGraph.Connect(playable, 0, currentMixer, 1);
            currentMixer.SetInputWeight(0, 1f);
            currentMixer.SetInputWeight(1, 0f);
            clipRoot = currentMixer;

            Tween tween = null;
            tween = DOVirtual.Float(0f, 1f, transitionDuration, weight =>
            {
                if (transitionTween != tween || !currentMixer.IsValid())
                    return;

                currentMixer.SetInputWeight(0, 1f - weight);
                currentMixer.SetInputWeight(1, weight);
            })
            .SetEase(Ease.OutQuad)
            .SetTarget(this)
            .OnComplete(() =>
            {
                if (transitionTween != tween)
                    return;

                transitionTween = null;
                if (!currentMixer.IsValid())
                    return;

                currentMixer.SetInputWeight(0, 0f);
                currentMixer.SetInputWeight(1, 1f);
            });
            transitionTween = tween;
        }
        else
        {
            currentMixer = default;
        }

        AnimationPlayableOutput output = AnimationPlayableOutput.Create(
            animationGraph,
            "YBot Animation",
            animator);

        if (actionLayer)
        {
            Playable layeredRoot = CreateLayeredActionRoot(clipRoot, useUpperBodyMask);
            output.SetSourcePlayable(layeredRoot);
        }
        else
        {
            output.SetSourcePlayable(clipRoot);
        }

        animationGraph.Play();

        if (!loop)
        {
            float duration = clip.length / speed;
            Tween timer = null;
            timer = DOVirtual.DelayedCall(Mathf.Max(0.01f, duration), () =>
            {
                if (animationTimer != timer)
                    return;

                animationTimer = null;
                if (holdFinalPose)
                {
                    if (currentPlayable.IsValid())
                    {
                        currentPlayable.SetTime(clip.length);
                        currentPlayable.SetSpeed(0d);
                    }

                    if (animationGraph.IsValid())
                        animationGraph.Evaluate(0f);
                }
                else if (onComplete != null)
                {
                    onComplete.Invoke();
                }
                else
                {
                    DestroyGraph();
                }
            }).SetTarget(this);
            animationTimer = timer;
        }

        return true;
    }

    private Playable CreateLayeredActionRoot(Playable actionRoot, bool useUpperBodyMask)
    {
        AnimationClip locomotionClip = GetLocomotionClip();
        if (locomotionClip == null)
            return actionRoot;

        AnimationClipPlayable locomotionPlayable =
            AnimationClipPlayable.Create(animationGraph, locomotionClip);
        locomotionPlayable.SetApplyFootIK(false);
        locomotionPlayable.SetApplyPlayableIK(false);
        locomotionPlayable.SetSpeed(animationSpeed);

        AnimationLayerMixerPlayable layerMixer =
            AnimationLayerMixerPlayable.Create(animationGraph, 2);
        animationGraph.Connect(locomotionPlayable, 0, layerMixer, 0);
        animationGraph.Connect(actionRoot, 0, layerMixer, 1);
        layerMixer.SetInputWeight(0, 1f);
        layerMixer.SetInputWeight(1, 1f);

        if (useUpperBodyMask && upperBodyActionMask != null)
            layerMixer.SetLayerMaskFromAvatarMask(1, upperBodyActionMask);

        return layerMixer;
    }

    private AnimationClip GetLocomotionClip()
    {
        return moving && walkingAnimation != null
            ? walkingAnimation
            : idleAnimation;
    }

    private bool ShouldUseUpperBodyMask(int comboStep)
    {
        return Mathf.Abs(comboStep) % 3 != 2;
    }

    private static double WrapClipTime(AnimationClip clip, double time)
    {
        if (clip == null || clip.length <= 0f)
            return 0d;

        return time % clip.length;
    }

    private void EnsureRuntimeReady()
    {
        if (animatedTransform == null)
            animatedTransform = transform;

        EnsureAnimationReferences();

        if (animator == null)
            animator = ResolveAnimator();
    }

    private void EnsureAnimationReferences()
    {
#if UNITY_EDITOR
        if (idleAnimation == null)
            idleAnimation = LoadClip("Assets/Projects/Game/Prefabs/Animations/Idle.fbx", "Idle");

        if (walkingAnimation == null)
            walkingAnimation = LoadClip("Assets/Projects/Game/Prefabs/Animations/Walking.fbx", "Walking");

        if (deathAnimation == null)
            deathAnimation = LoadClip("Assets/Projects/Game/Prefabs/Animations/Death.anim", "Death");

        if (upperBodyActionMask == null)
            upperBodyActionMask = LoadOrCreateUpperBodyMask();

        if (attackAnimations == null || attackAnimations.Length != 3 ||
            attackAnimations[0] == null || attackAnimations[1] == null || attackAnimations[2] == null)
        {
            attackAnimations = new[]
            {
                LoadClip("Assets/Projects/Game/Prefabs/Animations/Punching.fbx", "Punching"),
                LoadClip("Assets/Projects/Game/Prefabs/Animations/Punching_2.fbx", "Punching_2"),
                LoadClip("Assets/Projects/Game/Prefabs/Animations/Kicking.fbx", "Kicking")
            };
        }

        if (hitAnimations == null || hitAnimations.Length != 2 ||
            hitAnimations[0] == null || hitAnimations[1] == null)
        {
            hitAnimations = new[]
            {
                LoadClip("Assets/Projects/Game/Prefabs/Animations/Hit To Body.fbx", "Hit To Body"),
                LoadClip("Assets/Projects/Game/Prefabs/Animations/Kidney Hit.fbx", "Kidney Hit")
            };
        }
#endif
    }

    private Avatar LoadIdleAvatar()
    {
#if UNITY_EDITOR
        UnityEngine.Object[] assets =
            AssetDatabase.LoadAllAssetsAtPath("Assets/Projects/Game/Prefabs/Animations/Idle.fbx");
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is Avatar avatar)
                return avatar;
        }
#endif
        return null;
    }

#if UNITY_EDITOR
    private static AnimationClip LoadClip(string path, string clipName)
    {
        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(path);
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is AnimationClip clip && clip.name == clipName)
                return clip;
        }

        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is AnimationClip clip)
                return clip;
        }

        return AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
    }

    private static AvatarMask LoadOrCreateUpperBodyMask()
    {
        const string maskPath = "Assets/Projects/Game/Prefabs/Animations/YBotUpperBodyAction.mask";
        AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(maskPath);
        if (mask != null)
            return mask;

        mask = new AvatarMask();
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Root, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftHandIK, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightHandIK, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFootIK, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFootIK, false);
        AssetDatabase.CreateAsset(mask, maskPath);
        AssetDatabase.SaveAssets();
        return mask;
    }
#endif

    private float GetSpeed(float speedMultiplier = 1f)
    {
        float weaponSpeed = weapon != null ? weapon.AttackAnimationSpeed : 1f;
        return Mathf.Max(0.01f, animationSpeed * weaponSpeed * Mathf.Max(0.01f, speedMultiplier));
    }

    private void StopAnimation()
    {
        StopTimers();
        DestroyGraph();
    }

    private void StopTimers()
    {
        KillTween(ref animationTimer);
        KillTween(ref transitionTween);
    }

    private static void KillTween(ref Tween tween)
    {
        Tween activeTween = tween;
        tween = null;

        if (activeTween != null && activeTween.IsActive())
            activeTween.Kill(false);
    }

    private void DestroyGraph()
    {
        if (animationGraph.IsValid())
            animationGraph.Destroy();

        currentPlayable = default;
        currentMixer = default;
        currentClip = null;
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
