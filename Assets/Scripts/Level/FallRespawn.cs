using UnityEngine;

/// <summary>
/// Safety net for levels whose walkable ground does not cover the whole scene.
///
/// The meadow in SampleScene is only 10 x 10 m, and the house/roof sit at its edge, so a
/// player who steps off the roof can end up outside every collider. This component watches
/// the player's height and, once they fall below <see cref="fallLimitY"/>, puts them back on
/// the spawn point (snapped to the ground when possible) instead of falling forever.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-40)]
public class FallRespawn : MonoBehaviour
{
    [Header("Respawn")]
    [Tooltip("Falling below this world Y triggers a respawn.")]
    [SerializeField] private float fallLimitY = -10f;

    [Tooltip("Optional marker used as the respawn point. Empty = the player's start position.")]
    [SerializeField] private Transform respawnPoint;

    [Tooltip("When on, the respawn point is snapped down onto the first collider below it.")]
    [SerializeField] private bool snapToGround = true;

    [Tooltip("How far down to look for ground under the respawn point.")]
    [SerializeField] private float groundProbeHeight = 60f;

    private FirstPersonController player;
    private CharacterController controller;

    private Vector3 spawnPosition;
    private Quaternion spawnRotation;
    private bool hasSpawn;
    private bool respawning;
    private bool warnedNoGround;

    public float FallLimitY
    {
        get => fallLimitY;
        set => fallLimitY = value;
    }

    public bool HasSpawn => hasSpawn;

    private void Awake()
    {
        player = GetComponent<FirstPersonController>();
        controller = GetComponent<CharacterController>();

        if (respawnPoint != null)
        {
            SetSpawn(respawnPoint.position, respawnPoint.rotation);
        }
        else
        {
            SetSpawn(transform.position, transform.rotation);
        }
    }

    /// <summary>Overrides where the player is returned to. Used after a scene transition.</summary>
    public void SetSpawn(Vector3 position, Quaternion rotation)
    {
        spawnPosition = position;
        spawnRotation = rotation;
        hasSpawn = true;
    }

    private void Update()
    {
        if (!hasSpawn || respawning) return;
        if (transform.position.y >= fallLimitY) return;

        Respawn();
    }

    /// <summary>Teleports the player back to the spawn point, keeping the CharacterController in sync.</summary>
    public void Respawn()
    {
        if (!hasSpawn || respawning) return;
        respawning = true;

        // Stop the controller before moving it: a disabled CharacterController does not
        // resolve collisions or fight the teleport.
        if (player != null) player.SetMovementLocked(true);
        if (controller != null) controller.enabled = false;

        Vector3 target = spawnPosition;

        if (snapToGround)
        {
            Ray ray = new Ray(spawnPosition + Vector3.up * 2f, Vector3.down);

            if (Physics.Raycast(ray, out RaycastHit hit, groundProbeHeight,
                                ~0, QueryTriggerInteraction.Ignore))
            {
                float feetOffset = controller != null
                    ? controller.center.y - controller.height * 0.5f
                    : 0f;

                // Feet just above the hit point.
                target.y = hit.point.y - feetOffset + 0.05f;
            }
            else if (!warnedNoGround)
            {
                warnedNoGround = true;
                Debug.LogWarning("[FallRespawn] No ground under the respawn point. " +
                                 "Add a collider to the terrain or move the spawn point.", this);
            }
        }

        transform.SetPositionAndRotation(target, spawnRotation);

        if (controller != null) controller.enabled = true;
        if (player != null)
        {
            player.ResetVerticalVelocity();
            player.SetMovementLocked(false);
        }

        respawning = false;
        Debug.Log("[FallRespawn] Fell below Y=" + fallLimitY.ToString("F1") +
                  " and was returned to the spawn point.", this);
    }
}
