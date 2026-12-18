using System.Collections;
using UnityEngine;

/// <summary>
/// Moves a zombie along a fixed world direction at constant speed, keeps it glued to the
/// terrain surface, stops it in front of the first plant in its lane and bites it until the
/// plant dies, then carries on towards the house.
///
/// Lane scanning goes through <see cref="PlantGrid"/> instead of physics, because the plant
/// models have no colliders and the grid already knows exactly which cell is occupied.
/// </summary>
public class ZombieWalker : MonoBehaviour
{
    [Header("Movement")]
    [Tooltip("Extra height above the sampled terrain point, in meters. Raise it if the model sinks into the ground.")]
    [SerializeField] private float groundOffset = 0f;

    [Tooltip("Turn the model to face the walking direction. The bite lunge pitches around the model's local X.")]
    [SerializeField] private bool faceMoveDirection = true;

    [Tooltip("Yaw correction in degrees when the model's own forward is not +Z.")]
    [SerializeField] private float modelYawOffset = 0f;

    [Header("Combat")]
    [Tooltip("Damage dealt to a plant per bite.")]
    [SerializeField] private int attackDamage = 1;

    [Tooltip("Seconds between two bites.")]
    [SerializeField] private float attackInterval = 1f;

    [Tooltip("Distance from the plant centre where the zombie stops to attack, in meters.")]
    [SerializeField] private float attackRange = 0.9f;

    [Tooltip("Half width of the lane scanned for plants. A 2 m wide column means 1.0-1.2.")]
    [SerializeField] private float laneHalfWidth = 1.1f;

    [Tooltip("Fallback only: length of the simple root-pitch bite when no ZombieAttack clip is available, in seconds.")]
    [SerializeField] private float lungeDuration = 0.25f;

    [Tooltip("Fallback only: forward pitch in degrees at the peak of the simple root-pitch bite.")]
    [SerializeField] private float lungeAngle = 12f;

    [Tooltip("Backward pitch in degrees when the zombie is hit by the shovel.")]
    [SerializeField] private float recoilAngle = 9f;

    [Tooltip("Length of the recoil animation, in seconds.")]
    [SerializeField] private float recoilDuration = 0.22f;

    [Tooltip("Log every bite to the Console. Handy while tuning the attack range.")]
    [SerializeField] private bool logCombat = false;

    /// <summary>
    /// Slack on the "am I close enough" test. Advance() lands the zombie exactly on
    /// attackRange, and float error can leave it a hair above; without this the zombie
    /// would hover just outside the range and never bite.
    /// </summary>
    private const float BiteTolerance = 0.05f;

    [Header("Arrival")]
    [Tooltip("Health removed from the player when this zombie reaches the stop line.")]
    [SerializeField] private int damageOnArrival = 1;

    [Tooltip("Remove the zombie after it has arrived.")]
    [SerializeField] private bool destroyOnArrival = true;

    [Tooltip("Delay before the zombie is removed, in seconds. Leaves room for a future death animation or sound.")]
    [SerializeField] private float destroyDelay = 0.15f;

    private Vector3 direction = Vector3.forward;
    private float speed;
    private float remainingDistance;
    private Terrain terrain;

    /// <summary>Set for rooftop zombies: the roof replaces the terrain as the floor, and
    /// plants are looked up in <see cref="RoofGrid"/> instead of the meadow grid.</summary>
    private RoofGrid roofGrid;

    private bool initialized;
    private bool arrived;

    private Quaternion baseRotation = Quaternion.identity;
    private PlantHealth targetPlant;
    private float nextBiteTime;
    private Coroutine lungeRoutine;
    private float staggerUntil;
    private ZombieWalkAnimator walkAnimator;

    private void Awake()
    {
        // Every zombie has to be a valid shovel target, so the health component is
        // attached here rather than authored into the prefab: that way zombies placed
        // by hand and zombies spawned in rows both get it.
        if (!TryGetComponent(out ZombieHealth _))
        {
            gameObject.AddComponent<ZombieHealth>();
        }

        // Same idea for the animation driver: every spawned or hand-placed zombie gets the
        // limp walk and the authored bite attack without any prefab wiring.
        if (!TryGetComponent(out walkAnimator))
        {
            walkAnimator = gameObject.AddComponent<ZombieWalkAnimator>();
        }
    }

    public bool HasArrived => arrived;
    public float RemainingDistance => remainingDistance;

    /// <summary>Yaw correction applied on top of the walk direction, for models whose own
    /// forward is not +Z. Set by the spawner before <see cref="InitializeOnRoof"/>.</summary>
    public void SetModelYawOffset(float yawDegrees)
    {
        modelYawOffset = yawDegrees;
    }

    /// <summary>
    /// Plant this zombie is currently walking towards and biting, or null while the lane
    /// ahead is clear. <see cref="Chomper"/> reads it to avoid eating a zombie that is
    /// already busy with another plant further down the column.
    /// </summary>
    public PlantHealth TargetPlant => targetPlant;

    /// <summary>
    /// Called once by <see cref="ZombieSpawner"/> right after the object is created.
    /// </summary>
    public void Initialize(Vector3 moveDirection, float moveSpeed, float distance, Terrain groundTerrain, float verticalOffset)
    {
        direction = moveDirection.sqrMagnitude > 0.0001f ? moveDirection.normalized : Vector3.forward;
        speed = Mathf.Max(0f, moveSpeed);
        remainingDistance = Mathf.Max(0f, distance);
        terrain = groundTerrain;
        groundOffset = verticalOffset;

        if (faceMoveDirection)
        {
            baseRotation = Quaternion.LookRotation(direction, Vector3.up)
                           * Quaternion.Euler(0f, modelYawOffset, 0f);
            transform.rotation = baseRotation;
        }
        else
        {
            baseRotation = transform.rotation;
        }

        initialized = true;
        SnapToGround();

        // A zero-length walk (spawned already on the stop line) must still count as an arrival.
        if (remainingDistance <= 0f)
        {
            HandleArrival();
        }
    }

    /// <summary>
    /// Same walk, but the floor is the roof and the plants to bite live in its pots.
    /// </summary>
    public void InitializeOnRoof(Vector3 moveDirection, float moveSpeed, float distance, RoofGrid grid, float verticalOffset)
    {
        roofGrid = grid;
        Initialize(moveDirection, moveSpeed, distance, null, verticalOffset);

        if (roofGrid != null) SnapToGround();
    }

    private void Update()
    {
        if (!initialized || arrived) return;
        if (Time.time < staggerUntil) return;

        targetPlant = FindPlantInFront();

        if (targetPlant != null)
        {
            float gap = Vector3.Dot(targetPlant.transform.position - transform.position, direction);

            if (gap > attackRange + BiteTolerance)
            {
                // Walk up to the plant, never past the stopping distance.
                Advance(Mathf.Min(speed * Time.deltaTime, gap - attackRange));
                SnapToGround();
            }
            else
            {
                SnapToGround();
                TryBite();
            }

            return;
        }

        Advance(speed * Time.deltaTime);
        SnapToGround();

        if (remainingDistance <= 0f)
        {
            HandleArrival();
        }
    }

    // ------------------------------------------------------------------- movement

    /// <summary>Moves forward, clamped so the last step lands exactly on the stop line.</summary>
    private void Advance(float step)
    {
        step = Mathf.Min(Mathf.Max(0f, step), remainingDistance);
        if (step <= 0f) return;

        transform.position += direction * step;
        remainingDistance -= step;
    }

    /// <summary>
    /// Keeps the feet on the terrain. SampleHeight is cheap enough for this many zombies,
    /// and it is what makes walking over a sloped meadow look correct.
    /// </summary>
    private void SnapToGround()
    {
        if (roofGrid != null)
        {
            if (!roofGrid.TryGetSurfaceHeight(transform.position, out float roofHeight)) return;

            Vector3 onRoof = transform.position;
            onRoof.y = roofHeight + groundOffset;
            transform.position = onRoof;
            return;
        }

        if (terrain == null) return;

        Vector3 position = transform.position;
        float groundHeight = terrain.transform.position.y + terrain.SampleHeight(position);
        position.y = groundHeight + groundOffset;
        transform.position = position;
    }

    // --------------------------------------------------------------------- combat

    /// <summary>
    /// Nearest living plant ahead of the zombie, inside its lane. Null when the lane is
    /// clear, which is also what happens the moment the blocking plant dies.
    /// </summary>
    private PlantHealth FindPlantInFront()
    {
        if (roofGrid != null) return FindRoofPlantInFront();

        PlantGrid grid = PlantGrid.Instance;
        if (grid == null) return null;

        Vector3 right = Vector3.Cross(Vector3.up, direction).normalized;

        PlantHealth best = null;
        float bestAlong = float.MaxValue;

        for (int x = 0; x < grid.Columns; x++)
        {
            for (int y = 0; y < grid.Rows; y++)
            {
                GameObject occupant = grid.GetOccupant(new Vector2Int(x, y));
                if (occupant == null) continue;
                if (!occupant.TryGetComponent(out PlantHealth health)) continue;
                if (health.IsDead) continue;

                Vector3 to = grid.GetCellCenter(new Vector2Int(x, y)) - transform.position;
                to.y = 0f;

                float along = Vector3.Dot(to, direction);
                float lateral = Mathf.Abs(Vector3.Dot(to, right));

                if (along < 0f) continue;              // behind: ignore
                if (lateral > laneHalfWidth) continue; // other lane: ignore
                if (along >= bestAlong) continue;      // something closer already found

                bestAlong = along;
                best = health;
            }
        }

        return best;
    }

    /// <summary>
    /// Roof version: plants sit in pots, so the lane scan goes through the roof grid and
    /// reads the plant of each occupied pot.
    /// </summary>
    private PlantHealth FindRoofPlantInFront()
    {
        if (roofGrid == null || !roofGrid.IsBuilt) return null;

        Vector3 right = Vector3.Cross(Vector3.up, direction).normalized;

        PlantHealth best = null;
        float bestAlong = float.MaxValue;

        int count = roofGrid.CellCount;
        for (int i = 0; i < count; i++)
        {
            RoofGrid.Cell cell = roofGrid.GetCell(i);
            if (!cell.valid || cell.pot == null) continue;

            GameObject plant = cell.pot.Plant;
            if (plant == null) continue;
            if (!plant.TryGetComponent(out PlantHealth health)) continue;
            if (health.IsDead) continue;

            Vector3 to = cell.position - transform.position;
            to.y = 0f;

            float along = Vector3.Dot(to, direction);
            float lateral = Mathf.Abs(Vector3.Dot(to, right));

            if (along < 0f) continue;
            if (lateral > laneHalfWidth) continue;
            if (along >= bestAlong) continue;

            bestAlong = along;
            best = health;
        }

        return best;
    }

    /// <summary>
    /// Bites on a fixed interval. The first bite lands as soon as the zombie is in range.
    /// </summary>
    private void TryBite()
    {
        if (Time.time < nextBiteTime) return;

        nextBiteTime = Time.time + Mathf.Max(0.1f, attackInterval);

        // Prefer the authored two-chomp skeleton clip. Only fall back to the old root-pitch
        // lunge when the attack clip is missing (e.g. a build without the FBX/Resources clip).
        bool skeletalAttack = walkAnimator != null && walkAnimator.PlayAttack();
        if (skeletalAttack)
        {
            if (lungeRoutine != null)
            {
                StopCoroutine(lungeRoutine);
                lungeRoutine = null;
                transform.rotation = baseRotation;
            }
        }
        else
        {
            if (lungeRoutine != null) StopCoroutine(lungeRoutine);
            lungeRoutine = StartCoroutine(LungeRoutine());
        }

        if (targetPlant != null)
        {
            if (logCombat)
            {
                Debug.Log($"[Zombie] bite {targetPlant.name} for {attackDamage} " +
                          $"(hp {targetPlant.CurrentHealth}/{targetPlant.MaxHealth})", this);
            }

            targetPlant.TakeDamage(attackDamage);
        }
    }

    /// <summary>
    /// Quick forward pitch and back, so the bite reads as an attack without any extra
    /// animation asset. The model returns to its exact base rotation afterwards.
    /// </summary>
    private IEnumerator LungeRoutine()
    {
        float duration = Mathf.Max(0.05f, lungeDuration);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;

            float curve = Mathf.Sin(Mathf.Clamp01(elapsed / duration) * Mathf.PI);
            transform.rotation = baseRotation * Quaternion.Euler(-lungeAngle * curve, 0f, 0f);

            yield return null;
        }

        transform.rotation = baseRotation;
        lungeRoutine = null;
    }

    /// <summary>
    /// Called by <see cref="ZombieHealth"/> after a shovel hit: the walk freezes for a
    /// moment and the model rocks backwards, so a blow reads as a hit rather than as
    /// nothing happening. Interrupts a bite in progress.
    /// </summary>
    public void ApplyStagger(float duration)
    {
        if (arrived || !initialized) return;

        staggerUntil = Mathf.Max(staggerUntil, Time.time + Mathf.Max(0.01f, duration));

        if (lungeRoutine != null) StopCoroutine(lungeRoutine);
        lungeRoutine = null;

        // Interrupt the bite clip too: the zombie freezes and rocks back while staggered.
        if (walkAnimator != null) walkAnimator.CancelAttack();

        if (isActiveAndEnabled)
        {
            lungeRoutine = StartCoroutine(RecoilRoutine());
        }
    }

    private IEnumerator RecoilRoutine()
    {
        float duration = Mathf.Max(0.05f, recoilDuration);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;

            float curve = Mathf.Sin(Mathf.Clamp01(elapsed / duration) * Mathf.PI);
            transform.rotation = baseRotation * Quaternion.Euler(recoilAngle * curve, 0f, 0f);

            yield return null;
        }

        transform.rotation = baseRotation;
        lungeRoutine = null;
    }

    /// <summary>
    /// Runs once when the zombie reaches the house line: removes health, then removes
    /// the zombie. The arrived flag guarantees a single hit even if several frames
    /// happen to see remainingDistance at zero.
    /// </summary>
    private void HandleArrival()
    {
        if (arrived) return;
        arrived = true;

        if (lungeRoutine != null)
        {
            StopCoroutine(lungeRoutine);
            lungeRoutine = null;
            transform.rotation = baseRotation;
        }

        if (walkAnimator != null) walkAnimator.CancelAttack();

        if (damageOnArrival > 0)
        {
            GameState.Instance.TakeDamage(damageOnArrival);
        }

        if (destroyOnArrival)
        {
            if (destroyDelay > 0f)
            {
                // Unscaled time so the delay also works while the game is paused on game over.
                StartCoroutine(DestroyAfterDelay(destroyDelay));
            }
            else
            {
                Destroy(gameObject);
            }
        }
    }

    private IEnumerator DestroyAfterDelay(float delay)
    {
        yield return new WaitForSecondsRealtime(delay);
        Destroy(gameObject);
    }
}
