using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class HumanHitCollider : MonoBehaviour
{
    [SerializeField] private HumanBehaviour owner;
    [SerializeField] private Collider hitCollider;

    private readonly HashSet<HumanBehaviour> resolvedTargets = new HashSet<HumanBehaviour>();
    private int activeAttackId;

    public HumanBehaviour Owner => owner;
    public bool IsActive { get; private set; }

    private void Reset()
    {
        owner = GetComponentInParent<HumanBehaviour>();
        hitCollider = GetComponent<Collider>();
        ConfigureCollider();
    }

    private void Awake()
    {
        if (owner == null)
            owner = GetComponentInParent<HumanBehaviour>();

        if (hitCollider == null)
            hitCollider = GetComponent<Collider>();

        ConfigureCollider();
        SetActive(false, 0);
    }

    private void OnDisable()
    {
        SetActive(false, activeAttackId);
    }

    public void SetActive(bool active, int attackId)
    {
        IsActive = active;
        activeAttackId = attackId;

        if (active)
            resolvedTargets.Clear();

        if (hitCollider != null)
            hitCollider.enabled = active;
    }

    private void OnTriggerEnter(Collider other)
    {
        TryHit(other);
    }

    private void OnTriggerStay(Collider other)
    {
        TryHit(other);
    }

    private void TryHit(Collider other)
    {
        if (!IsActive || owner == null || other == null)
            return;

        HumanHurtCollider hurtCollider = other.GetComponentInParent<HumanHurtCollider>();
        if (hurtCollider == null || hurtCollider.Owner == null || hurtCollider.Owner == owner)
            return;

        if (resolvedTargets.Contains(hurtCollider.Owner))
            return;

        if (!hurtCollider.ReceiveHit(this))
            return;

        resolvedTargets.Add(hurtCollider.Owner);
    }

    private void ConfigureCollider()
    {
        if (hitCollider != null)
            hitCollider.isTrigger = true;
    }
}
