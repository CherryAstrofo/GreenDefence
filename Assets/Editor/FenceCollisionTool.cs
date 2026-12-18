#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Gives every fence model in the scene a solid collision volume.
///
/// The fences (wooden_fence.FBX) are imported models placed in the scene as plain
/// visual meshes: no collider, so the player's CharacterController walks straight
/// through them. This tool adds a BoxCollider fitted to each panel's own mesh
/// bounds, which is both cheaper and more predictable than a MeshCollider on a
/// thin, open, lattice-like shape.
///
/// Why a Box and not the mesh:
///   - a fence is a thin open lattice; a non-convex MeshCollider only works as a
///     static collider and behaves badly on a shape with almost no volume;
///   - the player should be stopped by the *panel*, not by every single picket,
///     so the AABB of the panel is exactly the volume we want.
///
/// The collider never covers the gaps between two neighbouring panels, so each
/// box is stretched by <see cref="SeamOverlap"/> metres along its long axis. That
/// overlap turns the seam into a continuous face and stops the capsule from
/// catching on the corner between two panels.
///
/// Runs automatically after a compile and again right before entering Play mode,
/// so a fence dropped into the scene is fixed without touching the Inspector.
/// Also available as CS423/Collision/给所有篱笆补碰撞体.
/// </summary>
[InitializeOnLoad]
internal static class FenceCollisionTool
{
    /// <summary>Matches "wooden_fence", "Fence_02", "Fences" - any casing.</summary>
    private static readonly Regex FenceToken = new Regex("fence", RegexOptions.IgnoreCase);

    /// <summary>Total extra length given to a panel so two panels overlap instead of butting together.</summary>
    private const float SeamOverlap = 0.04f;

    /// <summary>How far a hand-built invisible wall reaches below the lowest fence mesh.</summary>
    private const float WallGroundDrop = 0.15f;

    static FenceCollisionTool()
    {
        // Wait one frame: the scene is not fully loaded while the static constructor runs.
        EditorApplication.delayCall += () => EnsureAll(false);
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        // Catches a fence placed after the compile and before Play was pressed.
        if (state == PlayModeStateChange.ExitingEditMode) EnsureAll(false);
    }

    [MenuItem("CS423/Collision/给所有篱笆补碰撞体", false, 20)]
    private static void RunFromMenu()
    {
        EnsureAll(true);
    }

    /// <summary>Adds the missing colliders. Returns true when the scene was modified.</summary>
    private static bool EnsureAll(bool verbose)
    {
        if (EditorApplication.isPlaying)
        {
            if (verbose)
                Debug.LogWarning("[Fence] Play 模式下的修改不会被保存，请退出 Play 模式后再运行。");
            return false;
        }

        if (BuildPipeline.isBuildingPlayer) return false;

        List<MeshFilter> panels = CollectFencePanels();

        if (panels.Count == 0)
        {
            if (verbose) Debug.LogWarning("[Fence] 当前场景里没找到 fence 模型。");
            return false;
        }

        int added = 0;
        int kept = 0;

        foreach (MeshFilter panel in panels)
        {
            GameObject go = panel.gameObject;

            // Never stack a second collider on top of an existing one.
            if (go.GetComponent<Collider>() != null)
            {
                kept++;
                continue;
            }

            AddFittedBox(go, panel.sharedMesh);
            added++;
        }

        if (added > 0)
        {
            EditorSceneManager.MarkSceneDirty(panels[0].gameObject.scene);
            Debug.Log("[Fence] 找到 " + panels.Count + " 块篱笆，新增 " + added +
                      " 个 BoxCollider，跳过已有碰撞的 " + kept + " 块。按 Ctrl+S 保存场景。");
        }
        else if (verbose)
        {
            Debug.Log("[Fence] " + panels.Count + " 块篱笆都已有碰撞体，未做改动。");
        }

        return added > 0;
    }

    /// <summary>Every visible mesh in the open scene that belongs to a fence model.</summary>
    private static List<MeshFilter> CollectFencePanels()
    {
        List<MeshFilter> result = new List<MeshFilter>();

        MeshFilter[] all = Object.FindObjectsByType<MeshFilter>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (MeshFilter mf in all)
        {
            if (mf.sharedMesh == null) continue;

            // Skip invisible helpers; only real geometry needs blocking.
            if (mf.GetComponent<MeshRenderer>() == null) continue;

            if (!LooksLikeFence(mf)) continue;

            result.Add(mf);
        }

        return result;
    }

    private static bool LooksLikeFence(MeshFilter mf)
    {
        if (FenceToken.IsMatch(mf.gameObject.name)) return true;

        Mesh mesh = mf.sharedMesh;
        if (FenceToken.IsMatch(mesh.name)) return true;

        // Mesh names inside an FBX are not always reliable, but the asset path is:
        // Assets/Model/wooden_fence/wooden_fence.FBX
        string path = AssetDatabase.GetAssetPath(mesh);
        return !string.IsNullOrEmpty(path) && FenceToken.IsMatch(path);
    }

    private static void AddFittedBox(GameObject go, Mesh mesh)
    {
        BoxCollider box = Undo.AddComponent<BoxCollider>(go);

        // Mesh.bounds is already expressed in the mesh's own local space, so this stays
        // exact whatever rotation or scale the panel was given in the scene.
        Bounds local = mesh.bounds;
        Vector3 size = local.size;

        // Stretch along the long horizontal axis only. The thin axis must stay thin,
        // otherwise the box would stick out into the grass / the walking path.
        if (size.x >= size.z) size.x += SeamOverlap;
        else size.z += SeamOverlap;

        box.center = local.center;
        box.size = size;
        box.isTrigger = false;   // A trigger would let the player pass through again.
    }

    /// <summary>
    /// Fallback for a fence line whose panels are scattered: one solid invisible wall
    /// over everything selected. Select all panels of one side first, then run.
    /// </summary>
    [MenuItem("CS423/Collision/给选中的篱笆生成一条连续隐形墙", false, 21)]
    private static void BuildWallForSelection()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("[Fence] Play 模式下的修改不会被保存，请退出 Play 模式后再运行。");
            return;
        }

        if (Selection.gameObjects.Length == 0)
        {
            Debug.LogWarning("[Fence] 先选中同一条篱笆线上的所有模型，再运行这个命令。");
            return;
        }

        if (!TryGetWorldBounds(Selection.gameObjects, out Bounds bounds))
        {
            Debug.LogWarning("[Fence] 选中的对象里没有可渲染的网格。");
            return;
        }

        // Reach slightly below the lowest mesh so the capsule cannot slip under it.
        bounds.center -= new Vector3(0f, WallGroundDrop * 0.5f, 0f);
        bounds.size += new Vector3(0f, WallGroundDrop, 0f);

        GameObject wall = new GameObject("Fence_Invisible_Wall");
        Undo.RegisterCreatedObjectUndo(wall, "Create Fence Wall");

        wall.transform.SetParent(Selection.activeTransform, true);
        wall.transform.position = bounds.center;
        wall.transform.rotation = Quaternion.identity;
        wall.layer = Selection.activeGameObject.layer;

        BoxCollider box = wall.AddComponent<BoxCollider>();
        box.size = bounds.size;
        box.isTrigger = false;

        EditorSceneManager.MarkSceneDirty(wall.scene);
        Undo.SetCurrentGroupName("Create Fence Wall");

        Debug.Log("[Fence] 已生成隐形墙，尺寸 " + bounds.size.ToString("F2") +
                  "，覆盖 " + Selection.gameObjects.Length + " 个对象。按 Ctrl+S 保存场景。");
    }

    private static bool TryGetWorldBounds(GameObject[] roots, out Bounds bounds)
    {
        bounds = new Bounds();
        bool first = true;

        foreach (GameObject root in roots)
        {
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r is MeshRenderer == false && r is SkinnedMeshRenderer == false) continue;

                if (first)
                {
                    bounds = r.bounds;
                    first = false;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }
        }

        return !first;
    }

    /// <summary>Diagnostics: prints what was matched and how big each fitted box ended up.</summary>
    [MenuItem("CS423/Collision/诊断-打印篱笆碰撞体尺寸", false, 22)]
    private static void Diagnose()
    {
        List<MeshFilter> panels = CollectFencePanels();

        if (panels.Count == 0)
        {
            Debug.LogWarning("[Fence] 没匹配到任何 fence 网格。");
            return;
        }

        foreach (MeshFilter mf in panels)
        {
            Collider c = mf.GetComponent<Collider>();
            string info = c is BoxCollider b
                ? "Box " + b.size.ToString("F2") + " @ " + b.center.ToString("F2")
                : (c != null ? c.GetType().Name : "无碰撞体");

            Debug.Log("[Fence] " + mf.name + " | mesh=" + mf.sharedMesh.name +
                      " | worldScale=" + mf.transform.lossyScale.ToString("F2") +
                      " | " + info);
        }
    }
}
#endif
