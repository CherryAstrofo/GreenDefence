using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Repairs the two workarounds that were made when the ground had no usable collision:
/// gravity was set to 0 on the player, and nothing caught a fall outside the small meadow.
///
/// On every scene load this:
///   1. restores a normal gravity when the serialized value is still 0;
///   2. makes sure the player carries a <see cref="FallRespawn"/> safety net.
///
/// Both changes are visible at run time (Inspector values are not written back to the
/// scene), so the scene must still be saved once from the editor to keep them.
/// </summary>
public static class PlayerGroundBootstrap
{
    private const float DefaultGravity = -20f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;

        Setup();
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Setup();
    }

    private static void Setup()
    {
        FirstPersonController player = Object.FindAnyObjectByType<FirstPersonController>();
        if (player == null) return;

        // Gravity 0 was a workaround for falling through the world. With the house,
        // terrain and a fall-respawn in place, normal falling can be restored.
        if (Mathf.Approximately(player.Gravity, 0f))
        {
            player.Gravity = DefaultGravity;
            Debug.LogWarning("[Ground] Player gravity was 0 (workaround for missing ground). " +
                             "Restored to " + DefaultGravity + " m/s². " +
                             "Set a non-zero gravity in the Inspector to override this.");
        }

        FallRespawn respawn = player.GetComponent<FallRespawn>();
        if (respawn == null)
        {
            respawn = player.gameObject.AddComponent<FallRespawn>();
            Debug.Log("[Ground] Added FallRespawn to the player.");
        }

        if (!respawn.HasSpawn)
        {
            respawn.SetSpawn(player.transform.position, player.transform.rotation);
        }
    }
}
