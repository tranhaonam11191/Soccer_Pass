using UnityEngine;

public abstract class Weapon : MonoBehaviour
{
    [Header("Combat modifiers")]
    [SerializeField, Min(0)] private int attackDamageBonus = 1;
    [SerializeField, Min(0)] private int incomingDamageReduction;
    [SerializeField, Min(0)] private int guardedDamageReduction = 1;

    [Header("Animation profile")]
    [SerializeField, Min(0.01f)] private float attackAnimationSpeed = 1f;
    [SerializeField, Min(0f)] private float attackAnimationStrength = 1.25f;

    public int AttackDamageBonus => Mathf.Max(0, attackDamageBonus);
    public int IncomingDamageReduction => Mathf.Max(0, incomingDamageReduction);
    public int GuardedDamageReduction => Mathf.Max(0, guardedDamageReduction);
    public float AttackAnimationSpeed => Mathf.Max(0.01f, attackAnimationSpeed);
    public float AttackAnimationStrength => Mathf.Max(0f, attackAnimationStrength);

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

}
