/// <summary>
/// The small slice of a shelf item that the price panel needs: what it is called and
/// what it costs.
///
/// <see cref="ShopHud"/> is shared by every stand in the project (flowerpot, jetpack,
/// and anything added later), so it talks to this interface instead of one concrete
/// shop class.
/// </summary>
public interface IShopItem
{
    /// <summary>Name shown in the trade HUD.</summary>
    string ItemName { get; }

    /// <summary>Price in coins.</summary>
    int Price { get; }
}
