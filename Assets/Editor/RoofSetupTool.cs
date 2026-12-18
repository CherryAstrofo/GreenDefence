using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor helpers for the roof planter grid.
///
/// The grid also builds itself at run time (RoofGrid.Instance), but adding the component
/// to the roof in the editor is what makes the slot gizmos visible in the Scene view, so
/// alignment can be checked without entering play mode.
/// </summary>
public static class RoofSetupTool
{
    [MenuItem("CS423/屋顶/在 roof 上创建种植网格")]
    private static void CreateGrid()
    {
        GameObject roof = FindRoof();
        if (roof == null)
        {
            Debug.LogWarning("[Roof] No object named 'roof' with renderers was found in the scene.");
            return;
        }

        RoofGrid grid = roof.GetComponent<RoofGrid>();
        if (grid == null)
        {
            grid = Undo.AddComponent<RoofGrid>(roof);
        }

        SerializedObject serialized = new SerializedObject(grid);
        SerializedProperty property = serialized.FindProperty("roof");
        if (property != null) property.objectReferenceValue = roof.transform;
        serialized.ApplyModifiedProperties();

        grid.Rebuild();

        EditorUtility.SetDirty(grid);
        Selection.activeGameObject = roof;
        SceneView.RepaintAll();

        Debug.Log("[Roof] Grid built on '" + roof.name + "'. Select it to see the slots.", grid);
    }

    [MenuItem("CS423/屋顶/重建屋顶网格")]
    private static void RebuildAll()
    {
        RoofGrid[] grids = Object.FindObjectsByType<RoofGrid>(FindObjectsInactive.Exclude);

        if (grids.Length == 0)
        {
            CreateGrid();
            return;
        }

        foreach (RoofGrid grid in grids)
        {
            grid.Rebuild();
            EditorUtility.SetDirty(grid);
        }

        SceneView.RepaintAll();
        Debug.Log("[Roof] Rebuilt " + grids.Length + " roof grid(s).");
    }

    private static GameObject FindRoof()
    {
        GameObject best = null;
        float bestVolume = 0f;

        foreach (Transform candidate in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
        {
            if (candidate == null) continue;
            if (!string.Equals(candidate.name, "roof", System.StringComparison.OrdinalIgnoreCase)) continue;

            Renderer[] renderers = candidate.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) continue;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

            float volume = bounds.size.x * bounds.size.y * bounds.size.z;
            if (volume <= bestVolume) continue;

            best = candidate.gameObject;
            bestVolume = volume;
        }

        return best;
    }
}
