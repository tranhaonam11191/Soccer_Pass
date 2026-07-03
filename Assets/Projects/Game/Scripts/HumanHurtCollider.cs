using UnityEngine;

[DisallowMultipleComponent]
public sealed class HumanHurtCollider : MonoBehaviour
{
    [SerializeField] private HumanBehaviour owner;
    [SerializeField] private HitRegion region = HitRegion.Body;

    public HumanBehaviour Owner => owner;
    public HitRegion Region => region;

    public void Configure(HumanBehaviour newOwner, HitRegion newRegion)
    {
        owner = newOwner;
        region = newRegion;
        ConfigureCollider();
    }

    private void Reset()
    {
        owner = GetComponentInParent<HumanBehaviour>();
        ConfigureCollider();
    }

    private void Awake()
    {
        if (owner == null)
            owner = GetComponentInParent<HumanBehaviour>();

        ConfigureCollider();
    }

    public bool ReceiveHit(HumanHitCollider hitCollider)
    {
        if (hitCollider == null || owner == null)
            return false;

        return owner.ReceiveColliderHit(hitCollider.Owner, region);
    }

    private void ConfigureCollider()
    {
        Collider hurtCollider = GetComponent<Collider>();
        if (hurtCollider != null)
            hurtCollider.isTrigger = true;
    }
}
