using UnityEditor;
using UnityEngine;

/// <summary>
/// Authoring helpers for the player's body.
///
/// The body works without this tool: <see cref="PlayerBodyBootstrap"/> adds the component at
/// run time. These menu items exist so the component can also be baked into the scene, which
/// makes the model, fit and visibility mode editable in the Inspector without entering Play
/// mode.
/// </summary>
public static class PlayerBodySetupTool
{
    [MenuItem("CS423/玩家/给玩家添加身体模型")]
    private static void AddBody()
    {
        FirstPersonController player = Object.FindAnyObjectByType<FirstPersonController>();
        if (player == null)
        {
            Debug.LogWarning("[Body] No FirstPersonController in the open scene.");
            return;
        }

        if (player.GetComponent<PlayerBody>() != null)
        {
            Selection.activeGameObject = player.gameObject;
            Debug.Log("[Body] The player already has a PlayerBody component.");
            return;
        }

        Undo.AddComponent<PlayerBody>(player.gameObject);
        Selection.activeGameObject = player.gameObject;
        Debug.Log("[Body] PlayerBody added. Model, fit and visibility are editable now; save the scene to keep it.");
    }

    [MenuItem("CS423/玩家/身体模型切换为仅阴影")]
    private static void SwitchToShadowOnly()
    {
        PlayerBody body = Object.FindAnyObjectByType<PlayerBody>();
        if (body == null)
        {
            Debug.LogWarning("[Body] No PlayerBody in the open scene. Run 'CS423/玩家/给玩家添加身体模型' first.");
            return;
        }

        Undo.RecordObject(body, "Body: shadow only");
        body.SetMode(PlayerBody.BodyMode.ShadowOnly);
        EditorUtility.SetDirty(body);
        Debug.Log("[Body] The body is now shadow-only: no geometry in the camera, the shadow stays.");
    }

    [MenuItem("CS423/玩家/身体模型恢复为可见身体")]
    private static void SwitchToVisibleBody()
    {
        PlayerBody body = Object.FindAnyObjectByType<PlayerBody>();
        if (body == null)
        {
            Debug.LogWarning("[Body] No PlayerBody in the open scene. Run 'CS423/玩家/给玩家添加身体模型' first.");
            return;
        }

        Undo.RecordObject(body, "Body: visible");
        body.SetMode(PlayerBody.BodyMode.FirstPersonSplit);
        EditorUtility.SetDirty(body);
        Debug.Log("[Body] The body is visible again; the head is collapsed so it never clips the camera, " +
                  "and a twin copy keeps the full silhouette in the shadow.");
    }

    [MenuItem("CS423/玩家/身体模型显示完整模型（含头部）")]
    private static void SwitchToFullModel()
    {
        PlayerBody body = Object.FindAnyObjectByType<PlayerBody>();
        if (body == null)
        {
            Debug.LogWarning("[Body] No PlayerBody in the open scene. Run 'CS423/玩家/给玩家添加身体模型' first.");
            return;
        }

        Undo.RecordObject(body, "Body: full model");
        body.SetMode(PlayerBody.BodyMode.FullModel);
        EditorUtility.SetDirty(body);
        Debug.LogWarning("[Body] FullModel draws the head too, so the camera will clip through it. " +
                         "Use it only for screenshots or a third-person shot.");
    }
}
