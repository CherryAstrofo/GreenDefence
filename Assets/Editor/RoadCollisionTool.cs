#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Makes every road model in the scene walkable.
///
/// The roads are imported models (road.obj, Modular_Roads_Pack.fbx) placed in the scene with
/// "Generate Colliders" off, so nothing holds the CharacterController up and the player falls
/// straight through. This turns collider generation on for those models (so every instance of
/// the road pack is solid) and then adds a MeshCollider to any mesh the importer missed, giving
/// a collision volume that follows the surface, the curbs and the intersections.
///
/// Runs automatically after compilation and again right before entering Play mode, so a road
/// dropped into the scene is fixed without touching the Inspector. Also available as
/// <c>CS423/Collision/给所有路面补碰撞体</c>.
/// </summary>
[InitializeOnLoad]
internal static class RoadCollisionTool
{
    /// <summary>Matches "road", "roads", "Modular_Roads_Pack", "road_02" but not "broadleaf".</summary>
    private static readonly Regex RoadWord = new Regex(@"\broad", RegexOptions.IgnoreCase);

    static RoadCollisionTool()
    {
        EditorApplication.delayCall += () => EnsureAll(false);
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode)
        {
            EnsureAll(false);
        }
    }

    [MenuItem("CS423/Collision/给所有路面补碰撞体")]
    private static void RunFromMenu()
    {
        EnsureAll(true);
    }

    /// <summary>Adds the missing colliders. Returns true when the scene was modified.</summary>
    private static bool EnsureAll(bool verbose)
    {
        // Play mode is refused, but "about to enter Play mode" is exactly when we want to run,
        // so only the real isPlaying flag is checked here.
        if (EditorApplication.isPlaying) return false;
        if (BuildPipeline.isBuildingPlayer) return false;

        List<GameObject> roads = FindRoadObjects();

        if (roads.Count == 0)
        {
            if (verbose) Debug.LogWarning("[Collision] No road object found in this scene.");
            return false;
        }

        // Best fix: let the model importer generate the colliders, so every current and
        // future instance of the road pack is solid without per-instance overrides. That
        // needs Read/Write on the mesh, and the reimport rebuilds the prefab instances,
        // hence the second lookup before touching anything.
        if (EnableModelColliders(roads))
        {
            roads = FindRoadObjects();
        }

        // Fallback for meshes the importer did not cover (assembled prefabs, mixed sources).
        int added = AddMissingColliders(roads);

        if (added == 0)
        {
            if (verbose) Debug.Log("[Collision] Every road already has colliders.");
            return false;
        }

        foreach (GameObject road in roads)
        {
            EditorUtility.SetDirty(road);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(road.scene);
        }

        Debug.Log("[Collision] Added " + added + " MeshCollider(s) to " + roads.Count +
                  " road object(s). Save the scene (Ctrl+S) to keep them.");

        return true;
    }

    // ------------------------------------------------------------------ discovery

    /// <summary>
    /// Top-most objects whose name mentions a road. Children are skipped because their
    /// parent is already handled; that keeps nested road groups from being processed twice.
    /// </summary>
    private static List<GameObject> FindRoadObjects()
    {
        List<GameObject> roads = new List<GameObject>();

        Transform[] all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
        foreach (Transform candidate in all)
        {
            if (!IsRoadName(candidate.name)) continue;
            if (HasRoadAncestor(candidate)) continue;

            roads.Add(candidate.gameObject);
        }

        return roads;
    }

    private static bool IsRoadName(string name)
    {
        // Underscores and hyphens become spaces so "Modular_Roads_Pack" reads as words.
        string flattened = name.Replace('_', ' ').Replace('-', ' ');
        return RoadWord.IsMatch(flattened);
    }

    private static bool HasRoadAncestor(Transform transform)
    {
        for (Transform parent = transform.parent; parent != null; parent = parent.parent)
        {
            if (IsRoadName(parent.name)) return true;
        }

        return false;
    }

    // ------------------------------------------------------------------ colliders

    private static int AddMissingColliders(List<GameObject> roads)
    {
        int added = 0;

        foreach (GameObject road in roads)
        {
            foreach (MeshFilter filter in road.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                if (filter.GetComponent<MeshCollider>() != null) continue;

                MeshCollider collider = Undo.AddComponent<MeshCollider>(filter.gameObject);
                collider.sharedMesh = filter.sharedMesh;
                collider.convex = false;
                collider.isTrigger = false;

                // A mirrored (negative determinant) mesh turns inside out in a concave
                // collider, so fall back to its convex hull there (same rule as the house).
                Vector3 scale = filter.transform.lossyScale;
                if (scale.x * scale.y * scale.z < 0f) collider.convex = true;

                added++;
            }

            // A road model exported as a single skinned mesh would slip through the filter loop.
            foreach (SkinnedMeshRenderer renderer in road.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (renderer.sharedMesh == null) continue;
                if (renderer.GetComponent<MeshCollider>() != null) continue;

                MeshCollider collider = Undo.AddComponent<MeshCollider>(renderer.gameObject);
                collider.sharedMesh = renderer.sharedMesh;
                collider.convex = true;
                collider.isTrigger = false;

                added++;
            }
        }

        return added;
    }

    /// <summary>
    /// Makes the model importer of these roads generate colliders (and enables Read/Write,
    /// which the collider generation needs). Only models that still lack colliders are
    /// touched, so an already-solid road keeps the colliders it has. Returns true when an
    /// importer changed, meaning the caller has to look the scene up again.
    /// </summary>
    private static bool EnableModelColliders(List<GameObject> roads)
    {
        HashSet<string> paths = new HashSet<string>();

        // Collect first, reimport once per model: importing per mesh would reimport the same
        // FBX as many times as it has meshes.
        foreach (GameObject road in roads)
        {
            foreach (MeshFilter filter in road.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                if (filter.GetComponent<MeshCollider>() != null) continue;

                string modelPath = AssetDatabase.GetAssetPath(filter.sharedMesh);
                if (!string.IsNullOrEmpty(modelPath)) paths.Add(modelPath);
            }
        }

        bool changed = false;

        foreach (string modelPath in paths)
        {
            ModelImporter importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
            if (importer == null) continue;
            if (importer.addCollider && importer.isReadable) continue;

            // Unity 6 renamed "Generate Colliders" from addColliders to addCollider.
            importer.addCollider = true;
            importer.isReadable = true;
            importer.SaveAndReimport();

            changed = true;
            Debug.Log("[Collision] Enabled Generate Colliders on '" + modelPath + "'.");
        }

        if (changed)
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        return changed;
    }
}
#endif
