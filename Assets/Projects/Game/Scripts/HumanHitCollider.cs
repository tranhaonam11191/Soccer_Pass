using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class HumanHitCollider : MonoBehaviour
{
    [SerializeField] private HumanBehaviour owner;
    [SerializeField] private Collider hitCollider;
    [SerializeField] private Rigidbody hitRigidbody;

    private readonly HashSet<HumanBehaviour> resolvedTargets = new HashSet<HumanBehaviour>();
    private int activeAttackId;

    public HumanBehaviour Owner => owner;
    public bool IsActive { get; private set; }

    private void Reset()
    {
        owner = GetComponentInParent<HumanBehaviour>(true);
        hitCollider = GetComponent<Collider>();
        hitRigidbody = GetComponent<Rigidbody>();
        ConfigureCollider(false);
    }

    private void Awake()
    {
        if (owner == null)
            owner = GetComponentInParent<HumanBehaviour>(true);

        if (hitCollider == null)
            hitCollider = GetComponent<Collider>();

        ConfigureCollider(false);
    }

    private void OnDisable()
    {
        SetActive(false, activeAttackId);
    }

    public void SetActive(bool active, int attackId)
    {
        if (owner == null)
            owner = GetComponentInParent<HumanBehaviour>(true);

        if (hitCollider == null)
            hitCollider = GetComponent<Collider>();

        if (hitRigidbody == null)
            hitRigidbody = GetComponent<Rigidbody>();

        ConfigureCollider(true);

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
        if (!IsActive || other == null)
            return;

        if (owner == null)
            owner = GetComponentInParent<HumanBehaviour>(true);

        if (owner == null)
            return;

        HumanHurtCollider hurtCollider = other.GetComponentInParent<HumanHurtCollider>();
        if (hurtCollider == null)
            return;

        HumanBehaviour hurtOwner = hurtCollider.Owner;
        if (hurtOwner == null || hurtOwner == owner)
            return;

        if (resolvedTargets.Contains(hurtOwner))
            return;

        if (!hurtCollider.ReceiveHit(this))
            return;

        PlayHitEffect(other);
        resolvedTargets.Add(hurtOwner);
    }

    private void PlayHitEffect(Collider hurtCollider)
    {
        Vector3 hurtCenter = hurtCollider.bounds.center;
        Vector3 hitPoint = hitCollider != null
            ? hitCollider.ClosestPoint(hurtCenter)
            : transform.position;
        Vector3 hurtPoint = hurtCollider.ClosestPoint(hitPoint);
        Vector3 position = (hitPoint + hurtPoint) * 0.5f;

        Vector3 direction = hurtPoint - hitPoint;
        direction.y = 0f;
        if (direction.sqrMagnitude <= 0.0001f && owner != null)
        {
            direction = hurtCollider.transform.position - owner.transform.position;
            direction.y = 0f;
        }

        Quaternion rotation = direction.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(direction.normalized, Vector3.up)
            : transform.rotation;

        VfxManager.Instance.PlayHit(position, rotation);
    }

    private void ConfigureCollider(bool createRigidbody)
    {
        if (hitCollider != null)
            hitCollider.isTrigger = true;

        if (hitRigidbody == null)
            hitRigidbody = GetComponent<Rigidbody>();

        if (hitRigidbody == null && createRigidbody)
            hitRigidbody = gameObject.AddComponent<Rigidbody>();

        if (hitRigidbody == null)
            return;

        hitRigidbody.isKinematic = true;
        hitRigidbody.useGravity = false;
        hitRigidbody.detectCollisions = true;
    }
}
