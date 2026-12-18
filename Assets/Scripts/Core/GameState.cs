using System;
using UnityEngine;

/// <summary>
/// Single source of truth for the run-time game stats:
/// sunlight, coins and health.
///
/// Design notes:
///   - One instance only. The static Instance getter creates the object on demand,
///     so no scene setup is required.
///   - Nothing in here touches the UI. Other systems subscribe to Changed / Died
///     and refresh themselves, which keeps state and presentation separated.
///   - All mutators clamp their values, so callers can never push health below 0
///     or above MaxHealth.
/// </summary>
[DefaultExecutionOrder(-100)]
public class GameState : MonoBehaviour
{
    [Header("Starting Values")]
    [Tooltip("Sunlight the player owns when the game starts.")]
    [SerializeField] private int startingSunlight = 0;

    [Tooltip("Coins the player owns when the game starts.")]
    [SerializeField] private int startingCoins = 0;

    [Tooltip("Maximum health. Health also starts at this value.")]
    [SerializeField] private int maxHealth = 20;

    private static GameState instance;

    private int sunlight;
    private int coins;
    private int health;

    /// <summary>Global access point. Creates a hidden host object if none exists yet.</summary>
    public static GameState Instance
    {
        get
        {
            if (instance != null) return instance;

            instance = FindAnyObjectByType<GameState>();
            if (instance == null)
            {
                GameObject host = new GameObject("Game State");
                instance = host.AddComponent<GameState>();
            }

            return instance;
        }
    }

    public int Sunlight => sunlight;
    public int Coins => coins;
    public int Health => health;
    public int MaxHealth => maxHealth;
    public bool IsDead => health <= 0;

    /// <summary>Raised after any stat changes. The HUD listens to this.</summary>
    public event Action Changed;

    /// <summary>Raised once when health reaches 0.</summary>
    public event Action Died;

    private void Awake()
    {
        // Keep only the first instance alive; duplicates (e.g. after a scene reload) are removed.
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);

        ResetState();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    /// <summary>Restores every stat to its starting value.</summary>
    public void ResetState()
    {
        sunlight = Mathf.Max(0, startingSunlight);
        coins = Mathf.Max(0, startingCoins);
        health = Mathf.Max(1, maxHealth);

        Changed?.Invoke();
    }

    // ------------------------------------------------------------------ sunlight

    public void AddSunlight(int amount)
    {
        if (amount <= 0) return;

        sunlight += amount;
        Changed?.Invoke();
    }

    /// <summary>Spends sunlight if affordable. Returns false and changes nothing otherwise.</summary>
    public bool SpendSunlight(int amount)
    {
        if (amount <= 0) return true;
        if (sunlight < amount) return false;

        sunlight -= amount;
        Changed?.Invoke();
        return true;
    }

    // --------------------------------------------------------------------- coins

    public void AddCoins(int amount)
    {
        if (amount <= 0) return;

        coins += amount;
        Changed?.Invoke();
    }

    /// <summary>Spends coins if affordable. Returns false and changes nothing otherwise.</summary>
    public bool SpendCoins(int amount)
    {
        if (amount <= 0) return true;
        if (coins < amount) return false;

        coins -= amount;
        Changed?.Invoke();
        return true;
    }

    // -------------------------------------------------------------------- health

    public void TakeDamage(int amount)
    {
        if (amount <= 0 || IsDead) return;

        health = Mathf.Max(0, health - amount);
        Changed?.Invoke();

        if (health == 0)
        {
            Died?.Invoke();
        }
    }

    public void Heal(int amount)
    {
        if (amount <= 0 || IsDead) return;

        health = Mathf.Min(maxHealth, health + amount);
        Changed?.Invoke();
    }
}
