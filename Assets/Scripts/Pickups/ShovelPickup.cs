using UnityEngine;

/// <summary>
/// The shovel lying next to the house. Aim at it, press E, and it moves into the
/// player's hotbar as a new tool slot.
///
/// The object does not need a hand-made collider: the bounds of the rendered model
/// are measured once in Awake and a BoxCollider is fitted to them, which keeps the
/// pickup clickable no matter how the FBX was scaled on import.
///
/// While the player looks at it, every renderer is tinted through a
/// MaterialPropertyBlock. That highlights the pickup without instancing materials,
/// so the shared FBX material is never modified.
/// </summary>
public class ShovelPickup : InteractableBase
{
    [Header("Pickup")]
    [Tooltip("Name written into the hotbar slot.")]
    [SerializeField] private string toolName = "SHOVEL";

    [Header("Highlight")]
    [Tooltip("Colour the model is tinted with while the crosshair rests on it.")]
    [SerializeField] private Color glowColor = new Color(1f, 0.86f, 0.42f, 1f);

    [Tooltip("How fast the tint fades in / out.")]
    [SerializeField] private float highlightSpeed = 12f;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private Renderer[] renderers;
    private Color[] baseColors;
    private MaterialPropertyBlock block;

    private bool taken;
    private bool highlightTarget;
    private float highlightWeight;

    public string ToolName => toolName;

    /// <summary>Fills the tool name / prompt from the setup script.</summary>
    public void Configure(string name)
    {
        toolName = name;
        prompt = "TAKE " + name.ToUpperInvariant();
    }

    private void Awake()
    {
        CacheRenderers();
        EnsureCollider();
    }

    private void Update()
    {
        float target = highlightTarget ? 1f : 0f;
        if (Mathf.Approximately(highlightWeight, target)) return;

        highlightWeight = Mathf.MoveTowards(highlightWeight, target, highlightSpeed * Time.deltaTime);
        ApplyTint(highlightWeight);
    }

    public override bool CanInteract(GameObject interactor)
    {
        return !taken && base.CanInteract(interactor);
    }

    public override void SetHighlighted(bool highlighted)
    {
        highlightTarget = highlighted;
    }

    public override void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor)) return;

        PlayerShovel shovel = interactor.GetComponent<PlayerShovel>();
        if (shovel == null) shovel = FindAnyObjectByType<PlayerShovel>();
        if (shovel == null) return;

        // EquipShovel also pushes the new slot into the hotbar.
        if (!shovel.EquipShovel(this)) return;

        taken = true;
        SetHighlighted(false);

        // The model is a runtime instance, so removing it cannot touch the FBX asset.
        Destroy(gameObject);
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
            Color tint = Color.Lerp(baseColors[i], glowColor, weight * 0.7f);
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
            if (collider.enabled) return;
        }

        if (!TryGetWorldBounds(out Bounds bounds)) return;

        BoxCollider box = gameObject.AddComponent<BoxCollider>();

        // Convert the world bounds into this object's local space, so the box keeps
        // hugging the model once the root is rotated or scaled.
        box.center = transform.InverseTransformPoint(bounds.center);
        box.size = transform.InverseTransformVector(bounds.size) * 1.12f;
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
