using UnityEngine;

/// <summary>
/// Basic AI controller for a human-like enemy. It reuses every action, state,
/// movement rule, and animation hook provided by HumanBehaviour.
/// </summary>
public class EnemyBehaviour : HumanBehaviour
{
    [Header("Target")]
    [SerializeField] private HumanBehaviour target;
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
        ScheduleNextDecision();
    }

    protected override void Update()
    {
        base.Update();

        if (!behaviourEnabled)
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
            TryAttack();
            return;
        }

        roll -= attackWeight;
        if (roll < guardWeight)
        {
            if (SetGuard(true))
                guardEndsAt = Time.time + RandomInRange(guardDuration);

            return;
        }

        LateralDirection direction = Random.value < 0.5f
            ? LateralDirection.Left
            : LateralDirection.Right;

        TrySideStep(direction);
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
