using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Setup helpers for the Chomper, for the objects that were dropped into the scene straight
/// from the FBX instead of from Assets/Prefabs/Chomper.prefab.
///
/// A bare model instance carries no behaviour: no PlantHealth (so zombies only find it when
/// it is planted on the grid), no Chomper (so it never swallows anything) and, because the
/// raw model faces +Z while zombies walk towards +Z, it also stares at the house. The tools
/// below add the missing pieces in place, with Undo, without replacing the object the artist
/// positioned by hand.
/// </summary>
public static class ChomperSetupTool
{
    private const string ChomperPrefabPath = "Assets/Prefabs/Chomper.prefab";
    private const int ChomperHealth = 8;

    [MenuItem("Tools/CS423/Chomper/Setup Chomper In Open Scene")]
    public static void SetupOpenScene()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning("[ChomperSetupTool] Exit Play mode before running the setup.");
            return;
        }

        int configured = 0;

        Transform[] all = Object.FindObjectsByType<Transform>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (Transform candidate in all)
        {
            if (!candidate.name.StartsWith("Chomper")) continue;

            // Nested bones / meshes of the model share the prefix; only the root matters.
            if (candidate.parent != null && candidate.parent.name.StartsWith("Chomper")) continue;

            if (Configure(candidate.gameObject)) configured++;
        }

        if (configured == 0)
        {
            Debug.Log("[ChomperSetupTool] Every Chomper in the open scene is already configured. " +
                      "New plants: drag " + ChomperPrefabPath + " into the scene.");
            return;
        }

        Debug.Log($"[ChomperSetupTool] Configured {configured} Chomper object(s) in the open scene.");
    }

    [MenuItem("Tools/CS423/Chomper/Add Chomper Seed Packet")]
    public static void AddSeedPacket()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning("[ChomperSetupTool] Exit Play mode before editing the seed bar.");
            return;
        }

        PlantSelectionUI selection = Object.FindAnyObjectByType<PlantSelectionUI>();
        if (selection == null)
        {
            Debug.LogWarning("[ChomperSetupTool] No PlantSelectionUI found in the open scene.");
            return;
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ChomperPrefabPath);
        if (prefab == null)
        {
            Debug.LogWarning("[ChomperSetupTool] " + ChomperPrefabPath + " is missing.");
            return;
        }

        SerializedObject serialized = new SerializedObject(selection);
        SerializedProperty plants = serialized.FindProperty("plants");
        if (plants == null)
        {
            Debug.LogWarning("[ChomperSetupTool] PlantSelectionUI has no 'plants' list.");
            return;
        }

        for (int i = 0; i < plants.arraySize; i++)
        {
            SerializedProperty existing = plants
                .GetArrayElementAtIndex(i)
                .FindPropertyRelative("prefab");

            if (existing != null && existing.objectReferenceValue == prefab)
            {
                Debug.Log("[ChomperSetupTool] Chomper is already on the seed bar.");
                return;
            }
        }

        if (plants.arraySize >= 9)
        {
            Debug.LogWarning("[ChomperSetupTool] The seed bar already holds nine packets (the " +
                             "1-9 limit). Remove one before adding the Chomper.");
            return;
        }

        Undo.RecordObject(selection, "Add Chomper Seed Packet");

        plants.arraySize++;
        SerializedProperty entry = plants.GetArrayElementAtIndex(plants.arraySize - 1);

        entry.FindPropertyRelative("displayName").stringValue = "Chomper";
        entry.FindPropertyRelative("prefab").objectReferenceValue = prefab;
        entry.FindPropertyRelative("sunlightCost").intValue = 5;
        entry.FindPropertyRelative("cooldown").floatValue = 20f;
        entry.FindPropertyRelative("maxHealth").intValue = ChomperHealth;
        entry.FindPropertyRelative("overridePrefabHealth").boolValue = false;
        entry.FindPropertyRelative("iconColor").colorValue = new Color(0.62f, 0.32f, 0.55f, 1f);
        entry.FindPropertyRelative("yawOffset").floatValue = 0f;
        entry.FindPropertyRelative("verticalOffset").floatValue = 0f;
        entry.FindPropertyRelative("scale").floatValue = 1f;
        entry.FindPropertyRelative("producesSunlight").boolValue = false;
        entry.FindPropertyRelative("producesPeas").boolValue = false;

        serialized.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(selection.gameObject.scene);

        Debug.Log("[ChomperSetupTool] Chomper added to the seed bar (cost 5 sunlight, 20 s cooldown).");
    }

    private static bool Configure(GameObject root)
    {
        bool changed = false;

        if (!root.TryGetComponent(out PlantHealth health))
        {
            health = Undo.AddComponent<PlantHealth>(root);

            // A bare model has no health of its own, so give it the value the prefab uses.
            SerializedObject healthObject = new SerializedObject(health);
            SerializedProperty maxHealth = healthObject.FindProperty("maxHealth");
            if (maxHealth != null)
            {
                maxHealth.intValue = ChomperHealth;
                healthObject.ApplyModifiedProperties();
            }

            changed = true;
        }

        if (!root.TryGetComponent(out Chomper _))
        {
            // The defaults declared on the component are the ones tuned on the prefab.
            Undo.AddComponent<Chomper>(root);
            changed = true;
        }

        // The model's own front is +Z, zombies come from -Z: turn it to face the lane.
        float yaw = root.transform.eulerAngles.y;
        if (Mathf.Abs(Mathf.DeltaAngle(yaw, 180f)) > 1f)
        {
            Undo.RecordObject(root.transform, "Face Chomper Lane");
            root.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            changed = true;
        }

        if (changed && root.scene.IsValid())
        {
            EditorSceneManager.MarkSceneDirty(root.scene);
        }

        return changed;
    }
}
