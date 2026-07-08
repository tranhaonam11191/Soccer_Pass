using UnityEngine;

public abstract class Weapon : MonoBehaviour
{
    [System.Serializable]
    private struct AttackAnimationSetting
    {
        public AnimationClip clip;
        [Min(0.01f)] public float speed;
        [Min(0f)] public float enableAt;
        [Min(0f)] public float disableAt;
    }

    [Header("Combat modifiers")]
    [SerializeField, Min(0)] private int attackDamageBonus = 1;
    [SerializeField, Min(0)] private int incomingDamageReduction;
    [SerializeField, Min(0)] private int guardedDamageReduction = 1;

    [Header("Animation profile")]
    [SerializeField] private AnimationClip specialAttackAnimation;
    [SerializeField] private AnimationClip chargeAttackAnimation;
    [Tooltip("Enable Loop Time on this clip to loop while the character is guarding.")]
    [SerializeField] private AnimationClip guardAnimation;
    [SerializeField] private AnimationClip blockAnimation;
    [Tooltip("Global attack speed multiplier, applied before per-combo attack animation settings.")]
    [SerializeField, Min(0.01f)] private float attackAnimationSpeed = 1f;
    [SerializeField, Min(0f)] private float attackAnimationStrength = 1.25f;

    [Header("Hit colliders")]
    [Tooltip("Weapon colliders that deal damage while the attack hit window is active.")]
    [SerializeField] private HumanHitCollider[] hitColliders;
    [Tooltip("Per-combo attack clip, speed, and hit window. The combo index wraps around this list.")]
    [SerializeField] private AttackAnimationSetting[] attackAnimationSettings =
    {
        new AttackAnimationSetting { clip = null, speed = 1f, enableAt = 0.12f, disableAt = 0.42f },
        new AttackAnimationSetting { clip = null, speed = 1f, enableAt = 0.12f, disableAt = 0.42f },
        new AttackAnimationSetting { clip = null, speed = 1f, enableAt = 0.08f, disableAt = 0.50f }
    };

    public int AttackDamageBonus => Mathf.Max(0, attackDamageBonus);
    public int IncomingDamageReduction => Mathf.Max(0, incomingDamageReduction);
    public int GuardedDamageReduction => Mathf.Max(0, guardedDamageReduction);
    public float AttackAnimationSpeed => Mathf.Max(0.01f, attackAnimationSpeed);
    public float AttackAnimationStrength => Mathf.Max(0f, attackAnimationStrength);
    public AnimationClip GuardAnimation => guardAnimation;
    public AnimationClip BlockAnimation => blockAnimation;

    private void Awake()
    {
        EnsureHitColliders(true);
        SetHitCollidersActive(false, 0);
    }

    private void OnEnable()
    {
        EnsureHitColliders(true);
    }

    private void OnValidate()
    {
        EnsureHitColliders(false);
    }

    public HumanHitCollider[] GetHitColliders(bool createMissingComponents)
    {
        EnsureHitColliders(createMissingComponents);
        return hitColliders;
    }

    public bool TryGetAttackHitWindow(int presentationIndex, out float enableAt, out float disableAt)
    {
        enableAt = 0f;
        disableAt = 0f;

        if (!TryGetAttackAnimationSetting(presentationIndex, out AttackAnimationSetting setting))
            return false;

        enableAt = Mathf.Max(0f, setting.enableAt);
        disableAt = Mathf.Max(enableAt, setting.disableAt);
        return disableAt > enableAt;
    }

    public void SetHitCollidersActive(bool active, int attackId)
    {
        HumanHitCollider[] activeHitColliders = GetHitColliders(active);
        if (activeHitColliders == null)
            return;

        for (int i = 0; i < activeHitColliders.Length; i++)
        {
            if (activeHitColliders[i] == null)
                continue;

            activeHitColliders[i].SetActive(active, attackId);
        }
    }

    public virtual AnimationClip GetAttackAnimation(int presentationIndex)
    {
        if (presentationIndex == 3 && specialAttackAnimation != null)
            return specialAttackAnimation;

        if (presentationIndex == 4 && chargeAttackAnimation != null)
            return chargeAttackAnimation;

        if (!TryGetAttackAnimationSetting(presentationIndex, out AttackAnimationSetting setting))
            return null;

        return setting.clip;
    }

    public float GetAttackAnimationSpeedMultiplier(int presentationIndex)
    {
        if (!TryGetAttackAnimationSetting(presentationIndex, out AttackAnimationSetting setting))
            return 1f;

        return Mathf.Max(0.01f, setting.speed);
    }

    private bool TryGetAttackAnimationSetting(
        int presentationIndex,
        out AttackAnimationSetting setting)
    {
        setting = default;

        if (attackAnimationSettings == null || attackAnimationSettings.Length == 0)
            return false;

        int index = Mathf.Abs(presentationIndex) % attackAnimationSettings.Length;
        setting = attackAnimationSettings[index];
        return true;
    }

    public virtual int ModifyAttackDamage(int baseDamage)
    {
        return Mathf.Max(0, baseDamage) + AttackDamageBonus;
    }

    public virtual int ModifyIncomingDamage(int damage, bool wasGuarded)
    {
        int reduction = IncomingDamageReduction;
        if (wasGuarded)
            reduction += GuardedDamageReduction;

        return Mathf.Max(0, damage - reduction);
    }

    private void EnsureHitColliders(bool createMissingComponents)
    {
        Collider[] childColliders = GetComponentsInChildren<Collider>(true);
        if (childColliders == null || childColliders.Length == 0)
            return;

        System.Collections.Generic.List<HumanHitCollider> foundHitColliders =
            new System.Collections.Generic.List<HumanHitCollider>();

        HumanBehaviour owner = GetComponentInParent<HumanBehaviour>(true);
        for (int i = 0; i < childColliders.Length; i++)
        {
            Collider childCollider = childColliders[i];
            if (childCollider == null)
                continue;

            if (childCollider.GetComponent<HumanHurtCollider>() != null)
                continue;

            HumanHitCollider hitCollider = childCollider.GetComponent<HumanHitCollider>();
            if (hitCollider == null && createMissingComponents)
                hitCollider = childCollider.gameObject.AddComponent<HumanHitCollider>();

            if (hitCollider == null)
                continue;

            hitCollider.ConfigureOwner(owner, true);
            foundHitColliders.Add(hitCollider);
        }

        if (foundHitColliders.Count > 0)
            hitColliders = foundHitColliders.ToArray();
    }
}
