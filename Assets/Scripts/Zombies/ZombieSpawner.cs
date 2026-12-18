using System.Collections;
using UnityEngine;

/// <summary>
/// Spawns zombies on the lawn in waves, one row at a time.
///
/// Rows grow with play time. <see cref="ZombieWaveProfile"/> decides, every time a row is
/// due, how many zombies it holds and how long to wait for the next one: one or two
/// zombies roughly every half minute at the start, a full row every few seconds later.
/// When <see cref="ZombieWaveDirector"/> announces a huge wave, this spawner answers with
/// several full rows in quick succession.
///
/// Row geometry: the row is laid out perpendicular to the move direction using
/// right = Cross(up, direction). So the same script works whether the lane runs
/// along +Z or +X; only the direction changes.
///
/// Setup:
///   1. Create an empty GameObject "ZombieSpawner" and place it on the lawn edge
///      where zombies should appear (its position is the row centre).
///   2. Drag Assets/Prefabs/Zombie.prefab into Zombie Prefab.
///   3. Drag the House (or Player) into Stop Target, or leave it empty and tune
///      Travel Distance If No Target.
///   4. Press Play. The first row appears after First Row Delay, then the curve takes over.
///      Use the context menu "Spawn Row Now" to test instantly.
/// </summary>
public class ZombieSpawner : MonoBehaviour
{
    [Header("Prefab")]
    [Tooltip("Zombie prefab to spawn.")]
    [SerializeField] private GameObject zombiePrefab;

    [Tooltip("Add ZombieWalker automatically when the prefab does not already carry it.")]
    [SerializeField] private bool ensureWalkerComponent = true;

    [Header("Row Layout")]
    [Tooltip("Row centre. Empty = this object's position.")]
    [SerializeField] private Transform spawnCenter;

    [Tooltip("Direction the zombies walk. (0,0,1) = +Z, (1,0,0) = +X.")]
    [SerializeField] private Vector3 moveDirection = Vector3.forward;

    [Tooltip("How many slots the row offers. The curve decides how many of them are used; " +
             "early rows fill only one or two slots.")]
    [SerializeField] private int maxZombiesPerRow = 5;

    [Tooltip("Distance between two neighbours in the same row, in meters.")]
    [SerializeField] private float spacing = 2.2f;

    [Header("Timing")]
    [Tooltip("Delay before the first row, in seconds.")]
    [SerializeField] private float firstRowDelay = 3f;

    [Tooltip("Stretches the row gap coming from the curve. 1 = use the shared curve as-is.")]
    [SerializeField] private float intervalMultiplier = 1f;

    [Tooltip("How many rows to spawn in total. 0 = endless.")]
    [SerializeField] private int maxRows = 0;

    [Header("Movement")]
    [Tooltip("Walking speed in meters/second.")]
    [SerializeField] private float speed = 1.1f;

    [Tooltip("Random +/- variation applied to each zombie's speed.")]
    [SerializeField] private float speedJitter = 0.15f;

    [Tooltip("Object the zombies walk toward (House / Player). Used only to compute the travel distance.")]
    [SerializeField] private Transform stopTarget;

    [Tooltip("How far in front of Stop Target the zombies stop, in meters.")]
    [SerializeField] private float stopDistance = 2.5f;

    [Tooltip("Travel distance used when Stop Target is empty.")]
    [SerializeField] private float travelDistanceIfNoTarget = 18f;

    [Tooltip("Extra height above the terrain, in meters. Raise it if zombies sink into the meadow.")]
    [SerializeField] private float groundOffset = 0f;

    [Tooltip("Yaw correction for the model (degrees). Use 180 if the zombie walks backwards.")]
    [SerializeField] private float modelYaw = 0f;

    [Header("Ground")]
    [Tooltip("Terrain used to sample ground height. Empty = Meadow_Terrain, else the first active terrain.")]
    [SerializeField] private Terrain groundTerrain;

    private ZombieWaveDirector director;
    private int spawnedRows;

    private void Start()
    {
        if (zombiePrefab == null)
        {
            Debug.LogError("[ZombieSpawner] Zombie prefab is not assigned.", this);
            enabled = false;
            return;
        }

        if (ResolveTerrain() == null)
        {
            Debug.LogWarning("[ZombieSpawner] No terrain found. Zombies will keep their spawn height.", this);
        }

        director = ZombieWaveDirector.Instance;
        director.HugeWaveStarted += OnHugeWaveStarted;

        StartCoroutine(SpawnRows());
    }

    private void OnDestroy()
    {
        if (director != null) director.HugeWaveStarted -= OnHugeWaveStarted;
    }

    /// <summary>Seconds since the run started, shared with the roof spawner.</summary>
    private float ElapsedSeconds => director != null ? director.ElapsedSeconds : Time.timeSinceLevelLoad;

    private IEnumerator SpawnRows()
    {
        yield return new WaitForSeconds(firstRowDelay);

        while (maxRows <= 0 || spawnedRows < maxRows)
        {
            SpawnWaveRow();
            spawnedRows++;

            float interval = ZombieWaveProfile.GetRowPlan(ElapsedSeconds).Interval * Mathf.Max(0.1f, intervalMultiplier);
            yield return new WaitForSeconds(interval);
        }
    }

    /// <summary>One normal row, sized by the difficulty curve.</summary>
    private void SpawnWaveRow()
    {
        int capacity = Mathf.Max(1, maxZombiesPerRow);
        int count = ZombieWaveProfile.GetRowPlan(ElapsedSeconds).RollCount(capacity);

        SpawnRowWith(count);
    }

    /// <summary>
    /// The huge wave reaction: full rows, a little over a second apart, so the lawn fills
    /// up the way it does behind the original warning banner.
    /// </summary>
    private void OnHugeWaveStarted(int waveIndex)
    {
        if (!isActiveAndEnabled || zombiePrefab == null) return;

        StartCoroutine(SpawnHugeWaveRows(waveIndex));
    }

    private IEnumerator SpawnHugeWaveRows(int waveIndex)
    {
        int rows = ZombieWaveProfile.GetHugeWaveRowCount(waveIndex);

        for (int i = 0; i < rows; i++)
        {
            if (maxRows > 0 && spawnedRows >= maxRows) yield break;

            SpawnRowWith(Mathf.Max(1, maxZombiesPerRow));
            spawnedRows++;

            if (i < rows - 1)
            {
                yield return new WaitForSeconds(ZombieWaveProfile.HugeWaveRowInterval);
            }
        }
    }

    /// <summary>
    /// Creates a row with the given number of zombies on randomly chosen slots, then starts
    /// each of them walking.
    /// </summary>
    public void SpawnRowWith(int count)
    {
        if (zombiePrefab == null) return;

        int capacity = Mathf.Max(1, maxZombiesPerRow);
        count = Mathf.Clamp(count, 1, capacity);

        Vector3 center = spawnCenter != null ? spawnCenter.position : transform.position;
        Vector3 direction = moveDirection.sqrMagnitude > 0.0001f
            ? moveDirection.normalized
            : Vector3.forward;

        // Perpendicular to the walk direction, so the row is always side by side.
        Vector3 right = Vector3.Cross(Vector3.up, direction).normalized;

        int[] slots = ShuffledSlots(capacity);

        for (int i = 0; i < count; i++)
        {
            // Anchored on the full row span, so a lone zombie still lands inside the lane.
            float offset = (slots[i] - (capacity - 1) * 0.5f) * spacing;
            Vector3 spawnPosition = center + right * offset;
            spawnPosition.y = SampleGroundHeight(spawnPosition);

            Quaternion rotation = Quaternion.LookRotation(direction, Vector3.up)
                                  * Quaternion.Euler(0f, modelYaw, 0f);

            GameObject zombie = Instantiate(zombiePrefab, spawnPosition, rotation, transform);

            if (ensureWalkerComponent && !zombie.TryGetComponent(out ZombieWalker _))
            {
                zombie.AddComponent<ZombieWalker>();
            }

            ZombieWalker walker = zombie.GetComponent<ZombieWalker>();
            if (walker == null) continue;

            float travelDistance = GetTravelDistance(spawnPosition, direction);
            float zombieSpeed = speed + Random.Range(-speedJitter, speedJitter);

            walker.Initialize(direction, zombieSpeed, travelDistance, ResolveTerrain(), groundOffset);
        }
    }

    /// <summary>A full row, for the context menu and anything that wants maximum pressure.</summary>
    [ContextMenu("Spawn Row Now")]
    public void SpawnRow()
    {
        SpawnRowWith(Mathf.Max(1, maxZombiesPerRow));
    }

    /// <summary>Fisher-Yates shuffle, so early rows pick their slots without repeats.</summary>
    private static int[] ShuffledSlots(int capacity)
    {
        int[] slots = new int[capacity];

        for (int i = 0; i < capacity; i++)
        {
            slots[i] = i;
        }

        for (int i = capacity - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            int swap = slots[i];
            slots[i] = slots[j];
            slots[j] = swap;
        }

        return slots;
    }

    /// <summary>
    /// Distance to walk before stopping. Projecting the vector to the target onto the
    /// walk direction means this stays correct even if the target is off-centre.
    /// </summary>
    private float GetTravelDistance(Vector3 from, Vector3 direction)
    {
        if (stopTarget == null) return travelDistanceIfNoTarget;

        Vector3 toTarget = stopTarget.position - from;
        float projected = Vector3.Dot(toTarget, direction);
        return Mathf.Max(0f, projected - stopDistance);
    }

    private float SampleGroundHeight(Vector3 position)
    {
        Terrain terrain = ResolveTerrain();
        if (terrain == null) return position.y;

        return terrain.transform.position.y + terrain.SampleHeight(position) + groundOffset;
    }

    private Terrain ResolveTerrain()
    {
        if (groundTerrain != null) return groundTerrain;

        Terrain[] allTerrains = Terrain.activeTerrains;
        foreach (Terrain terrain in allTerrains)
        {
            if (terrain.name == "Meadow_Terrain") return terrain;
        }

        return allTerrains.Length > 0 ? allTerrains[0] : null;
    }

#if UNITY_EDITOR
    /// <summary>
    /// Shows the row slots and the walk direction in the Scene view.
    /// </summary>
    private void OnDrawGizmosSelected()
    {
        Vector3 center = spawnCenter != null ? spawnCenter.position : transform.position;
        Vector3 direction = moveDirection.sqrMagnitude > 0.0001f
            ? moveDirection.normalized
            : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, direction).normalized;

        int capacity = Mathf.Max(1, maxZombiesPerRow);
        float halfCount = (capacity - 1) * 0.5f;

        Gizmos.color = new Color(0.95f, 0.35f, 0.3f, 1f);
        for (int i = 0; i < capacity; i++)
        {
            Vector3 point = center + right * ((i - halfCount) * spacing);
            point.y = SampleGroundHeight(point);
            Gizmos.DrawSphere(point, 0.25f);
        }

        Gizmos.color = new Color(0.95f, 0.65f, 0.2f, 1f);
        Vector3 arrowEnd = center + direction * 5f;
        Gizmos.DrawLine(center, arrowEnd);
        Gizmos.DrawLine(arrowEnd, arrowEnd - direction * 0.8f + right * 0.4f);
        Gizmos.DrawLine(arrowEnd, arrowEnd - direction * 0.8f - right * 0.4f);
    }
#endif
}
