using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Owns the shovel once picked up: the first-person viewmodel, the swing animation and
/// the dig action that uproots a plant from its <see cref="PlantGrid"/> cell.
///
/// The viewmodel is a stripped clone of the shovel object that was picked up, so it
/// keeps the mesh, material and proportions the scene author tuned; only its scale is
/// normalised to a comfortable first-person length.
///
/// Inventory model:
///   - the shovel is a tool, not a seed packet, so it lives in the extra hotbar slot
///     that <see cref="PlantSelectionUI.AddToolSlot"/> appends the moment the pickup
///     succeeds;
///   - the viewmodel is only visible while that slot is selected, which means the
///     mouse wheel switches between "hold a seed packet" and "hold the shovel";
///   - while a plant packet is selected this component stays completely passive, so
///     <see cref="PlantPlacer"/> keeps all left-click planting as before.
/// </summary>
[DefaultExecutionOrder(35)]
public class PlayerShovel : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Camera the viewmodel is parented to. Empty = Camera.main.")]
    [SerializeField] private Camera playerCamera;

    [Tooltip("Hotbar that receives the new tool slot. Empty = searched on this object.")]
    [SerializeField] private PlantSelectionUI hotbar;

    [Tooltip("Grid that owns the cells. Empty = the shared PlantGrid instance.")]
    [SerializeField] private PlantGrid plantGrid;

    [Header("Viewmodel Pose")]
    [Tooltip("Local position of the shovel inside the camera, in meters.")]
    [SerializeField] private Vector3 viewmodelLocalPosition = new Vector3(0.22f, -0.14f, 0.62f);

    [Tooltip("Where the handle should point, in camera space. Measured from the model: its " +
             "local +Z is the handle, -Z is the blade, so the handle aims up-right-backwards.")]
    [SerializeField] private Vector3 viewmodelHandleDirection = new Vector3(0.62f, 0.62f, -0.48f);

    [Tooltip("Where the flat face of the blade should look, in camera space. The blade is " +
             "thin along the model's local Y, aiming it back at the player shows the scoop.")]
    [SerializeField] private Vector3 viewmodelFaceDirection = new Vector3(0f, 0.32f, -0.95f);

    [Tooltip("Rotate the model 180 degrees around its own X axis, in case the blade and handle " +
             "sit the other way round in a replacement mesh.")]
    [SerializeField] private bool flipViewmodelEnds = false;

    [Tooltip("How long the shovel is in view, in meters. The picked-up model is scaled to this size.")]
    [SerializeField] private float viewmodelLength = 0.78f;

    [Tooltip("Duration of the raise animation played when the tool becomes selected.")]
    [SerializeField] private float equipDuration = 0.3f;

    [Header("Dig Swing (right click)")]
    [Tooltip("Length of one dig swing, in seconds.")]
    [SerializeField] private float digDuration = 0.55f;

    [Tooltip("Peak rotation around the holder's local X axis, in degrees. The blade swings down.")]
    [SerializeField] private float digAngle = 46f;

    [Tooltip("Normalised time inside the dig swing at which the blade touches the ground.")]
    [Range(0f, 1f)]
    [SerializeField] private float digImpactTime = 0.42f;

    [Header("Attack Swing (left click)")]
    [Tooltip("Damage dealt to a zombie per hit.")]
    [SerializeField] private int attackDamage = 1;

    [Tooltip("How far in front of the camera a zombie can be hit, in meters.")]
    [SerializeField] private float attackRange = 3f;

    [Tooltip("Layers the attack ray can hit. Zombie colliders are triggers, and the ray " +
             "is cast with QueryTriggerInteraction.Collide so they are included.")]
    [SerializeField] private LayerMask attackMask = ~0;

    [Tooltip("Length of one attack swing, in seconds. Shorter than a dig: it is a jab, not a chop.")]
    [SerializeField] private float attackDuration = 0.34f;

    [Tooltip("Peak horizontal sweep around the holder's local Y axis, in degrees.")]
    [SerializeField] private float attackSweep = 78f;

    [Tooltip("Peak downward pitch during the sweep, in degrees.")]
    [SerializeField] private float attackPitch = 16f;

    [Tooltip("How far the shovel jabs forward at the peak of an attack, in meters.")]
    [SerializeField] private float attackThrust = 0.12f;

    [Tooltip("Normalised time inside the attack swing at which the blade lands.")]
    [Range(0f, 1f)]
    [SerializeField] private float attackImpactTime = 0.3f;

    [Header("Digging")]
    [Tooltip("How far in front of the camera the shovel can reach, in meters.")]
    [SerializeField] private float digRange = 3f;

    [Tooltip("Layers the dig ray can hit.")]
    [SerializeField] private LayerMask digMask = ~0;

    [Tooltip("Also uproot the plant that occupies the hit cell.")]
    [SerializeField] private bool uprootPlants = true;

    [Header("Feedback")]
    [SerializeField] private Color dirtColor = new Color(0.36f, 0.25f, 0.15f, 1f);

    [Tooltip("Colour of the little burst thrown up when the shovel hits a zombie.")]
    [SerializeField] private Color zombieHitColor = new Color(0.42f, 0.55f, 0.22f, 1f);

    private Transform holder;
    private GameObject viewmodel;
    private CharacterController character;

    private bool ownsShovel;
    private float swingClock = -1f;
    private SwingStyle swingStyle = SwingStyle.None;
    private bool impactDone;
    private float equipClock = 1f;
    private float bobPhase;
    private bool wasCursorLocked;

    /// <summary>Which of the two swings is currently playing.</summary>
    private enum SwingStyle
    {
        None,
        /// <summary>Right click: overhead chop that uproots a plant.</summary>
        Dig,
        /// <summary>Left click: horizontal jab that hurts a zombie.</summary>
        Attack
    }

    /// <summary>True once the pickup has been collected.</summary>
    public bool OwnsShovel => ownsShovel;

    /// <summary>True while the hotbar has the shovel slot selected.</summary>
    public bool IsToolSelected => ownsShovel && hotbar != null && hotbar.IsToolSelected;

    /// <summary>Wires the references when the component is created from code.</summary>
    public void Configure(Camera camera, PlantSelectionUI selection)
    {
        playerCamera = camera;
        hotbar = selection;
    }

    private void Awake()
    {
        if (playerCamera == null) playerCamera = Camera.main;
        if (hotbar == null) hotbar = GetComponent<PlantSelectionUI>();
        character = GetComponent<CharacterController>();
    }

    private void Update()
    {
        bool selected = IsToolSelected;

        if (viewmodel != null && viewmodel.activeSelf != selected)
        {
            viewmodel.SetActive(selected);

            // Replay the raise animation every time the player switches back to the tool.
            if (selected) equipClock = 0f;
        }

        if (!selected)
        {
            swingClock = -1f;
            swingStyle = SwingStyle.None;
            return;
        }

        equipClock = Mathf.Min(equipClock + Time.deltaTime, equipDuration);
        HandleSwingInput();
        AnimateHolder();
    }

    // --------------------------------------------------------------- equipment

    /// <summary>
    /// Called by <see cref="ShovelPickup"/>. Creates the viewmodel, appends the hotbar
    /// slot and returns false when the shovel was already owned.
    /// </summary>
    public bool EquipShovel(ShovelPickup source)
    {
        if (ownsShovel) return false;

        ownsShovel = true;
        EnsureViewmodel(source != null ? source.gameObject : null);
        equipClock = 0f;

        string name = source != null && !string.IsNullOrEmpty(source.ToolName) ? source.ToolName : "SHOVEL";

        if (hotbar != null)
        {
            hotbar.AddToolSlot(name, HotbarArt.ShovelIcon);
        }

        return true;
    }

    /// <summary>
    /// Rebuilds the first-person model from the shovel the player just picked up, so the
    /// viewmodel keeps the exact mesh, material and proportions authored in the scene.
    /// </summary>
    private void EnsureViewmodel(GameObject template)
    {
        if (viewmodel != null || playerCamera == null) return;

        holder = new GameObject("Shovel Holder").transform;
        holder.SetParent(playerCamera.transform, false);
        holder.localPosition = viewmodelLocalPosition;
        holder.localRotation = RestRotation;
        holder.localScale = Vector3.one;

        viewmodel = CreateViewmodel(template);
        viewmodel.transform.SetParent(holder, false);
        viewmodel.SetActive(false);
    }

    /// <summary>
    /// Rest pose of the holder, built from directions instead of Euler angles: the model is
    /// 0.77 m long on its local Z with the blade at -Z, so aiming the axes directly is far
    /// less error-prone than guessing a triple of angles.
    /// </summary>
    private Quaternion RestRotation
    {
        get
        {
            Vector3 handle = viewmodelHandleDirection.sqrMagnitude > 0.0001f
                ? viewmodelHandleDirection.normalized
                : Vector3.forward;

            Vector3 face = viewmodelFaceDirection.sqrMagnitude > 0.0001f
                ? viewmodelFaceDirection.normalized
                : Vector3.up;

            // LookRotation needs a second axis that is not parallel to the first one.
            if (Mathf.Abs(Vector3.Dot(handle, face)) > 0.98f) face = Vector3.up;

            Quaternion rotation = Quaternion.LookRotation(handle, face);
            if (flipViewmodelEnds) rotation *= Quaternion.Euler(180f, 0f, 0f);
            return rotation;
        }
    }

    private GameObject CreateViewmodel(GameObject template)
    {
        GameObject visual;

        if (template != null)
        {
            visual = Instantiate(template);
            visual.name = "Shovel Viewmodel";
            visual.SetActive(false);

            // Keep only the art: the clone must not be pickable, collidable or physical.
            StripGameplayComponents(visual);

            // Drop the authored world pose (the shovel may be lying on the ground) and
            // re-scale it to a comfortable first-person length.
            visual.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            NormaliseViewmodel(visual);
        }
        else
        {
            visual = ShovelModelFactory.Create(viewmodelLength);
        }

        // A viewmodel should not cast a shadow into the world: the light would paint a
        // giant shovel on the lawn while the player holds it.
        Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        return visual;
    }

    private static void StripGameplayComponents(GameObject root)
    {
        ShovelPickup pickup = root.GetComponent<ShovelPickup>();
        if (pickup != null) Object.Destroy(pickup);

        Rigidbody body = root.GetComponent<Rigidbody>();
        if (body != null) Object.Destroy(body);

        Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
        foreach (Collider collider in colliders)
        {
            collider.enabled = false;
            Object.Destroy(collider);
        }
    }

    /// <summary>
    /// Scales the clone to <see cref="viewmodelLength"/> and moves it so its bounding-box
    /// centre sits on the holder origin. Without this, a model whose pivot is at the
    /// handle would hang off the corner of the screen.
    /// </summary>
    private void NormaliseViewmodel(GameObject root)
    {
        if (!ShovelModelFactory.TryGetWorldBounds(root, out Bounds bounds)) return;

        float longest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
        if (longest <= 0.0001f) return;

        root.transform.localScale *= viewmodelLength / longest;

        if (ShovelModelFactory.TryGetWorldBounds(root, out Bounds scaled))
        {
            root.transform.position = -scaled.center;
        }
    }

    // ------------------------------------------------------------------ swinging

    private void HandleSwingInput()
    {
        if (swingClock >= 0f) return;
        if (Time.timeScale <= 0f) return;

        // VR: right trigger attacks a zombie, right grip digs out a plant.
        // The same two swings, same aim ray, no cursor to wait for.
        if (VrMode.Active)
        {
            wasCursorLocked = true;

            if (VrInput.FirePressed)
            {
                StartSwing(SwingStyle.Attack);
            }
            else if (VrInput.AltFirePressed)
            {
                StartSwing(SwingStyle.Dig);
            }

            return;
        }

        bool locked = Cursor.lockState == CursorLockMode.Locked;

        // The click that re-locks the mouse also arrives this frame; requiring the
        // cursor to have been locked last frame keeps that click from swinging.
        bool justRelocked = locked && !wasCursorLocked;
        wasCursorLocked = locked;

        if (!locked || justRelocked) return;

        // Left click attacks, right click digs: the two swings share the same aim
        // but never the same animation.
        if (VrInput.FirePressed)
        {
            StartSwing(SwingStyle.Attack);
        }
        else if (VrInput.AltFirePressed)
        {
            StartSwing(SwingStyle.Dig);
        }
    }

    private void StartSwing(SwingStyle style)
    {
        if (swingClock >= 0f) return;

        swingStyle = style;
        swingClock = 0f;
        impactDone = false;
    }

    private void AnimateHolder()
    {
        if (holder == null) return;

        float pitch = 0f;
        float yaw = 0f;
        float roll = 0f;
        float thrust = 0f;

        if (swingClock >= 0f)
        {
            swingClock += Time.deltaTime;

            bool attacking = swingStyle == SwingStyle.Attack;
            float duration = attacking ? attackDuration : digDuration;
            float impact = attacking ? attackImpactTime : digImpactTime;

            float progress = Mathf.Clamp01(swingClock / Mathf.Max(0.01f, duration));

            // sin(pi * p^0.65) strikes fast and returns slowly, which reads as a real blow.
            float curve = Mathf.Sin(Mathf.PI * Mathf.Pow(progress, 0.65f));

            if (attacking)
            {
                // Horizontal jab: sweeps across the view, leans into the hit and lunges.
                yaw = -attackSweep * curve;
                pitch = attackPitch * curve;
                roll = -16f * curve;
                thrust = attackThrust * curve;
            }
            else
            {
                // Overhead chop: the local X of the holder is the pivot across the shaft,
                // so the blade travels down towards the ground.
                pitch = digAngle * curve;
                yaw = -digAngle * 0.28f * curve;
            }

            if (!impactDone && progress >= impact)
            {
                impactDone = true;

                if (attacking) PerformAttack();
                else Dig();
            }

            if (progress >= 1f)
            {
                swingClock = -1f;
                swingStyle = SwingStyle.None;
            }
        }

        // Raise animation: the shovel slides in from below the screen.
        float equip = Mathf.Clamp01(equipClock / Mathf.Max(0.01f, equipDuration));
        float ease = 1f - Mathf.Pow(1f - equip, 3f);
        Vector3 equipOffset = new Vector3(0f, Mathf.Lerp(-0.45f, 0f, ease), Mathf.Lerp(-0.15f, 0f, ease));

        // Walk bob: small and only while the character actually moves.
        Vector3 bob = Vector3.zero;
        if (character != null && character.isGrounded)
        {
            Vector3 velocity = character.velocity;
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            if (speed > 0.2f)
            {
                bobPhase += Time.deltaTime * (6f + speed);
                bob = new Vector3(Mathf.Sin(bobPhase) * 0.008f, Mathf.Sin(bobPhase * 2f) * 0.006f, 0f);
            }
        }

        holder.localPosition = viewmodelLocalPosition + equipOffset + bob + Vector3.forward * thrust;

        holder.localRotation = RestRotation * Quaternion.Euler(
            pitch - 22f * (1f - ease),
            yaw,
            roll + 14f * (1f - ease));
    }

    // -------------------------------------------------------------------- attack

    /// <summary>
    /// Casts through the crosshair at the moment the jab lands and damages whatever zombie
    /// is under it. Nothing else in the world reacts: plants are the job of the right click.
    /// </summary>
    private void PerformAttack()
    {
        if (playerCamera == null) return;

        Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

        // Zombie colliders are triggers so they do not shove the player around, which
        // means the query has to include triggers or every swing would miss.
        if (!Physics.Raycast(ray, out RaycastHit hit, attackRange, attackMask, QueryTriggerInteraction.Collide))
        {
            return;
        }

        ZombieHealth zombie = hit.collider.GetComponentInParent<ZombieHealth>();
        if (zombie == null || zombie.IsDead) return;

        zombie.TakeDamage(attackDamage, hit.point);
        SpawnBurst(hit.point, 9, zombieHitColor);
    }

    // -------------------------------------------------------------------- digging

    /// <summary>
    /// Casts through the crosshair at the moment of impact. If the hit lands inside a
    /// grid cell that holds a plant, the plant is dug out; otherwise a small dirt puff
    /// is thrown up so the swing always gives feedback.
    /// </summary>
    private void Dig()
    {
        if (playerCamera == null) return;

        Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

        if (!Physics.Raycast(ray, out RaycastHit hit, digRange, digMask, QueryTriggerInteraction.Ignore))
        {
            return;
        }

        PlantGrid grid = plantGrid != null ? plantGrid : PlantGrid.Instance;

        if (grid != null && grid.WorldToCell(hit.point, out Vector2Int cell))
        {
            GameObject plant = uprootPlants ? grid.GetOccupant(cell) : null;

            if (plant != null)
            {
                grid.Release(cell);
                StartCoroutine(Uproot(plant));
                SpawnDirtBurst(grid.GetCellCenter(cell) + Vector3.up * 0.15f, 26);
                return;
            }
        }

        SpawnDirtBurst(hit.point + hit.normal * 0.02f, 10);
    }

    /// <summary>Lifts the plant out of the ground while shrinking it, then destroys it.</summary>
    private IEnumerator Uproot(GameObject plant)
    {
        float duration = 0.24f;
        float elapsed = 0f;

        Vector3 startPosition = plant.transform.position;
        Vector3 startScale = plant.transform.localScale;
        Vector3 endPosition = startPosition + Vector3.up * 0.55f;

        while (elapsed < duration && plant != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);

            plant.transform.position = Vector3.Lerp(startPosition, endPosition, t);
            plant.transform.localScale = Vector3.Lerp(startScale, startScale * 0.15f, t);

            yield return null;
        }

        if (plant != null) Destroy(plant);
    }

    /// <summary>
    /// One-shot dirt puff. The particle system is created, fired and destroyed in code
    /// so no prefab or material asset is needed.
    /// </summary>
    private void SpawnDirtBurst(Vector3 position, int count)
    {
        SpawnBurst(position, count, dirtColor);
    }

    /// <summary>
    /// Shared one-shot burst used for dirt and for zombie hits: same setup, different
    /// tint, so the two feedbacks stay consistent without a second particle asset.
    /// </summary>
    private void SpawnBurst(Vector3 position, int count, Color color)
    {
        GameObject host = new GameObject("Shovel Burst");
        host.transform.position = position;
        host.transform.rotation = Quaternion.LookRotation(Vector3.up);

        ParticleSystem system = host.AddComponent<ParticleSystem>();

        // AddComponent starts the system immediately, and Unity refuses duration / loop
        // edits while it plays. Stop and clear first; the burst is emitted manually below.
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = system.main;
        main.duration = 0.25f;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.9f, 2.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.09f);
        main.startColor = color;
        main.gravityModifier = 1.3f;
        main.maxParticles = 120;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        ParticleSystem.EmissionModule emission = system.emission;
        emission.enabled = false;

        ParticleSystem.ShapeModule shape = system.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 38f;
        shape.radius = 0.06f;

        ParticleSystemRenderer renderer = host.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.material = CreateParticleMaterial();

        system.Play();
        system.Emit(count);

        Destroy(host, 1.2f);
    }

    private static Material CreateParticleMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");

        return new Material(shader);
    }
}
