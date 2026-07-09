using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Keeps the camera at its initial position and rotation offsets from the player.
/// Continuous tracking is updated in LateUpdate to follow after player movement.
/// </summary>
public sealed class PlayerCameraFollow : MonoBehaviour
{
    [SerializeField] private PlayerController player;
    [SerializeField] private EnemyManager enemyManager;
    [SerializeField, Min(0f)] private float smoothTime = 0.15f;
    [SerializeField, Min(0f)] private float rotationSmoothTime = 0.15f;
    [SerializeField] private bool useCinemachineLockOn = true;
    [SerializeField] private Vector3 lockOnFollowTargetLocalOffset = new Vector3(0f, 1f, 0f);
    [SerializeField] private Vector3 enemyFocusOffset = new Vector3(0f, 1f, 0f);
    [SerializeField, Min(0f)] private float lockOnAimDamping = 0.15f;
    [SerializeField, Min(0f)] private float lockOnTargetSmoothTime = 0.25f;
    [SerializeField, Min(0f)] private float lockOnRotationSmoothTime = 0.18f;
    [SerializeField] private string lockOnCameraName = "Follow with Lock On Enemy";
    [SerializeField] private Vector3 localPositionOffset;
    [SerializeField] private Quaternion rotationOffset = Quaternion.identity;
    [SerializeField] private bool captureInitialOffset = true;

    public PlayerController Player => player;
    public Vector3 LocalPositionOffset => localPositionOffset;
    public Quaternion RotationOffset => rotationOffset;

    private Vector3 followVelocity;
    private Vector3 directFollowTransitionVelocity;
    private Vector3 smoothedPlayerPosition;
    private Quaternion smoothedPlayerRotation;
    private Camera unityCamera;
    private CinemachineBrain cinemachineBrain;
    private CinemachineCamera lockOnCamera;
    private CinemachineFollow lockOnFollow;
    private CinemachineRotationComposer lockOnAim;
    private Transform lockOnFollowTarget;
    private Transform lockOnLookTarget;
    private Vector3 lockOnLookTargetVelocity;
    private EnemyBehaviour currentLockOnEnemy;
    private bool offsetInitialized;
    private bool followStateInitialized;
    private bool lockOnRigInitialized;
    private bool cinemachineLockOnActive;
    private bool lockOnLookTargetInitialized;
    private bool directFollowTransitionActive;

    private void Awake()
    {
        AcquirePlayer();
        AcquireEnemyManager();
        InitializeOffset();
    }

    private void LateUpdate()
    {
        if (player == null)
        {
            AcquirePlayer();
            InitializeOffset();
        }

        if (enemyManager == null)
            AcquireEnemyManager();

        if (player == null)
            return;

        InitializeFollowState();
        EnemyBehaviour currentEnemy = ResolveCurrentEnemy();
        if (UpdateCinemachineLockOn(currentEnemy))
            return;

        smoothedPlayerPosition = smoothTime <= 0f
            ? player.transform.position
            : Vector3.SmoothDamp(
                smoothedPlayerPosition,
                player.transform.position,
                ref followVelocity,
                smoothTime);

        if (rotationSmoothTime <= 0f)
        {
            smoothedPlayerRotation = player.transform.rotation;
        }
        else
        {
            float rotationBlend = 1f - Mathf.Exp(-Time.deltaTime / rotationSmoothTime);
            smoothedPlayerRotation = Quaternion.Slerp(
                smoothedPlayerRotation,
                player.transform.rotation,
                rotationBlend);
        }

        Vector3 scaledOffset = Vector3.Scale(localPositionOffset, player.transform.lossyScale);
        Quaternion cameraRotation = smoothedPlayerRotation * rotationOffset;
        Vector3 baseCameraPosition = smoothedPlayerPosition + smoothedPlayerRotation * scaledOffset;
        transform.SetPositionAndRotation(
            GetDirectFollowPosition(baseCameraPosition),
            GetDirectFollowRotation(cameraRotation));
    }

    public void SetPlayer(PlayerController newPlayer, bool recaptureOffset = false)
    {
        ResetCinemachineRig();
        player = newPlayer;
        followVelocity = Vector3.zero;
        directFollowTransitionVelocity = Vector3.zero;
        directFollowTransitionActive = false;
        followStateInitialized = false;

        if (recaptureOffset)
            offsetInitialized = false;

        InitializeOffset();
    }

    private void AcquirePlayer()
    {
        if (player == null)
            player = FindAnyObjectByType<PlayerController>();
    }

    private void AcquireEnemyManager()
    {
        if (enemyManager == null)
            enemyManager = FindAnyObjectByType<EnemyManager>();
    }

    private void InitializeOffset()
    {
        if (player == null || offsetInitialized)
            return;

        if (captureInitialOffset)
        {
            localPositionOffset = player.transform.InverseTransformPoint(transform.position);
            rotationOffset = Quaternion.Inverse(player.transform.rotation) * transform.rotation;
        }

        offsetInitialized = true;
        InitializeFollowState();
    }

    private void InitializeFollowState()
    {
        if (player == null || followStateInitialized)
            return;

        smoothedPlayerPosition = player.transform.position;
        smoothedPlayerRotation = player.transform.rotation;
        followVelocity = Vector3.zero;
        followStateInitialized = true;
    }

    private bool UpdateCinemachineLockOn(EnemyBehaviour currentEnemy)
    {
        if (!useCinemachineLockOn || currentEnemy == null)
        {
            SetCinemachineLockOnActive(false);
            return false;
        }

        EnsureCinemachineRig();
        if (!lockOnRigInitialized)
            return false;

        UpdateLockOnLookTarget(currentEnemy);
        UpdateLockOnFollowTarget();
        lockOnCamera.Follow = lockOnFollowTarget;
        lockOnCamera.LookAt = lockOnLookTarget;
        lockOnAim.TargetOffset = Vector3.zero;

        currentLockOnEnemy = currentEnemy;
        SetCinemachineLockOnActive(true);
        return true;
    }

    private void EnsureCinemachineRig()
    {
        if (lockOnRigInitialized || player == null)
            return;

        unityCamera = unityCamera != null ? unityCamera : GetComponent<Camera>();
        if (unityCamera == null)
            return;

        cinemachineBrain = GetComponent<CinemachineBrain>();
        if (cinemachineBrain == null)
            cinemachineBrain = gameObject.AddComponent<CinemachineBrain>();

        cinemachineBrain.enabled = false;

        GameObject followTargetObject = new GameObject("LockOnFollowTarget");
        followTargetObject.transform.SetParent(player.transform, false);
        lockOnFollowTarget = followTargetObject.transform;
        lockOnFollowTarget.localPosition = lockOnFollowTargetLocalOffset;
        lockOnFollowTarget.localRotation = Quaternion.identity;

        GameObject lookTargetObject = new GameObject("LockOnLookTarget");
        lockOnLookTarget = lookTargetObject.transform;
        lockOnLookTarget.position = lockOnFollowTarget.position + transform.forward;

        GameObject cameraObject = new GameObject(lockOnCameraName);
        lockOnCamera = cameraObject.AddComponent<CinemachineCamera>();
        lockOnCamera.Lens.FieldOfView = unityCamera.fieldOfView;
        lockOnCamera.Lens.NearClipPlane = unityCamera.nearClipPlane;
        lockOnCamera.Lens.FarClipPlane = unityCamera.farClipPlane;
        lockOnCamera.BlendHint = CinemachineCore.BlendHints.InheritPosition;

        lockOnFollow = cameraObject.AddComponent<CinemachineFollow>();
        lockOnFollow.FollowOffset = lockOnFollowTarget.InverseTransformPoint(transform.position);

        lockOnAim = cameraObject.AddComponent<CinemachineRotationComposer>();
        lockOnAim.CenterOnActivate = true;
        lockOnAim.Damping = Vector2.one * lockOnAimDamping;
        ScreenComposerSettings composition = lockOnAim.Composition;
        composition.ScreenPosition = Vector2.zero;
        composition.DeadZone.Enabled = false;
        composition.HardLimits.Enabled = false;
        lockOnAim.Composition = composition;

        lockOnCamera.enabled = false;
        lockOnRigInitialized = true;
    }

    private void UpdateLockOnLookTarget(EnemyBehaviour currentEnemy)
    {
        Vector3 targetPosition = currentEnemy.transform.position + enemyFocusOffset;

        if (!lockOnLookTargetInitialized)
        {
            lockOnLookTarget.position = GetCameraForwardLookPosition();
            lockOnLookTargetVelocity = Vector3.zero;
            lockOnLookTargetInitialized = true;
        }

        if (lockOnTargetSmoothTime <= 0f)
        {
            lockOnLookTarget.position = targetPosition;
            lockOnLookTargetVelocity = Vector3.zero;
            return;
        }

        lockOnLookTarget.position = Vector3.SmoothDamp(
            lockOnLookTarget.position,
            targetPosition,
            ref lockOnLookTargetVelocity,
            lockOnTargetSmoothTime);
    }

    private Vector3 GetCameraForwardLookPosition()
    {
        Vector3 forward = transform.forward;
        if (forward.sqrMagnitude <= 0.0001f)
            forward = player != null ? player.transform.forward : Vector3.forward;

        return transform.position + forward.normalized * Mathf.Max(1f, localPositionOffset.magnitude);
    }

    private void UpdateLockOnFollowTarget()
    {
        lockOnFollowTarget.localPosition = lockOnFollowTargetLocalOffset;

        Vector3 direction = lockOnLookTarget.position - lockOnFollowTarget.position;
        direction.y = 0f;

        if (direction.sqrMagnitude <= 0.0001f)
        {
            SetLockOnFollowTargetRotation(player.transform.rotation);
            return;
        }

        SetLockOnFollowTargetRotation(Quaternion.LookRotation(direction.normalized, Vector3.up));
    }

    private void SetLockOnFollowTargetRotation(Quaternion targetRotation)
    {
        if (!cinemachineLockOnActive || lockOnRotationSmoothTime <= 0f)
        {
            lockOnFollowTarget.rotation = targetRotation;
            return;
        }

        float rotationBlend = 1f - Mathf.Exp(-Time.deltaTime / lockOnRotationSmoothTime);
        lockOnFollowTarget.rotation = Quaternion.Slerp(
            lockOnFollowTarget.rotation,
            targetRotation,
            rotationBlend);
    }

    private void SetCinemachineLockOnActive(bool active)
    {
        if (cinemachineBrain != null)
            cinemachineBrain.enabled = active;

        if (lockOnCamera != null)
            lockOnCamera.enabled = active;

        if (cinemachineLockOnActive && !active)
        {
            if (player != null)
            {
                smoothedPlayerPosition = player.transform.position;
                smoothedPlayerRotation = player.transform.rotation;
                followVelocity = Vector3.zero;
                followStateInitialized = true;
            }

            directFollowTransitionActive = true;
            directFollowTransitionVelocity = Vector3.zero;
            currentLockOnEnemy = null;
            lockOnLookTargetInitialized = false;
            lockOnLookTargetVelocity = Vector3.zero;
        }

        cinemachineLockOnActive = active;
    }

    private Vector3 GetDirectFollowPosition(Vector3 targetPosition)
    {
        if (!directFollowTransitionActive)
            return targetPosition;

        if (smoothTime <= 0f)
        {
            directFollowTransitionActive = false;
            directFollowTransitionVelocity = Vector3.zero;
            return targetPosition;
        }

        Vector3 cameraPosition = Vector3.SmoothDamp(
            transform.position,
            targetPosition,
            ref directFollowTransitionVelocity,
            smoothTime);

        if ((cameraPosition - targetPosition).sqrMagnitude <= 0.0001f)
        {
            directFollowTransitionActive = false;
            directFollowTransitionVelocity = Vector3.zero;
        }

        return cameraPosition;
    }

    private Quaternion GetDirectFollowRotation(Quaternion targetRotation)
    {
        if (!directFollowTransitionActive || rotationSmoothTime <= 0f)
            return targetRotation;

        float rotationBlend = 1f - Mathf.Exp(-Time.deltaTime / rotationSmoothTime);
        Quaternion cameraRotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationBlend);

        if (Quaternion.Angle(cameraRotation, targetRotation) <= 0.1f)
            return targetRotation;

        return cameraRotation;
    }

    private void ResetCinemachineRig()
    {
        SetCinemachineLockOnActive(false);

        if (lockOnCamera != null)
            Destroy(lockOnCamera.gameObject);

        if (lockOnFollowTarget != null)
            Destroy(lockOnFollowTarget.gameObject);

        if (lockOnLookTarget != null)
            Destroy(lockOnLookTarget.gameObject);

        lockOnCamera = null;
        lockOnFollow = null;
        lockOnAim = null;
        lockOnFollowTarget = null;
        lockOnLookTarget = null;
        lockOnLookTargetVelocity = Vector3.zero;
        directFollowTransitionVelocity = Vector3.zero;
        currentLockOnEnemy = null;
        lockOnRigInitialized = false;
        lockOnLookTargetInitialized = false;
        directFollowTransitionActive = false;
    }

    private EnemyBehaviour ResolveCurrentEnemy()
    {
        if (enemyManager != null && enemyManager.ActiveEnemy != null)
            return enemyManager.ActiveEnemy;

        HumanBehaviour combatTarget = player != null ? player.CombatTarget : null;
        return combatTarget as EnemyBehaviour;
    }

    private void OnDisable()
    {
        followVelocity = Vector3.zero;
        SetCinemachineLockOnActive(false);
        directFollowTransitionVelocity = Vector3.zero;
        directFollowTransitionActive = false;
        followStateInitialized = false;
    }
}
