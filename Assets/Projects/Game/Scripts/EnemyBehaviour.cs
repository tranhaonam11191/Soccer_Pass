using UnityEngine;

/// <summary>
/// Basic AI controller for a human-like enemy. It reuses every action, state,
/// movement rule, and animation hook provided by HumanBehaviour.
/// </summary>
public class EnemyBehaviour : HumanBehaviour
{
    public override HumanFaction Faction => HumanFaction.Enemy;

    [Header("Target")]
    [SerializeField] private HumanBehaviour target;
    [SerializeField] private EnemyManager manager;
    [SerializeField] private bool autoAcquirePlayer = true;
    [SerializeField, Min(0f)] private float engagementRange = 4f;
    [SerializeField, Min(0f)] private float turnSpeed = 540f;

    [Header("Decision loop")]
    [SerializeField] private bool behaviourEnabled = true;
    [SerializeField] private Vector2 decisionInterval = new Vector2(0.55f, 1.1f);
    [SerializeField] private Vector2 guardDuration = new Vector2(0.35f, 0.8f);

    [Header("Action weights")]
    [SerializeField, Min(0f)] private float attackWeight = 0.5f;
    [SerializeField, Min(0f)] private float guardWeight = 0.25f;
    [SerializeField, Min(0f)] private float sideStepWeight = 0.25f;

    public HumanBehaviour Target => target;
    public EnemyManager Manager => manager;
    public bool BehaviourEnabled => behaviourEnabled;

    private float nextDecisionAt;
    private float guardEndsAt;

    protected override void Awake()
    {
        base.Awake();

        if (target == null && autoAcquirePlayer)
            AcquireTarget();
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        if (manager == null)
            manager = FindAnyObjectByType<EnemyManager>();

        if (manager != null)
            manager.RegisterEnemy(this);

        ScheduleNextDecision();
    }

    protected override void OnDisable()
    {
        if (manager != null)
            manager.UnregisterEnemy(this);

        base.OnDisable();
    }

    protected override void Update()
    {
        base.Update();

        if (IsDead || !behaviourEnabled)
            return;

        if (target == null)
        {
            if (autoAcquirePlayer)
                AcquireTarget();

            if (target == null)
                return;
        }

        FaceTarget();

        if (CurrentState == HumanActionState.Guarding)
        {
            if (Time.time >= guardEndsAt)
            {
                SetGuard(false);
                ScheduleNextDecision();
            }

            return;
        }

        if (CurrentState != HumanActionState.Idle ||
            Time.time < nextDecisionAt ||
            !IsTargetInEngagementRange())
        {
            return;
        }

        ChooseNextAction();
        ScheduleNextDecision();
    }

    public void SetTarget(HumanBehaviour newTarget)
    {
        target = newTarget;
    }

    public bool TryManagedAttack()
    {
        if (manager != null)
            return manager.TryBeginAttack(this);

        return TryAttack();
    }

    public bool TryGuardFor(float duration)
    {
        if (!SetGuard(true))
            return false;

        guardEndsAt = Time.time + Mathf.Max(0.01f, duration);
        return true;
    }

    public void SetBehaviourEnabled(bool active)
    {
        behaviourEnabled = active;

        if (!active && CurrentState == HumanActionState.Guarding)
            SetGuard(false);

        if (active)
            ScheduleNextDecision();
    }

    protected virtual void AcquireTarget()
    {
        target = FindAnyObjectByType<PlayerController>();
    }

    protected virtual bool IsTargetInEngagementRange()
    {
        Vector3 offset = target.transform.position - transform.position;
        offset.y = 0f;
        return offset.sqrMagnitude <= engagementRange * engagementRange;
    }

    protected virtual void ChooseNextAction()
    {
        float totalWeight = attackWeight + guardWeight + sideStepWeight;
        if (totalWeight <= 0f)
            return;

        float roll = Random.value * totalWeight;

        if (roll < attackWeight)
        {
            TryManagedAttack();
            return;
        }

        roll -= attackWeight;
        if (roll < guardWeight)
        {
            TryGuardFor(RandomInRange(guardDuration));

            return;
        }

        LateralDirection direction = Random.value < 0.5f
            ? LateralDirection.Left
            : LateralDirection.Right;

        TrySideStep(direction);
    }

    protected override void OnActionCompleted(HumanActionState completedAction)
    {
        base.OnActionCompleted(completedAction);

        if (completedAction == HumanActionState.Attacking && manager != null)
            manager.NotifyAttackFinished(this);
    }

    internal void AssignManager(EnemyManager newManager)
    {
        manager = newManager;
    }

    internal void ClearManager(EnemyManager currentManager)
    {
        if (manager == currentManager)
            manager = null;
    }

    protected virtual void FaceTarget()
    {
        Vector3 direction = target.transform.position - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude <= 0.0001f)
            return;

        Quaternion desiredRotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(
            transform.rotation,
            desiredRotation,
            turnSpeed * Time.deltaTime);
    }

    protected override HumanBehaviour FindAttackTarget()
    {
        if (IsValidAttackTarget(target))
            return target;

        return base.FindAttackTarget();
    }

    private void ScheduleNextDecision()
    {
        nextDecisionAt = Time.time + RandomInRange(decisionInterval);
    }

    private static float RandomInRange(Vector2 range)
    {
        float minimum = Mathf.Max(0f, Mathf.Min(range.x, range.y));
        float maximum = Mathf.Max(minimum, Mathf.Max(range.x, range.y));
        return Random.Range(minimum, maximum);
    }
}
