using System.Collections;
using UnityEngine;

/// <summary>
/// Roof version of <see cref="ZombieSpawner"/>: zombies appear on the far edge of the roof
/// (the +X side by default) and walk across it in one lane per pot column, so the five
/// columns of <see cref="RoofGrid"/> line up with five walking lanes.
///
/// Differences from the meadow spawner:
///   - nothing spawns for the first <see cref="ZombieWaveProfile.RoofStartDelay"/> seconds
///     (2:30); a banner tells the player when the roof finally gets attacked,
///   - lane positions come from the roof grid instead of a uniform spacing,
///   - travel distance is measured between the two edges of the own column,
///   - the zombie follows the roof surface instead of the terrain, and looks for plants
///     in pots rather than on the meadow,
///   - row size and cadence come from the same curve, only stretched by
///     <see cref="intervalMultiplier"/> so the roof stays survivable.
///
/// Setup: add this component to the "ZombieSpawner(roof)" object, drag Assets/Prefabs/
/// Zombie.prefab into Zombie Prefab, keep Move Direction at (-1, 0, 0), press Play.
/// </summary>
[AddComponentMenu("CS423/僵尸/屋顶僵尸生成器 RoofZombieSpawner")]
[DefaultExecutionOrder(-30)]
public class RoofZombieSpawner : MonoBehaviour
{
    [Header("Prefab")]
    [Tooltip("Zombie prefab to spawn.")]
    [SerializeField] private GameObject zombiePrefab;

    [Tooltip("Add ZombieWalker automatically when the prefab does not already carry it.")]
    [SerializeField] private bool ensureWalkerComponent = true;

    [Header("Lanes")]
    [Tooltip("Roof grid that owns the pots. Empty = RoofGrid.Instance.")]
    [SerializeField] private RoofGrid roofGrid;

    [Tooltip("Walk direction: (-1,0,0) walks towards -X, the house side.")]
    [SerializeField] private Vector3 moveDirection = Vector3.left;

    [Tooltip("How far outside the spawn edge the zombies appear, in meters.")]
    [SerializeField] private float spawnInset = 0.35f;

    [Tooltip("Zombies stop this far inside the far roof edge, in meters. 0 = walk all the way to the edge.")]
    [SerializeField] private float stopDistance = 0.4f;

    [Tooltip("Lanes to use. 0 = one lane per roof grid column.")]
    [SerializeField] private int laneCount = 0;

    [Header("Timing")]
    [Tooltip("Seconds of play before the roof is attacked at all. Default 150 = 2:30.")]
    [SerializeField] private float startDelay = ZombieWaveProfile.RoofStartDelay;

    [Tooltip("Stretches the row gap coming from the curve. The roof is slower to cross, " +
             "so a value above 1 keeps the pressure readable.")]
    [SerializeField] private float intervalMultiplier = 1.5f;

    [Tooltip("How many rows to spawn. 0 = endless.")]
    [SerializeField] private int maxRows = 0;

    [Header("Movement")]
    [Tooltip("Walking speed in meters/second.")]
    [SerializeField] private float speed = 0.5f;

    [Tooltip("Random +/- variation applied to each zombie's speed.")]
    [SerializeField] private float speedJitter = 0.15f;

    [Tooltip("Extra height above the roof surface, in meters.")]
    [SerializeField] private float groundOffset = 0f;

    [Tooltip("Yaw correction for the model (degrees). Use 180 if the zombie walks backwards.")]
    [SerializeField] private float modelYaw = 0f;

    /// <summary>Old default, measured from the last cell centre instead of the roof edge.</summary>
    private const float LegacyStopDistance = 1.2f;

    private ZombieWaveDirector director;
    private int spawnedRows;
    private bool roofActive;

    private void Awake()
    {
        NormalizeStopDistance();

        if (roofGrid == null) roofGrid = RoofGrid.Instance;
    }

    private void OnValidate()
    {
        NormalizeStopDistance();
    }

    /// <summary>
    /// Scenes saved before the distance became edge-relative still carry 1.2, which left the
    /// zombies a metre short of the far edge. Bring those instances onto the new value once.
    /// </summary>
    private void NormalizeStopDistance()
    {
        if (Mathf.Approximately(stopDistance, LegacyStopDistance)) stopDistance = 0.4f;
    }

    private void Start()
    {
        if (zombiePrefab == null)
        {
            Debug.LogError("[RoofZombieSpawner] Zombie prefab is not assigned.", this);
            enabled = false;
            return;
        }

        if (roofGrid == null || !roofGrid.IsBuilt)
        {
            Debug.LogWarning("[RoofZombieSpawner] Roof grid is not built yet; no zombies will spawn.", this);
            enabled = false;
            return;
        }

        director = ZombieWaveDirector.Instance;
        director.HugeWaveStarted += OnHugeWaveStarted;

        StartCoroutine(SpawnRows());
    }

    private void OnDestroy()
    {
        if (director != null) director.HugeWaveStarted -= OnHugeWaveStarted;
    }

    private float ElapsedSeconds => director != null ? director.ElapsedSeconds : Time.timeSinceLevelLoad;

    private IEnumerator SpawnRows()
    {
        // The roof is safe for the first two and a half minutes; the banner fires on the
        // frame the first lane starts walking so the warning lines up with the zombies.
        yield return new WaitForSeconds(startDelay);

        roofActive = true;
        WaveAnnouncementUI.AnnounceRoofSiege();
        yield return null;

        while (maxRows <= 0 || spawnedRows < maxRows)
        {
            SpawnWaveRow();
            spawnedRows++;

            float interval = ZombieWaveProfile.GetRowPlan(ElapsedSeconds).Interval
                             * Mathf.Max(0.1f, intervalMultiplier);
            yield return new WaitForSeconds(interval);
        }
    }

    /// <summary>One normal row, sized by the difficulty curve and spread over random lanes.</summary>
    private void SpawnWaveRow()
    {
        if (zombiePrefab == null) return;
        if (roofGrid == null) roofGrid = RoofGrid.Instance;
        if (roofGrid == null || !roofGrid.IsBuilt) return;

        Vector3 direction = CurrentDirection();

        bool byColumn;
        int lanes = ResolveLanes(direction, out byColumn);
        if (lanes <= 0) return;

        int count = ZombieWaveProfile.GetRowPlan(ElapsedSeconds).RollCount(lanes);
        SpawnOnLanes(count, direction, byColumn, lanes);
    }

    /// <summary>Huge wave density on the roof: every lane, back to back.</summary>
    private void OnHugeWaveStarted(int waveIndex)
    {
        if (!isActiveAndEnabled || !roofActive || zombiePrefab == null) return;

        StartCoroutine(SpawnHugeWaveRows(waveIndex));
    }

    private IEnumerator SpawnHugeWaveRows(int waveIndex)
    {
        int rows = ZombieWaveProfile.GetHugeWaveRowCount(waveIndex);

        for (int i = 0; i < rows; i++)
        {
            if (maxRows > 0 && spawnedRows >= maxRows) yield break;

            SpawnFullRow();
            spawnedRows++;

            if (i < rows - 1)
            {
                yield return new WaitForSeconds(ZombieWaveProfile.HugeWaveRowInterval);
            }
        }
    }

    /// <summary>Puts one zombie on every lane, each at its own far edge.</summary>
    [ContextMenu("Spawn Row Now")]
    public void SpawnRow()
    {
        SpawnFullRow();
    }

    private void SpawnFullRow()
    {
        if (zombiePrefab == null) return;
        if (roofGrid == null) roofGrid = RoofGrid.Instance;
        if (roofGrid == null || !roofGrid.IsBuilt) return;

        Vector3 direction = CurrentDirection();

        bool byColumn;
        int lanes = ResolveLanes(direction, out byColumn);
        if (lanes <= 0) return;

        SpawnOnLanes(lanes, direction, byColumn, lanes);
    }

    private Vector3 CurrentDirection()
    {
        return moveDirection.sqrMagnitude > 0.0001f
            ? moveDirection.normalized
            : Vector3.left;
    }

    /// <summary>
    /// Spawns on <paramref name="count"/> distinct lanes chosen at random, so a small early
    /// row does not always appear on the same three columns.
    /// </summary>
    private void SpawnOnLanes(int count, Vector3 direction, bool byColumn, int lanes)
    {
        count = Mathf.Clamp(count, 1, lanes);

        int[] order = ShuffledLanes(lanes);

        for (int i = 0; i < count; i++)
        {
            if (!TryGetLane(order[i], direction, byColumn, out Vector3 edgePoint, out float travel)) continue;

            Vector3 spawnPosition = edgePoint - direction * spawnInset;

            Quaternion rotation = Quaternion.LookRotation(direction, Vector3.up);
            GameObject zombie = Instantiate(zombiePrefab, spawnPosition, rotation, transform);

            if (ensureWalkerComponent && !zombie.TryGetComponent(out ZombieWalker _))
            {
                zombie.AddComponent<ZombieWalker>();
            }

            ZombieWalker walker = zombie.GetComponent<ZombieWalker>();
            if (walker == null) continue;

            walker.SetModelYawOffset(modelYaw);

            float zombieSpeed = speed + Random.Range(-speedJitter, speedJitter);
            walker.InitializeOnRoof(direction, zombieSpeed, travel, roofGrid, groundOffset);
        }
    }

    private static int[] ShuffledLanes(int lanes)
    {
        int[] order = new int[lanes];

        for (int i = 0; i < lanes; i++)
        {
            order[i] = i;
        }

        for (int i = lanes - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            int swap = order[i];
            order[i] = order[j];
            order[j] = swap;
        }

        return order;
    }

    /// <summary>
    /// Decides which grid index forms the lanes. Columns are the intended five lanes, but
    /// if the grid axes end up swapped they would be only one cell long, so rows are used
    /// instead and a warning explains how to fix the grid.
    /// </summary>
    private int ResolveLanes(Vector3 direction, out bool byColumn)
    {
        float columnSpan = LaneSpan(true, direction);
        float rowSpan = LaneSpan(false, direction);

        byColumn = true;

        if (columnSpan < 0.6f && rowSpan > columnSpan + 0.6f)
        {
            byColumn = false;
            Debug.LogWarning("[RoofZombieSpawner] Grid columns run along the walk direction, so the " +
                             "lanes are taken from the rows. Tick Exchange Axes on RoofGrid to use columns.", this);
        }

        int lanes = byColumn
            ? roofGrid.Columns
            : roofGrid.Sections * roofGrid.RowsPerSection;

        return laneCount > 0 ? Mathf.Min(laneCount, lanes) : lanes;
    }

    /// <summary>Longest run of one lane group, in meters, used to detect a swapped grid.</summary>
    private float LaneSpan(bool byColumn, Vector3 direction)
    {
        int total = byColumn
            ? roofGrid.Columns
            : roofGrid.Sections * roofGrid.RowsPerSection;

        float longest = 0f;

        for (int lane = 0; lane < total; lane++)
        {
            if (!TryGetLane(lane, direction, byColumn, out _, out float travel)) continue;
            longest = Mathf.Max(longest, travel + stopDistance);
        }

        return longest;
    }

    /// <summary>
    /// Finds the start of one lane and how far the zombie has to walk. The start is the
    /// cell of that lane furthest back along the walk direction, so the opposite edge of
    /// the same lane gives the distance.
    /// </summary>
    private bool TryGetLane(int lane, Vector3 direction, bool byColumn, out Vector3 edgePoint, out float travel)
    {
        edgePoint = Vector3.zero;
        travel = 0f;

        if (!roofGrid.IsBuilt) return false;

        float minAlong = float.MaxValue;
        float maxAlong = float.MinValue;
        int laneCells = 0;
        bool found = false;

        int count = roofGrid.CellCount;
        for (int i = 0; i < count; i++)
        {
            RoofGrid.Cell cell = roofGrid.GetCell(i);
            if (!cell.valid) continue;
            if (byColumn ? cell.column != lane : cell.row != lane) continue;

            float along = Vector3.Dot(cell.position, direction);

            if (along < minAlong)
            {
                minAlong = along;
                edgePoint = cell.position;
            }

            if (along > maxAlong) maxAlong = along;
            laneCells++;
            found = true;
        }

        if (!found) return false;

        // Cell centres stop half a slot short of the roof edge, so extend the walk by that
        // half slot; otherwise the zombie visibly freezes in the middle of the last row.
        float spacing = laneCells > 1 ? (maxAlong - minAlong) / (laneCells - 1) : 0f;
        float farEdge = maxAlong + spacing * 0.5f;

        travel = Mathf.Max(0f, farEdge - minAlong - stopDistance);
        return true;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (roofGrid == null) roofGrid = RoofGrid.Instance;
        if (roofGrid == null || !roofGrid.IsBuilt) return;

        Vector3 direction = CurrentDirection();

        bool byColumn;
        int lanes = ResolveLanes(direction, out byColumn);

        for (int lane = 0; lane < lanes; lane++)
        {
            if (!TryGetLane(lane, direction, byColumn, out Vector3 edgePoint, out float travel)) continue;

            Gizmos.color = new Color(0.95f, 0.35f, 0.3f, 1f);
            Gizmos.DrawSphere(edgePoint - direction * spawnInset, 0.2f);

            Gizmos.color = new Color(0.95f, 0.65f, 0.2f, 0.9f);
            Vector3 endPoint = edgePoint + direction * (travel + stopDistance);
            Gizmos.DrawLine(edgePoint, endPoint);
        }
    }
#endif
}
