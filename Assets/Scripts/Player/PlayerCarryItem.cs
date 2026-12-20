using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Holds purchased items in the first person view, the same way <see cref="PlayerShovel"/>
/// holds the shovel.
///
/// The viewmodel is a clone of the model on the shelf, keeping its authored mesh,
/// material and world scale, so the pot in hand is exactly the size of the pot the
/// player bought. The clone is stripped of every gameplay component: it must never be
/// interactable, collidable or registered in a grid.
///
/// Inventory model:
///   - one hotbar slot is appended the first time an item is bought
///     (<see cref="PlantSelectionUI.AddItemSlot"/>), and the count is written into it;
///   - buying again only raises the count, so the same slot holds "x2", "x3", ...;
///   - the viewmodel is visible only while that slot is selected, exactly like the
///     shovel, so the wheel switches between seeds, tool and carried items.
///
/// Placing consumes one item: a left click on a free <see cref="RoofGrid"/> slot drops a
/// pot there, and plants can only be grown in those pots.
/// </summary>
[DefaultExecutionOrder(35)]
public class PlayerCarryItem : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Camera the viewmodel is parented to. Empty = Camera.main.")]
    [SerializeField] private Camera playerCamera;

    [Tooltip("Hotbar that receives the item slot. Empty = searched on this object.")]
    [SerializeField] private PlantSelectionUI hotbar;

    [Header("Viewmodel Pose")]
    [Tooltip("Local position of the item inside the camera, in meters.")]
    [SerializeField] private Vector3 viewmodelLocalPosition = new Vector3(0.3f, -0.3f, 0.56f);

    [Tooltip("Local rotation of the item inside the camera, in degrees.")]
    [SerializeField] private Vector3 viewmodelLocalEuler = new Vector3(0f, -20f, 0f);

    [Tooltip("Extra scale multiplier. 1 = exactly the size of the model on the shelf.")]
    [SerializeField] private float viewmodelScale = 1f;

    [Tooltip("Duration of the raise animation played when the item becomes selected.")]
    [SerializeField] private float equipDuration = 0.28f;

    [Header("Placement")]
    [Tooltip("Roof grid the pot is planted into. Empty = RoofGrid.Instance.")]
    [SerializeField] private RoofGrid roofGrid;

    [Tooltip("How far the player can reach to place a pot, in meters.")]
    [SerializeField] private float placeDistance = 8f;

    [Tooltip("Ghost size as a fraction of the roof slot.")]
    [SerializeField, Range(0.2f, 1f)] private float ghostCellScale = 0.82f;

    [SerializeField] private Color validGhostColor = new Color(0.35f, 1f, 0.45f, 0.35f);
    [SerializeField] private Color invalidGhostColor = new Color(1f, 0.35f, 0.35f, 0.35f);

    private Transform holder;
    private GameObject viewmodel;
    private CharacterController character;

    private GameObject itemTemplate;
    private GameObject ghost;
    private Material ghostMaterial;
    private int targetCell = -1;
    private bool targetValid;

    private bool equipped;
    private int count;
    private string itemName = "Flower Pot";

    private float equipClock = 1f;
    private float bobPhase;

    /// <summary>How many of the item the player owns.</summary>
    public int Count => count;

    /// <summary>Name written into the hotbar slot.</summary>
    public string ItemName => itemName;

    /// <summary>True once at least one item has been bought.</summary>
    public bool IsEquipped => equipped && viewmodel != null;

    /// <summary>True while the hotbar has the item slot selected.</summary>
    public bool IsSelected => equipped && (hotbar == null || hotbar.IsItemSelected);

    /// <summary>Wires the references when the component is created from code.</summary>
    public void Configure(Camera camera, PlantSelectionUI selection)
    {
        if (camera != null) playerCamera = camera;
        if (selection != null) hotbar = selection;
    }

    private void Awake()
    {
        if (playerCamera == null) playerCamera = Camera.main;
        if (hotbar == null) hotbar = GetComponent<PlantSelectionUI>();
        if (roofGrid == null) roofGrid = RoofGrid.Instance;

        character = GetComponent<CharacterController>();
        CreateGhost();
    }

    private void OnDestroy()
    {
        if (ghost != null) Destroy(ghost);
        if (ghostMaterial != null) Destroy(ghostMaterial);
    }

    private void Update()
    {
        // An empty stack still owns the slot, but there is nothing left to hold.
        bool visible = IsSelected && count > 0;

        if (viewmodel != null && viewmodel.activeSelf != visible)
        {
            viewmodel.SetActive(visible);

            // Replay the raise animation every time the player switches back to the item.
            if (visible) equipClock = 0f;
        }

        if (visible && viewmodel != null)
        {
            equipClock = Mathf.Min(equipClock + Time.deltaTime, equipDuration);
            AnimateHolder();
        }

        UpdatePlacement(visible);
    }

    // ---------------------------------------------------------------- inventory

    /// <summary>
    /// Adds one item bought on a shelf: creates the viewmodel on the first purchase,
    /// appends the hotbar slot, bumps the count and selects the slot.
    /// </summary>
    public void AddItem(string name, GameObject template, Sprite icon)
    {
        if (!string.IsNullOrEmpty(name)) itemName = name;
        if (template != null) itemTemplate = template;

        if (!equipped)
        {
            equipped = true;
            EnsureViewmodel(template);
        }

        count++;

        // Resolve the bar lazily: the bootstrap may have run before the bar existed,
        // and without it the item would never get a slot to live in.
        if (hotbar == null) hotbar = GetComponent<PlantSelectionUI>();
        if (hotbar == null) hotbar = FindAnyObjectByType<PlantSelectionUI>();

        if (hotbar != null)
        {
            hotbar.AddItemSlot(itemName, icon);
            hotbar.SetItemCount(count);
            hotbar.Select(hotbar.ItemSlotIndex);
        }

        equipClock = 0f;
    }

    // --------------------------------------------------------------- viewmodel

    private void EnsureViewmodel(GameObject template)
    {
        if (viewmodel != null || playerCamera == null) return;

        holder = new GameObject("Carry Holder").transform;
        holder.SetParent(playerCamera.transform, false);
        holder.localPosition = viewmodelLocalPosition;
        holder.localRotation = Quaternion.Euler(viewmodelLocalEuler);
        holder.localScale = Vector3.one;

        viewmodel = CreateViewmodel(template);
        if (viewmodel == null) return;

        viewmodel.transform.SetParent(holder, false);
        viewmodel.SetActive(false);
    }

    private GameObject CreateViewmodel(GameObject template)
    {
        if (template == null)
        {
            Debug.LogWarning("[Carry] No model template to clone; the item will be invisible.", this);
            return null;
        }

        // The clone is detached from the shelf, so its local scale has to become the
        // template's world scale; otherwise a pot inside a scaled shelf would shrink.
        Vector3 worldScale = template.transform.lossyScale;

        GameObject visual = Instantiate(template);
        visual.name = "Carried Item";
        visual.SetActive(false);

        StripGameplayComponents(visual);

        visual.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        visual.transform.localScale = worldScale * Mathf.Max(0.01f, viewmodelScale);

        CentreOnPivot(visual);

        // A viewmodel should not cast a shadow into the world.
        Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        return visual;
    }

    /// <summary>
    /// Removes everything that could still act: scripts, colliders and rigidbodies.
    /// Components are disabled before the deferred Destroy so nothing runs in the frame
    /// between cloning and the end of the frame.
    /// </summary>
    private static void StripGameplayComponents(GameObject root)
    {
        MonoBehaviour[] behaviours = root.GetComponentsInChildren<MonoBehaviour>(true);
        foreach (MonoBehaviour behaviour in behaviours)
        {
            if (behaviour == null) continue;
            behaviour.enabled = false;
            Destroy(behaviour);
        }

        Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
        foreach (Collider collider in colliders)
        {
            if (collider == null) continue;
            collider.enabled = false;
            Destroy(collider);
        }

        Rigidbody[] bodies = root.GetComponentsInChildren<Rigidbody>(true);
        foreach (Rigidbody body in bodies)
        {
            if (body == null) continue;
            body.isKinematic = true;
            Destroy(body);
        }
    }

    /// <summary>Moves the clone so its bounding-box centre sits on the holder origin.</summary>
    private static void CentreOnPivot(GameObject root)
    {
        if (!TryGetWorldBounds(root, out Bounds bounds)) return;

        root.transform.position = -bounds.center;
    }

    private static bool TryGetWorldBounds(GameObject root, out Bounds bounds)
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

    // ---------------------------------------------------------------- placement

    /// <summary>
    /// Aims at the roof: a free grid slot shows a green pad, an occupied one turns red,
    /// and a left click drops one pot into the slot.
    /// </summary>
    private void UpdatePlacement(bool visible)
    {
        if (!visible || itemTemplate == null || roofGrid == null || playerCamera == null
            || (!VrMode.Active && Cursor.lockState != CursorLockMode.Locked))
        {
            HideGhost();
            return;
        }

        Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (!Physics.Raycast(ray, out RaycastHit hit, placeDistance, ~0, QueryTriggerInteraction.Ignore)
            || !roofGrid.TryFindCell(hit.point, out int index))
        {
            HideGhost();
            return;
        }

        RoofGrid.Cell cell = roofGrid.GetCell(index);
        targetCell = index;
        targetValid = cell.valid && cell.pot == null;

        ShowGhost(cell);

        // Left mouse button on desktop, right trigger in VR.
        if (VrInput.FirePressed)
        {
            TryPlacePot();
        }
    }

    private void ShowGhost(RoofGrid.Cell cell)
    {
        if (ghost == null) return;

        ghost.transform.position = cell.position + cell.up * 0.015f;
        ghost.transform.rotation = Quaternion.FromToRotation(Vector3.forward, cell.up);
        ghost.transform.localScale = new Vector3(
            roofGrid.CellWidth * ghostCellScale,
            roofGrid.CellDepth * ghostCellScale,
            1f);

        if (ghostMaterial != null)
        {
            ghostMaterial.color = targetValid ? validGhostColor : invalidGhostColor;
        }

        if (!ghost.activeSelf) ghost.SetActive(true);
    }

    private void HideGhost()
    {
        targetCell = -1;
        targetValid = false;

        if (ghost != null && ghost.activeSelf) ghost.SetActive(false);
    }

    private void TryPlacePot()
    {
        if (!targetValid || count <= 0 || itemTemplate == null || roofGrid == null) return;
        if (!roofGrid.TryGetCell(targetCell, out RoofGrid.Cell cell) || cell.pot != null) return;

        RoofPot pot = SpawnPot(cell);
        if (pot == null) return;

        roofGrid.SetPot(targetCell, pot);

        count = Mathf.Max(0, count - 1);
        if (hotbar != null) hotbar.SetItemCount(count);

        HideGhost();
    }

    /// <summary>
    /// Builds the pot from the shelf model: same mesh, same material, same world scale.
    /// Gameplay scripts are stripped, a box collider is added so the plant ray can hit it,
    /// and an anchor is placed just under the rim for the plant to grow from.
    /// </summary>
    private RoofPot SpawnPot(RoofGrid.Cell cell)
    {
        Vector3 worldScale = itemTemplate.transform.lossyScale;

        GameObject pot = Instantiate(itemTemplate);
        pot.name = itemName;
        StripGameplayComponents(pot);

        // Keep the model's own orientation and only rotate it the minimum needed to stand
        // on the roof face. Assuming the prefab is Y-up would tip pots that were modelled
        // with another axis onto their side.
        Quaternion align = Quaternion.FromToRotation(itemTemplate.transform.up, cell.up);
        pot.transform.SetPositionAndRotation(cell.position, align * itemTemplate.transform.rotation);
        pot.transform.localScale = worldScale;

        if (!TryGetLocalBounds(pot, out Bounds local))
        {
            local = new Bounds(Vector3.zero, new Vector3(0.3f, 0.3f, 0.3f));
        }

        // Seat the pot on the roof: models are usually pivoted at their centre, so placing
        // the pivot on the surface would bury the lower half of the pot.
        SeatOnSurface(pot, cell.up, cell.position);

        if (!TryGetLocalBounds(pot, out local))
        {
            local = new Bounds(Vector3.zero, new Vector3(0.3f, 0.3f, 0.3f));
        }

        BoxCollider box = pot.AddComponent<BoxCollider>();
        box.center = local.center;
        box.size = local.size * 1.02f;
        box.isTrigger = false;

        RoofPot roofPot = pot.AddComponent<RoofPot>();

        Transform anchor = new GameObject("Plant Anchor").transform;
        anchor.SetParent(pot.transform, false);
        anchor.localPosition = new Vector3(
            local.center.x,
            local.max.y - local.size.y * 0.06f,
            local.center.z);
        anchor.localRotation = Quaternion.identity;

        roofPot.Bind(roofGrid, targetCell, anchor);
        return roofPot;
    }

    private void CreateGhost()
    {
        ghost = GameObject.CreatePrimitive(PrimitiveType.Quad);
        ghost.name = "Pot Ghost";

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

    /// <summary>
    /// Drops the model until its lowest rendered point along <paramref name="up"/> touches
    /// <paramref name="surfacePoint"/>. Works for any pivot and any roof tilt.
    /// </summary>
    private static void SeatOnSurface(GameObject root, Vector3 up, Vector3 surfacePoint)
    {
        if (!TryGetWorldBounds(root, out Bounds bounds)) return;

        float lowest = float.MaxValue;

        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = new Vector3(
                (corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                (corner & 2) == 0 ? bounds.min.y : bounds.max.y,
                (corner & 4) == 0 ? bounds.min.z : bounds.max.z);

            lowest = Mathf.Min(lowest, Vector3.Dot(point, up));
        }

        float lift = Vector3.Dot(surfacePoint, up) - lowest;
        if (Mathf.Abs(lift) > 0.0001f) root.transform.position += up * lift;
    }

    /// <summary>Bounding box of every renderer, expressed in the root's local space.</summary>
    private static bool TryGetLocalBounds(GameObject root, out Bounds bounds)
    {
        bounds = new Bounds(Vector3.zero, Vector3.zero);
        bool found = false;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer)
            {
                continue;
            }

            Bounds source = renderer.localBounds;
            Transform target = renderer.transform;

            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 point = new Vector3(
                    (corner & 1) == 0 ? source.min.x : source.max.x,
                    (corner & 2) == 0 ? source.min.y : source.max.y,
                    (corner & 4) == 0 ? source.min.z : source.max.z);

                Vector3 local = root.transform.InverseTransformPoint(target.TransformPoint(point));

                if (!found)
                {
                    bounds = new Bounds(local, Vector3.zero);
                    found = true;
                }
                else
                {
                    bounds.Encapsulate(local);
                }
            }
        }

        return found;
    }

    private void AnimateHolder()
    {
        if (holder == null) return;

        // Raise animation: the item slides in from below the screen.
        float equip = Mathf.Clamp01(equipClock / Mathf.Max(0.01f, equipDuration));
        float ease = 1f - Mathf.Pow(1f - equip, 3f);
        Vector3 equipOffset = new Vector3(0f, Mathf.Lerp(-0.32f, 0f, ease), Mathf.Lerp(-0.1f, 0f, ease));

        // Walk bob: small and only while the character actually moves.
        Vector3 bob = Vector3.zero;
        if (character != null && character.isGrounded)
        {
            Vector3 velocity = character.velocity;
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            if (speed > 0.2f)
            {
                bobPhase += Time.deltaTime * (6f + speed);
                bob = new Vector3(Mathf.Sin(bobPhase) * 0.006f, Mathf.Sin(bobPhase * 2f) * 0.005f, 0f);
            }
        }

        holder.localPosition = viewmodelLocalPosition + equipOffset + bob;

        holder.localRotation = Quaternion.Euler(
            viewmodelLocalEuler.x - 16f * (1f - ease),
            viewmodelLocalEuler.y,
            viewmodelLocalEuler.z + 10f * (1f - ease));
    }
}
