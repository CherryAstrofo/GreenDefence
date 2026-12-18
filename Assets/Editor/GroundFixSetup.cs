#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Writes the gravity fix into the open scene so the Inspector shows the real value and
/// the setting survives a restart (the runtime bootstrap can only change it while playing).
///
/// Runs once after the editor compiles this file:
///   - Player gravity 0 -> -20;
///   - Player gets a FallRespawn component.
/// </summary>
[InitializeOnLoad]
internal static class GroundFixSetup
{
    private const string PrefKey = "CS423.GroundFixDone.";

    static GroundFixSetup()
    {
        EditorApplication.delayCall += RunOnce;
    }

    private static void RunOnce()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (BuildPipeline.isBuildingPlayer) return;

        string key = PrefKey + Application.dataPath;
        if (EditorPrefs.GetBool(key, false)) return;

        GameObject player = GameObject.Find("Player");
        if (player == null) return;

        FirstPersonController controller = player.GetComponent<FirstPersonController>();
        if (controller == null) return;

        bool changed = false;

        SerializedObject serialized = new SerializedObject(controller);
        SerializedProperty gravity = serialized.FindProperty("gravity");

        if (gravity != null && Mathf.Approximately(gravity.floatValue, 0f))
        {
            Undo.RecordObject(controller, "Restore Player Gravity");
            gravity.floatValue = -20f;
            serialized.ApplyModifiedProperties();
            changed = true;
            Debug.Log("[Ground] Player gravity changed from 0 to -20 in the scene.");
        }

        if (player.GetComponent<FallRespawn>() == null)
        {
            Undo.AddComponent<FallRespawn>(player);
            changed = true;
            Debug.Log("[Ground] Added FallRespawn to the Player.");
        }

        if (changed)
        {
            EditorUtility.SetDirty(controller);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(player.scene);
            Debug.Log("[Ground] Save the scene (Ctrl+S) to keep the gravity and respawn setup.");
        }

        EditorPrefs.SetBool(key, true);
    }
}
#endif
