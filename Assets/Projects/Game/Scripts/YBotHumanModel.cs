using System;
using System.Collections;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
#if UNITY_EDITOR
using UnityEditor;
#endif

public sealed class YBotHumanModel : HumanModel
{
    [Serializable]
    private struct AttackHitWindow
    {
        public HumanAttackLimb limb;
        [Min(0f)] public float enableAt;
        [Min(0f)] public float disableAt;
    }

    private enum PresentationState
    {
        Idle,
        Attacking,
        Reacting,
        Dead
    }

    private enum HumanAttackLimb
    {
        Hand,
        Foot,
        Weapon
    }

    [SerializeField] private Transform animatedTransform;
    [SerializeField] private Animator animator;
    [SerializeField] private HumanHitCollider[] handHitColliders;
    [SerializeField] private HumanHitCollider[] footHitColliders;
    [SerializeField] private HumanHitCollider[] weaponHitColliders;
    [SerializeField] private HumanHurtCollider headHurtCollider;
    [SerializeField] private HumanHurtCollider bodyHurtCollider;

    [Header("Animation clips")]
    [SerializeField] private AnimationClip idleAnimation;
    [SerializeField] private AnimationClip walkingAnimation;
    [SerializeField] private AnimationClip[] attackAnimations;
    [SerializeField] private AnimationClip[] hitAnimations;
    [SerializeField] private AnimationClip[] bodyHitAnimations;
    [SerializeField] private AnimationClip[] headHitAnimations;
    [SerializeField] private AnimationClip blockAnimation;
    [SerializeField] private AnimationClip blockReactionAnimation;
    [SerializeField] private AnimationClip deathAnimation;
    [SerializeField] private AvatarMask upperBodyActionMask;
    [SerializeField, Min(0.01f)] private float animationSpeed = 1f;
    [SerializeField, Min(0.01f)] private float attackAnimationSpeedMultiplier = 1.25f;
    [SerializeField, Min(0.01f)] private float actionBlendDuration = 0.05f;
    [SerializeField, Min(0.01f)] private float comboBlendDuration = 0.035f;
    [SerializeField, Min(0.01f)] private float locomotionBlendDuration = 0.08f;
    [SerializeField, Min(0f)] private float weaponHitWindowMinimumDuration = 0.25f;

    [Header("Hit collider windows")]
    [SerializeField] private AttackHitWindow[] attackHitWindows =
    {
        new AttackHitWindow { limb = HumanAttackLimb.Hand, enableAt = 0.18f, disableAt = 0.32f },
        new AttackHitWindow { limb = HumanAttackLimb.Hand, enableAt = 0.18f, disableAt = 0.34f },
        new AttackHitWindow { limb = HumanAttackLimb.Foot, enableAt = 0.05f, disableAt = 1.20f }
    };

    private PresentationState state;
    private Weapon weapon;
    private PlayableGraph animationGraph;
    private AnimationClipPlayable currentPlayable;
    private AnimationMixerPlayable currentMixer;
    private Tween animationTimer;
    private Tween transitionTween;
    private Tween queuedAttackTween;
    private AnimationClip currentClip;
    private AnimationClip currentLoopClip;
    private bool moving;
    private bool guarding;
    private bool playingBlockReaction;
    private int nextHitAnimationIndex;
    private int nextHeadHitAnimationIndex;
    private int currentAttackId;
    private Coroutine hitWindowCoroutine;

    private void Awake()
    {
        if (animatedTransform == null)
            animatedTransform = transform;

        EnsureColliderReferences(true);
        EnsureAnimationReferences();
        animator = ResolveAnimator();
        PlayLocomotionAnimation();
    }

    private void OnValidate()
    {
        if (animatedTransform == null)
            animatedTransform = transform;

        EnsureColliderReferences(false);
        EnsureAnimationReferences();
        DisableHitColliders();
    }

    public override void SetWeapon(Weapon weapon)
    {
        StopAnimation();
        this.weapon = weapon;
        RefreshWeaponHitColliders(true);
        DisableHitColliders();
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
        bool isComboContinuation =
            state == PresentationState.Attacking &&
            currentClip != null &&
            animationGraph.IsValid();

        state = PresentationState.Attacking;
        currentAttackId++;
        AnimationClip clip = GetAttackAnimation(comboStep);
        if (isComboContinuation)
        {
            QueueComboAttack(clip, comboStep);
            return;
        }

        if (!PlayAnimation(
                clip,
                false,
                CompleteAction,
                actionBlendDuration,
                true,
                ShouldUseUpperBodyMask(comboStep),
                false,
                GetAttackSpeedMultiplier(comboStep)))
        {
            CompleteAction();
            return;
        }

        StartHitWindow(comboStep);
    }

    public override void PlayHit()
    {
        PlayHit(HitRegion.Body);
    }

    public override void PlayHit(HitRegion region)
    {
        if (state == PresentationState.Dead)
            return;

        EnsureRuntimeReady();
        state = PresentationState.Reacting;
        AnimationClip clip = GetNextHitAnimation(region);
        if (!PlayAnimation(clip, false, CompleteAction, -1f, true, false))
            CompleteAction();
    }

    public override void PlayBlock()
    {
        if (state == PresentationState.Dead)
            return;

        EnsureRuntimeReady();
        playingBlockReaction = true;
        state = PresentationState.Reacting;

        if (PlayAnimation(
                GetBlockReactionAnimation(),
                false,
                CompleteBlockReaction,
                -1f,
                true,
                true))
        {
            return;
        }

        playingBlockReaction = false;
        PlayHit();
    }

    public override void SetGuard(bool active)
    {
        if (state == PresentationState.Dead)
            return;

        guarding = active;
        if (playingBlockReaction)
            return;

        if (active && weapon != null && weapon.GuardAnimation != null)
        {
            PlayAnimation(weapon.GuardAnimation, false, null, -1f, true, true, true);
            return;
        }

        if (active && PlayAnimation(GetBlockAnimation(), false, null, -1f, true, true, true))
            return;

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
        guarding = false;
        playingBlockReaction = false;
        nextHitAnimationIndex = 0;
        nextHeadHitAnimationIndex = 0;
        DisableHitColliders();
        PlayLocomotionAnimation();
    }

    public override bool IsPlayingHitReaction => state == PresentationState.Reacting;
    public override bool IsPlayingBlockReaction => playingBlockReaction;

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

    private AnimationClip GetNextHitAnimation(HitRegion region)
    {
        if (region == HitRegion.Head)
            return GetNextHeadHitAnimation();

        return GetNextBodyHitAnimation();
    }

    private AnimationClip GetBlockAnimation()
    {
        if (weapon != null && weapon.BlockAnimation != null)
            return weapon.BlockAnimation;

        return blockAnimation;
    }

    private AnimationClip GetBlockReactionAnimation()
    {
        return blockReactionAnimation != null
            ? blockReactionAnimation
            : GetBlockAnimation();
    }

    private void CompleteBlockReaction()
    {
        playingBlockReaction = false;

        if (state == PresentationState.Dead)
            return;

        if (guarding)
        {
            state = PresentationState.Idle;
            SetGuard(true);
            return;
        }

        CompleteAction();
    }

    private AnimationClip GetNextBodyHitAnimation()
    {
        AnimationClip[] clips =
            HasUsableClips(bodyHitAnimations)
                ? bodyHitAnimations
                : hitAnimations;

        if (!HasUsableClips(clips))
            return null;

        int index = Mathf.Abs(nextHitAnimationIndex) % clips.Length;
        while (clips[index] == null)
        {
            nextHitAnimationIndex++;
            index = Mathf.Abs(nextHitAnimationIndex) % clips.Length;
        }

        nextHitAnimationIndex++;
        return clips[index];
    }

    private AnimationClip GetNextHeadHitAnimation()
    {
        AnimationClip[] clips =
            HasUsableClips(headHitAnimations)
                ? headHitAnimations
                : hitAnimations;

        if (!HasUsableClips(clips))
            return null;

        int index = Mathf.Abs(nextHeadHitAnimationIndex) % clips.Length;
        while (clips[index] == null)
        {
            nextHeadHitAnimationIndex++;
            index = Mathf.Abs(nextHeadHitAnimationIndex) % clips.Length;
        }

        nextHeadHitAnimationIndex++;
        return clips[index];
    }

    private static bool HasUsableClips(AnimationClip[] clips)
    {
        if (clips == null)
            return false;

        for (int i = 0; i < clips.Length; i++)
        {
            if (clips[i] != null)
                return true;
        }

        return false;
    }

    private void CompleteAction()
    {
        if (state == PresentationState.Dead)
            return;

        DisableHitColliders();
        state = PresentationState.Idle;
        PlayLocomotionAnimation();
    }

    public void EnableHandHit()
    {
        EnsureColliderReferences(true);
        if (HasActiveWeaponHitColliders())
        {
            SetHitCollidersActive(handHitColliders, false);
            SetHitCollidersActive(footHitColliders, false);
            SetHitCollidersActive(weaponHitColliders, true);
            return;
        }

        SetHitCollidersActive(handHitColliders, true);
    }

    public void DisableHandHit()
    {
        EnsureColliderReferences(true);
        SetHitCollidersActive(handHitColliders, false);
        if (HasActiveWeaponHitColliders())
            SetHitCollidersActive(weaponHitColliders, false);
    }

    public void EnableFootHit()
    {
        EnsureColliderReferences(true);
        if (HasActiveWeaponHitColliders())
        {
            SetHitCollidersActive(handHitColliders, false);
            SetHitCollidersActive(footHitColliders, false);
            SetHitCollidersActive(weaponHitColliders, true);
            return;
        }

        SetHitCollidersActive(footHitColliders, true);
    }

    public void DisableFootHit()
    {
        EnsureColliderReferences(true);
        SetHitCollidersActive(footHitColliders, false);
        if (HasActiveWeaponHitColliders())
            SetHitCollidersActive(weaponHitColliders, false);
    }

    public void EnableWeaponHit()
    {
        EnsureColliderReferences(true);
        SetHitCollidersActive(handHitColliders, false);
        SetHitCollidersActive(footHitColliders, false);
        SetHitCollidersActive(weaponHitColliders, true);
    }

    public void DisableWeaponHit()
    {
        EnsureColliderReferences(true);
        SetHitCollidersActive(weaponHitColliders, false);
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

    private void QueueComboAttack(AnimationClip clip, int comboStep)
    {
        if (clip == null)
        {
            CompleteAction();
            return;
        }

        KillTween(ref queuedAttackTween);
        KillTween(ref animationTimer);

        float remainingDuration = GetRemainingCurrentClipDuration();
        float transitionDelay = Mathf.Max(0f, remainingDuration - comboBlendDuration);
        Tween tween = null;
        tween = DOVirtual.DelayedCall(transitionDelay, () =>
        {
            if (queuedAttackTween != tween)
                return;

            queuedAttackTween = null;
            if (state == PresentationState.Dead)
                return;

            state = PresentationState.Attacking;
            if (!PlayAnimation(
                    clip,
                    false,
                    CompleteAction,
                    comboBlendDuration,
                    true,
                    ShouldUseUpperBodyMask(comboStep),
                    false,
                    GetAttackSpeedMultiplier(comboStep)))
            {
                CompleteAction();
                return;
            }

            StartHitWindow(comboStep);
        })
        .SetTarget(this);

        queuedAttackTween = tween;
    }

    private float GetRemainingCurrentClipDuration()
    {
        if (currentClip == null || !currentPlayable.IsValid())
            return 0f;

        double wrappedTime = WrapClipTime(currentClip, currentPlayable.GetTime());
        double remainingClipTime = Math.Max(0d, currentClip.length - wrappedTime);
        double speed = Math.Abs(currentPlayable.GetSpeed());
        if (speed <= 0.0001d)
            speed = GetSpeed(attackAnimationSpeedMultiplier);

        return (float)(remainingClipTime / speed);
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

        EnsureColliderReferences(true);
        EnsureAnimationReferences();

        if (animator == null)
            animator = ResolveAnimator();
    }

    private void EnsureColliderReferences(bool createMissingComponents)
    {
        HumanHitCollider[] foundHandHitColliders = FindHitColliders("HandCollider", createMissingComponents);
        if (foundHandHitColliders.Length > 0)
            handHitColliders = foundHandHitColliders;

        HumanHitCollider[] foundFootHitColliders = FindHitColliders("FootCollider", createMissingComponents);
        if (foundFootHitColliders.Length > 0)
            footHitColliders = foundFootHitColliders;

        if (createMissingComponents)
        {
            EnsureHitColliderGameObjectsActive(handHitColliders);
            EnsureHitColliderGameObjectsActive(footHitColliders);
        }

        RefreshWeaponHitColliders(createMissingComponents);

        if (headHurtCollider == null)
            headHurtCollider = FindHurtCollider("HeadCollider", HitRegion.Head, createMissingComponents);

        if (bodyHurtCollider == null)
            bodyHurtCollider = FindHurtCollider("BodyCollider", HitRegion.Body, createMissingComponents);
    }

    private HumanHitCollider[] FindHitColliders(string colliderName, bool createMissingComponent)
    {
        System.Collections.Generic.List<HumanHitCollider> hitColliders = new System.Collections.Generic.List<HumanHitCollider>();
        Transform[] children = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i].name != colliderName)
                continue;

            HumanHitCollider hitCollider = children[i].GetComponent<HumanHitCollider>();
            if (hitCollider == null && createMissingComponent)
                hitCollider = children[i].gameObject.AddComponent<HumanHitCollider>();

            if (hitCollider != null)
                hitColliders.Add(hitCollider);
        }

        return hitColliders.ToArray();
    }

    private void EnsureHitColliderGameObjectsActive(HumanHitCollider[] hitColliders)
    {
        if (hitColliders == null)
            return;

        for (int i = 0; i < hitColliders.Length; i++)
        {
            if (hitColliders[i] != null && !hitColliders[i].gameObject.activeSelf)
                hitColliders[i].gameObject.SetActive(true);
        }
    }

    private void RefreshWeaponHitColliders(bool createMissingComponents)
    {
        ResolveWeaponReference();

        if (weapon == null)
        {
            weaponHitColliders = null;
            return;
        }

        weaponHitColliders = weapon.GetHitColliders(createMissingComponents);

        if (createMissingComponents)
            EnsureHitColliderGameObjectsActive(weaponHitColliders);
    }

    private HumanHurtCollider FindHurtCollider(string colliderName, HitRegion region, bool createMissingComponent)
    {
        HumanBehaviour owner = GetComponentInParent<HumanBehaviour>();
        Transform[] children = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i].name != colliderName)
                continue;

            HumanHurtCollider hurtCollider = children[i].GetComponent<HumanHurtCollider>();
            if (hurtCollider == null && createMissingComponent)
                hurtCollider = children[i].gameObject.AddComponent<HumanHurtCollider>();

            if (hurtCollider != null)
                hurtCollider.Configure(owner, region);

            return hurtCollider;
        }

        return null;
    }

    private void EnsureAnimationReferences()
    {
#if UNITY_EDITOR
        if (idleAnimation == null)
            idleAnimation = LoadClip("Assets/Projects/Game/Prefabs/Animations/Default/Idle.fbx", "Idle");

        if (walkingAnimation == null)
            walkingAnimation = LoadClip("Assets/Projects/Game/Prefabs/Animations/Default/Walking.fbx", "Walking");

        if (deathAnimation == null)
            deathAnimation = LoadClip("Assets/Projects/Game/Prefabs/Animations/Default/Death.anim", "Death");

        if (blockAnimation == null)
            blockAnimation = LoadClip("Assets/Projects/Game/Prefabs/Animations/Default/Block.anim", "Block");

        if (blockReactionAnimation == null)
            blockReactionAnimation = LoadClip("Assets/Projects/Game/Prefabs/Animations/Default/Block2.anim", "Block2");

        if (upperBodyActionMask == null)
            upperBodyActionMask = LoadOrCreateUpperBodyMask();

        if (attackAnimations == null || attackAnimations.Length != 3 ||
            attackAnimations[0] == null || attackAnimations[1] == null || attackAnimations[2] == null)
        {
            attackAnimations = new[]
            {
                LoadClip("Assets/Projects/Game/Prefabs/Animations/Default/Punching.fbx", "Punching"),
                LoadClip("Assets/Projects/Game/Prefabs/Animations/Default/Punching_2.fbx", "Punching_2"),
                LoadClip("Assets/Projects/Game/Prefabs/Animations/Default/Kicking.fbx", "Kicking")
            };
        }

        if (hitAnimations == null || hitAnimations.Length != 2 ||
            hitAnimations[0] == null || hitAnimations[1] == null)
        {
            hitAnimations = new[]
            {
                LoadClip("Assets/Projects/Game/Prefabs/Animations/Default/Hit To Body.fbx", "Hit To Body"),
                LoadClip("Assets/Projects/Game/Prefabs/Animations/Default/Kidney Hit.fbx", "Kidney Hit")
            };
        }

        if (!HasUsableClips(bodyHitAnimations))
            bodyHitAnimations = hitAnimations;
#endif
    }

    private Avatar LoadIdleAvatar()
    {
#if UNITY_EDITOR
        UnityEngine.Object[] assets =
            AssetDatabase.LoadAllAssetsAtPath("Assets/Projects/Game/Prefabs/Animations/Default/Idle.fbx");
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
        const string maskPath = "Assets/Projects/Game/Prefabs/Animations/Default/YBotUpperBodyAction.mask";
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

    private float GetAttackSpeedMultiplier(int comboStep)
    {
        float comboSpeed = weapon != null
            ? weapon.GetAttackAnimationSpeedMultiplier(comboStep)
            : 1f;

        return attackAnimationSpeedMultiplier * comboSpeed;
    }

    private void StopAnimation()
    {
        StopTimers();
        DestroyGraph();
    }

    private void StopTimers()
    {
        KillTween(ref queuedAttackTween);
        KillTween(ref animationTimer);
        KillTween(ref transitionTween);
        StopHitWindow();
        DisableHitColliders();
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

    private void StartHitWindow(int comboStep)
    {
        StopHitWindow();
        DisableHitColliders();

        if (TryStartWeaponHitWindow(comboStep))
            return;

        if (attackHitWindows == null || attackHitWindows.Length == 0)
            return;

        int index = Mathf.Abs(comboStep) % attackHitWindows.Length;
        AttackHitWindow window = attackHitWindows[index];
        float enableAt = Mathf.Max(0f, window.enableAt);
        float disableAt = Mathf.Max(enableAt, window.disableAt);
        HumanHitCollider[] hitColliders = GetAttackHitColliders(window.limb);

        if (hitColliders == null || hitColliders.Length == 0)
            return;

        if (hitColliders == weaponHitColliders && weaponHitWindowMinimumDuration > 0f)
            disableAt = Mathf.Max(disableAt, enableAt + weaponHitWindowMinimumDuration);

        hitWindowCoroutine = StartCoroutine(RunHitWindow(hitColliders, enableAt, disableAt));
    }

    private bool TryStartWeaponHitWindow(int comboStep)
    {
        if (!HasActiveWeaponHitColliders() ||
            weaponHitColliders == null ||
            weaponHitColliders.Length == 0 ||
            weapon == null ||
            !weapon.TryGetAttackHitWindow(comboStep, out float enableAt, out float disableAt))
        {
            return false;
        }

        hitWindowCoroutine = StartCoroutine(RunHitWindow(weaponHitColliders, enableAt, disableAt));
        return true;
    }

    private IEnumerator RunHitWindow(HumanHitCollider[] hitColliders, float enableAt, float disableAt)
    {
        if (enableAt > 0f)
            yield return new WaitForSeconds(enableAt);

        SetHitCollidersActive(hitColliders, true);

        float activeDuration = disableAt - enableAt;
        if (activeDuration > 0f)
            yield return new WaitForSeconds(activeDuration);

        SetHitCollidersActive(hitColliders, false);
        hitWindowCoroutine = null;
    }

    private HumanHitCollider[] GetAttackHitColliders(HumanAttackLimb limb)
    {
        if (HasActiveWeaponHitColliders())
            return weaponHitColliders;

        if (limb == HumanAttackLimb.Weapon)
            return weaponHitColliders;

        return limb == HumanAttackLimb.Foot
            ? footHitColliders
            : handHitColliders;
    }

    private bool HasActiveWeaponHitColliders()
    {
        ResolveWeaponReference();

        if (weapon == null)
            return false;

        RefreshWeaponHitColliders(true);
        return weaponHitColliders != null && weaponHitColliders.Length > 0;
    }

    private void ResolveWeaponReference()
    {
        if (weapon != null)
            return;

        HumanBehaviour owner = GetComponentInParent<HumanBehaviour>(true);
        if (owner != null && owner.EquippedWeapon != null)
        {
            weapon = owner.EquippedWeapon;
            return;
        }

        weapon = GetComponentInParent<Weapon>(true);
        if (weapon == null)
            weapon = GetComponentInChildren<Weapon>(true);
    }

    private void StopHitWindow()
    {
        if (hitWindowCoroutine == null)
            return;

        StopCoroutine(hitWindowCoroutine);
        hitWindowCoroutine = null;
    }

    private void DisableHitColliders()
    {
        SetHitCollidersActive(handHitColliders, false);
        SetHitCollidersActive(footHitColliders, false);
        SetHitCollidersActive(weaponHitColliders, false);
    }

    private void SetHitCollidersActive(HumanHitCollider[] hitColliders, bool active)
    {
        if (hitColliders == null)
            return;

        for (int i = 0; i < hitColliders.Length; i++)
            SetHitColliderActive(hitColliders[i], active);
    }

    private void SetHitColliderActive(HumanHitCollider hitCollider, bool active)
    {
        if (hitCollider == null)
            return;

        hitCollider.SetActive(active, currentAttackId);
    }
}
