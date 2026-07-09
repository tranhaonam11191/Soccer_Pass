using UnityEngine;

/// <summary>
/// Presentation contract for a human's replaceable visual model.
/// Combat logic talks only to this component, so procedural and Animator-driven
/// models can be swapped without changing HumanBehaviour.
/// </summary>
public abstract class HumanModel : MonoBehaviour
{
    public virtual void SetWeapon(Weapon weapon) { }
    public abstract void PlayAttack();
    public virtual void PlayAttack(int comboStep) => PlayAttack();
    public virtual void PlayHit() { }
    public virtual void PlayHit(HitRegion region) => PlayHit();
    public virtual void PlayBlock() { }
    public virtual void PlayKnockDown() { }
    public virtual void PlayStandUp() { }
    public abstract void PlayDeath();
    public abstract void ResetPresentation();
    public virtual bool IsPlayingHitReaction => false;
    public virtual bool IsPlayingBlockReaction => false;

    public virtual void SetGuard(bool active) { }
    public virtual void SetMoving(bool active) { }
    public virtual void PlaySideStep(LateralDirection direction) { }
    public virtual void PlayDodge(LateralDirection direction) { }
}
