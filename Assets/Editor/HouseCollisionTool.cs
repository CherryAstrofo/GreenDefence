#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// One-click collision setup for the house.
///
/// The house is a set of imported meshes (walls, side roof, red roof) whose FBX files
/// were imported with "Generate Colliders" off and Read/Write off. Without a collider
/// the player's CharacterController simply walks through them.
///
/// What this tool does:
///   1. turns Read/Write on for every model that owns a mesh (required for MeshCollider);
///   2. adds a non-convex MeshCollider to every MeshFilter under the selected object;
///   3. keeps existing colliders and updates their mesh instead of duplicating them.
///
/// A box-shell command is provided as a fallback for mirrored meshes (negative scale),
/// where a triangle MeshCollider can behave unpredictably.
/// </summary>
public static class HouseCollisionTool
{
    [MenuItem("CS423/Collision/Make House Collidable")]
    private static void MakeHouseCollidable()
    {
        GameObject house = GameObject.Find("House");
        if (house == null)
        {
            Debug.LogWarning("[Collision] No object named 'House' in the scene. " +
                             "Select the house manually and use 'Make Selected Object Collidable'.");
            return;
        }

        Undo.RegisterFullObjectHierarchyUndo(house, "Make House Collidable");
        int count = AddMeshColliders(house);

        EditorUtility.SetDirty(house);
        Debug.Log("[Collision] Added/updated " + count + " MeshCollider(s) under 'House'. " +
                  "Save the scene (Ctrl+S) and press Play.");
    }

    [MenuItem("CS423/Collision/Make Selected Object Collidable")]
    private static void MakeSelectedCollidable()
    {
        if (Selection.gameObjects.Length == 0)
        {
            Debug.LogWarning("[Collision] Select the house (or any static model) first.");
            return;
        }

        int total = 0;

        foreach (GameObject selected in Selection.gameObjects)
        {
            Undo.RegisterFullObjectHierarchyUndo(selected, "Make Collidable");
            total += AddMeshColliders(selected);
            EditorUtility.SetDirty(selected);
        }

        Debug.Log("[Collision] Added/updated " + total + " MeshCollider(s). " +
                  "Save the scene (Ctrl+S) and press Play.");
    }

    /// <summary>
    /// Fallback for meshes with a negative scale: a solid box around the selection.
    /// Cheap and reliable, but it also blocks doorways and fills concave parts.
    /// </summary>
    [MenuItem("CS423/Collision/Add Box Shell To Selection")]
    private static void AddBoxShell()
    {
        if (Selection.gameObjects.Length == 0)
        {
            Debug.LogWarning("[Collision] Select the object that should get a box shell first.");
            return;
        }

        foreach (GameObject selected in Selection.gameObjects)
        {
            if (!LadderBootstrap.TryGetLocalBounds(selected.transform, out Bounds local)) continue;

            BoxCollider box = selected.GetComponent<BoxCollider>();
            if (box == null) box = Undo.AddComponent<BoxCollider>(selected);

            box.center = local.center;
            box.size = local.size;
            box.isTrigger = false;

            EditorUtility.SetDirty(box);
            Debug.Log("[Collision] Box shell on '" + selected.name + "' size " + local.size.ToString("F2") + ".");
        }
    }

    // ------------------------------------------------------------------ implementation

    internal static int AddMeshColliders(GameObject root)
    {
        int count = 0;
        int mirrored = 0;

        foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null) continue;

            EnsureModelReadable(filter.sharedMesh);

            // The importer reimport can replace the mesh object, so read it again.
            if (filter.sharedMesh == null) continue;

            MeshCollider collider = filter.GetComponent<MeshCollider>();
            if (collider == null)
            {
                collider = Undo.AddComponent<MeshCollider>(filter.gameObject);
            }

            bool mirroredMesh = HasMirroredScale(filter.transform);

            collider.sharedMesh = filter.sharedMesh;

            // A mirrored (negative scale) mesh flips its triangle winding, so a non-convex
            // collider can behave like an inside-out shell and raycasts can miss it.
            // A convex hull is built from the vertices, stays solid and is scale-safe.
            collider.convex = mirroredMesh;
            EditorUtility.SetDirty(collider);

            if (mirroredMesh)
            {
                mirrored++;
                Debug.Log("[Collision] '" + filter.name + "' uses a negative scale, " +
                          "so a convex hull collider was used instead of a triangle mesh.", filter);
            }

            count++;
        }

        if (mirrored > 0)
        {
            Debug.LogWarning("[Collision] " + mirrored + " mirrored mesh(es) found under '" +
                             root.name + "'. Convex hulls were used so the collider stays solid, " +
                             "but concave details (doorways, gaps) are filled in. " +
                             "For an exact collider, replace the negative scale with rotation.", root);
        }

        return count;
    }

    /// <summary>MeshCollider can only cook meshes whose import settings allow read access.</summary>
    private static void EnsureModelReadable(Mesh mesh)
    {
        string path = AssetDatabase.GetAssetPath(mesh);
        if (string.IsNullOrEmpty(path)) return;

        ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null || importer.isReadable) return;

        importer.isReadable = true;
        importer.SaveAndReimport();
    }

    /// <summary>True when the transform mirrors the mesh (odd number of negative axes).</summary>
    private static bool HasMirroredScale(Transform transform)
    {
        Vector3 scale = transform.lossyScale;
        return scale.x * scale.y * scale.z < 0f;
    }
}

/// <summary>
/// Runs the house collision setup once, automatically, after the editor compiles this file.
///
/// The scene already contains a hand-placed House but no colliders at all, so the first
/// Play would still let the player walk through it. Instead of relying on a menu click,
/// this hook adds the colliders right away, marks the scene dirty and never runs again.
/// The menu items above stay available for other objects or for re-running by hand.
/// </summary>
[InitializeOnLoad]
internal static class HouseCollisionAutoSetup
{
    private const string PrefKeyPrefix = "CS423.HouseCollisionDone.";
    private const string TargetScene = "SampleScene";
    private const string TargetName = "House";

    static HouseCollisionAutoSetup()
    {
        EditorApplication.delayCall += RunOnce;
    }

    private static void RunOnce()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (BuildPipeline.isBuildingPlayer) return;

        string key = PrefKeyPrefix + Application.dataPath;
        if (EditorPrefs.GetBool(key, false)) return;

        UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.name != TargetScene) return;

        GameObject house = GameObject.Find(TargetName);
        if (house == null) return;

        // Mark first so an exception below can never retry on every domain reload.
        EditorPrefs.SetBool(key, true);

        if (HasColliderOnEveryMesh(house))
        {
            Debug.Log("[Collision] 'House' already has colliders, auto-setup skipped.");
            return;
        }

        Undo.RegisterFullObjectHierarchyUndo(house, "House Collision Auto Setup");
        int count = HouseCollisionTool.AddMeshColliders(house);

        if (count > 0)
        {
            EditorUtility.SetDirty(house);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[Collision] Auto-added " + count + " MeshCollider(s) to 'House'. " +
                      "Save the scene with Ctrl+S so the colliders survive a restart.");
        }
    }

    private static bool HasColliderOnEveryMesh(GameObject root)
    {
        foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null) continue;
            if (filter.GetComponent<Collider>() == null) return false;
        }

        return true;
    }
}
#endif
