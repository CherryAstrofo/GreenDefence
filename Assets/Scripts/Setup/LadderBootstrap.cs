using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Zero-setup glue for the ladder, in the same spirit as <see cref="ShovelBootstrap"/>.
///
/// Dropping the imported ladder model into the scene is enough:
///   1. every outermost object whose name contains "ladder" gets a <see cref="LadderClimb"/>;
///   2. if the model came in without any collider, a BoxCollider fitted to its renderers
///      is added so the interaction ray has something to hit.
///
/// Existing components and hand-authored colliders are never replaced, so a scene that
/// was set up with the CS423 menu keeps working unchanged.
/// </summary>
public static class LadderBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;

        Setup(SceneManager.GetActiveScene());
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Setup(scene);
    }

    private static void Setup(Scene scene)
    {
        Transform[] all = Object.FindObjectsByType<Transform>();

        foreach (Transform candidate in all)
        {
            if (candidate == null) continue;

            string lower = candidate.name.ToLowerInvariant();
            if (!lower.Contains("ladder")) continue;

            // Keep the outermost object only: the imported mesh child usually repeats
            // the model name and would otherwise get a second component.
            if (candidate.parent != null && candidate.parent.name.ToLowerInvariant().Contains("ladder"))
            {
                continue;
            }

            if (candidate.GetComponentInChildren<Renderer>(true) == null) continue;
            if (candidate.GetComponentInParent<LadderClimb>() != null) continue;

            EnsureCollider(candidate.gameObject);
            candidate.gameObject.AddComponent<LadderClimb>();

            Debug.Log("[Ladder] Auto-configured '" + candidate.name +
                      "'. Aim at it and press E to climb.");
        }
    }

    /// <summary>Adds a fitted BoxCollider when the model has no collider at all.</summary>
    private static void EnsureCollider(GameObject root)
    {
        if (root.GetComponentInChildren<Collider>(true) != null) return;
        if (!TryGetLocalBounds(root.transform, out Bounds localBounds)) return;

        BoxCollider box = root.AddComponent<BoxCollider>();
        box.center = localBounds.center;
        box.size = localBounds.size;
    }

    /// <summary>
    /// Combined bounds in the root's local space, built from mesh bounds when possible and
    /// from renderer bounds otherwise. Handles the large pivot offsets common to OBJ files.
    /// Public so the CS423 editor menu can fit colliders with exactly the same math.
    /// </summary>
    public static bool TryGetLocalBounds(Transform root, out Bounds bounds)
    {
        bounds = new Bounds(Vector3.zero, Vector3.zero);
        bool found = false;
        Matrix4x4 toRoot = root.worldToLocalMatrix;

        foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null) continue;

            Matrix4x4 matrix = toRoot * filter.transform.localToWorldMatrix;
            EncapsulateBounds(ref bounds, ref found, filter.sharedMesh.bounds, matrix);
        }

        if (found) return true;

        // Fallback for skinned meshes or models without a readable mesh.
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null) continue;
            if (renderer is ParticleSystemRenderer
                || renderer is TrailRenderer
                || renderer is LineRenderer) continue;

            Matrix4x4 matrix = toRoot * renderer.transform.localToWorldMatrix;
            EncapsulateBounds(ref bounds, ref found, renderer.localBounds, matrix);
        }

        return found;
    }

    private static bool EncapsulateBounds(ref Bounds bounds, ref bool found, Bounds source, Matrix4x4 matrix)
    {
        Vector3 center = source.center;
        Vector3 extents = source.extents;

        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = center + new Vector3(
                (i & 1) == 0 ? -extents.x : extents.x,
                (i & 2) == 0 ? -extents.y : extents.y,
                (i & 4) == 0 ? -extents.z : extents.z);

            Vector3 point = matrix.MultiplyPoint3x4(corner);

            if (!found)
            {
                bounds = new Bounds(point, Vector3.zero);
                found = true;
            }
            else
            {
                bounds.Encapsulate(point);
            }
        }

        return true;
    }
}
