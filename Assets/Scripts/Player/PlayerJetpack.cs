using UnityEngine;

/// <summary>
/// Wears a jetpack on the player's back and switches its exhaust on while the
/// <see cref="FirstPersonController"/> reports that the thruster is firing.
///
/// The model comes from the shelf stand exactly as the author placed it:
///   1. clone it, so the shop keeps its display model;
///   2. strip every gameplay component (shop script, colliders, rigidbodies);
///   3. scale it to <see cref="wearHeight"/> and centre it in a socket behind the chest;
///   4. hand the fitted model to <see cref="JetpackThruster"/>, which builds the two
///      trails, the flame cones and the nozzle lights from the model's own bounds.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(40)]
public class PlayerJetpack : MonoBehaviour
{
    [Header("Wear pose")]
    [Tooltip("Local position of the jetpack inside the player, in metres.")]
    [SerializeField] private Vector3 wearLocalPosition = new Vector3(0f, 1.06f, -0.2f);

    [Tooltip("Local rotation of the jetpack in degrees.")]
    [SerializeField] private Vector3 wearLocalEuler = new Vector3(0f, 180f, 0f);

    [Tooltip("Height the model is scaled to when worn, in metres.")]
    [SerializeField, Min(0.1f)] private float wearHeight = 0.62f;

    [Header("Thrusters")]
    [Tooltip("Hot core colour of the exhaust, closest to the nozzle.")]
    [SerializeField] private Color coreColor = new Color(0.72f, 0.95f, 1f, 1f);

    [Tooltip("Colour the exhaust fades to as it cools down.")]
    [SerializeField] private Color edgeColor = new Color(0.22f, 0.5f, 1f, 0f);

    [Tooltip("How long a trail segment stays visible, in seconds.")]
    [SerializeField, Min(0.05f)] private float trailLifetime = 0.42f;

    [Tooltip("Width of the trail where it leaves the nozzle, in metres.")]
    [SerializeField, Min(0.005f)] private float trailStartWidth = 0.075f;

    [Tooltip("Add short flame particles under each nozzle, on top of the two trails.")]
    [SerializeField] private bool exhaustParticles = true;

    [Tooltip("Add a small point light at each nozzle while flying.")]
    [SerializeField] private bool nozzleLights = true;

    private FirstPersonController controller;
    private GameObject socket;
    private GameObject worn;
    private JetpackThruster thruster;

    /// <summary>True while a jetpack model is attached to the player.</summary>
    public bool IsWearing => worn != null;

    /// <summary>The fitted model instance, or null.</summary>
    public GameObject Worn => worn;

    private void Awake()
    {
        controller = GetComponent<FirstPersonController>();

        // The bootstrap usually adds this component after the controller has woken up,
        // so hand the reference over explicitly instead of relying on Awake order.
        if (controller != null) controller.BindJetpack(this);
    }

    private void Update()
    {
        if (thruster == null) return;

        // The controller owns the flight state; the visuals only follow it.
        thruster.SetThrust(controller != null && controller.IsFlying);
    }

    /// <summary>Equips with the pose configured in the Inspector.</summary>
    public bool Equip(GameObject template)
    {
        if (IsWearing) return true;

        if (template == null)
        {
            Debug.LogWarning("[Jetpack] No model to wear.", this);
            return false;
        }

        // The clone must not inherit the shelf's scale chain, otherwise a scaled shelf
        // would shrink or stretch the model on the player.
        GameObject clone = Instantiate(template);
        clone.name = "Worn Jetpack";
        clone.SetActive(false);
        StripGameplayComponents(clone);

        socket = new GameObject("Jetpack Socket");
        socket.transform.SetParent(transform, false);
        socket.transform.localPosition = wearLocalPosition;
        socket.transform.localRotation = Quaternion.Euler(wearLocalEuler);
        socket.transform.localScale = Vector3.one;

        clone.transform.SetParent(socket.transform, false);
        clone.transform.localPosition = Vector3.zero;
        clone.transform.localRotation = Quaternion.identity;
        clone.transform.localScale = Vector3.one;

        // Measure at unit scale, then scale the model so it is exactly wearHeight tall
        // and shift it so the bounding-box centre sits on the socket origin.
        if (!TryGetLocalBounds(clone, out Bounds bounds) || bounds.size.y < 0.0001f)
        {
            Debug.LogWarning("[Jetpack] The model has no renderers to fit.", this);
            Destroy(clone);
            Destroy(socket);
            socket = null;
            return false;
        }

        float scale = Mathf.Max(0.1f, wearHeight) / bounds.size.y;
        clone.transform.localScale = Vector3.one * scale;
        clone.transform.localPosition = -bounds.center * scale;

        thruster = clone.AddComponent<JetpackThruster>();
        thruster.Configure(
            bounds,
            coreColor,
            edgeColor,
            trailLifetime,
            trailStartWidth,
            exhaustParticles,
            nozzleLights);

        worn = clone;
        clone.SetActive(true);
        return true;
    }

    /// <summary>Removes everything that could act: scripts, colliders and rigidbodies.</summary>
    private static void StripGameplayComponents(GameObject root)
    {
        MonoBehaviour[] behaviours = root.GetComponentsInChildren<MonoBehaviour>(true);
        foreach (MonoBehaviour behaviour in behaviours)
        {
            if (behaviour == null || behaviour is PlayerJetpack || behaviour is JetpackThruster) continue;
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
}
