using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Makes sure the first-person player has a visible body (and therefore a shadow).
///
/// The body model itself is instantiated by <see cref="PlayerBody"/> at run time from the
/// imported character, so the scene needs no extra objects or saved prefab. This bootstrap
/// only adds the missing component; if the component was already baked into the scene, its
/// Inspector values win and nothing is changed here.
/// </summary>
public static class PlayerBodyBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;

        EnsureBody();
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureBody();
    }

    private static void EnsureBody()
    {
        FirstPersonController player = Object.FindAnyObjectByType<FirstPersonController>();
        if (player == null) return;

        if (player.GetComponent<PlayerBody>() != null) return;

        player.gameObject.AddComponent<PlayerBody>();
        Debug.Log("[Body] Player had no body component; added one (imported model + shadow).");
    }
}
