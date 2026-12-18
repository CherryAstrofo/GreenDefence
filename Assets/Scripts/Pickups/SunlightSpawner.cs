using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spawns the sunlight prefab at random points inside a rectangular area on one terrain,
/// one every random time interval.
///
/// Why an explicit area: the scene contains several terrains (Meadow_Terrain, SideWay1,
/// SideWay2, FrontFloor). Sampling "all active terrains" drops sunlight onto the roads too,
/// so the spawn area is limited to one terrain plus a hand-tuned rectangle.
///
/// Setup:
///   1. Put this script on an empty GameObject "SunlightSpawner" under the scene root.
///   2. Drag Assets/Prefabs/sunlight.prefab into Sunlight Prefab.
///   3. Drag Meadow_Terrain into Spawn Terrain.
///   4. Create an empty child "SpawnArea", place it in the middle of the lawn,
///      drag it into Area Center, then set Area Size (X, Z) in meters.
///      Or skip step 4 and just move the spawner itself: its position is the area center.
///   5. Select the spawner to see the yellow wire box in the Scene view and tune the size.
/// </summary>
public class SunlightSpawner : MonoBehaviour
{
    [Header("Prefab")]
    [Tooltip("The sunlight prefab to spawn.")]
    [SerializeField] private GameObject sunlightPrefab;

    [Tooltip("Add SunlightPickup automatically when the prefab does not already carry it.")]
    [SerializeField] private bool ensurePickupComponent = true;

    [Header("Spawn Area")]
    [Tooltip("Terrain the sunlight is allowed to land on. Empty = Meadow_Terrain, otherwise the first active terrain.")]
    [SerializeField] private Terrain spawnTerrain;

    [Tooltip("Center of the spawn rectangle. Empty = this object's position.")]
    [SerializeField] private Transform areaCenter;

    [Tooltip("Width (X) and depth (Z) of the spawn rectangle in world meters.")]
    [SerializeField] private Vector2 areaSize = new Vector2(30f, 30f);

    [Tooltip("Vertical offset above the sampled ground point, in meters.")]
    [SerializeField] private float heightOffset = 0.5f;

    [Tooltip("Layers that count as obstacles (house, walls, props). Spawn points under them are rejected. Leave Nothing to skip the check.")]
    [SerializeField] private LayerMask blockedLayers;

    [Header("Timing")]
    [Tooltip("Shortest wait between two spawns, in seconds.")]
    [SerializeField] private float minInterval = 3f;

    [Tooltip("Longest wait between two spawns, in seconds.")]
    [SerializeField] private float maxInterval = 8f;

    [Header("Limits")]
    [Tooltip("Maximum number of sunlights alive at the same time.")]
    [SerializeField] private int maxAlive = 8;

    [Tooltip("Seconds before a spawned sunlight removes itself. Handed to the SunlightPickup on the prefab; 0 = never auto-remove.")]
    [SerializeField] private float lifetime = 20f;

    [Header("Player Distance")]
    [Tooltip("Player transform used to avoid spawning right on top of the player. Empty = find by tag 'Player'.")]
    [SerializeField] private Transform player;

    [Tooltip("Minimum horizontal distance from the player when spawning, in meters.")]
    [SerializeField] private float minDistanceFromPlayer = 4f;

    [Header("Scale Variation")]
    [Tooltip("Smallest random scale multiplier applied to the prefab.")]
    [SerializeField] private float minScaleFactor = 0.85f;

    [Tooltip("Largest random scale multiplier applied to the prefab.")]
    [SerializeField] private float maxScaleFactor = 1.15f;

    // Every sunlight currently alive, so we can cap the count and clean up dead entries.
    private readonly List<GameObject> alive = new List<GameObject>();

    private void Start()
    {
        if (sunlightPrefab == null)
        {
            Debug.LogError("[SunlightSpawner] Sunlight prefab is not assigned.", this);
            enabled = false;
            return;
        }

        if (ResolveTerrain() == null)
        {
            Debug.LogError("[SunlightSpawner] No terrain found. Assign Spawn Terrain manually.", this);
            enabled = false;
            return;
        }

        // Auto-find the player if it was not dragged in manually.
        if (player == null)
        {
            GameObject playerObject = GameObject.FindGameObjectWithTag("Player");
            if (playerObject != null)
            {
                player = playerObject.transform;
            }
        }

        StartCoroutine(SpawnLoop());
    }

    /// <summary>
    /// Infinite loop: wait a random interval, then try to spawn one sunlight.
    /// </summary>
    private IEnumerator SpawnLoop()
    {
        // Small random delay before the very first spawn so it doesn't feel scripted.
        yield return new WaitForSeconds(Random.Range(minInterval, maxInterval));

        while (true)
        {
            // Collected sunlights destroy themselves, so the list holds null holes.
            // Drop them here as well: otherwise the cap would stop spawning for good.
            alive.RemoveAll(item => item == null);

            if (alive.Count < maxAlive)
            {
                SpawnOne();
            }

            yield return new WaitForSeconds(Random.Range(minInterval, maxInterval));
        }
    }

    /// <summary>
    /// Instantiates one sunlight at a valid random point inside the spawn rectangle.
    /// </summary>
    private void SpawnOne()
    {
        // Sunlights may be destroyed by a pickup script, so drop the null holes first.
        alive.RemoveAll(item => item == null);

        if (alive.Count >= maxAlive) return;
        if (!TryGetSpawnPoint(out Vector3 position)) return;

        GameObject sunlight = Instantiate(
            sunlightPrefab,
            position,
            sunlightPrefab.transform.rotation,
            transform);

        // Random size so the meadow doesn't look like it is stamping clones.
        float scaleFactor = Random.Range(minScaleFactor, maxScaleFactor);
        sunlight.transform.localScale = sunlightPrefab.transform.localScale * scaleFactor;

        // Make sure the drop is collectable even if the prefab carries no pickup component.
        SunlightPickup pickup = sunlight.GetComponent<SunlightPickup>();
        if (pickup == null && ensurePickupComponent)
        {
            pickup = sunlight.AddComponent<SunlightPickup>();
        }

        // The pickup owns the countdown; this keeps the inspector setting authoritative
        // for naturally spawned sunlights. Set before Start runs, so the value is used.
        if (pickup != null && lifetime > 0f)
        {
            pickup.Lifetime = lifetime;
        }

        alive.Add(sunlight);
    }

    /// <summary>
    /// Picks a random world X/Z inside the area rectangle and derives Y from the terrain
    /// height. Returns false if every attempt was rejected.
    /// </summary>
    private bool TryGetSpawnPoint(out Vector3 point)
    {
        const int maxAttempts = 12;
        point = Vector3.zero;

        Terrain terrain = ResolveTerrain();
        if (terrain == null) return false;

        Vector3 terrainPosition = terrain.transform.position;
        Vector3 terrainSize = terrain.terrainData.size;

        Vector3 center = areaCenter != null ? areaCenter.position : transform.position;
        Vector2 halfSize = areaSize * 0.5f;

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            float x = center.x + Random.Range(-halfSize.x, halfSize.x);
            float z = center.z + Random.Range(-halfSize.y, halfSize.y);

            // The rectangle may be larger than the terrain; reject points that fall off it.
            bool insideX = x >= terrainPosition.x && x <= terrainPosition.x + terrainSize.x;
            bool insideZ = z >= terrainPosition.z && z <= terrainPosition.z + terrainSize.z;
            if (!insideX || !insideZ) continue;

            Vector3 candidate = new Vector3(x, 0f, z);

            // SampleHeight returns height relative to the terrain, so add the terrain Y.
            candidate.y = terrainPosition.y + terrain.SampleHeight(candidate) + heightOffset;

            // Reject points too close to the player (horizontal distance only).
            if (player != null)
            {
                Vector3 flatCandidate = new Vector3(candidate.x, 0f, candidate.z);
                Vector3 flatPlayer = new Vector3(player.position.x, 0f, player.position.z);
                if (Vector3.Distance(flatCandidate, flatPlayer) < minDistanceFromPlayer)
                {
                    continue;
                }
            }

            // Reject points that sit under a house / wall / prop.
            if (blockedLayers.value != 0)
            {
                Vector3 rayOrigin = candidate + Vector3.up * 20f;
                if (Physics.Raycast(rayOrigin, Vector3.down, 40f, blockedLayers, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }
            }

            point = candidate;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Returns the terrain to sample: the assigned one, else Meadow_Terrain, else the first active terrain.
    /// </summary>
    private Terrain ResolveTerrain()
    {
        if (spawnTerrain != null) return spawnTerrain;

        Terrain[] allTerrains = Terrain.activeTerrains;
        foreach (Terrain terrain in allTerrains)
        {
            if (terrain.name == "Meadow_Terrain") return terrain;
        }

        return allTerrains.Length > 0 ? allTerrains[0] : null;
    }

    /// <summary>
    /// Context menu helper: resets the rectangle to cover the whole assigned terrain.
    /// Right-click the component header -> "Fit Area To Whole Terrain".
    /// </summary>
    [ContextMenu("Fit Area To Whole Terrain")]
    private void FitAreaToWholeTerrain()
    {
        Terrain terrain = ResolveTerrain();
        if (terrain == null)
        {
            Debug.LogWarning("[SunlightSpawner] No terrain to fit.", this);
            return;
        }

        Vector3 terrainPosition = terrain.transform.position;
        Vector3 terrainSize = terrain.terrainData.size;
        Vector3 targetCenter = new Vector3(
            terrainPosition.x + terrainSize.x * 0.5f,
            terrainPosition.y,
            terrainPosition.z + terrainSize.z * 0.5f);

#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(this, "Fit Sunlight Area");
        if (areaCenter != null) UnityEditor.Undo.RecordObject(areaCenter, "Fit Sunlight Area");
        else UnityEditor.Undo.RecordObject(transform, "Fit Sunlight Area");
#endif

        if (areaCenter != null) areaCenter.position = targetCenter;
        else transform.position = targetCenter;

        areaSize = new Vector2(terrainSize.x, terrainSize.z);

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
    }

    /// <summary>
    /// Lets you test one spawn from the Inspector context menu without waiting for the timer.
    /// </summary>
    [ContextMenu("Spawn One Now")]
    private void SpawnOneNow()
    {
        if (sunlightPrefab == null) return;
        SpawnOne();
    }

#if UNITY_EDITOR
    /// <summary>
    /// Draws the spawn rectangle in the Scene view so the area can be tuned visually.
    /// </summary>
    private void OnDrawGizmosSelected()
    {
        Terrain terrain = ResolveTerrain();
        Vector3 center = areaCenter != null ? areaCenter.position : transform.position;

        float groundY = center.y;
        if (terrain != null)
        {
            Vector3 sample = new Vector3(center.x, 0f, center.z);
            groundY = terrain.transform.position.y + terrain.SampleHeight(sample);
        }

        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.9f);
        Gizmos.DrawWireCube(
            new Vector3(center.x, groundY + 1f, center.z),
            new Vector3(Mathf.Max(areaSize.x, 0.1f), 2f, Mathf.Max(areaSize.y, 0.1f)));
    }
#endif
}
