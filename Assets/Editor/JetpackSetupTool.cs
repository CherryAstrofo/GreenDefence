using UnityEditor;
using UnityEngine;

/// <summary>
/// One-click authoring helpers for the jetpack shelf.
///
/// The jetpack is fully usable without this tool: <see cref="JetpackBootstrap"/> wires
/// the stand at run time. These menu items exist so the components can also be baked
/// into the scene, which is what makes the wear pose and the flight tuning editable in
/// the Inspector.
/// </summary>
public static class JetpackSetupTool
{
    [MenuItem("CS423/商店/把选中对象设为喷气背包商品")]
    private static void AddToSelection()
    {
        GameObject[] selection = Selection.gameObjects;

        if (selection == null || selection.Length == 0)
        {
            Debug.LogWarning("[Jetpack] Select the jetpack model on the shelf first.");
            return;
        }

        int added = 0;
        foreach (GameObject target in selection)
        {
            if (target.GetComponent<JetpackShop>() != null) continue;

            Undo.AddComponent<JetpackShop>(target);
            added++;
        }

        Debug.Log("[Jetpack] " + added + " object(s) now sell the 30-coin jetpack.");
    }

    [MenuItem("CS423/商店/自动查找场景中的喷气背包")]
    private static void FindJetpack()
    {
        GameObject model = FindShelfModel();
        if (model == null)
        {
            Debug.LogWarning("[Jetpack] No object named like 'Z-3_Jetpack' / '喷气背包' found in the open scene.");
            return;
        }

        if (model.GetComponent<JetpackShop>() != null)
        {
            Debug.Log("[Jetpack] " + model.name + " already sells the jetpack.");
            return;
        }

        Undo.AddComponent<JetpackShop>(model);
        Selection.activeGameObject = model;
        Debug.Log("[Jetpack] " + model.name + " is now a 30-coin jetpack stand.");
    }

    [MenuItem("CS423/商店/给玩家添加喷气背包佩戴组件")]
    private static void AddWearer()
    {
        FirstPersonController player = Object.FindAnyObjectByType<FirstPersonController>();
        if (player == null)
        {
            Debug.LogWarning("[Jetpack] No FirstPersonController in the open scene.");
            return;
        }

        if (player.GetComponent<PlayerJetpack>() != null)
        {
            Debug.Log("[Jetpack] The player already has a PlayerJetpack component.");
            return;
        }

        Undo.AddComponent<PlayerJetpack>(player.gameObject);
        Selection.activeGameObject = player.gameObject;
        Debug.Log("[Jetpack] PlayerJetpack added; the wear pose and the exhaust colours are now editable.");
    }

    [MenuItem("CS423/商店/重置喷气背包购买状态")]
    private static void ResetPurchase()
    {
        JetpackState.ResetPurchased();
        Debug.Log("[Jetpack] Purchase state cleared. Re-enter Play mode to buy it again.");
    }

    private static GameObject FindShelfModel()
    {
        string[] hints = { "jetpack", "jet pack", "backpack", "back pack", "喷气", "背包", "z-3", "z3" };

        GameObject best = null;
        int bestScore = int.MinValue;

        Transform[] all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);

        foreach (Transform candidate in all)
        {
            if (candidate == null) continue;
            if (!Matches(candidate.name, hints)) continue;
            if (candidate.GetComponentInChildren<Renderer>(true) == null) continue;

            if (candidate.parent != null && Matches(candidate.parent.name, hints)) continue;

            int score = 0;
            for (Transform parent = candidate.parent; parent != null; parent = parent.parent)
            {
                if (parent.name.IndexOf("shelf", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    score += 2;
                    break;
                }
            }

            if (score > bestScore)
            {
                bestScore = score;
                best = candidate.gameObject;
            }
        }

        return best;
    }

    private static bool Matches(string name, string[] hints)
    {
        if (string.IsNullOrEmpty(name)) return false;

        foreach (string hint in hints)
        {
            if (name.IndexOf(hint, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }

        return false;
    }
}
