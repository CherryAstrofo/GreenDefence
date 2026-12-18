using System.Collections;
using UnityEngine;

/// <summary>
/// Sunflower behaviour: after a short delay it drops one sunlight pickup, then keeps
/// dropping one every Production Interval seconds.
///
/// Attach this to the sunflower prefab and point Sunlight Prefab at
/// Assets/Prefabs/sunlight.prefab, so the behaviour travels with the model.
/// <see cref="PlantPlacer"/> only injects the prefab when it is still empty, so a
/// reference authored inside the prefab is never overwritten.
/// </summary>
public class Sunflower : MonoBehaviour
{
    [Header("Production")]
    [Tooltip("Sunlight prefab dropped by this plant.")]
    [SerializeField] private GameObject sunlightPrefab;

    [Tooltip("Delay before the first drop, in seconds.")]
    [SerializeField] private float initialDelay = 4f;

    [Tooltip("Seconds between two drops.")]
    [SerializeField] private float productionInterval = 8f;

    [Tooltip("Spawn point offset from the plant origin. Y is used as a fallback height.")]
    [SerializeField] private Vector3 spawnOffset = new Vector3(0f, 0.15f, 0f);

    [Tooltip("Random horizontal scatter so drops do not stack on one point.")]
    [SerializeField] private float scatterRadius = 0.2f;

    [Header("Spawn Height")]
    [Tooltip("Drop from the top of the model (the flower head) instead of the pivot. " +
             "Measured from the renderers at Start, so it fits any model scale.")]
    [SerializeField] private bool spawnAtModelTop = true;

    [Tooltip("Fraction of the measured model height used as the drop height.")]
    [SerializeField, Range(0.1f, 1f)] private float modelTopRatio = 0.85f;

    [Header("Animation")]
    [Tooltip("Seconds after the Produce clip starts before the sunlight appears (the clip's " +
             "peak stretch is around 0.42 s). Ignored when the plant has no Produce clip.")]
    [SerializeField] private float produceAnimDelay = 0.42f;

    /// <summary>Height above the plant origin that sunlight appears at.</summary>
    private float resolvedHeight;

    private bool warnedMissingPrefab;
    private PlantAnimator plantAnimator;

    /// <summary>Lets the placer hand the sunlight prefab to a runtime-generated placeholder.</summary>
    public GameObject SunlightPrefab
    {
        set { sunlightPrefab = value; }
        get { return sunlightPrefab; }
    }

    private void Start()
    {
        plantAnimator = GetComponent<PlantAnimator>();

        resolvedHeight = spawnOffset.y;

        if (spawnAtModelTop)
        {
            resolvedHeight = Mathf.Max(resolvedHeight, MeasureModelHeight() * modelTopRatio);
        }

        StartCoroutine(ProduceLoop());
    }

    private IEnumerator ProduceLoop()
    {
        yield return new WaitForSeconds(Mathf.Max(0f, initialDelay));

        while (true)
        {
            Produce();
            yield return new WaitForSeconds(Mathf.Max(0.1f, productionInterval));
        }
    }

    private void Produce()
    {
        if (sunlightPrefab == null)
        {
            // Warn once; repeating it every cycle would flood the console.
            if (!warnedMissingPrefab)
            {
                warnedMissingPrefab = true;
                Debug.LogWarning("[Sunflower] No sunlight prefab assigned, nothing to drop. " +
                                 "Assign Assets/Prefabs/sunlight.prefab on the Sunflower component.", this);
            }

            return;
        }

        // Play the "giving sun" clip and drop the pickup at its peak stretch, so the sun
        // pops out of the flower head instead of appearing while the plant is still idle.
        if (plantAnimator != null && plantAnimator.PlayAction("Produce"))
        {
            StartCoroutine(ProduceDelayed(Mathf.Max(0f, produceAnimDelay)));
            return;
        }

        SpawnSun();
    }

    private IEnumerator ProduceDelayed(float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        SpawnSun();
    }

    private void SpawnSun()
    {
        if (sunlightPrefab == null) return;

        Vector2 scatter = Random.insideUnitCircle * scatterRadius;
        Vector3 position = transform.position + new Vector3(
            spawnOffset.x + scatter.x,
            resolvedHeight,
            spawnOffset.z + scatter.y);

        GameObject sunlight = Instantiate(sunlightPrefab, position, Quaternion.identity);

        // Guarantee the drop is collectable even if the prefab has no pickup component.
        if (!sunlight.TryGetComponent(out SunlightPickup _))
        {
            sunlight.AddComponent<SunlightPickup>();
        }
    }

    /// <summary>
    /// World-space height of the tallest renderer above the plant origin. Particle and
    /// line renderers are ignored because their bounds are unreliable at Start.
    /// </summary>
    private float MeasureModelHeight()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return 0f;

        bool found = false;
        Bounds bounds = new Bounds(transform.position, Vector3.zero);

        foreach (Renderer renderer in renderers)
        {
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer)
            {
                continue;
            }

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

        return found ? Mathf.Max(0f, bounds.max.y - transform.position.y) : 0f;
    }
}
