#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Read-only diagnostics for the "player falls through the meadow" bug.
/// Logs every terrain, the ground hit under the player, and the serialized gravity,
/// without touching the scene. Runs once after the editor compiles this file.
/// </summary>
[InitializeOnLoad]
internal static class GroundDiagnostics
{
    private const string PrefKey = "CS423.GroundDiagnosticsDone2";

    static GroundDiagnostics()
    {
        EditorApplication.delayCall += RunOnce;
    }

    [MenuItem("CS423/Diagnostics/Log Ground Report")]
    private static void RunOnce()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorPrefs.GetBool(PrefKey, false)) return;
        EditorPrefs.SetBool(PrefKey, true);

        GameObject player = GameObject.Find("Player");
        Vector3 spawn = player != null ? player.transform.position : new Vector3(3.85f, 1.22f, 2.7f);

        Debug.Log("[Ground] Scene: " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        Debug.Log("[Ground] Player position: " + spawn.ToString("F3"));

        foreach (Terrain terrain in Object.FindObjectsByType<Terrain>())
        {
            TerrainCollider collider = terrain.GetComponent<TerrainCollider>();
            string sample = "outside";

            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;

            bool inside = spawn.x >= origin.x && spawn.x <= origin.x + size.x
                          && spawn.z >= origin.z && spawn.z <= origin.z + size.z;

            if (inside) sample = (origin.y + terrain.SampleHeight(spawn)).ToString("F3");

            Debug.Log("[Ground] Terrain '" + terrain.name + "' pos=" + origin.ToString("F3") +
                      " size=" + size.ToString("F2") +
                      " collider=" + (collider != null ? collider.enabled.ToString() : "MISSING") +
                      " heightAtSpawn=" + sample +
                      " layer=" + terrain.gameObject.layer);
        }

        Ray ray = new Ray(spawn + Vector3.up * 5f, Vector3.down);
        if (Physics.Raycast(ray, out RaycastHit hit, 30f, ~0, QueryTriggerInteraction.Ignore))
        {
            Debug.Log("[Ground] Raycast from " + (spawn + Vector3.up * 5f).ToString("F2") +
                      " hits '" + hit.collider.name + "' (" + hit.collider.GetType().Name + ")" +
                      " at y=" + hit.point.y.ToString("F3") +
                      " distance=" + hit.distance.ToString("F2") +
                      " layer=" + hit.collider.gameObject.layer);
        }
        else
        {
            Debug.LogWarning("[Ground] Raycast straight down from the player found NOTHING within 30 m.");
        }

        // Second pass: ignore the player itself to find the real ground.
        RaycastHit[] allHits = Physics.RaycastAll(ray, 40f, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(allHits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit candidate in allHits)
        {
            if (player != null && (candidate.collider.transform == player.transform
                                   || candidate.collider.transform.IsChildOf(player.transform)))
            {
                continue;
            }

            Debug.Log("[Ground] Real ground under player: '" + candidate.collider.name +
                      "' (" + candidate.collider.GetType().Name + ") at y=" +
                      candidate.point.y.ToString("F3") + " layer=" + candidate.collider.gameObject.layer);
            break;
        }

        GameObject house = GameObject.Find("House");
        if (house != null)
        {
            bool found = false;
            Bounds bounds = new Bounds(house.transform.position, Vector3.zero);

            foreach (Renderer renderer in house.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null) continue;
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

            if (found)
            {
                Debug.Log("[Ground] House render bounds center=" + bounds.center.ToString("F2") +
                          " size=" + bounds.size.ToString("F2") +
                          " minY=" + bounds.min.y.ToString("F2") +
                          " maxY=" + bounds.max.y.ToString("F2"));
            }
        }

        FirstPersonController controller = Object.FindAnyObjectByType<FirstPersonController>();
        if (controller != null)
        {
            CharacterController cc = controller.GetComponent<CharacterController>();
            SerializedObject serialized = new SerializedObject(controller);
            SerializedProperty gravity = serialized.FindProperty("gravity");

            Debug.Log("[Ground] Player gravity=" + (gravity != null ? gravity.floatValue.ToString("F2") : "?") +
                      " ccEnabled=" + (cc != null ? cc.enabled.ToString() : "MISSING") +
                      " ccHeight=" + (cc != null ? cc.height.ToString("F2") : "?") +
                      " ccRadius=" + (cc != null ? cc.radius.ToString("F2") : "?"));
        }
    }
}
#endif
