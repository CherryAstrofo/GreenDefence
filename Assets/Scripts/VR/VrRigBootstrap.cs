using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Entry point for the VR runtime. A hidden, persistent "[VR Runtime]" object is
/// created once when the first scene loads; from then on it survives scene
/// reloads (restarting a run reloads the scene) and re-applies the headset setup
/// to the new camera.
/// </summary>
public static class VrRigBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (Object.FindAnyObjectByType<VrRuntime>() != null) return;

        GameObject host = new GameObject("[VR Runtime]");
        Object.DontDestroyOnLoad(host);
        host.AddComponent<VrRuntime>();
    }
}