using UnityEditor;
using UnityEngine;

/// <summary>
/// Swaps the meadow zombie spawner on "ZombieSpawner(roof)" for the rooftop one, keeping
/// the prefab and timing the user already tuned. Saves removing and re-adding components
/// by hand.
/// </summary>
public static class RoofZombieSetupTool
{
    private const string RoofObjectName = "ZombieSpawner(roof)";

    [MenuItem("CS423/僵尸/把 ZombieSpawner(roof) 换成屋顶生成器")]
    private static void ConvertSceneSpawner()
    {
        GameObject host = FindByName(RoofObjectName) ?? FindByName("ZombieSpawner (roof)");

        if (host == null)
        {
            Debug.LogWarning("[RoofZombie] No object named '" + RoofObjectName + "' in this scene.");
            return;
        }

        GameObject prefab = null;
        float intervalMultiplier = 1.5f;
        float speed = 0.5f;
        int maxRows = 0;

        ZombieSpawner old = host.GetComponent<ZombieSpawner>();
        if (old != null)
        {
            SerializedObject serialized = new SerializedObject(old);

            SerializedProperty prefabProperty = serialized.FindProperty("zombiePrefab");
            if (prefabProperty != null) prefab = prefabProperty.objectReferenceValue as GameObject;

            // The roof keeps its own 2:30 grace period; only the pacing knobs carry over.
            speed = serialized.FindProperty("speed")?.floatValue ?? speed;
            maxRows = serialized.FindProperty("maxRows")?.intValue ?? maxRows;

            Undo.DestroyObjectImmediate(old);
        }

        if (prefab == null)
        {
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Zombie.prefab");
        }

        RoofZombieSpawner spawner = host.GetComponent<RoofZombieSpawner>();
        if (spawner == null) spawner = Undo.AddComponent<RoofZombieSpawner>(host);

        SerializedObject target = new SerializedObject(spawner);

        SerializedProperty property = target.FindProperty("zombiePrefab");
        if (property != null && prefab != null) property.objectReferenceValue = prefab;

        property = target.FindProperty("moveDirection");
        if (property != null) property.vector3Value = new Vector3(-1f, 0f, 0f);

        property = target.FindProperty("startDelay");
        if (property != null) property.floatValue = ZombieWaveProfile.RoofStartDelay;

        property = target.FindProperty("intervalMultiplier");
        if (property != null) property.floatValue = intervalMultiplier;

        property = target.FindProperty("speed");
        if (property != null) property.floatValue = speed;

        property = target.FindProperty("maxRows");
        if (property != null) property.intValue = maxRows;

        target.ApplyModifiedProperties();

        EditorUtility.SetDirty(spawner);
        Selection.activeGameObject = host;
        SceneView.RepaintAll();

        Debug.Log("[RoofZombie] '" + host.name + "' now uses RoofZombieSpawner, walking -X.", spawner);
    }

    [MenuItem("CS423/僵尸/创建屋顶僵尸生成器对象")]
    private static void CreateHost()
    {
        if (FindByName(RoofObjectName) != null)
        {
            ConvertSceneSpawner();
            return;
        }

        GameObject host = new GameObject(RoofObjectName);
        Undo.RegisterCreatedObjectUndo(host, "Create roof zombie spawner");

        RoofZombieSpawner spawner = Undo.AddComponent<RoofZombieSpawner>(host);
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Zombie.prefab");

        if (prefab != null)
        {
            SerializedObject serialized = new SerializedObject(spawner);
            SerializedProperty property = serialized.FindProperty("zombiePrefab");
            if (property != null) property.objectReferenceValue = prefab;
            serialized.ApplyModifiedProperties();
        }

        Selection.activeGameObject = host;
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
            UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());

        Debug.Log("[RoofZombie] Created '" + RoofObjectName + "'.");
    }

    private static GameObject FindByName(string name)
    {
        foreach (GameObject candidate in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Exclude))
        {
            if (candidate != null && candidate.name == name) return candidate;
        }

        return null;
    }
}
