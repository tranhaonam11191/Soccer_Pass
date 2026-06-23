using UnityEngine;

/// <summary>
/// Keeps the camera at its initial position and rotation offsets from the player.
/// Continuous tracking is updated in LateUpdate to follow after player movement.
/// </summary>
public sealed class PlayerCameraFollow : MonoBehaviour
{
    [SerializeField] private PlayerController player;
    [SerializeField, Min(0f)] private float smoothTime = 0.15f;
    [SerializeField, Min(0f)] private float rotationSmoothTime = 0.15f;
    [SerializeField] private Vector3 localPositionOffset;
    [SerializeField] private Quaternion rotationOffset = Quaternion.identity;
    [SerializeField] private bool captureInitialOffset = true;

    public PlayerController Player => player;
    public Vector3 LocalPositionOffset => localPositionOffset;
    public Quaternion RotationOffset => rotationOffset;

    private Vector3 followVelocity;
    private bool offsetInitialized;

    private void Awake()
    {
        AcquirePlayer();
        InitializeOffset();
    }

    private void LateUpdate()
    {
        if (player == null)
        {
            AcquirePlayer();
            InitializeOffset();
        }

        if (player == null)
            return;

        Vector3 targetPosition = player.transform.TransformPoint(localPositionOffset);
        Quaternion targetRotation = player.transform.rotation * rotationOffset;

        transform.position = smoothTime <= 0f
            ? targetPosition
            : Vector3.SmoothDamp(
                transform.position,
                targetPosition,
                ref followVelocity,
                smoothTime);

        if (rotationSmoothTime <= 0f)
        {
            transform.rotation = targetRotation;
        }
        else
        {
            float rotationBlend = 1f - Mathf.Exp(-Time.deltaTime / rotationSmoothTime);
            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                targetRotation,
                rotationBlend);
        }
    }

    public void SetPlayer(PlayerController newPlayer, bool recaptureOffset = false)
    {
        player = newPlayer;
        followVelocity = Vector3.zero;

        if (recaptureOffset)
            offsetInitialized = false;

        InitializeOffset();
    }

    private void AcquirePlayer()
    {
        if (player == null)
            player = FindAnyObjectByType<PlayerController>();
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
    }

    private void OnDisable()
    {
        followVelocity = Vector3.zero;
    }
}
