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
    private Vector3 smoothedPlayerPosition;
    private Quaternion smoothedPlayerRotation;
    private bool offsetInitialized;
    private bool followStateInitialized;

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

        InitializeFollowState();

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
        Vector3 cameraPosition = smoothedPlayerPosition + smoothedPlayerRotation * scaledOffset;
        Quaternion cameraRotation = smoothedPlayerRotation * rotationOffset;
        transform.SetPositionAndRotation(cameraPosition, cameraRotation);
    }

    public void SetPlayer(PlayerController newPlayer, bool recaptureOffset = false)
    {
        player = newPlayer;
        followVelocity = Vector3.zero;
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

    private void OnDisable()
    {
        followVelocity = Vector3.zero;
        followStateInitialized = false;
    }
}
