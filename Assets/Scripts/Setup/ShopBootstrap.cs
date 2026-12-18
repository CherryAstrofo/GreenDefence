using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Zero-setup glue for the shelf shop, in the same spirit as <see cref="ShovelBootstrap"/>.
///
/// The only component that must exist at run time is <see cref="PlayerCarryItem"/> on the
/// Player; the shelf stands are scene objects the author places. Adding the component
/// here keeps the purchase code from mutating the player during an interaction.
/// </summary>
public static class ShopBootstrap
{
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
        FirstPersonController controller = Object.FindAnyObjectByType<FirstPersonController>();
        if (controller == null) return;

        GameObject player = controller.gameObject;

        Camera camera = controller.GetComponentInChildren<Camera>();
        if (camera == null) camera = Camera.main;

        // The seed bar lives on the Player in this project, but fall back to a scene
        // search so a different setup still gets its item slot.
        PlantSelectionUI hotbar = player.GetComponent<PlantSelectionUI>();
        if (hotbar == null) hotbar = Object.FindAnyObjectByType<PlantSelectionUI>();

        PlayerCarryItem carry = player.GetComponent<PlayerCarryItem>();
        if (carry == null) carry = player.AddComponent<PlayerCarryItem>();

        carry.Configure(camera, hotbar);
    }
}
