using UnityEditor;
using UnityEngine;

/// <summary>
/// One-click fix for plant models whose muzzle points the wrong way when grown in a roof
/// pot. The pea shooter's mesh faces -Z while the rest of the pack faces +Z, so its pot
/// entry needs an extra 180 degrees.
/// </summary>
public static class PlantFacingSetupTool
{
    [MenuItem("CS423/植物/把豌豆射手的花盆朝向翻 180")]
    private static void FlipPeaShooter()
    {
        PlantSelectionUI selection = Object.FindAnyObjectByType<PlantSelectionUI>();
        if (selection == null)
        {
            Debug.LogWarning("[PlantFacing] No PlantSelectionUI in this scene.");
            return;
        }

        SerializedObject serialized = new SerializedObject(selection);
        SerializedProperty plants = serialized.FindProperty("plants");

        if (plants == null || !plants.isArray)
        {
            Debug.LogWarning("[PlantFacing] Could not find the Plants list on PlantSelectionUI.");
            return;
        }

        int changed = 0;

        for (int i = 0; i < plants.arraySize; i++)
        {
            SerializedProperty element = plants.GetArrayElementAtIndex(i);
            string displayName = element.FindPropertyRelative("displayName")?.stringValue ?? string.Empty;

            bool isPeaShooter = displayName.ToLowerInvariant().Contains("pea")
                                || displayName.Contains("豌豆")
                                || displayName.Contains("射手");

            if (!isPeaShooter) continue;

            SerializedProperty yaw = element.FindPropertyRelative("potYawOffset");
            if (yaw == null) continue;

            yaw.floatValue = 180f;
            changed++;
        }

        serialized.ApplyModifiedProperties();

        if (changed > 0)
        {
            EditorUtility.SetDirty(selection);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
                UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
            Debug.Log("[PlantFacing] Flipped " + changed + " pea shooter entry (pot yaw 180).");
        }
        else
        {
            Debug.LogWarning("[PlantFacing] No entry named like a pea shooter was found.");
        }
    }

    [MenuItem("CS423/植物/把花盆朝向恢复为 0")]
    private static void ResetFacing()
    {
        PlantSelectionUI selection = Object.FindAnyObjectByType<PlantSelectionUI>();
        if (selection == null) return;

        SerializedObject serialized = new SerializedObject(selection);
        SerializedProperty plants = serialized.FindProperty("plants");
        if (plants == null || !plants.isArray) return;

        for (int i = 0; i < plants.arraySize; i++)
        {
            SerializedProperty yaw = plants.GetArrayElementAtIndex(i).FindPropertyRelative("potYawOffset");
            if (yaw != null) yaw.floatValue = 0f;
        }

        serialized.ApplyModifiedProperties();
        EditorUtility.SetDirty(selection);
    }
}
