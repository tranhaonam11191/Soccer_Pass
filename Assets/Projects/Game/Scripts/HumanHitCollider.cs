using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class HumanHitCollider : MonoBehaviour
{
    private const QueryTriggerInteraction HitQueryTriggerInteraction = QueryTriggerInteraction.Collide;

    [SerializeField] private HumanBehaviour owner;
    [SerializeField] private Collider hitCollider;
    [SerializeField] private Rigidbody hitRigidbody;

    private readonly HashSet<HumanBehaviour> resolvedTargets = new HashSet<HumanBehaviour>();
    private int activeAttackId;
    private bool scriptActive;
    private bool animationDrivenActive;
    private bool colliderWasEnabled;

    public HumanBehaviour Owner => owner;
    public bool IsActive => scriptActive || animationDrivenActive;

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

        if (!IsActive && hitCollider != null)
            hitCollider.enabled = false;
    }

    private void OnDisable()
    {
        SetActive(false, activeAttackId);
    }

    private void Update()
    {
        RefreshAnimationDrivenActive();
        TryHitCurrentOverlaps();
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

        scriptActive = active;
        animationDrivenActive = false;
        activeAttackId = attackId;

        if (active)
            resolvedTargets.Clear();

        if (hitCollider != null)
            hitCollider.enabled = active;

        if (active)
            TryHitCurrentOverlaps();
    }

    public void ConfigureOwner(HumanBehaviour newOwner)
    {
        ConfigureOwner(newOwner, false);
    }

    public void ConfigureOwner(HumanBehaviour newOwner, bool createRigidbody)
    {
        owner = newOwner;

        if (hitCollider == null)
            hitCollider = GetComponent<Collider>();

        ConfigureCollider(createRigidbody);

        if (!IsActive && hitCollider != null)
            hitCollider.enabled = false;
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
        RefreshAnimationDrivenActive();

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

        Debug.Log("hitCollider: " + transform.name + "hurtCollider: " + hurtCollider.name);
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

    private void RefreshAnimationDrivenActive()
    {
        if (scriptActive)
        {
            animationDrivenActive = false;
            colliderWasEnabled = hitCollider != null && hitCollider.enabled;
            return;
        }

        if (owner == null)
            owner = GetComponentInParent<HumanBehaviour>(true);

        if (hitCollider == null)
            hitCollider = GetComponent<Collider>();

        bool colliderEnabled = hitCollider != null && hitCollider.enabled;
        bool isWeaponCollider = GetComponentInParent<Weapon>() != null;
        bool shouldBeActive =
            colliderEnabled &&
            owner != null &&
            owner.CurrentState == HumanActionState.Attacking &&
            (!owner.HasWeapon || isWeaponCollider);

        if (shouldBeActive && (!animationDrivenActive || !colliderWasEnabled))
            resolvedTargets.Clear();

        animationDrivenActive = shouldBeActive;
        colliderWasEnabled = colliderEnabled;

        if (!animationDrivenActive)
            return;

        ConfigureCollider(true);
    }

    private void TryHitCurrentOverlaps()
    {
        if (!IsActive || hitCollider == null || !hitCollider.enabled)
            return;

        Physics.SyncTransforms();

        Bounds bounds = hitCollider.bounds;
        if (bounds.extents.sqrMagnitude <= 0.0001f)
            return;

        Collider[] overlaps = Physics.OverlapBox(
            bounds.center,
            bounds.extents,
            Quaternion.identity,
            Physics.DefaultRaycastLayers,
            HitQueryTriggerInteraction);

        for (int i = 0; i < overlaps.Length; i++)
        {
            Collider overlap = overlaps[i];
            if (overlap == null || overlap == hitCollider)
                continue;

            TryHit(overlap);
        }
    }
}
