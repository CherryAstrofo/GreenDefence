using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Aim-and-plant controller: casts a ray from the centre of the view, snaps the hit
/// point to a <see cref="PlantGrid"/> cell, previews it with a flat ghost quad and
/// plants on left click.
///
/// Guard rails:
///   - only free cells of the grid are valid (50 cells on the 10 x 10 meadow, five per row)
///   - the selected packet must be off cooldown and the player must afford it
///   - planting requires the cursor to be locked, so the click that re-locks the
///     cursor never places a plant by accident
/// </summary>
[DefaultExecutionOrder(45)]
public class PlantPlacer : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Camera used for aiming. Empty = Camera.main.")]
    [SerializeField] private Camera playerCamera;

    [Tooltip("Grid to plant on. Empty = the shared PlantGrid instance (created automatically).")]
    [SerializeField] private PlantGrid plantGrid;

    [Tooltip("Roof grid that owns the pots. Empty = RoofGrid.Instance.")]
    [SerializeField] private RoofGrid roofGrid;

    [Tooltip("Seed bar that supplies the selected plant. Empty = this object.")]
    [SerializeField] private PlantSelectionUI selection;

    [Header("Placement")]
    [Tooltip("How far the player can plant, in meters.")]
    [SerializeField] private float maxPlantDistance = 10f;

    [Tooltip("Layers that count as ground. Everything by default; the grid rejects points off the meadow.")]
    [SerializeField] private LayerMask groundMask = ~0;

    [Tooltip("Only plant while the cursor is locked (first-person mode).")]
    [SerializeField] private bool requireCursorLocked = true;

    [Tooltip("Lift every planted model until its lowest rendered point rests on the meadow. " +
             "Keeps models with a centre pivot (peashooter, wall-nut) out of the ground.")]
    [SerializeField] private bool alignToGround = true;

    [Header("Roof Pots")]
    [Tooltip("Facing of plants grown in pots, in degrees around the world up axis: " +
             "0 = +Z, 90 = +X, 180 = -Z, -90 = -X. Roof zombies come from +X, so 90 is the default.")]
    [SerializeField] private float potFacingYaw = 90f;

    [Tooltip("Keep pot plants upright instead of leaning with the roof slope; matches the meadow plants.")]
    [SerializeField] private bool uprightOnPots = true;

    [Header("Placeholder")]
    [Tooltip("Sunlight prefab handed to planted sunflowers so they can drop pickups.")]
    [SerializeField] private GameObject sunlightPrefab;

    [Tooltip("Off = a plant without a prefab is refused with an error instead of spawning a " +
             "generated stem + sphere stand-in.")]
    [SerializeField] private bool allowPlaceholderFallback = false;

    [Header("Ghost")]
    [SerializeField] private Color validGhostColor = new Color(0.35f, 1f, 0.45f, 0.35f);
    [SerializeField] private Color invalidGhostColor = new Color(1f, 0.35f, 0.35f, 0.35f);

    private GameObject ghost;
    private Material ghostMaterial;

    private Vector2Int targetCell;
    private RoofPot targetPot;
    private bool hasTarget;
    private bool targetValid;

    private void Awake()
    {
        if (playerCamera == null) playerCamera = Camera.main;
        if (plantGrid == null) plantGrid = PlantGrid.Instance;
        if (roofGrid == null) roofGrid = RoofGrid.Instance;
        if (selection == null) selection = GetComponent<PlantSelectionUI>();

        CreateGhost();
    }

    private void OnDestroy()
    {
        if (ghost != null) Destroy(ghost);
        if (ghostMaterial != null) Destroy(ghostMaterial);
    }

    private void Update()
    {
        UpdateTarget();

        if (!CanPlantInput()) return;

        // Left mouse button on desktop, right trigger in VR.
        if (VrInput.FirePressed)
        {
            TryPlant();
        }
    }

    /// <summary>
    /// Casts through the crosshair every frame and keeps the ghost in sync.
    /// </summary>
    private void UpdateTarget()
    {
        if (ghost == null || playerCamera == null || plantGrid == null || selection == null)
        {
            HideGhost();
            return;
        }

        // Tools and carried items own the crosshair; the placer must stay silent.
        if (selection.SelectedPlant == null)
        {
            selection.SetStatusHint(null);
            HideGhost();
            return;
        }

        Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

        if (!Physics.Raycast(ray, out RaycastHit hit, maxPlantDistance, groundMask, QueryTriggerInteraction.Ignore))
        {
            selection.SetStatusHint(null);
            HideGhost();
            return;
        }

        // Up on the roof the flowerpot is the only valid soil.
        RoofPot pot = hit.collider != null ? hit.collider.GetComponentInParent<RoofPot>() : null;
        if (pot != null)
        {
            ShowPotTarget(pot);
            return;
        }

        // Bare roof: refuse and explain, instead of silently doing nothing.
        if (roofGrid != null && roofGrid.TryFindCell(hit.point, out int roofIndex))
        {
            ShowRoofTarget(roofIndex);
            return;
        }

        targetPot = null;
        selection.SetStatusHint(null);

        if (!plantGrid.WorldToCell(hit.point, out Vector2Int cell))
        {
            HideGhost();
            return;
        }

        targetCell = cell;
        hasTarget = true;

        int index = selection.SelectedIndex;
        targetValid = plantGrid.IsFree(cell)
                      && selection.IsReady(index)
                      && selection.CanAfford(index);

        Vector3 center = plantGrid.GetCellCenter(cell);
        Vector3 cellSize = plantGrid.CellSize;

        ghost.transform.position = center + Vector3.up * 0.02f;
        ghost.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
        ghost.transform.localScale = new Vector3(cellSize.x * 0.9f, cellSize.z * 0.9f, 1f);

        ghostMaterial.color = targetValid ? validGhostColor : invalidGhostColor;

        if (!ghost.activeSelf) ghost.SetActive(true);
    }

    /// <summary>Ghost snaps to the rim of a pot; the plant will grow from its anchor.</summary>
    private void ShowPotTarget(RoofPot pot)
    {
        targetPot = pot;
        hasTarget = false;

        int index = selection.SelectedIndex;
        targetValid = pot.IsFree && selection.IsReady(index) && selection.CanAfford(index);

        Transform anchor = pot.PlantAnchor;

        ghost.transform.position = anchor.position + anchor.up * 0.01f;
        ghost.transform.rotation = Quaternion.FromToRotation(Vector3.forward, anchor.up);
        ghost.transform.localScale = new Vector3(0.34f, 0.34f, 1f);
        ghostMaterial.color = targetValid ? validGhostColor : invalidGhostColor;

        if (!ghost.activeSelf) ghost.SetActive(true);

        selection.SetStatusHint(pot.IsFree ? null : "THIS POT ALREADY HAS A PLANT");
    }

    /// <summary>Red pad on a bare roof slot, plus a hint that a pot is required first.</summary>
    private void ShowRoofTarget(int roofIndex)
    {
        targetPot = null;
        hasTarget = false;
        targetValid = false;

        RoofGrid.Cell cell = roofGrid.GetCell(roofIndex);

        ghost.transform.position = cell.position + cell.up * 0.02f;
        ghost.transform.rotation = Quaternion.FromToRotation(Vector3.forward, cell.up);
        ghost.transform.localScale = new Vector3(
            roofGrid.CellWidth * 0.8f,
            roofGrid.CellDepth * 0.8f,
            1f);
        ghostMaterial.color = invalidGhostColor;

        if (!ghost.activeSelf) ghost.SetActive(true);

        selection.SetStatusHint("PLACE A POT ON THE ROOF FIRST");
    }

    private void HideGhost()
    {
        hasTarget = false;
        targetValid = false;
        targetPot = null;

        if (ghost != null && ghost.activeSelf) ghost.SetActive(false);
    }

    private bool CanPlantInput()
    {
        // Desktop requires the locked cursor; in VR the headset is always aiming.
        if (!VrMode.Active && requireCursorLocked && Cursor.lockState != CursorLockMode.Locked) return false;
        return true;
    }

    private void TryPlant()
    {
        if (targetPot != null)
        {
            TryPlantOnPot(targetPot);
            return;
        }

        if (!hasTarget || !targetValid) return;

        PlantDefinition definition = selection.SelectedPlant;
        if (definition == null) return;

        // Re-check the cell: another plant may have taken it since the ghost was updated.
        if (!plantGrid.IsFree(targetCell)) return;

        // Resolve the model first, so a missing prefab never charges the player sunlight.
        if (definition.prefab == null && !allowPlaceholderFallback)
        {
            Debug.LogError("[PlantPlacer] '" + definition.displayName + "' has no Prefab assigned. " +
                           "Fill Prefab on the Plants list of PlantSelectionUI (Assets/Prefabs/Sunflower.prefab), " +
                           "or enable Allow Placeholder Fallback on PlantPlacer.", this);
            return;
        }

        if (!GameState.Instance.SpendSunlight(definition.sunlightCost)) return;

        Vector3 groundCenter = plantGrid.GetCellCenter(targetCell);
        Quaternion rotation = ResolveRotation(definition);

        GameObject plant;
        if (definition.prefab != null)
        {
            plant = Instantiate(definition.prefab, groundCenter, rotation, plantGrid.transform);

            if (definition.scale > 0f && !Mathf.Approximately(definition.scale, 1f))
            {
                plant.transform.localScale *= definition.scale;
            }

            // Pivot-agnostic grounding: lift the model until the lowest rendered point
            // touches the grass, then add the per-plant manual offset on top.
            if (alignToGround) SnapBottomToGround(plant, groundCenter.y);

            plant.transform.position += Vector3.up * definition.verticalOffset;
        }
        else
        {
            plant = CreatePlaceholder(definition, groundCenter + Vector3.up * definition.verticalOffset);
        }

        // A model prefab carries no behaviour, so the producer is attached at run time.
        if (definition.producesSunlight) EnsureSunflower(plant);

        // Every plant gets health, so zombies have something to chew on.
        EnsureHealth(plant, definition);

        // Shooters fire peas down their lane.
        EnsurePeaShooter(plant, definition);

        plantGrid.TryOccupy(targetCell, plant);
        selection.BeginCooldown(selection.SelectedIndex);

        HideGhost();
    }

    /// <summary>
    /// Plants into a roof pot. The plant is parented to the pot anchor, so it inherits the
    /// roof tilt and disappears with the pot.
    /// </summary>
    private void TryPlantOnPot(RoofPot pot)
    {
        if (pot == null || !pot.IsFree) return;

        PlantDefinition definition = selection.SelectedPlant;
        if (definition == null) return;

        if (definition.prefab == null && !allowPlaceholderFallback)
        {
            Debug.LogError("[PlantPlacer] '" + definition.displayName + "' has no Prefab assigned. " +
                           "Fill Prefab on the Plants list of PlantSelectionUI (Assets/Prefabs/Sunflower.prefab), " +
                           "or enable Allow Placeholder Fallback on PlantPlacer.", this);
            return;
        }

        if (!GameState.Instance.SpendSunlight(definition.sunlightCost)) return;

        Transform anchor = pot.PlantAnchor;

        // Pot plants get an explicit yaw instead of inheriting the pot's rotation: the pot
        // is cloned with its own alignment, so the plant would otherwise end up facing
        // whatever direction the pot model happens to transform +Z into.
        Vector3 plantUp = uprightOnPots ? Vector3.up : anchor.up;
        float facing = ResolvePotFacing(definition);
        Vector3 forward = Quaternion.Euler(0f, facing, 0f) * Vector3.forward;
        Quaternion rotation = Quaternion.LookRotation(forward, plantUp);

        GameObject plant;
        if (definition.prefab != null)
        {
            plant = Instantiate(definition.prefab, anchor.position, rotation, anchor);

            // The pot is a scaled instance of the shelf model (usually 30x), so a plant
            // parented to its anchor would inherit that scale. Divide it out, otherwise
            // the plant comes out 30 times too big.
            plant.transform.localScale = ResolvePlantScale(definition, anchor);

            if (alignToGround) SnapBottomToAnchor(plant, anchor, plantUp);

            plant.transform.position += plantUp * definition.verticalOffset;
        }
        else
        {
            plant = CreatePlaceholder(definition, anchor.position + plantUp * definition.verticalOffset);
            plant.transform.SetParent(anchor, true);
            plant.transform.rotation = rotation;
        }

        if (definition.producesSunlight) EnsureSunflower(plant);

        EnsureHealth(plant, definition);

        // Aim at the lane, not at the model: pot plants are laid out along Pot Facing Yaw, while
        // a model whose art faces backwards carries a yaw offset that would invert its muzzle.
        EnsurePeaShooter(plant, definition, PlantForward(Quaternion.Euler(0f, potFacingYaw, 0f)));

        pot.TryPlant(plant);
        selection.BeginCooldown(selection.SelectedIndex);

        HideGhost();
    }

    /// <summary>
    /// Yaw a pot plant is laid out along: the lane yaw plus the per-plant corrections.
    /// Models whose mesh is authored facing -Z (the pea shooter) get an extra half turn here,
    /// because a pot forces them to look down the lane and their art points the other way.
    /// The meadow path keeps them untouched: there they already look at the zombies.
    /// </summary>
    private float ResolvePotFacing(PlantDefinition definition)
    {
        float facing = potFacingYaw + definition.yawOffset + definition.potYawOffset;

        if (Mathf.Approximately(definition.potYawOffset, 0f) && FacesBackwards(definition))
        {
            facing += 180f;
        }

        return facing;
    }

    /// <summary>True for models authored facing -Z while the rest of the pack faces +Z.</summary>
    private static bool FacesBackwards(PlantDefinition definition)
    {
        string prefabName = definition.prefab != null ? definition.prefab.name : string.Empty;
        string plantName = definition.displayName ?? string.Empty;
        string haystack = (prefabName + "|" + plantName).ToLowerInvariant();

        // "pea shooter", "peashooter1" and "PeaShooter" all hit the same entry.
        return haystack.Contains("peashooter") || haystack.Contains("pea shooter");
    }

    /// <summary>
    /// Local scale that makes the plant keep the prefab's world size while parented to a
    /// pot that may itself be scaled (the scene flowerpot is ~30x).
    /// </summary>
    private static Vector3 ResolvePlantScale(PlantDefinition definition, Transform parent)
    {
        Vector3 baseScale = definition.prefab != null ? definition.prefab.transform.localScale : Vector3.one;
        float factor = definition.scale > 0f && !Mathf.Approximately(definition.scale, 1f)
            ? definition.scale
            : 1f;

        Vector3 parentScale = parent.lossyScale;

        return new Vector3(
            baseScale.x * factor / SafeScale(parentScale.x),
            baseScale.y * factor / SafeScale(parentScale.y),
            baseScale.z * factor / SafeScale(parentScale.z));
    }

    private static float SafeScale(float value)
    {
        return Mathf.Abs(value) < 0.0001f ? 1f : value;
    }

    /// <summary>
    /// Lifts the model until its lowest point touches the pot rim, measured along
    /// <paramref name="up"/> so an upright plant on a sloped roof still seats on the rim.
    /// </summary>
    private static void SnapBottomToAnchor(GameObject root, Transform anchor, Vector3 up)
    {
        if (!TryGetWorldBounds(root, out Bounds bounds)) return;

        // Project all eight corners of the bounds onto the up axis and seat the lowest one,
        // so a plant in a pot on a slope is not left floating.
        float lowest = float.MaxValue;

        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = new Vector3(
                (i & 1) == 0 ? bounds.min.x : bounds.max.x,
                (i & 2) == 0 ? bounds.min.y : bounds.max.y,
                (i & 4) == 0 ? bounds.min.z : bounds.max.z);

            lowest = Mathf.Min(lowest, Vector3.Dot(corner, up));
        }

        float lift = Vector3.Dot(anchor.position, up) - lowest;

        if (Mathf.Abs(lift) > 0.0001f)
        {
            root.transform.position += up * lift;
        }
    }

    /// <summary>
    /// Instantiate would overwrite the prefab root rotation with the value passed here, so
    /// the yaw authored inside the prefab is read back first and the per-plant offset is
    /// applied on top of it. That makes "model faces backwards" a one-field fix.
    /// </summary>
    private static Quaternion ResolveRotation(PlantDefinition definition)
    {
        if (definition.prefab == null)
        {
            return Quaternion.Euler(0f, definition.yawOffset, 0f);
        }

        return definition.prefab.transform.rotation * Quaternion.Euler(0f, definition.yawOffset, 0f);
    }

    /// <summary>
    /// Moves a freshly spawned model so its lowest rendered point sits on the grass.
    /// Models exported from Blender often put the pivot at the object centre, so planting
    /// at the cell centre buries half of the mesh; measuring the renderer bounds and
    /// lifting by (ground - bounds.min.y) fixes every plant without per-model tuning.
    /// </summary>
    private static void SnapBottomToGround(GameObject root, float groundY)
    {
        if (!TryGetWorldBounds(root, out Bounds bounds)) return;

        float lift = groundY - bounds.min.y;
        if (Mathf.Abs(lift) > 0.0001f)
        {
            root.transform.position += Vector3.up * lift;
        }
    }

    /// <summary>
    /// Combined world bounds of every visible renderer under the root. Effects are skipped
    /// because their bounds are usually huge and would drag the model into the ground.
    /// </summary>
    private static bool TryGetWorldBounds(GameObject root, out Bounds bounds)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);

        bounds = new Bounds(root.transform.position, Vector3.zero);
        bool found = false;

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

    /// <summary>
    /// Gives the plant health. A prefab that already carries a PlantHealth component keeps
    /// its own value (wall-nut 25); the definition value is only used for prefabs without
    /// one, unless <see cref="PlantDefinition.overridePrefabHealth"/> is ticked.
    /// </summary>
    private static void EnsureHealth(GameObject plant, PlantDefinition definition)
    {
        if (!plant.TryGetComponent(out PlantHealth plantHealth))
        {
            plantHealth = plant.AddComponent<PlantHealth>();
            plantHealth.Configure(definition.maxHealth);
            return;
        }

        if (definition.overridePrefabHealth)
        {
            plantHealth.Configure(definition.maxHealth);
        }
    }

    /// <summary>
    /// Adds the shooting behaviour. The definition flag is the explicit switch, and a model
    /// whose name contains "pea" is picked up automatically so an already configured scene
    /// starts shooting without any extra Inspector work.
    /// </summary>
    private static void EnsurePeaShooter(GameObject plant, PlantDefinition definition, Vector3? shootDirection = null)
    {
        if (!definition.producesPeas && !plant.name.ToLowerInvariant().Contains("pea")) return;

        if (plant.TryGetComponent(out PeaShooter existing))
        {
            if (shootDirection.HasValue) existing.SetShootDirection(shootDirection.Value);
            return;
        }

        PeaShooter shooter = plant.AddComponent<PeaShooter>();
        if (shootDirection.HasValue) shooter.SetShootDirection(shootDirection.Value);
    }

    /// <summary>Horizontal forward of a rotation, so a shooter aims exactly where it looks.</summary>
    private static Vector3 PlantForward(Quaternion rotation)
    {
        Vector3 forward = rotation * Vector3.forward;
        forward.y = 0f;

        return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
    }

    /// <summary>
    /// Adds (or reuses) the Sunflower component and hands it the sunlight prefab.
    /// </summary>
    private void EnsureSunflower(GameObject plant)
    {
        if (!plant.TryGetComponent(out Sunflower sunflower))
        {
            sunflower = plant.AddComponent<Sunflower>();
        }

        // Only fill an empty reference: a prefab-authored one must survive planting.
        if (sunlightPrefab != null && sunflower.SunlightPrefab == null)
        {
            sunflower.SunlightPrefab = sunlightPrefab;
        }
    }

    /// <summary>
    /// Builds a simple stem + head stand-in so planting and sunflower production can be
    /// tested before a real model exists.
    /// </summary>
    private GameObject CreatePlaceholder(PlantDefinition definition, Vector3 position)
    {
        GameObject root = new GameObject(definition.displayName);
        root.transform.SetParent(plantGrid.transform, false);
        root.transform.position = position;

        GameObject stem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stem.name = "Stem";
        stem.transform.SetParent(root.transform, false);
        stem.transform.localPosition = new Vector3(0f, 0.28f, 0f);
        stem.transform.localScale = new Vector3(0.12f, 0.28f, 0.12f);
        Destroy(stem.GetComponent<Collider>());
        Tint(stem, new Color(0.25f, 0.62f, 0.28f));

        GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        head.name = "Head";
        head.transform.SetParent(root.transform, false);
        head.transform.localPosition = new Vector3(0f, 0.62f, 0f);
        head.transform.localScale = new Vector3(0.42f, 0.42f, 0.42f);
        Destroy(head.GetComponent<Collider>());
        Tint(head, definition.iconColor);

        return root;
    }

    private static void Tint(GameObject target, Color color)
    {
        Renderer renderer = target.GetComponent<Renderer>();
        if (renderer == null) return;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        Material material = new Material(shader);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        else material.color = color;

        renderer.sharedMaterial = material;
    }

    private void CreateGhost()
    {
        ghost = GameObject.CreatePrimitive(PrimitiveType.Quad);
        ghost.name = "Plant Ghost";

        // No collider, otherwise the ghost would block the very raycast that positions it.
        Destroy(ghost.GetComponent<Collider>());

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");

        ghostMaterial = new Material(shader);
        ghostMaterial.color = validGhostColor;

        Renderer renderer = ghost.GetComponent<Renderer>();
        renderer.sharedMaterial = ghostMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        ghost.SetActive(false);
    }
}
