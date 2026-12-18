using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Health for a zombie plus the feedback that makes ten shovel hits readable.
///
/// One zombie has ten hit points, the shovel takes one per swing, so the player needs
/// to see progress: every hit flashes the model red, nudges the walker into a short
/// stagger and grows a slim health bar above the head. The bar is a pair of unlit
/// quads rather than a canvas, so a row of zombies costs no extra UI batching.
///
/// The component is added by <see cref="ZombieWalker"/> the first time a zombie is
/// created, and it builds its own trigger capsule: the imported zombie model has no
/// collider, and without one the shovel's crosshair ray would pass straight through.
/// </summary>
[DefaultExecutionOrder(20)]
public class ZombieHealth : MonoBehaviour
{
    [Header("Health")]
    [Tooltip("Hit points. The shovel deals one per swing, so ten means ten hits.")]
    [SerializeField] private int maxHealth = 10;

    [Tooltip("Seconds the corpse stays on the lawn before it is removed.")]
    [SerializeField] private float corpseDuration = 1.2f;

    [Header("Hit Feedback")]
    [Tooltip("Colour the model flashes with on every hit.")]
    [SerializeField] private Color flashColor = new Color(1f, 0.28f, 0.24f, 1f);

    [Tooltip("Length of the red flash, in seconds.")]
    [SerializeField] private float flashDuration = 0.16f;

    [Tooltip("How long the zombie stops walking after a hit, in seconds.")]
    [SerializeField] private float staggerDuration = 0.22f;

    [Header("Health Bar")]
    [Tooltip("Show a small bar above the head once the zombie has been hit.")]
    [SerializeField] private bool showHealthBar = true;

    [Tooltip("Gap between the top of the model and the bar, in meters.")]
    [SerializeField] private float barGap = 0.18f;

    [Tooltip("Bar width and height in meters.")]
    [SerializeField] private Vector2 barSize = new Vector2(0.82f, 0.085f);

    [SerializeField] private Color barFillColor = new Color(0.94f, 0.33f, 0.26f, 1f);
    [SerializeField] private Color barBackColor = new Color(0.05f, 0.05f, 0.05f, 0.72f);

    [Header("Death")]
    [Tooltip("Degrees the corpse tips over when it dies.")]
    [SerializeField] private float fallAngle = 84f;

    [Tooltip("Seconds the corpse takes to fall.")]
    [SerializeField] private float fallDuration = 0.42f;

    [Header("Coin Drop")]
    [Tooltip("Chance (0-1) that a killed zombie drops a coin. 0.25 = one kill in four.")]
    [SerializeField, Range(0f, 1f)] private float coinDropChance = 0.25f;

    [Tooltip("Coins credited to the player when a coin drops.")]
    [SerializeField] private int coinValue = 1;

    [Tooltip("Gap between the top of the model and the coin, in meters.")]
    [SerializeField] private float coinGap = 0.22f;

    /// <summary>Raised whenever the zombie loses health but survives.</summary>
    public event Action<ZombieHealth> Damaged;

    /// <summary>Raised once when health reaches zero.</summary>
    public event Action<ZombieHealth> Died;

    private int currentHealth;
    private bool dead;
    private bool coinDropped;

    private Renderer[] renderers;
    private Color[] baseColors;
    private MaterialPropertyBlock block;
    private Coroutine flashRoutine;

    private ZombieWalker walker;
    private Collider bodyCollider;

    private Transform barRoot;
    private Transform barFill;
    private Material barBackMaterial;
    private Material barFillMaterial;
    private float barAnchorHeight;
    private Vector3 barAnchorSide;
    private bool barVisible;

    public int MaxHealth => maxHealth;
    public int CurrentHealth => currentHealth;
    public bool IsDead => dead;
    public float HealthRatio => maxHealth <= 0 ? 0f : (float)currentHealth / maxHealth;

    /// <summary>
    /// Every enabled zombie. Peashooters scan this instead of calling
    /// FindObjectsByType on a timer, which would allocate and walk the whole scene.
    /// </summary>
    private static readonly List<ZombieHealth> active = new List<ZombieHealth>();

    /// <summary>Live view of the registered zombies. Dead ones stay listed for a moment.</summary>
    public static IReadOnlyList<ZombieHealth> Active => active;

    private void OnEnable()
    {
        if (!active.Contains(this)) active.Add(this);
    }

    private void OnDisable()
    {
        active.Remove(this);
    }

    private void Awake()
    {
        walker = GetComponent<ZombieWalker>();

        currentHealth = Mathf.Max(1, maxHealth);

        CacheRenderers();
        EnsureTriggerCollider();
    }

    private void OnDestroy()
    {
        if (barRoot != null) Destroy(barRoot.gameObject);

        // The bar materials are created at run time, so they are not owned by any asset.
        if (barBackMaterial != null) Destroy(barBackMaterial);
        if (barFillMaterial != null) Destroy(barFillMaterial);
    }

    private void LateUpdate()
    {
        if (!barVisible || barRoot == null) return;

        // Billboard in world space; the bar lives outside the zombie hierarchy so the
        // model's yaw and scale never distort it.
        Camera camera = Camera.main;
        if (camera == null) return;

        Vector3 anchor = transform.position + barAnchorSide + Vector3.up * barAnchorHeight;
        barRoot.position = anchor;

        Vector3 toCamera = camera.transform.position - anchor;
        if (toCamera.sqrMagnitude > 0.0001f)
        {
            barRoot.rotation = Quaternion.LookRotation(toCamera.normalized, Vector3.up);
        }
    }

    // --------------------------------------------------------------------- damage

    /// <summary>
    /// Applies damage from the shovel. Returns true when this hit killed the zombie.
    /// </summary>
    public bool TakeDamage(int amount, Vector3 hitPoint)
    {
        if (dead || amount <= 0) return false;

        currentHealth = Mathf.Max(0, currentHealth - amount);

        if (currentHealth <= 0)
        {
            Die();
            return true;
        }

        Damaged?.Invoke(this);

        Flash();
        ShowBar();
        RefreshBar();

        if (walker != null) walker.ApplyStagger(staggerDuration);

        return false;
    }

    /// <summary>
    /// Takes the zombie out of the fight without the corpse fall, for a Chomper that is
    /// swallowing it. Health bar, collider and brain are dropped at once so the plant
    /// stops being bitten and peas stop aiming here; the caller destroys the object once
    /// the pull-in animation has played.
    /// </summary>
    public void Swallowed()
    {
        if (dead)
        {
            Destroy(gameObject);
            return;
        }

        dead = true;

        DropCoin();

        HideBar();

        if (bodyCollider != null) bodyCollider.enabled = false;

        // Stops walking and biting; a disabled component also cancels its coroutines.
        if (walker != null) walker.enabled = false;

        if (flashRoutine != null)
        {
            StopCoroutine(flashRoutine);
            flashRoutine = null;
            ApplyFlash(0f);
        }
    }

    private void Die()
    {
        dead = true;

        Died?.Invoke(this);

        DropCoin();

        HideBar();

        if (bodyCollider != null) bodyCollider.enabled = false;

        // Stop walking/attacking; a disabled component also cancels its coroutines.
        if (walker != null) walker.enabled = false;

        if (flashRoutine != null)
        {
            StopCoroutine(flashRoutine);
            flashRoutine = null;
            ApplyFlash(0f);
        }

        if (isActiveAndEnabled)
        {
            StartCoroutine(DeathRoutine());
        }
        else
        {
            Destroy(gameObject);
        }
    }

    /// <summary>
    /// Rolls the coin drop once per zombie, however it left the fight (shovel kill or
    /// Chomper swallow). The coin is spawned above the head so the death fall, which tips
    /// the model over, cannot bury it in the ground.
    /// </summary>
    private void DropCoin()
    {
        if (coinDropped) return;
        coinDropped = true;

        Vector3 head = transform.position + Vector3.up * 1.6f;

        if (TryGetWorldBounds(out Bounds bounds))
        {
            head = new Vector3(bounds.center.x, bounds.max.y + coinGap, bounds.center.z);
        }

        CoinDrop.TryDrop(head, coinDropChance, coinValue);
    }

    /// <summary>
    /// Tips the corpse over, waits a moment, then removes it. Unscaled waits keep it
    /// working while the game is paused on game over.
    /// </summary>
    private IEnumerator DeathRoutine()
    {
        Quaternion startRotation = transform.rotation;
        Vector3 startPosition = transform.position;
        Quaternion endRotation = startRotation * Quaternion.Euler(-fallAngle, 0f, 0f);
        Vector3 endPosition = startPosition + Vector3.down * 0.12f;

        float duration = Mathf.Max(0.05f, fallDuration);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = 1f - Mathf.Pow(1f - Mathf.Clamp01(elapsed / duration), 3f);

            transform.rotation = Quaternion.Slerp(startRotation, endRotation, t);
            transform.position = Vector3.Lerp(startPosition, endPosition, t);

            yield return null;
        }

        transform.rotation = endRotation;
        transform.position = endPosition;

        yield return new WaitForSecondsRealtime(Mathf.Max(0f, corpseDuration));

        Destroy(gameObject);
    }

    // -------------------------------------------------------------------- visuals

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
        if (material.HasProperty("_BaseColor")) return material.GetColor("_BaseColor");
        return material.color;
    }

    private void Flash()
    {
        if (flashRoutine != null) StopCoroutine(flashRoutine);
        if (!isActiveAndEnabled) return;
        flashRoutine = StartCoroutine(FlashRoutine());
    }

    private IEnumerator FlashRoutine()
    {
        float duration = Mathf.Max(0.05f, flashDuration);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float weight = 1f - Mathf.Clamp01(elapsed / duration);
            ApplyFlash(weight);
            yield return null;
        }

        ApplyFlash(0f);
        flashRoutine = null;
    }

    private void ApplyFlash(float weight)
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
            Color tint = Color.Lerp(baseColors[i], flashColor, weight * 0.85f);
            block.SetColor("_BaseColor", tint);
            block.SetColor("_Color", tint);
            renderer.SetPropertyBlock(block);
        }
    }

    // --------------------------------------------------------------- health bar

    private void ShowBar()
    {
        if (!showHealthBar || barRoot != null) return;

        BuildBar();
        barVisible = barRoot != null;

        if (barRoot != null) barRoot.gameObject.SetActive(true);
    }

    private void HideBar()
    {
        barVisible = false;
        if (barRoot != null) barRoot.gameObject.SetActive(false);
    }

    /// <summary>
    /// Two unlit quads above the head. The fill is left-anchored so shrinking its X
    /// scale drains the bar from right to left, the way a health bar should.
    /// </summary>
    private void BuildBar()
    {
        if (!TryGetWorldBounds(out Bounds bounds)) return;

        barAnchorHeight = bounds.max.y - transform.position.y + barGap;
        barAnchorSide = new Vector3(bounds.center.x - transform.position.x, 0f, bounds.center.z - transform.position.z);

        GameObject root = new GameObject("Zombie Health Bar");
        barRoot = root.transform;

        float width = Mathf.Max(0.1f, barSize.x);
        float height = Mathf.Max(0.02f, barSize.y);

        Transform background = CreateQuad("Back", barRoot, barBackColor);
        background.localScale = new Vector3(width, height, 1f);
        background.localPosition = Vector3.zero;

        barFill = CreateQuad("Fill", barRoot, barFillColor);
        barFill.localScale = new Vector3(width, height * 0.68f, 1f);
        barFill.localPosition = new Vector3(0f, 0f, 0.001f);

        barBackMaterial = background.GetComponent<Renderer>().sharedMaterial;
        barFillMaterial = barFill.GetComponent<Renderer>().sharedMaterial;
    }

    private static Transform CreateQuad(string name, Transform parent, Color color)
    {
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = name;

        // The bar must never block the aim ray that produces the hits.
        Collider collider = quad.GetComponent<Collider>();
        if (collider != null)
        {
            collider.enabled = false;
            Destroy(collider);
        }

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");

        Material material = new Material(shader);
        material.color = color;

        MeshRenderer renderer = quad.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        quad.transform.SetParent(parent, false);
        return quad.transform;
    }

    private void RefreshBar()
    {
        if (barFill == null) return;

        float width = Mathf.Max(0.1f, barSize.x);
        float ratio = Mathf.Clamp01(HealthRatio);

        barFill.localScale = new Vector3(width * ratio, barSize.y * 0.68f, 1f);

        // Keep the left edge pinned while the right edge drains.
        Vector3 position = barFill.localPosition;
        position.x = -width * 0.5f + width * ratio * 0.5f;
        barFill.localPosition = position;
    }

    // ------------------------------------------------------------------- collider

    private void EnsureTriggerCollider()
    {
        if (GetComponentsInChildren<Collider>(true).Length > 0)
        {
            bodyCollider = GetComponentsInChildren<Collider>(true)[0];
            return;
        }

        if (!TryGetWorldBounds(out Bounds bounds)) return;

        Vector3 localSize = transform.InverseTransformVector(bounds.size);
        float height = Mathf.Max(0.4f, localSize.y);

        // Slightly generous radius: this collider only exists so the shovel crosshair has
        // something to hit, and a body that is too thin is frustrating to aim at.
        float radius = Mathf.Clamp(Mathf.Max(localSize.x, localSize.z) * 0.45f, 0.08f, height * 0.5f);

        CapsuleCollider capsule = gameObject.AddComponent<CapsuleCollider>();
        capsule.direction = 1;
        capsule.center = transform.InverseTransformPoint(bounds.center);
        capsule.height = height;
        capsule.radius = radius;

        // A trigger keeps the player and the other zombies from being pushed around;
        // the attack ray is cast with QueryTriggerInteraction.Collide so it still hits.
        capsule.isTrigger = true;

        bodyCollider = capsule;
    }

    private bool TryGetWorldBounds(out Bounds bounds)
    {
        bounds = new Bounds(transform.position, Vector3.zero);
        bool found = false;

        Renderer[] all = GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in all)
        {
            if (IsEffectRenderer(renderer)) continue;
            if (barRoot != null && renderer.transform.IsChildOf(barRoot)) continue;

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
