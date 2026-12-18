using UnityEditor;
using UnityEngine;

/// <summary>
/// Scene view help for <see cref="RoofGrid"/>: a drag handle to slide the lattice onto the
/// roof by eye, and a rebuild button, so the slots can be lined up without editing numbers
/// in the Inspector.
/// </summary>
[CustomEditor(typeof(RoofGrid))]
public class RoofGridEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        RoofGrid grid = (RoofGrid)target;

        EditorGUILayout.Space(6f);

        if (GUILayout.Button("重建屋顶网格", GUILayout.Height(26f)))
        {
            grid.Rebuild();
            SceneView.RepaintAll();
        }

        if (GUILayout.Button("把偏移归零"))
        {
            Undo.RecordObject(grid, "Reset roof grid offset");
            grid.ResetLayoutOffset();
            grid.Rebuild();
            SceneView.RepaintAll();
        }

        EditorGUILayout.HelpBox(
            grid.IsBuilt
                ? "场景视图里拖动绿色方块可以整体平移网格；参数改动会自动重建。"
                : "网格尚未建立：确认上方 Roof 字段指向 roof 物体后点「重建屋顶网格」。",
            MessageType.Info);
    }

    private void OnSceneGUI()
    {
        RoofGrid grid = (RoofGrid)target;
        if (!grid.IsBuilt) return;

        Vector3 centre = grid.GridCentre;

        Handles.color = new Color(0.35f, 1f, 0.5f, 0.9f);
        Handles.DrawWireDisc(centre, Vector3.up, grid.CellWidth * 0.5f);

        EditorGUI.BeginChangeCheck();
        Vector3 moved = Handles.PositionHandle(centre, Quaternion.identity);

        if (EditorGUI.EndChangeCheck())
        {
            grid.MoveBy(moved - centre);
            SceneView.RepaintAll();
        }
    }
}
