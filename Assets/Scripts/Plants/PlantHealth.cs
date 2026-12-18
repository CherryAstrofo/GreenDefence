using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Health for a planted object plus the "got bitten" feedback.
///
/// Attached at planting time by <see cref="PlantPlacer"/>, so the same script works for
/// the sunflower (5 HP), the wall-nut (tanky) and anything added later. On death it frees
/// its <see cref="PlantGrid"/> cell immediately, which is what lets zombies walk on and
/// the player replant the same spot.
/// </summary>
public class PlantHealth : MonoBehaviour
{
    [Header("Health")]
    [Tooltip("Starting and maximum health. Sunflower = 5.")]
    [SerializeField] private int maxHealth = 5;

    [Tooltip("Seconds the corpse stays before it is removed.")]
    [SerializeField] private float deathDelay = 0.2f;

    [Header("Hit Shake")]
    [Tooltip("Length of the shake played on every bite, in seconds.")]
    [SerializeField] private float shakeDuration = 0.25f;

    [Tooltip("Peak sideways offset of the shake, in meters.")]
    [SerializeField] private float shakeAmplitude = 0.09f;

    [Tooltip("How fast the shake oscillates. Higher = more vibration-like.")]
    [SerializeField] private float shakeFrequency = 34f;

    /// <summary>Raised whenever the plant loses health but survives.</summary>
    public event Action<PlantHealth> Damaged;

    /// <summary>Raised once when health reaches zero.</summary>
    public event Action<PlantHealth> Died;

    private int currentHealth;
    private bool dead;

    private Vector3 restLocalPosition;
    private Coroutine shakeRoutine;

    public int MaxHealth => maxHealth;
    public int CurrentHealth => currentHealth;
    public bool IsDead => dead;

    /// <summary>0..1, handy for a health bar or a color tint later on.</summary>
    public float HealthRatio => maxHealth <= 0 ? 0f : (float)currentHealth / maxHealth;

    private void Start()
    {
        // Captured here, not in Awake: the placer has already moved the plant onto its
        // grid cell by now, and the shake must return to that exact spot.
        restLocalPosition = transform.localPosition;
        currentHealth = maxHealth;
    }

    /// <summary>
    /// Applies the definition's health. Called right after Instantiate.
    /// </summary>
    public void Configure(int health)
    {
        maxHealth = Mathf.Max(1, health);
        currentHealth = maxHealth;
    }

    public void TakeDamage(int amount)
    {
        if (dead || amount <= 0) return;

        currentHealth = Mathf.Max(0, currentHealth - amount);

        if (currentHealth > 0)
        {
            Damaged?.Invoke(this);
            PlayHitShake();
            return;
        }

        Die();
    }

    private void Die()
    {
        dead = true;

        Died?.Invoke(this);

        // Free the slot at once, so the grid stops reporting it as occupied.
        PlantGrid grid = PlantGrid.Instance;
        if (grid != null)
        {
            grid.ReleaseByInstance(gameObject);
        }

        // Stop any running shake so the corpse is not left offset.
        if (shakeRoutine != null)
        {
            StopCoroutine(shakeRoutine);
            shakeRoutine = null;
            transform.localPosition = restLocalPosition;
        }

        Destroy(gameObject, Mathf.Max(0f, deathDelay));
    }

    private void PlayHitShake()
    {
        if (!isActiveAndEnabled) return;

        if (shakeRoutine != null)
        {
            StopCoroutine(shakeRoutine);
            transform.localPosition = restLocalPosition;
        }

        shakeRoutine = StartCoroutine(ShakeRoutine());
    }

    /// <summary>
    /// Damped sine on X (with a little Z) so the plant wobbles sideways and settles.
    /// The amplitude is in world meters and converted into the parent's space: a plant in a
    /// roof pot hangs under a 30x scaled pot, and a raw local offset would be magnified 30x.
    /// </summary>
    private IEnumerator ShakeRoutine()
    {
        float duration = Mathf.Max(0.05f, shakeDuration);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;

            float falloff = 1f - Mathf.Clamp01(elapsed / duration);
            float offset = Mathf.Sin(elapsed * shakeFrequency) * shakeAmplitude * falloff;

            Vector3 worldOffset = new Vector3(offset, 0f, offset * 0.35f);
            transform.localPosition = restLocalPosition + ToLocalOffset(worldOffset);

            yield return null;
        }

        transform.localPosition = restLocalPosition;
        shakeRoutine = null;
    }

    /// <summary>Converts a world-space nudge into the offset this transform needs locally.</summary>
    private Vector3 ToLocalOffset(Vector3 worldOffset)
    {
        return transform.parent != null
            ? transform.parent.InverseTransformVector(worldOffset)
            : worldOffset;
    }
}
