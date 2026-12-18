using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Turns the roof model into the 5 x 12 planter grid: three sections of 5 x 4 cells.
///
/// The roof is made of several sloped faces and the scene instance is mirrored with a
/// negative scale, so the grid is not authored by hand: the component measures the roof
/// renderers, lays a lattice over their footprint and snaps every cell onto the real
/// surface with a downward ray. Cells that hit a vertical fascia or miss the roof are
/// dropped, so the grid always follows the geometry that is actually in the scene.
///
/// Slots hold pots, never plants - <see cref="RoofPot"/> owns the plant on top.
/// </summary>
[DefaultExecutionOrder(-40)]
[AddComponentMenu("CS423/屋顶/屋顶种植网格 RoofGrid")]
public class RoofGrid : MonoBehaviour
{
    /// <summary>One planter slot on the roof surface.</summary>
    public struct Cell
    {
        public Vector3 position;   // centre of the slot on the roof
        public Vector3 up;         // surface normal, flipped to point up
        public bool valid;         // false when the ray missed or hit a wall
        public int column;         // 0..columns-1
        public int row;            // 0..sections*rowsPerSection-1
        public int section;        // 0..sections-1
        public RoofPot pot;        // null while the slot is empty
    }

    [Header("Roof")]
    [Tooltip("Roof model. Empty = found by name below.")]
    [SerializeField] private Transform roof;

    [Tooltip("Object name searched when Roof is empty.")]
    [SerializeField] private string roofName = "roof";

    [Header("Layout")]
    [SerializeField] private int columns = 5;
    [SerializeField] private int sections = 3;
    [SerializeField] private int rowsPerSection = 4;

    [Tooltip("Fraction of the roof footprint trimmed on every side, to keep slots off the fascia.")]
    [SerializeField, Range(0f, 0.25f)] private float edgeInset = 0.06f;

    [Tooltip("Maximum tilt of a pot, in degrees. Slopes steeper than this are flattened.")]
    [SerializeField] private float maxTilt = 35f;

    [Tooltip("Tick when the grid comes out rotated 90 degrees: swaps the two horizontal axes.")]
    [SerializeField] private bool exchangeAxes;

    [Header("Fine tuning (Survives Rebuild)")]
    [Tooltip("Rotates the whole lattice around the world up axis, in degrees.")]
    [SerializeField] private float layoutYaw;

    [Tooltip("Slides the lattice along its own axes, in meters: X = across (columns), Y = along (rows).")]
    [SerializeField] private Vector2 layoutOffset;

    [Tooltip("Lifts or sinks every slot, in meters. Use it when the grid floats above the roof.")]
    [SerializeField] private float heightOffset;

    [Tooltip("Scales the lattice up or down around its center; 1 = fit the roof footprint exactly.")]
    [SerializeField, Range(0.5f, 1.5f)] private float layoutScale = 1f;

    [Tooltip("Keep drawing the slots even when the roof is not selected.")]
    [SerializeField] private bool alwaysDrawGizmos;

    [Header("Sampling")]
    [SerializeField] private int probesAcross = 40;
    [SerializeField] private int probesAlong = 60;

    [Tooltip("Minimum up-ness of a hit normal to count as a walkable roof face.")]
    [SerializeField] private float minUpDot = 0.35f;

    [Tooltip("Draw the slots in the Scene view while the object is selected.")]
    [SerializeField] private bool drawGizmos = true;

    private static RoofGrid instance;

    private Cell[] cells;
    private int rows;

    private Vector3 origin;
    private Vector3 axisRight;
    private Vector3 axisForward;
    private float uMin;
    private float vMin;
    private float uMax;
    private float vMax;

    private bool built;

    private float sampleTopY;
    private float sampleDistance;

    private readonly HashSet<Collider> roofColliders = new HashSet<Collider>();
    private readonly RaycastHit[] hitBuffer = new RaycastHit[32];

    public static RoofGrid Instance
    {
        get
        {
            if (instance != null) return instance;

            instance = FindAnyObjectByType<RoofGrid>();
            if (instance == null)
            {
                GameObject host = new GameObject("Roof Grid");
                instance = host.AddComponent<RoofGrid>();
            }

            return instance;
        }
    }

    public bool IsBuilt => built && cells != null;
    public int CellCount => cells == null ? 0 : cells.Length;
    public int Columns => columns;
    public int Sections => sections;
    public int RowsPerSection => rowsPerSection;

    /// <summary>Slot size in meters, used by the placement ghost.</summary>
    public float CellWidth => (uMax - uMin) / Mathf.Max(1, columns);
    public float CellDepth => (vMax - vMin) / Mathf.Max(1, rows);

    /// <summary>Horizontal axes the lattice is laid out on (world space, unit length).</summary>
    public Vector3 AxisRight => axisRight;
    public Vector3 AxisForward => axisForward;

    /// <summary>Middle of the fitted lattice, used by the Scene view drag handle.</summary>
    public Vector3 GridCentre
    {
        get
        {
            if (!built) return origin;
            return origin
                   + axisRight * ((uMin + uMax) * 0.5f)
                   + axisForward * ((vMin + vMax) * 0.5f)
                   + Vector3.up * heightOffset;
        }
    }

    /// <summary>Clears the manual offset (used by the "reset" button).</summary>
    public void ResetLayoutOffset()
    {
        layoutOffset = Vector2.zero;
        heightOffset = 0f;
        layoutYaw = 0f;
        layoutScale = 1f;
    }

    /// <summary>
    /// Slides the lattice by a world-space vector, split onto its own axes. Used by the
    /// Scene view handle so the grid can be nudged onto the roof by eye.
    /// </summary>
    public void MoveBy(Vector3 worldDelta)
    {
        Vector2 delta;
        delta.x = Vector3.Dot(worldDelta, axisRight);
        delta.y = Vector3.Dot(worldDelta, axisForward);

        if (delta.sqrMagnitude < 0.000001f) return;

#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.Undo.RecordObject(this, "Move roof grid");
#endif

        layoutOffset += delta;

#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.EditorUtility.SetDirty(this);
#endif

        Rebuild();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Debug.LogWarning("[RoofGrid] A second grid was created; keeping the first one.", this);
            Destroy(this);
            return;
        }

        instance = this;
        Rebuild();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    // ---------------------------------------------------------------------- build

    /// <summary>Rebuilds every slot. Safe to call again after moving or rescaling the roof.</summary>
    [ContextMenu("重建屋顶网格")]
    public void Rebuild()
    {
        built = false;
        cells = null;

        if (!ResolveRoof())
        {
            Debug.LogWarning("[RoofGrid] No object named '" + roofName + "' with renderers was found.", this);
            return;
        }

        EnsureColliders();
        if (roofColliders.Count == 0)
        {
            Debug.LogWarning("[RoofGrid] The roof has no mesh to sample.", this);
            return;
        }

        // Colliders added this frame must be visible to the physics queries below.
        Physics.SyncTransforms();

        // The scene roof is mirrored (negative scale), so its collider winding can be
        // inside-out. Back-face queries make the sampling and the aiming ray reliable.
        Physics.queriesHitBackfaces = true;

        if (!ResolveAxes()) return;
        if (!ProbeFootprint()) return;

        BuildCells();
        built = true;

        int valid = 0;
        for (int i = 0; i < cells.Length; i++)
        {
            if (cells[i].valid) valid++;
        }

        Debug.Log("[RoofGrid] " + valid + " of " + cells.Length + " slots snapped to the roof ("
                  + columns + " x " + rows + "). Footprint "
                  + (uMax - uMin).ToString("0.00") + " x " + (vMax - vMin).ToString("0.00")
                  + " m, slot " + CellWidth.ToString("0.00") + " x " + CellDepth.ToString("0.00") + " m.", this);
    }

    private bool ResolveRoof()
    {
        if (roof != null && roof.GetComponentInChildren<Renderer>() != null) return true;

        Transform best = null;
        float bestVolume = 0f;

        Transform[] all = FindObjectsByType<Transform>(FindObjectsInactive.Exclude);
        foreach (Transform candidate in all)
        {
            if (candidate == null) continue;
            if (!string.Equals(candidate.name, roofName, System.StringComparison.OrdinalIgnoreCase)) continue;
            if (!TryGetRendererBounds(candidate.gameObject, out Bounds bounds)) continue;

            float volume = bounds.size.x * bounds.size.y * bounds.size.z;
            if (volume <= bestVolume) continue;

            best = candidate;
            bestVolume = volume;
        }

        roof = best;
        return roof != null;
    }

    /// <summary>
    /// Adds a MeshCollider to every renderer that lacks one, so the lattice can be snapped
    /// onto the mesh. Existing box/sphere colliders are ignored on purpose: their flat top
    /// would put the whole roof at one height.
    /// </summary>
    private void EnsureColliders()
    {
        roofColliders.Clear();

        MeshFilter[] filters = roof.GetComponentsInChildren<MeshFilter>(true);
        foreach (MeshFilter filter in filters)
        {
            if (filter == null || filter.sharedMesh == null) continue;

            MeshCollider collider = filter.GetComponent<MeshCollider>();
            if (collider == null)
            {
#if UNITY_EDITOR
                if (!Application.isPlaying)
                {
                    collider = UnityEditor.Undo.AddComponent<MeshCollider>(filter.gameObject);
                }
                else
#endif
                {
                    collider = filter.gameObject.AddComponent<MeshCollider>();
                }
            }

            if (collider == null) continue;

            collider.sharedMesh = filter.sharedMesh;
            collider.convex = false;
            roofColliders.Add(collider);
        }

        // Honour mesh colliders that were already authored somewhere else in the hierarchy.
        // They are forced concave: a convex hull would replace the three sloped faces with
        // one wrapped shell, which is the main reason slots end up floating off the roof.
        MeshCollider[] existing = roof.GetComponentsInChildren<MeshCollider>(true);
        foreach (MeshCollider collider in existing)
        {
            if (collider == null) continue;

            if (collider.sharedMesh == null && collider.GetComponent<MeshFilter>() != null)
            {
                collider.sharedMesh = collider.GetComponent<MeshFilter>().sharedMesh;
            }

#if UNITY_EDITOR
            if (!Application.isPlaying && collider.convex)
            {
                UnityEditor.Undo.RecordObject(collider, "Roof collider concave");
                collider.convex = false;
                UnityEditor.EditorUtility.SetDirty(collider);
                Debug.Log("[RoofGrid] '" + collider.name + "' had a convex MeshCollider; switched to concave so the roof faces sample correctly.", collider);
            }
            else
#endif
            {
                collider.convex = false;
            }

            roofColliders.Add(collider);
        }
    }

    private bool ResolveAxes()
    {
        origin = roof.position;

        axisRight = Vector3.ProjectOnPlane(roof.right, Vector3.up);
        axisForward = Vector3.ProjectOnPlane(roof.forward, Vector3.up);

        if (axisRight.sqrMagnitude < 0.0001f)
        {
            axisRight = Vector3.ProjectOnPlane(roof.up, Vector3.up);
        }

        if (axisRight.sqrMagnitude < 0.0001f)
        {
            axisRight = Vector3.right;
        }

        axisRight.Normalize();

        if (axisForward.sqrMagnitude < 0.0001f)
        {
            axisForward = Vector3.Cross(Vector3.up, axisRight);
        }

        axisForward = Vector3.ProjectOnPlane(axisForward, axisRight);
        if (axisForward.sqrMagnitude < 0.0001f)
        {
            axisForward = Vector3.Cross(Vector3.up, axisRight);
        }

        axisForward.Normalize();

        if (exchangeAxes)
        {
            Vector3 swap = axisRight;
            axisRight = axisForward;
            axisForward = swap;
        }

        // Manual yaw: some roofs are modelled at a slight angle to their transform, and
        // rotating the lattice is far easier than re-exporting the model.
        if (!Mathf.Approximately(layoutYaw, 0f))
        {
            Quaternion yaw = Quaternion.AngleAxis(layoutYaw, Vector3.up);
            axisRight = yaw * axisRight;
            axisForward = yaw * axisForward;
        }

        return true;
    }

    /// <summary>
    /// Scans the roof footprint and records the extents that actually receive a hit, so
    /// gutters, chimneys and empty corners do not stretch the grid.
    /// </summary>
    private bool ProbeFootprint()
    {
        if (!TryGetRendererBounds(roof.gameObject, out Bounds bounds)) return false;

        sampleTopY = bounds.max.y + 5f;
        sampleDistance = bounds.size.y + 12f;

        // Project the eight bounds corners onto the roof axes: the footprint is the
        // rectangle those corners span, not the axis-aligned world bounds.
        float u0 = float.MaxValue, u1 = float.MinValue;
        float v0 = float.MaxValue, v1 = float.MinValue;

        Vector3 min = bounds.min;
        Vector3 max = bounds.max;

        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = new Vector3(
                (corner & 1) == 0 ? min.x : max.x,
                (corner & 2) == 0 ? min.y : max.y,
                (corner & 4) == 0 ? min.z : max.z);

            float u = Vector3.Dot(point - origin, axisRight);
            float v = Vector3.Dot(point - origin, axisForward);

            u0 = Mathf.Min(u0, u);
            u1 = Mathf.Max(u1, u);
            v0 = Mathf.Min(v0, v);
            v1 = Mathf.Max(v1, v);
        }

        float probeU0 = float.MaxValue, probeU1 = float.MinValue;
        float probeV0 = float.MaxValue, probeV1 = float.MinValue;
        int hits = 0;

        for (int i = 0; i < probesAcross; i++)
        {
            float u = Mathf.Lerp(u0, u1, (i + 0.5f) / probesAcross);
            for (int j = 0; j < probesAlong; j++)
            {
                float v = Mathf.Lerp(v0, v1, (j + 0.5f) / probesAlong);

                if (!TrySampleRoof(origin + axisRight * u + axisForward * v, out RaycastHit hit)) continue;

                float hu = Vector3.Dot(hit.point - origin, axisRight);
                float hv = Vector3.Dot(hit.point - origin, axisForward);

                probeU0 = Mathf.Min(probeU0, hu);
                probeU1 = Mathf.Max(probeU1, hu);
                probeV0 = Mathf.Min(probeV0, hv);
                probeV1 = Mathf.Max(probeV1, hv);
                hits++;
            }
        }

        if (hits < 10 || probeU1 - probeU0 < 0.05f || probeV1 - probeV0 < 0.05f)
        {
            Debug.LogWarning("[RoofGrid] The roof sampling found no usable surface (" + hits + " hits).", this);
            return false;
        }

        float spanU = (probeU1 - probeU0) * Mathf.Max(0.1f, layoutScale);
        float spanV = (probeV1 - probeV0) * Mathf.Max(0.1f, layoutScale);

        float centreU = (probeU0 + probeU1) * 0.5f + layoutOffset.x;
        float centreV = (probeV0 + probeV1) * 0.5f + layoutOffset.y;

        uMin = centreU - spanU * (0.5f - edgeInset);
        uMax = centreU + spanU * (0.5f - edgeInset);
        vMin = centreV - spanV * (0.5f - edgeInset);
        vMax = centreV + spanV * (0.5f - edgeInset);

        return true;
    }

    private void BuildCells()
    {
        rows = Mathf.Max(1, sections * rowsPerSection);
        cells = new Cell[columns * rows];

        float width = CellWidth;
        float depth = CellDepth;

        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                Cell cell = new Cell
                {
                    column = column,
                    row = row,
                    section = Mathf.Clamp(row / Mathf.Max(1, rowsPerSection), 0, sections - 1)
                };

                float u = uMin + (column + 0.5f) * width;
                float v = vMin + (row + 0.5f) * depth;

                Vector3 sum = Vector3.zero;
                Vector3 normalSum = Vector3.zero;
                float minY = float.MaxValue;
                float maxY = float.MinValue;
                int hits = 0;

                for (int sample = 0; sample < 5; sample++)
                {
                    float du = sample == 1 ? -0.28f : sample == 2 ? 0.28f : 0f;
                    float dv = sample == 3 ? -0.28f : sample == 4 ? 0.28f : 0f;

                    Vector3 point = origin + axisRight * (u + du * width) + axisForward * (v + dv * depth);
                    if (!TrySampleRoof(point, out RaycastHit hit)) continue;

                    sum += hit.point;
                    minY = Mathf.Min(minY, hit.point.y);
                    maxY = Mathf.Max(maxY, hit.point.y);

                    Vector3 normal = hit.normal;
                    if (normal.sqrMagnitude < 0.0001f) normal = Vector3.up;
                    if (normal.y < 0f) normal = -normal;

                    normalSum += normal.normalized;
                    hits++;
                }

                // Three of five probes must land on the roof, and they must agree on the
                // height: a railing or a chimney edge inside the slot would split them.
                if (hits < 3 || maxY - minY > 0.35f)
                {
                    cell.valid = false;
                    cells[row * columns + column] = cell;
                    continue;
                }

                Vector3 up = normalSum.sqrMagnitude > 0.0001f ? normalSum.normalized : Vector3.up;

                // A steep fascia is not a planting surface; require a mostly-up normal.
                if (up.y < minUpDot)
                {
                    cell.valid = false;
                    cells[row * columns + column] = cell;
                    continue;
                }

                float tilt = Vector3.Angle(Vector3.up, up);
                if (tilt > maxTilt && tilt > 0.001f)
                {
                    up = Vector3.Slerp(Vector3.up, up, maxTilt / tilt).normalized;
                }

                cell.up = up;
                cell.position = sum / hits + up * 0.004f + Vector3.up * heightOffset;
                cell.valid = true;

                cells[row * columns + column] = cell;
            }
        }
    }

    /// <summary>Casts down from above the roof and returns the closest hit on the roof itself.</summary>
    private bool TrySampleRoof(Vector3 columnPoint, out RaycastHit hit)
    {
        hit = default;

        Vector3 from = new Vector3(columnPoint.x, sampleTopY, columnPoint.z);
        int count = Physics.RaycastNonAlloc(from, Vector3.down, hitBuffer, sampleDistance, ~0,
            QueryTriggerInteraction.Ignore);

        float best = float.MaxValue;
        bool found = false;

        for (int i = 0; i < count; i++)
        {
            RaycastHit candidate = hitBuffer[i];
            if (candidate.collider == null) continue;
            if (!roofColliders.Contains(candidate.collider)) continue;
            if (candidate.distance >= best) continue;

            best = candidate.distance;
            hit = candidate;
            found = true;
        }

        return found;
    }

    // ----------------------------------------------------------------------- query

    public Cell GetCell(int index)
    {
        if (cells == null || index < 0 || index >= cells.Length) return default;
        return cells[index];
    }

    public bool TryGetCell(int index, out Cell cell)
    {
        cell = GetCell(index);
        return cell.valid;
    }

    /// <summary>
    /// Maps a world point to the slot under it. Returns false when the point is outside
    /// the fitted grid or lands on a slot without a surface.
    /// </summary>
    public bool TryFindCell(Vector3 world, out int index)
    {
        index = -1;
        if (!IsBuilt) return false;

        float u = Vector3.Dot(world - origin, axisRight);
        float v = Vector3.Dot(world - origin, axisForward);

        int column = Mathf.FloorToInt((u - uMin) / Mathf.Max(0.0001f, CellWidth));
        int row = Mathf.FloorToInt((v - vMin) / Mathf.Max(0.0001f, CellDepth));

        if (column < 0 || column >= columns || row < 0 || row >= rows) return false;

        index = row * columns + column;
        return cells[index].valid;
    }

    /// <summary>Height of the roof surface under a world point, for rooftop movement.</summary>
    public bool TryGetSurfaceHeight(Vector3 world, out float height)
    {
        height = world.y;
        if (!IsBuilt) return false;
        if (!TrySampleRoof(new Vector3(world.x, sampleTopY, world.z), out RaycastHit hit)) return false;

        height = hit.point.y;
        return true;
    }

    /// <summary>Records the pot that now owns a slot.</summary>
    public void SetPot(int index, RoofPot pot)
    {
        if (cells == null || index < 0 || index >= cells.Length) return;
        cells[index].pot = pot;
    }

    public void ClearPot(int index, RoofPot pot)
    {
        if (cells == null || index < 0 || index >= cells.Length) return;
        if (cells[index].pot == pot) cells[index].pot = null;
    }

    public RoofPot GetPot(int index)
    {
        if (cells == null || index < 0 || index >= cells.Length) return null;
        return cells[index].pot;
    }

    // ----------------------------------------------------------------------- utils

    private static bool TryGetRendererBounds(GameObject root, out Bounds bounds)
    {
        bounds = new Bounds(root.transform.position, Vector3.zero);
        bool found = false;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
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

        return found;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (!drawGizmos) return;
        DrawSlots();
    }

    private void OnDrawGizmos()
    {
        if (!alwaysDrawGizmos) return;
        DrawSlots();
    }

    private void DrawSlots()
    {
        if (cells == null) return;

        float width = CellWidth;
        float depth = CellDepth;

        for (int i = 0; i < cells.Length; i++)
        {
            Cell cell = cells[i];

            if (!cell.valid)
            {
                Gizmos.color = new Color(0.55f, 0.55f, 0.55f, 0.25f);
            }
            else if (cell.pot != null)
            {
                Gizmos.color = new Color(1f, 0.82f, 0.3f, 0.75f);
            }
            else
            {
                Gizmos.color = new Color(0.35f, 1f, 0.5f, 0.6f);
            }

            Matrix4x4 previous = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(cell.position,
                Quaternion.FromToRotation(Vector3.up, cell.up), Vector3.one);

            Gizmos.DrawWireCube(Vector3.zero, new Vector3(width * 0.86f, 0.004f, depth * 0.86f));

            Gizmos.matrix = previous;
        }
    }

    // Editing a slider should redraw the slots immediately, otherwise every tweak needs a
    // trip through play mode to be seen.
    private void OnValidate()
    {
        if (Application.isPlaying || !isActiveAndEnabled) return;
        if (UnityEditor.EditorApplication.isCompiling || UnityEditor.EditorApplication.isUpdating) return;

        UnityEditor.EditorApplication.delayCall -= RebuildFromInspector;
        UnityEditor.EditorApplication.delayCall += RebuildFromInspector;
    }

    private void RebuildFromInspector()
    {
        if (this == null || Application.isPlaying) return;
        Rebuild();
        UnityEditor.SceneView.RepaintAll();
    }
#endif
}
