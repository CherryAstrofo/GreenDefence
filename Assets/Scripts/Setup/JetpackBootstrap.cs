using System;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Zero-setup glue for the jetpack shelf, in the same spirit as
/// <see cref="ShopBootstrap"/>.
///
/// The author only has to drop the jetpack model on the shelf and save the scene; this
/// bootstrap then, once per scene load:
///   1. makes sure the player carries a <see cref="PlayerJetpack"/> component;
///   2. turns the model on the shelf into a 30-coin <see cref="JetpackShop"/> if it is
///      not one already (the collider is fitted by <see cref="ShopItemBase"/>);
///   3. after a reload of an already-bought jetpack, hides the sold stand again and
///      puts the jetpack back on the player, because <see cref="JetpackState"/> keeps
///      the purchase alive across scenes while the model itself does not survive.
/// </summary>
public static class JetpackBootstrap
{
    private static readonly string[] NameHints =
    {
        "jetpack", "jet pack", "backpack", "back pack", "喷气", "背包", "z-3", "z3"
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;

        Setup();
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Setup();
    }

    private static void Setup()
    {
        FirstPersonController player = UnityEngine.Object.FindAnyObjectByType<FirstPersonController>();
        if (player == null) return;

        PlayerJetpack jetpack = player.GetComponent<PlayerJetpack>();
        if (jetpack == null) jetpack = player.gameObject.AddComponent<PlayerJetpack>();

        JetpackShop shop = UnityEngine.Object.FindAnyObjectByType<JetpackShop>();
        if (shop == null)
        {
            GameObject model = FindShelfModel(player.transform);
            if (model != null)
            {
                shop = AttachShop(model);
            }
            else
            {
                Debug.LogWarning("[Jetpack] No jetpack model found in this scene. " +
                                 "Name the object 'Z-3_Jetpack' (or use CS423 > 商店 > " +
                                 "把选中对象设为喷气背包商品) so it can become a 30-coin stand.");
            }
        }

        if (!JetpackState.Purchased) return;

        if (shop != null)
        {
            if (!jetpack.IsWearing) shop.EquipOn(jetpack);
            shop.ApplySoldState();
        }
    }

    /// <summary>
    /// Finds the jetpack model the author placed on the shelf. Matches by name and keeps
    /// the outermost matching object, because an imported FBX root and its mesh child
    /// usually share the same name. Anything already under the player is skipped, so the
    /// worn copy can never be mistaken for the shelf item.
    /// </summary>
    private static GameObject FindShelfModel(Transform player)
    {
        GameObject best = null;
        int bestScore = int.MinValue;

        Transform[] all = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);

        foreach (Transform candidate in all)
        {
            if (candidate == null) continue;
            if (!Matches(candidate.name)) continue;
            if (candidate.IsChildOf(player)) continue;
            if (candidate.GetComponentInChildren<Renderer>(true) == null) continue;

            // Keep the outermost match: a model and its child share the name, and the
            // stand must sit on the object the player aims at.
            if (candidate.parent != null && Matches(candidate.parent.name)) continue;

            int score = 0;

            // A shelf parent wins over a stray copy lying elsewhere in the scene.
            for (Transform parent = candidate.parent; parent != null; parent = parent.parent)
            {
                if (parent.name.IndexOf("shelf", StringComparison.OrdinalIgnoreCase) >= 0)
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

    private static bool Matches(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;

        foreach (string hint in NameHints)
        {
            if (name.IndexOf(hint, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }

        return false;
    }

    private static JetpackShop AttachShop(GameObject model)
    {
        JetpackShop shop = model.GetComponent<JetpackShop>();
        if (shop != null) return shop;

        shop = model.AddComponent<JetpackShop>();
        Debug.Log("[Jetpack] " + model.name + " is now a 30-coin jetpack stand.", model);
        return shop;
    }
}
