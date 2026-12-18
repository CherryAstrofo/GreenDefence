using UnityEditor;
using UnityEngine;

/// <summary>
/// One-click setup for the shelf shop.
///
/// The shop stand is a component on the pot that is displayed on the shelf, so the
/// author has two ways to wire the scene:
///   - select the pot(s) and use "给选中对象添加商品";
///   - or let "自动查找场景中的花盆" find every object whose name contains
///     "flowerpot" / "flower pot" / "花盆".
///
/// The collider is fitted at run time by <see cref="ShopStand"/>, so the tool only adds
/// the component and never touches the authored transform.
/// </summary>
public static class ShopSetupTool
{
    [MenuItem("CS423/商店/给选中对象添加商品")]
    private static void AddToSelection()
    {
        GameObject[] selection = Selection.gameObjects;

        if (selection == null || selection.Length == 0)
        {
            Debug.LogWarning("[Shop] Select the flowerpot on the shelf first.");
            return;
        }

        int added = 0;
        foreach (GameObject target in selection)
        {
            if (EnsureStand(target)) added++;
        }

        Debug.Log($"[Shop] {added} object(s) now sell an item.");
    }

    [MenuItem("CS423/商店/自动查找场景中的花盆")]
    private static void FindFlowerpots()
    {
        int added = 0;

        foreach (Transform candidate in Object.FindObjectsByType<Transform>())
        {
            if (candidate == null) continue;

            string lower = candidate.name.ToLowerInvariant();
            bool nameMatch = lower.Contains("flowerpot") || lower.Contains("flower pot")
                             || candidate.name.Contains("花盆");
            if (!nameMatch) continue;

            // Keep the outermost match: a model prefab and its child usually share the
            // name, and the stand must sit on the root the player will aim at.
            if (candidate.parent != null)
            {
                string parentLower = candidate.parent.name.ToLowerInvariant();
                if (parentLower.Contains("flowerpot") || parentLower.Contains("flower pot")
                    || candidate.parent.name.Contains("花盆"))
                {
                    continue;
                }
            }

            if (candidate.GetComponentInChildren<Renderer>(true) == null) continue;
            if (EnsureStand(candidate.gameObject)) added++;
        }

        Debug.Log($"[Shop] {added} flowerpot(s) turned into shop stands.");
    }

    private static bool EnsureStand(GameObject target)
    {
        if (target.GetComponent<ShopStand>() != null) return false;

        Undo.AddComponent<ShopStand>(target);
        return true;
    }
}
