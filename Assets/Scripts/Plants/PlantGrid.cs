using UnityEngine;

/// <summary>
/// Turns one terrain into a fixed planting grid and tracks which cells are taken.
///
/// A 10 x 10 terrain with Columns = 5 and Rows = 10 gives 50 cells of 2 x 1 meters,
/// which is five plants across one row and ten rows deep. Cell size is derived from
/// the real terrain data, so the grid always lines up with the grass even if the
/// terrain is resized later. Swap Columns / Rows to rotate the footprint.
///
/// Occupancy is a plain 2D array, so "is this cell free?" is O(1) with no physics
/// queries or raycasts involved.
/// </summary>
public class PlantGrid : MonoBehaviour
{
    [Header("Grid")]
    [Tooltip("Terrain to plant on. Empty = Meadow_Terrain, else the first active terrain.")]
    [SerializeField] private Terrain terrain;

    [Tooltip("Cells along X. With a 10 m wide terrain, 5 columns give 2 m per plant, i.e. five per row.")]
    [SerializeField] private int columns = 5;

    [Tooltip("Cells along Z. With a 10 m deep terrain, 10 rows give 1 m per plant.")]
    [SerializeField] private int rows = 10;

    private static PlantGrid instance;

    // Reference to whatever occupies each cell. Unity's fake-null makes destroyed
    // plants read as empty automatically.
    private GameObject[,] occupants;

    public static PlantGrid Instance
    {
        get
        {
            if (instance != null) return instance;

            instance = FindAnyObjectByType<PlantGrid>();
            if (instance == null)
            {
                GameObject host = new GameObject("Plant Grid");
                instance = host.AddComponent<PlantGrid>();
            }

            return instance;
        }
    }

    public int Columns => columns;
    public int Rows => rows;

    /// <summary>Size of one cell in world meters (Y is always 0).</summary>
    public Vector3 CellSize
    {
        get
        {
            Terrain target = ResolveTerrain();
            if (target == null) return Vector3.one;

            Vector3 size = target.terrainData.size;
            return new Vector3(size.x / Mathf.Max(1, columns), 0f, size.z / Mathf.Max(1, rows));
        }
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(this);
            return;
        }

        instance = this;
        occupants = new GameObject[columns, rows];
        ResolveTerrain();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    public Terrain ResolveTerrain()
    {
        if (terrain != null) return terrain;

        Terrain[] allTerrains = Terrain.activeTerrains;
        foreach (Terrain candidate in allTerrains)
        {
            if (candidate.name == "Meadow_Terrain")
            {
                terrain = candidate;
                return terrain;
            }
        }

        if (allTerrains.Length > 0)
        {
            terrain = allTerrains[0];
        }

        return terrain;
    }

    public bool IsInside(Vector2Int cell)
    {
        return cell.x >= 0 && cell.x < columns && cell.y >= 0 && cell.y < rows;
    }

    /// <summary>
    /// World position of a cell centre, snapped to the terrain surface.
    /// </summary>
    public Vector3 GetCellCenter(Vector2Int cell)
    {
        Terrain target = ResolveTerrain();
        if (target == null) return transform.position;

        Vector3 origin = target.transform.position;
        Vector3 size = target.terrainData.size;

        float x = origin.x + (cell.x + 0.5f) * size.x / columns;
        float z = origin.z + (cell.y + 0.5f) * size.z / rows;

        Vector3 world = new Vector3(x, 0f, z);
        world.y = origin.y + target.SampleHeight(world);
        return world;
    }

    /// <summary>
    /// Converts a world point to a cell. Returns false when the point is outside the
    /// terrain footprint, which is what keeps planting limited to the meadow.
    /// </summary>
    public bool WorldToCell(Vector3 world, out Vector2Int cell)
    {
        cell = Vector2Int.zero;

        Terrain target = ResolveTerrain();
        if (target == null) return false;

        Vector3 origin = target.transform.position;
        Vector3 size = target.terrainData.size;

        float u = (world.x - origin.x) / size.x;
        float v = (world.z - origin.z) / size.z;

        if (u < 0f || u >= 1f || v < 0f || v >= 1f) return false;

        cell = new Vector2Int(
            Mathf.FloorToInt(u * columns),
            Mathf.FloorToInt(v * rows));

        return IsInside(cell);
    }

    public bool IsFree(Vector2Int cell)
    {
        if (occupants == null || !IsInside(cell)) return false;
        return occupants[cell.x, cell.y] == null;
    }

    /// <summary>
    /// Claims a cell. Fails when another living plant already owns it.
    /// </summary>
    public bool TryOccupy(Vector2Int cell, GameObject plant)
    {
        if (occupants == null || !IsInside(cell)) return false;
        if (occupants[cell.x, cell.y] != null) return false;

        occupants[cell.x, cell.y] = plant;
        return true;
    }

    public void Release(Vector2Int cell)
    {
        if (occupants == null || !IsInside(cell)) return;

        occupants[cell.x, cell.y] = null;
    }

    /// <summary>
    /// What is planted in a cell, or null when the slot is empty. Destroyed plants read as
    /// null automatically thanks to Unity's fake-null.
    /// </summary>
    public GameObject GetOccupant(Vector2Int cell)
    {
        if (occupants == null || !IsInside(cell)) return null;
        return occupants[cell.x, cell.y];
    }

    /// <summary>
    /// Clears whichever cell belongs to this plant. Used when a plant dies, because the
    /// killing blow may come from a zombie that never knew the cell index.
    /// </summary>
    public void ReleaseByInstance(GameObject plant)
    {
        if (occupants == null || plant == null) return;

        for (int x = 0; x < columns; x++)
        {
            for (int y = 0; y < rows; y++)
            {
                if (occupants[x, y] != plant) continue;

                occupants[x, y] = null;
                return;
            }
        }
    }

#if UNITY_EDITOR
    /// <summary>
    /// Draws every cell border in the Scene view so the 10 x 10 layout is visible.
    /// </summary>
    private void OnDrawGizmosSelected()
    {
        Terrain target = ResolveTerrain();
        if (target == null) return;

        Gizmos.color = new Color(0.4f, 1f, 0.5f, 0.65f);

        // Draw lines along X for every row boundary.
        for (int j = 0; j <= rows; j++)
        {
            for (int i = 0; i < columns; i++)
            {
                Gizmos.DrawLine(CornerWorld(target, i, j), CornerWorld(target, i + 1, j));
            }
        }

        // Draw lines along Z for every column boundary.
        for (int i = 0; i <= columns; i++)
        {
            for (int j = 0; j < rows; j++)
            {
                Gizmos.DrawLine(CornerWorld(target, i, j), CornerWorld(target, i, j + 1));
            }
        }
    }

    private Vector3 CornerWorld(Terrain target, int i, int j)
    {
        Vector3 origin = target.transform.position;
        Vector3 size = target.terrainData.size;

        float x = origin.x + i * size.x / columns;
        float z = origin.z + j * size.z / rows;

        Vector3 world = new Vector3(x, 0f, z);
        world.y = origin.y + target.SampleHeight(world) + 0.03f;
        return world;
    }
#endif
}
