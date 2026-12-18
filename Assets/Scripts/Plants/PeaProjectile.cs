using UnityEngine;

/// <summary>
/// One pea in flight. Moves in a straight line and removes itself on the first thing it
/// touches, dealing damage when that thing turns out to be a zombie.
///
/// Movement is a per-frame sphere sweep instead of a moving trigger collider: a 9 m/s pea
/// covers about 0.15 m per frame, which is enough to tunnel straight through a thin
/// zombie capsule. A sweep cannot miss, and it needs no Rigidbody or Collider at all.
/// </summary>
public class PeaProjectile : MonoBehaviour
{
    [SerializeField] private LayerMask hitMask = ~0;

    private Vector3 direction = Vector3.back;
    private float speed = 9f;
    private int damage = 1;
    private float lifetime = 3f;
    private float radius = 0.08f;
    private bool launched;

    /// <summary>
    /// Hands the pea its flight data. Called by <see cref="PeaShooter"/> right after the
    /// prefab is instantiated.
    /// </summary>
    public void Launch(Vector3 flyDirection, float flySpeed, int hitDamage, float lifeSeconds)
    {
        direction = flyDirection.sqrMagnitude > 0.0001f ? flyDirection.normalized : Vector3.back;
        speed = Mathf.Max(0.1f, flySpeed);
        damage = Mathf.Max(1, hitDamage);
        lifetime = Mathf.Max(0.1f, lifeSeconds);

        radius = MeasureRadius();
        launched = true;

        transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
    }

    private void Update()
    {
        if (!launched) return;

        lifetime -= Time.deltaTime;
        if (lifetime <= 0f)
        {
            Destroy(gameObject);
            return;
        }

        float step = speed * Time.deltaTime;

        // +1 cm so a target that is already touching the pea still registers.
        if (Physics.SphereCast(transform.position, radius, direction, out RaycastHit hit,
                               step + 0.01f, hitMask, QueryTriggerInteraction.Collide))
        {
            ZombieHealth zombie = hit.collider.GetComponentInParent<ZombieHealth>();

            if (zombie != null && !zombie.IsDead)
            {
                zombie.TakeDamage(damage, hit.point);
                BurstEffect.Spawn(hit.point, 6, new Color(0.55f, 0.85f, 0.35f, 1f), 0.4f, 1.3f);
            }

            Destroy(gameObject);
            return;
        }

        transform.position += direction * step;
    }

    /// <summary>
    /// Radius of the sweep, taken from the pea model so a resized prefab keeps hitting
    /// what it visually touches.
    /// </summary>
    private float MeasureRadius()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return 0.08f;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }

        return Mathf.Clamp(bounds.extents.magnitude * 0.5f, 0.03f, 0.2f);
    }
}
