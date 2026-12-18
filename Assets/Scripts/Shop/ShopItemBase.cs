using UnityEngine;

/// <summary>
/// Shared behaviour of every shelf item that can be bought with coins:
/// the highlight tint, the price prompt, the "not enough coins" refusal and the
/// purchase feedback.
///
/// A concrete shop only answers two questions:
///   <see cref="CanDeliver"/> - can the player receive the item right now? (no money taken yet)
///   <see cref="Deliver"/>    - hand the item over, after <see cref="GameState.SpendCoins"/> succeeded.
///
/// If <see cref="Deliver"/> fails the base class refunds the coins, so a purchase can
/// never leave the player both poorer and empty-handed.
/// </summary>
public abstract class ShopItemBase : InteractableBase, IShopItem
{
    [Header("Highlight")]
    [Tooltip("Colour the model is tinted with while the crosshair rests on it.")]
    [SerializeField] private Color glowColor = new Color(1f, 0.86f, 0.42f, 1f);

    [Tooltip("How fast the tint fades in / out.")]
    [SerializeField] private float highlightSpeed = 12f;

    [Header("Feedback")]
    [Tooltip("Colour of the small burst thrown up when a purchase succeeds.")]
    [SerializeField] private Color purchaseBurstColor = new Color(1f, 0.85f, 0.35f, 1f);

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private Renderer[] renderers;
    private Color[] baseColors;
    private MaterialPropertyBlock block;

    private bool highlightTarget;
    private float highlightWeight;

    public abstract string ItemName { get; }
    public abstract int Price { get; }

    /// <summary>True once the item can no longer be bought. Shops that are not single-use keep false.</summary>
    public virtual bool IsSoldOut => false;

    public override string Prompt
    {
        get
        {
            return IsSoldOut ? "SOLD OUT" : "BUY " + ItemName.ToUpperInvariant();
        }
    }

    /// <summary>
    /// False: the shop panel already shows the key and the price, so the generic
    /// "press E" pill would only duplicate it under the crosshair.
    /// </summary>
    public override bool ShowsDefaultPrompt => false;

    public override bool CanInteract(GameObject interactor)
    {
        return base.CanInteract(interactor) && !IsSoldOut;
    }

    protected virtual void Awake()
    {
        CacheRenderers();
        EnsureCollider();
    }

    protected virtual void Update()
    {
        float target = highlightTarget ? 1f : 0f;
        if (Mathf.Approximately(highlightWeight, target)) return;

        highlightWeight = Mathf.MoveTowards(highlightWeight, target, highlightSpeed * Time.deltaTime);
        ApplyTint(highlightWeight);
    }

    public override void SetHighlighted(bool highlighted)
    {
        highlightTarget = highlighted;

        if (highlighted) ShopHud.Instance.Show(this);
        else ShopHud.Instance.Hide(this);
    }

    public override void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor)) return;

        GameState state = GameState.Instance;
        if (state == null) return;

        if (state.Coins < Price)
        {
            ShopHud.Instance.NotifyDenied();
            return;
        }

        // Refuse before taking the money: without a valid receiver the item would vanish.
        if (!CanDeliver(interactor)) return;

        if (!state.SpendCoins(Price))
        {
            ShopHud.Instance.NotifyDenied();
            return;
        }

        if (!Deliver(interactor))
        {
            // The player paid for something they did not get; give the coins back.
            state.AddCoins(Price);
            ShopHud.Instance.NotifyDenied();
            return;
        }

        ShopHud.Instance.NotifyPurchased();
        BurstEffect.Spawn(transform.position + Vector3.up * 0.12f, 14, purchaseBurstColor, 0.8f, 2.2f);
        OnPurchased();
    }

    /// <summary>Checks the receiver without side effects. Runs before the coins are taken.</summary>
    protected abstract bool CanDeliver(GameObject interactor);

    /// <summary>Hands the item over. Returning false refunds the purchase.</summary>
    protected abstract bool Deliver(GameObject interactor);

    /// <summary>Hook for subclasses that change the shelf after a successful purchase.</summary>
    protected virtual void OnPurchased()
    {
    }

    // ------------------------------------------------------------------ visuals

    private void CacheRenderers()
    {
        Renderer[] all = GetComponentsInChildren<Renderer>(true);

        int count = 0;
        foreach (Renderer renderer in all)
        {
            if (IsEffectRenderer(renderer)) continue;
            count++;
        }

        renderers = new Renderer[count];
        baseColors = new Color[count];
        block = new MaterialPropertyBlock();

        int index = 0;
        foreach (Renderer renderer in all)
        {
            if (IsEffectRenderer(renderer)) continue;

            renderers[index] = renderer;
            baseColors[index] = ReadBaseColor(renderer);
            index++;
        }
    }

    private static bool IsEffectRenderer(Renderer renderer)
    {
        return renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer;
    }

    private static Color ReadBaseColor(Renderer renderer)
    {
        Material material = renderer.sharedMaterial;
        if (material == null) return Color.white;
        if (material.HasProperty(BaseColorId)) return material.GetColor(BaseColorId);
        return material.color;
    }

    private void ApplyTint(float weight)
    {
        if (renderers == null) return;

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null) continue;

            if (weight <= 0.001f)
            {
                renderer.SetPropertyBlock(null);
                continue;
            }

            block.Clear();
            Color tint = Color.Lerp(baseColors[i], glowColor, weight * 0.65f);
            block.SetColor(BaseColorId, tint);
            block.SetColor(ColorId, tint);
            renderer.SetPropertyBlock(block);
        }
    }

    // ----------------------------------------------------------------- collider

    private void EnsureCollider()
    {
        Collider[] existing = GetComponentsInChildren<Collider>(true);
        foreach (Collider collider in existing)
        {
            // A trigger is invisible to the interaction ray (it ignores triggers), so
            // only a solid collider counts as "already set up".
            if (collider.enabled && !collider.isTrigger) return;
        }

        if (!TryGetWorldBounds(out Bounds bounds)) return;

        BoxCollider box = gameObject.AddComponent<BoxCollider>();

        // Slight padding makes a small item easier to aim at from across the room.
        box.center = transform.InverseTransformPoint(bounds.center);
        box.size = transform.InverseTransformVector(bounds.size) * 1.15f;
        box.isTrigger = false;
    }

    private bool TryGetWorldBounds(out Bounds bounds)
    {
        bounds = new Bounds(transform.position, Vector3.zero);
        bool found = false;

        Renderer[] all = GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in all)
        {
            if (IsEffectRenderer(renderer)) continue;

            if (!found)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return found;
    }
}
