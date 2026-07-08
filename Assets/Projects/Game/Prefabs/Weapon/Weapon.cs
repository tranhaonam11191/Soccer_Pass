using UnityEngine;

public abstract class Weapon : MonoBehaviour
{
    [System.Serializable]
    private struct AttackHitWindow
    {
        [Min(0f)] public float enableAt;
        [Min(0f)] public float disableAt;
    }

    [Header("Combat modifiers")]
    [SerializeField, Min(0)] private int attackDamageBonus = 1;
    [SerializeField, Min(0)] private int incomingDamageReduction;
    [SerializeField, Min(0)] private int guardedDamageReduction = 1;

    [Header("Animation profile")]
    [Tooltip("Normal attack/combo clips. The combo index wraps around this list.")]
    [SerializeField] private AnimationClip[] attackAnimations;
    [SerializeField] private AnimationClip specialAttackAnimation;
    [SerializeField] private AnimationClip chargeAttackAnimation;
    [Tooltip("Enable Loop Time on this clip to loop while the character is guarding.")]
    [SerializeField] private AnimationClip guardAnimation;
    [SerializeField] private AnimationClip blockAnimation;
    [SerializeField, Min(0.01f)] private float attackAnimationSpeed = 1f;
    [SerializeField, Min(0f)] private float attackAnimationStrength = 1.25f;

    [Header("Hit colliders")]
    [Tooltip("Weapon colliders that deal damage while the attack hit window is active.")]
    [SerializeField] private HumanHitCollider[] hitColliders;
    [Tooltip("Weapon-specific hit windows. If set, these override YBotHumanModel attackHitWindows while this weapon is equipped.")]
    [SerializeField] private AttackHitWindow[] attackHitWindows =
    {
        new AttackHitWindow { enableAt = 0.12f, disableAt = 0.42f },
        new AttackHitWindow { enableAt = 0.12f, disableAt = 0.42f },
        new AttackHitWindow { enableAt = 0.08f, disableAt = 0.50f }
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

        if (attackHitWindows == null || attackHitWindows.Length == 0)
            return false;

        int index = Mathf.Abs(presentationIndex) % attackHitWindows.Length;
        AttackHitWindow window = attackHitWindows[index];
        enableAt = Mathf.Max(0f, window.enableAt);
        disableAt = Mathf.Max(enableAt, window.disableAt);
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

        if (attackAnimations == null || attackAnimations.Length == 0)
            return null;

        int index = Mathf.Abs(presentationIndex) % attackAnimations.Length;
        return attackAnimations[index];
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
