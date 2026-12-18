using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Zero-setup glue for the shovel feature.
///
/// The rest of this project is wired in the scene, but the shovel needs a few new
/// components on the Player and one object in the world. Instead of asking for a
/// manual setup pass, this bootstrap adds whatever is missing after every scene load:
///
///   Player  + CrosshairUI + InteractionPromptUI + PlayerInteractor + PlayerShovel
///   Scene   + "Shovel Pickup" leaning beside the House (only if none exists yet)
///
/// Everything is created through the same public API the components expose, so a
/// scene-authored setup keeps working: existing components are reused, and an
/// already placed pickup is never duplicated.
/// </summary>
public static class ShovelBootstrap
{
    private const string HouseName = "House";
    private const string PickupName = "Shovel Pickup";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;

        Setup(SceneManager.GetActiveScene());
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Setup(scene);
    }

    private static void Setup(Scene scene)
    {
        FirstPersonController controller = Object.FindAnyObjectByType<FirstPersonController>();
        if (controller == null) return;

        GameObject player = controller.gameObject;
        Camera camera = controller.GetComponentInChildren<Camera>();
        if (camera == null) camera = Camera.main;

        PlantSelectionUI hotbar = player.GetComponent<PlantSelectionUI>();
        if (hotbar == null) hotbar = Object.FindAnyObjectByType<PlantSelectionUI>();

        CrosshairUI crosshair = Ensure<CrosshairUI>(player);
        InteractionPromptUI prompt = Ensure<InteractionPromptUI>(player);
        PlayerInteractor interactor = Ensure<PlayerInteractor>(player);
        PlayerShovel shovel = Ensure<PlayerShovel>(player);

        interactor.Configure(camera, crosshair, prompt);
        shovel.Configure(camera, hotbar);

        // The old HUD drew a 6 px dot; the new crosshair replaces it so the centre of
        // the screen is not drawn twice.
        if (hotbar != null) hotbar.SetCrosshairVisible(false);

        // A hand-placed shovel already exists in the scene, with its material and scale
        // tuned by hand: use that one. Only generate a pickup when the scene has none.
        if (FindOrCreateScenePickup() == null)
        {
            Debug.LogWarning("[Shovel] No shovel found in the scene, so a stand-in pickup was " +
                             "generated. Place the shovel model in the scene to use the real one.");
            SpawnPickup();
        }
    }

    /// <summary>
    /// Returns the shovel that sits in the scene. When the object carries no
    /// <see cref="ShovelPickup"/> yet, one is added in place; its position, rotation and
    /// scale are never touched, so the authored placement is preserved exactly.
    /// </summary>
    private static ShovelPickup FindOrCreateScenePickup()
    {
        ShovelPickup existing = Object.FindAnyObjectByType<ShovelPickup>();
        if (existing != null)
        {
            existing.Configure("SHOVEL");
            return existing;
        }

        Transform match = FindShovelInScene();
        if (match == null) return null;

        ShovelPickup pickup = match.GetComponent<ShovelPickup>();
        if (pickup == null) pickup = match.gameObject.AddComponent<ShovelPickup>();

        pickup.Configure("SHOVEL");
        return pickup;
    }

    private static T Ensure<T>(GameObject target) where T : Component
    {
        T component = target.GetComponent<T>();
        return component != null ? component : target.AddComponent<T>();
    }

    /// <summary>
    /// Locates the shovel the scene author placed. Two passes, because the object may have
    /// been renamed: a name match that prefers the outermost object, then a match on the
    /// imported mesh name ("shovel_Shovel"), which survives any renaming of the root.
    /// </summary>
    private static Transform FindShovelInScene()
    {
        Transform byName = null;
        Transform byMesh = null;

        foreach (Transform candidate in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (candidate == null) continue;

            string lower = candidate.name.ToLowerInvariant();

            // Ignore the objects this feature builds at run time.
            if (lower.StartsWith("shovel visual") || lower.StartsWith("shovel holder")
                || lower.StartsWith("shovel viewmodel")) continue;

            if (byName == null && lower.Contains("shovel"))
            {
                // Keep the outermost match: a model prefab and its child usually share the name.
                bool outermost = candidate.parent == null
                                 || !candidate.parent.name.ToLowerInvariant().Contains("shovel");

                if (outermost && candidate.GetComponentInChildren<Renderer>(true) != null)
                {
                    byName = candidate;
                }
            }

            if (byMesh == null && UsesShovelMesh(candidate))
            {
                byMesh = candidate;
            }
        }

        return byName != null ? byName : byMesh;
    }

    private static bool UsesShovelMesh(Transform candidate)
    {
        MeshFilter filter = candidate.GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh == null) return false;
        return filter.sharedMesh.name.ToLowerInvariant().Contains("shovel");
    }

    // ------------------------------------------------------------------- spawning

    private static void SpawnPickup()
    {
        Transform house = FindHouse();

        if (!TryResolveSpotBesideHouse(house, out Vector3 spot, out float groundY))
        {
            spot = house != null
                ? house.position + new Vector3(-2.4f, 0f, -2.6f)
                : new Vector3(-2.4f, 0f, 6.7f);

            groundY = ResolveGroundY(spot, 12f);
        }

        GameObject root = new GameObject(PickupName);
        root.transform.SetPositionAndRotation(
            new Vector3(spot.x, groundY, spot.z),
            Quaternion.Euler(0f, 26f, -9f));

        GameObject visual = ShovelModelFactory.Create(1.15f);
        visual.transform.SetParent(root.transform, false);

        // The factory centres the model on its pivot, so lift it until its lowest point
        // rests on the grass.
        if (ShovelModelFactory.TryGetWorldBounds(visual, out Bounds bounds))
        {
            float lift = groundY + 0.02f - bounds.min.y;
            root.transform.position += Vector3.up * lift;
        }

        ShovelPickup pickup = root.AddComponent<ShovelPickup>();
        pickup.Configure("SHOVEL");
    }

    private static Transform FindHouse()
    {
        GameObject house = GameObject.Find(HouseName);
        return house != null ? house.transform : null;
    }

    /// <summary>
    /// Finds a standable spot next to the house. Four candidate points (left, right and
    /// both front corners) are tried in order, each one nudged outward until it is clear
    /// of every wall collider. Absurd bounds from a badly scaled prefab are rejected so
    /// the shovel can never end up half a map away.
    /// </summary>
    private static bool TryResolveSpotBesideHouse(Transform house, out Vector3 spot, out float groundY)
    {
        spot = Vector3.zero;
        groundY = 0f;

        if (house == null) return false;

        Transform model = house.Find("house");
        if (model == null) model = house;

        if (!TryGetBounds(model, out Bounds bounds)) return false;

        bool sane = bounds.size.x < 30f && bounds.size.y < 30f && bounds.size.z < 30f;
        if (!sane) return false;

        // Start the ground probe above the base but below the roof eaves, so the ray
        // lands on the grass instead of on the roof itself.
        float probeY = bounds.min.y + 2.5f;

        Vector3[] candidates =
        {
            new Vector3(bounds.min.x - 0.85f, 0f, Mathf.Lerp(bounds.min.z, bounds.max.z, 0.25f)),
            new Vector3(bounds.max.x + 0.85f, 0f, Mathf.Lerp(bounds.min.z, bounds.max.z, 0.25f)),
            new Vector3(Mathf.Lerp(bounds.min.x, bounds.max.x, 0.2f), 0f, bounds.min.z - 1.1f),
            new Vector3(Mathf.Lerp(bounds.min.x, bounds.max.x, 0.8f), 0f, bounds.min.z - 1.1f)
        };

        for (int i = 0; i < candidates.Length; i++)
        {
            // Nudge away from the wall a few times before giving up on this side.
            for (int step = 0; step < 3; step++)
            {
                Vector3 shifted = candidates[i] + new Vector3(-0.5f * step, 0f, -0.5f * step);
                float ground = ResolveGroundY(shifted, probeY);

                if (ground < bounds.min.y - 3f || ground > bounds.min.y + 3.5f) continue;

                Vector3 probe = new Vector3(shifted.x, ground + 0.6f, shifted.z);
                if (Physics.CheckSphere(probe, 0.35f, ~0, QueryTriggerInteraction.Ignore)) continue;

                spot = new Vector3(shifted.x, 0f, shifted.z);
                groundY = ground;
                return true;
            }
        }

        return false;
    }

    /// <summary>Bounds of the given model, skipping terrain and effects.</summary>
    private static bool TryGetBounds(Transform root, out Bounds bounds)
    {
        bounds = new Bounds(root.position, Vector3.zero);
        bool found = false;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            // Terrain derives from Renderer; the front floor would cover the whole yard.
            if (renderer is Terrain) continue;
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer) continue;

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

    /// <summary>Casts down onto whatever collider is under the spot, then falls back to terrain sampling.</summary>
    private static float ResolveGroundY(Vector3 spot, float startY)
    {
        Ray ray = new Ray(new Vector3(spot.x, startY, spot.z), Vector3.down);
        if (Physics.Raycast(ray, out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore))
        {
            return hit.point.y;
        }

        float best = 0f;
        bool found = false;

        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            Vector3 scale = terrain.transform.lossyScale;

            bool inside = spot.x >= origin.x && spot.x <= origin.x + size.x * scale.x
                          && spot.z >= origin.z && spot.z <= origin.z + size.z * scale.z;

            if (!inside) continue;

            float height = origin.y + terrain.SampleHeight(new Vector3(spot.x, 0f, spot.z));
            if (!found || height > best)
            {
                best = height;
                found = true;
            }
        }

        return found ? best : 0f;
    }
}
