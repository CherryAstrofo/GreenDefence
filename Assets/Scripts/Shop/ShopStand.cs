using UnityEngine;

/// <summary>
/// A flowerpot on the shelf that the player can buy with coins.
///
/// The object stays on the shelf as the display model; a purchase does not remove it.
/// What the player receives is a clone of <see cref="ModelTemplate"/> (this object by
/// default) which <see cref="PlayerCarryItem"/> puts in their hand, so the bought pot
/// keeps the exact mesh, material and scale the scene author placed on the shelf.
///
/// The buying flow itself (price check, spend, refund, burst, highlight) lives in
/// <see cref="ShopItemBase"/>; this class only decides how a pot is handed over.
/// </summary>
public class ShopStand : ShopItemBase
{
    [Header("Item")]
    [Tooltip("Name shown in the trade HUD and in the hotbar slot.")]
    [SerializeField] private string itemName = "Flower Pot";

    [Tooltip("Price in coins. GameState.Coins is checked before the purchase.")]
    [SerializeField] private int price = 1;

    [Tooltip("Model cloned into the player's hand. Empty = this object.")]
    [SerializeField] private GameObject modelTemplate;

    [Tooltip("Hotbar icon for the bought item. Empty = a generated flowerpot icon.")]
    [SerializeField] private Sprite icon;

    public override string ItemName => itemName;
    public override int Price => Mathf.Max(0, price);

    /// <summary>The object cloned into the player's hand.</summary>
    public GameObject ModelTemplate => modelTemplate != null ? modelTemplate : gameObject;

    /// <summary>Icon passed to the hotbar slot.</summary>
    public Sprite Icon => icon != null ? icon : ShopArt.FlowerpotIcon;

    protected override bool CanDeliver(GameObject interactor)
    {
        if (FindCarry(interactor) != null) return true;

        Debug.LogWarning("[Shop] No PlayerCarryItem found; purchase cancelled.", this);
        return false;
    }

    protected override bool Deliver(GameObject interactor)
    {
        PlayerCarryItem carry = FindCarry(interactor);
        if (carry == null) return false;

        carry.AddItem(ItemName, ModelTemplate, Icon);
        return true;
    }

    private static PlayerCarryItem FindCarry(GameObject interactor)
    {
        PlayerCarryItem carry = interactor != null ? interactor.GetComponent<PlayerCarryItem>() : null;
        if (carry == null) carry = Object.FindAnyObjectByType<PlayerCarryItem>();
        return carry;
    }
}
