using UnityEditor;
using UnityEngine;

/// <summary>
/// Adds the <see cref="GameState"/> object to the scene so its starting values (sunlight,
/// coins, health) can be edited in the Inspector. Without it the game still runs: GameState
/// creates itself at run time with the script defaults, but then there is nothing to tune.
/// </summary>
public static class GameStateSetupTool
{
    [MenuItem("CS423/游戏状态/创建 GameState（设置初始阳光和金币）")]
    private static void CreateGameState()
    {
        GameState existing = Object.FindAnyObjectByType<GameState>();
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            EditorGUIUtility.PingObject(existing.gameObject);
            Debug.Log("[GameState] Already in the scene; select it and edit Starting Values.", existing);
            return;
        }

        GameObject host = new GameObject("Game State");
        Undo.RegisterCreatedObjectUndo(host, "Create Game State");
        Undo.AddComponent<GameState>(host);

        Selection.activeGameObject = host;
        EditorGUIUtility.PingObject(host);
        MarkSceneDirty();

        Debug.Log("[GameState] Created. Set Starting Sunlight / Starting Coins in the Inspector.");
    }

    [MenuItem("CS423/游戏状态/选中场景中的 GameState")]
    private static void SelectGameState()
    {
        GameState existing = Object.FindAnyObjectByType<GameState>();
        if (existing == null)
        {
            Debug.LogWarning("[GameState] No GameState in this scene. Use the create menu first.");
            return;
        }

        Selection.activeGameObject = existing.gameObject;
        EditorGUIUtility.PingObject(existing.gameObject);
    }

    private static void MarkSceneDirty()
    {
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
            UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
    }
}
