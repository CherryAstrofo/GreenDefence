using UnityEngine;

/// <summary>
/// The jetpack on the shelf: costs 30 coins, can be bought once per session, and the
/// purchase puts the model on the player's back instead of in their hand.
///
/// The item is "worn" rather than carried, so it does not go through
/// <see cref="PlayerCarryItem"/> or the hotbar: <see cref="PlayerJetpack"/> clones the
/// shelf model, scales it to the configured wear height, mounts it behind the chest and
/// builds the two exhaust trails. Once sold the stand removes itself, and
/// <see cref="JetpackState"/> keeps it sold across scene reloads.
/// </summary>
[AddComponentMenu("CS423/Shop/Jetpack Shop (30 coins)")]
public class JetpackShop : ShopItemBase
{
    [Header("Item")]
    [Tooltip("Name shown in the trade HUD.")]
    [SerializeField] private string itemName = "Jetpack";

    [Tooltip("Price in coins.")]
    [SerializeField] private int price = 30;

    [Tooltip("Model cloned onto the player's back. Empty = this object.")]
    [SerializeField] private GameObject modelTemplate;

    [Header("Sold out")]
    [Tooltip("Hide the shelf model once it has been bought.")]
    [SerializeField] private bool hideWhenSold = true;

    public override string ItemName => itemName;
    public override int Price => Mathf.Max(0, price);
    public override bool IsSoldOut => JetpackState.Purchased;

    /// <summary>Model copied onto the player's back.</summary>
    public GameObject ModelTemplate => modelTemplate != null ? modelTemplate : gameObject;

    protected override bool CanDeliver(GameObject interactor)
    {
        if (FindPlayer(interactor) != null) return true;

        Debug.LogWarning("[Jetpack] No FirstPersonController found; purchase cancelled.", this);
        return false;
    }

    protected override bool Deliver(GameObject interactor)
    {
        FirstPersonController player = FindPlayer(interactor);
        if (player == null) return false;

        PlayerJetpack jetpack = player.GetComponent<PlayerJetpack>();
        if (jetpack == null) jetpack = player.gameObject.AddComponent<PlayerJetpack>();

        if (!EquipOn(jetpack)) return false;

        JetpackState.MarkPurchased();

        WaveAnnouncementUI.Show("JETPACK EQUIPPED", "Hold SPACE to fly", 3.6f);

        return true;
    }

    /// <summary>
    /// Puts this shop's model on the given player. The fit (position, rotation, height)
    /// belongs to <see cref="PlayerJetpack"/>, so the same pose is used whether the
    /// purchase happens now or a scene reload re-equips it.
    /// </summary>
    public bool EquipOn(PlayerJetpack jetpack)
    {
        if (jetpack == null) return false;
        return jetpack.Equip(ModelTemplate);
    }

    /// <summary>Restores the "already sold" look after a scene reload.</summary>
    public void ApplySoldState()
    {
        if (!IsSoldOut) return;
        if (hideWhenSold && gameObject.activeSelf) gameObject.SetActive(false);
    }

    protected override void OnPurchased()
    {
        if (hideWhenSold) gameObject.SetActive(false);
    }

    private static FirstPersonController FindPlayer(GameObject interactor)
    {
        FirstPersonController player = interactor != null
            ? interactor.GetComponent<FirstPersonController>()
            : null;

        if (player == null) player = Object.FindAnyObjectByType<FirstPersonController>();
        return player;
    }
}
