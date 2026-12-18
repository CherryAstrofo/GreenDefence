using System.Collections;
using UnityEngine;

/// <summary>
/// Lets the player pick up a spawned sunlight by walking into it.
///
/// This script lives on the sunlight prefab, together with the trigger it needs. It owns
/// the whole pick-up lifetime:
///   - the trigger sphere is fitted to the model in Start, after the spawner has applied
///     its random scale, so collection feels the same for every drop;
///   - if <see cref="lifetime"/> is above zero the sunlight shrinks away on its own, which
///     is what keeps sunflower drops from piling up on the lawn;
///   - on collection it credits sunlight, plays the pick-up sound and runs a short
///     pop-and-shrink before removing itself.
///
/// The spawner can still attach this component at run time, see
/// SunlightSpawner.ensurePickupComponent; in that case the defaults below apply.
/// </summary>
[RequireComponent(typeof(SphereCollider))]
public class SunlightPickup : MonoBehaviour
{
    [Header("Pickup")]
    [Tooltip("How much sunlight this pickup is worth.")]
    [SerializeField] private int sunlightAmount = 1;

    [Tooltip("Padding applied when the trigger sphere is fitted to the model bounds.")]
    [SerializeField] private float colliderPadding = 1.15f;

    [Tooltip("Sound played when the player collects this sunlight.")]
    [SerializeField] private AudioClip pickupSound;

    [Tooltip("Pick-up volume, so the effect can sit under the background music.")]
    [Range(0f, 1f)]
    [SerializeField] private float pickupVolume = 0.9f;

    [Header("Lifetime")]
    [Tooltip("Seconds before the sunlight disappears on its own. 0 = never. " +
             "Keeps sunflower drops temporary, exactly like the naturally spawned ones.")]
    [SerializeField] private float lifetime = 20f;

    [Tooltip("Seconds of shrink before the expired sunlight is removed.")]
    [SerializeField] private float expireDuration = 0.35f;

    [Header("Collect Animation")]
    [Tooltip("Seconds the pop-and-shrink animation lasts before the object is removed.")]
    [SerializeField] private float collectDuration = 0.12f;

    private bool collected;

    /// <summary>True when the "no clip assigned" warning has already been shown this session.</summary>
    private static bool warnedMissingSound;

    /// <summary>
    /// How long this drop survives, in seconds. The spawner writes its own value here
    /// before Start runs, so scene settings still win for naturally spawned sunlights.
    /// </summary>
    public float Lifetime
    {
        get { return lifetime; }
        set { lifetime = value; }
    }

    private void Awake()
    {
        SphereCollider trigger = GetComponent<SphereCollider>();
        if (trigger == null)
        {
            trigger = gameObject.AddComponent<SphereCollider>();
        }

        trigger.isTrigger = true;
    }

    private void Start()
    {
        // Scale is applied by the spawner right after Instantiate, so the fit has to wait
        // until Start; fitting in Awake would size the trigger to the unscaled prefab.
        SphereCollider trigger = GetComponent<SphereCollider>();
        if (trigger != null)
        {
            FitColliderToModel(trigger);
        }

        if (lifetime > 0f)
        {
            StartCoroutine(ExpireAfterLifetime());
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (collected) return;

        // The player is recognised by the first-person controller or the Player tag.
        bool isPlayer = other.GetComponentInParent<FirstPersonController>() != null
                        || other.CompareTag("Player");
        if (!isPlayer) return;

        Collect();
    }

    private void Collect()
    {
        collected = true;

        // Disable the trigger immediately so a second collider cannot double-count.
        Collider trigger = GetComponent<Collider>();
        if (trigger != null) trigger.enabled = false;

        GameState.Instance.AddSunlight(sunlightAmount);

        if (pickupSound != null)
        {
            AudioSource.PlayClipAtPoint(pickupSound, transform.position, Mathf.Clamp01(pickupVolume));
        }
        else if (!warnedMissingSound)
        {
            // Most likely the setup tool has not wired the prefab yet; say so once.
            warnedMissingSound = true;
            Debug.LogWarning("[Sunlight] No pick-up clip assigned. Run \"CS423/音频/设置阳光拾取音效\".", this);
        }

        StartCoroutine(CollectRoutine());
    }

    /// <summary>
    /// Quick pop then shrink, so the pickup reads as "consumed" instead of vanishing.
    /// </summary>
    private IEnumerator CollectRoutine()
    {
        Vector3 startScale = transform.localScale;
        float duration = Mathf.Max(0.01f, collectDuration);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);

            // First half: pop to 1.25x. Second half: shrink to zero.
            float scale = t < 0.5f
                ? Mathf.Lerp(1f, 1.25f, t * 2f)
                : Mathf.Lerp(1.25f, 0f, (t - 0.5f) * 2f);

            transform.localScale = startScale * scale;
            yield return null;
        }

        Destroy(gameObject);
    }

    /// <summary>
    /// Ages out an uncollected drop: a short shrink, then removal. Aborts if the player
    /// grabs it mid-fade, because the collect animation then owns the object.
    /// </summary>
    private IEnumerator ExpireAfterLifetime()
    {
        yield return new WaitForSeconds(lifetime);

        if (collected) yield break;

        Vector3 startScale = transform.localScale;
        float duration = Mathf.Max(0.01f, expireDuration);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            if (collected) yield break;

            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            transform.localScale = startScale * (1f - t * t);

            yield return null;
        }

        // Removing the trigger first guarantees the final frame cannot still collect it.
        Collider trigger = GetComponent<Collider>();
        if (trigger != null) trigger.enabled = false;

        Destroy(gameObject);
    }

    /// <summary>
    /// Sizes the trigger sphere from the renderer bounds. Works even though the
    /// prefab root is scaled 20x, because bounds are converted back to local space.
    /// </summary>
    private void FitColliderToModel(SphereCollider trigger)
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            trigger.radius = 0.5f;
            return;
        }

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }

        Vector3 scale = transform.lossyScale;
        float safeX = Mathf.Max(Mathf.Abs(scale.x), 0.0001f);
        float safeY = Mathf.Max(Mathf.Abs(scale.y), 0.0001f);
        float safeZ = Mathf.Max(Mathf.Abs(scale.z), 0.0001f);

        float localRadius = Mathf.Max(
            bounds.extents.x / safeX,
            Mathf.Max(bounds.extents.y / safeY, bounds.extents.z / safeZ));

        trigger.center = transform.InverseTransformPoint(bounds.center);
        trigger.radius = localRadius * colliderPadding;
    }
}
