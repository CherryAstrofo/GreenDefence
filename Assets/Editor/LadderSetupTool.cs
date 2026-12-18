#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor helpers for the ladder feature, under the same "CS423" menu as the player setup.
///
/// Typical workflow:
///   1. Drag the ladder model into the scene and place it against the house wall.
///   2. Select it, then CS423 > Ladder > Setup Selected Ladder (adds the script + a collider).
///   3. Select the roof, then CS423 > Ladder > Make Selected Roof Walkable.
///   4. Press Play, aim at the ladder and press E.
///
/// The runtime <see cref="LadderBootstrap"/> repeats step 2 automatically, so a forgotten
/// menu click at least results in a usable ladder instead of a silent dead model.
/// </summary>
public static class LadderSetupTool
{
    [MenuItem("CS423/Ladder/Setup Selected Ladder")]
    private static void SetupSelectedLadder()
    {
        if (Selection.gameObjects.Length == 0)
        {
            Debug.LogWarning("[Ladder] Select the ladder object in the scene first.");
            return;
        }

        int configured = 0;

        foreach (GameObject selected in Selection.gameObjects)
        {
            if (selected.GetComponentInChildren<Renderer>(true) == null)
            {
                Debug.LogWarning("[Ladder] '" + selected.name + "' has no renderer, skipped.");
                continue;
            }

            EnsureCollider(selected);

            if (selected.GetComponent<LadderClimb>() == null)
            {
                Undo.AddComponent<LadderClimb>(selected);
            }

            EditorUtility.SetDirty(selected);
            configured++;

            if (LadderBootstrap.TryGetLocalBounds(selected.transform, out Bounds local))
            {
                Vector3 worldSize = Vector3.Scale(local.size, selected.transform.lossyScale);
                Debug.Log("[Ladder] '" + selected.name + "' ready. Approx. size " +
                          worldSize.ToString("F2") + " m. " +
                          (worldSize.y > 6f
                              ? "The model looks very tall - scale it to 3-4 m for a house ladder."
                              : "Aim at it and press E."));
            }
        }

        if (configured > 0)
        {
            Debug.Log("[Ladder] Configured " + configured +
                      " ladder object(s). Save the scene to keep the setup.");
        }
    }

    [MenuItem("CS423/Ladder/Make Selected Roof Walkable")]
    private static void MakeSelectedRoofWalkable()
    {
        if (Selection.gameObjects.Length == 0)
        {
            Debug.LogWarning("[Ladder] Select the roof object in the scene first.");
            return;
        }

        int colliders = 0;

        foreach (GameObject selected in Selection.gameObjects)
        {
            MeshFilter[] filters = selected.GetComponentsInChildren<MeshFilter>(true);

            foreach (MeshFilter filter in filters)
            {
                if (filter.sharedMesh == null) continue;

                // A MeshCollider can only cook a mesh that allows read access, and every
                // model in this project was imported with Read/Write disabled.
                string path = AssetDatabase.GetAssetPath(filter.sharedMesh);
                ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;

                if (importer != null && !importer.isReadable)
                {
                    importer.isReadable = true;
                    importer.SaveAndReimport();
                }

                if (filter.sharedMesh == null) continue;

                MeshCollider collider = filter.GetComponent<MeshCollider>();
                if (collider == null)
                {
                    collider = Undo.AddComponent<MeshCollider>(filter.gameObject);
                }

                collider.sharedMesh = filter.sharedMesh;
                collider.convex = false;

                EditorUtility.SetDirty(filter.gameObject);
                colliders++;
            }
        }

        Debug.Log(colliders > 0
            ? "[Ladder] Added/updated " + colliders + " MeshCollider(s). The roof is now walkable."
            : "[Ladder] No MeshFilter found on the selection - select the roof mesh object.");

        if (colliders > 0)
        {
            Debug.Log("[Ladder] Save the scene. LadderClimb will now find the roof automatically.");
        }
    }

    /// <summary>Adds a BoxCollider fitted to the model when no collider exists yet.</summary>
    private static void EnsureCollider(GameObject root)
    {
        if (root.GetComponentInChildren<Collider>(true) != null) return;
        if (!LadderBootstrap.TryGetLocalBounds(root.transform, out Bounds local)) return;

        BoxCollider box = Undo.AddComponent<BoxCollider>(root);
        box.center = local.center;
        box.size = local.size;

        EditorUtility.SetDirty(box);
    }
}
#endif
