using UnityEngine;

/// <summary>
/// Peashooter behaviour: watches the lane in front of the plant and spits a pea down it
/// every <see cref="interval"/> seconds while a zombie is there to hit.
///
/// The lane is a straight strip measured along <see cref="shootDirection"/>: a zombie
/// counts as "in this lane" when its sideways distance from the plant is inside
/// <see cref="laneHalfWidth"/>, which is the same width <see cref="ZombieWalker"/> uses
/// to decide which plants block it. That keeps the two systems agreeing about which
/// zombie belongs to which column.
///
/// Aiming is independent of how the model happens to be rotated: zombies walk towards +Z,
/// so peas always fly at -Z and the muzzle is derived from the renderer bounds.
/// </summary>
[DefaultExecutionOrder(10)]
public class PeaShooter : MonoBehaviour
{
    /// <summary>Editor-only path used when the field is left empty.</summary>
    public const string EditorPeaPath = "Assets/Prefabs/pea.prefab";

    [Header("Aim")]
    [Tooltip("World direction the pea flies. Zombies walk towards +Z, so the shooter aims at -Z.")]
    [SerializeField] private Vector3 shootDirection = Vector3.back;

    [Tooltip("Half width of the lane, in meters. 1.1 matches the zombie lane test.")]
    [SerializeField] private float laneHalfWidth = 1.15f;

    [Tooltip("Maximum firing distance, in meters.")]
    [SerializeField] private float range = 18f;

    [Tooltip("Turn the model so it faces the firing direction on Start. Off by default: " +
             "PeaShooter2 already faces -Z once imported, and rotating it would only fight the art.")]
    [SerializeField] private bool faceShootDirection = false;

    [Tooltip("Extra yaw in degrees, applied after the facing step. Set 180 if the plant ends up " +
             "looking away from the zombies.")]
    [SerializeField] private float modelYawOffset = 0f;

    /// <summary>
    /// Overrides the firing direction, e.g. so a potted shooter on the roof aims across it
    /// instead of down the meadow lane. Call before Start (right after AddComponent).
    /// </summary>
    public void SetShootDirection(Vector3 worldDirection)
    {
        if (worldDirection.sqrMagnitude < 0.0001f) return;
        shootDirection = worldDirection.normalized;
    }

    [Header("Fire")]
    [Tooltip("Seconds between two peas.")]
    [SerializeField] private float interval = 1.2f;

    [Tooltip("Damage one pea deals to a zombie.")]
    [SerializeField] private int damage = 1;

    [Tooltip("Pea prefab. Empty = Assets/Prefabs/pea.prefab in the editor, then Resources/Pea.")]
    [SerializeField] private GameObject peaPrefab;

    [Tooltip("Flight speed of the pea, in meters per second.")]
    [SerializeField] private float peaSpeed = 9f;

    [Tooltip("Seconds before an unobstructed pea removes itself.")]
    [SerializeField] private float peaLifetime = 3f;

    [Header("Muzzle")]
    [Tooltip("Height of the muzzle as a fraction of the model height, measured from its base.")]
    [SerializeField, Range(0.2f, 0.95f)] private float muzzleHeightRatio = 0.65f;

    [Tooltip("Distance in front of the model's front face where the pea starts. A small negative " +
             "value tucks it into the mouth so the pea never pops into view ahead of the plant.")]
    [SerializeField, Range(-0.4f, 0.4f)] private float muzzleForwardOffset = -0.03f;

    [Tooltip("Colour of the little puff at the mouth.")]
    [SerializeField] private Color muzzleColor = new Color(0.55f, 0.85f, 0.35f, 1f);

    private Vector3 aimDirection = Vector3.back;
    private Vector3 muzzleWorld;
    private float cooldown;
    private bool ready;
    private bool warnedMissingPrefab;
    private PlantAnimator plantAnimator;

    private void Start()
    {
        plantAnimator = GetComponent<PlantAnimator>();

        aimDirection = shootDirection.sqrMagnitude > 0.0001f
            ? shootDirection.normalized
            : Vector3.back;

        // Start, not Awake: the placer has finished grounding / scaling the plant by now.
        if (faceShootDirection)
        {
            transform.rotation = Quaternion.LookRotation(aimDirection, Vector3.up)
                                 * Quaternion.Euler(0f, modelYawOffset, 0f);
        }

        ResolveMuzzle();
        ResolvePeaPrefab();

        // A shooter that already sees a zombie fires straight away; otherwise the first
        // pea waits for the interval, like a reload.
        cooldown = 0f;
        ready = true;
    }

    private void Update()
    {
        if (!ready) return;

        cooldown -= Time.deltaTime;

        if (cooldown > 0f) return;

        ZombieHealth target = FindTarget();
        if (target == null) return;

        Fire();
        cooldown = Mathf.Max(0.05f, interval);
    }

    // --------------------------------------------------------------------- target

    /// <summary>
    /// Nearest living zombie inside this lane. Reads the registry <see cref="ZombieHealth"/>
    /// maintains, so no per-frame scene search is needed.
    /// </summary>
    private ZombieHealth FindTarget()
    {
        Vector3 right = Vector3.Cross(Vector3.up, aimDirection).normalized;

        ZombieHealth best = null;
        float bestDistance = float.MaxValue;

        var zombies = ZombieHealth.Active;
        for (int i = 0; i < zombies.Count; i++)
        {
            ZombieHealth zombie = zombies[i];
            if (zombie == null || zombie.IsDead) continue;

            Vector3 to = zombie.transform.position - transform.position;
            to.y = 0f;

            float along = Vector3.Dot(to, aimDirection);
            if (along <= 0f || along > range) continue;

            float lateral = Mathf.Abs(Vector3.Dot(to, right));
            if (lateral > laneHalfWidth) continue;

            if (along >= bestDistance) continue;

            bestDistance = along;
            best = zombie;
        }

        return best;
    }

    // -------------------------------------------------------------------- firing

    private void Fire()
    {
        // Recoil clip: the snout snaps back and stretches as the pea leaves the mouth.
        if (plantAnimator != null) plantAnimator.PlayAction("Shoot");

        GameObject pea = InstantiatePea();
        if (pea == null) return;

        PeaProjectile projectile = pea.GetComponent<PeaProjectile>();
        if (projectile == null) projectile = pea.AddComponent<PeaProjectile>();

        projectile.Launch(aimDirection, peaSpeed, damage, peaLifetime);
        BurstEffect.Spawn(muzzleWorld, 6, muzzleColor, 0.3f, 1.1f);
    }

    private GameObject InstantiatePea()
    {
        if (peaPrefab == null)
        {
            if (!warnedMissingPrefab)
            {
                warnedMissingPrefab = true;
                Debug.LogWarning("[PeaShooter] No pea prefab found. Assign Assets/Prefabs/pea.prefab " +
                                 "on the PeaShooter component.", this);
            }

            return null;
        }

        GameObject pea = Instantiate(peaPrefab, muzzleWorld, Quaternion.LookRotation(aimDirection, Vector3.up));
        pea.name = "Pea";
        return pea;
    }

    /// <summary>
    /// Puts the mouth on the model's silhouette on the firing side, at head height.
    ///
    /// The bounds' support point is used instead of centre ± half depth because this model is
    /// lopsided along its depth: the head sits almost at one end, so the centre of the bounds is
    /// roughly half a body behind the mouth and "centre + depth" would spawn peas in mid air.
    /// </summary>
    private void ResolveMuzzle()
    {
        if (!TryGetWorldBounds(out Bounds bounds))
        {
            muzzleWorld = transform.position + Vector3.up * 0.6f + aimDirection * 0.4f;
            return;
        }

        // Support point of the bounds in the firing direction: the front face of the plant.
        Vector3 extents = bounds.extents;
        Vector3 frontFace = new Vector3(aimDirection.x * extents.x,
                                        aimDirection.y * extents.y,
                                        aimDirection.z * extents.z);

        muzzleWorld = bounds.center + frontFace + aimDirection * muzzleForwardOffset;
        muzzleWorld.y = bounds.min.y + bounds.size.y * muzzleHeightRatio;
    }

    private GameObject ResolvePeaPrefab()
    {
        if (peaPrefab != null) return peaPrefab;

#if UNITY_EDITOR
        peaPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(EditorPeaPath);
        if (peaPrefab != null) return peaPrefab;
#endif
        peaPrefab = Resources.Load<GameObject>("Pea");
        return peaPrefab;
    }

    private bool TryGetWorldBounds(out Bounds bounds)
    {
        bounds = new Bounds(transform.position, Vector3.zero);
        bool found = false;

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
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
        Vector3 direction = shootDirection.sqrMagnitude > 0.0001f ? shootDirection.normalized : Vector3.back;
        Vector3 right = Vector3.Cross(Vector3.up, direction).normalized;

        Gizmos.color = new Color(0.55f, 0.9f, 0.4f, 0.85f);
        Gizmos.DrawLine(transform.position, transform.position + direction * range);
        Gizmos.DrawLine(transform.position + right * laneHalfWidth, transform.position + direction * range + right * laneHalfWidth);
        Gizmos.DrawLine(transform.position - right * laneHalfWidth, transform.position + direction * range - right * laneHalfWidth);
    }
#endif
}
