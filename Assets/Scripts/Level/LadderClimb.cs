using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Turns an imported ladder model into a usable ladder.
///
/// Flow:
///   aim at the ladder -> "[E] CLIMB LADDER (W/S)" -> press E to grab
///   W / S            -> climb up / down (mouse look stays active)
///   E                -> let go and drop
///   reach the top    -> the player mantles onto the roof behind the ladder
///
/// No hand-placed markers are required: the grab point, the climb line and the roof
/// exit are derived from the model's renderer bounds and a few short raycasts. Optional
/// anchors can override any of them when a model has an unusual pivot.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(20)]
public class LadderClimb : InteractableBase
{
    [Header("Optional anchors")]
    [Tooltip("Feet position at the bottom of the ladder. Empty = the player's feet when grabbing.")]
    [SerializeField] private Transform bottomAnchor;

    [Tooltip("Feet position at the top of the ladder. Empty = the highest point of the model.")]
    [SerializeField] private Transform topAnchor;

    [Tooltip("Exactly where the player stands after climbing onto the roof. " +
             "Empty = the first walkable surface found behind the top of the ladder.")]
    [SerializeField] private Transform roofExitAnchor;

    [Header("Climbing")]
    [Tooltip("Vertical climb speed in meters per second.")]
    [SerializeField, Min(0.1f)] private float climbSpeed = 2.4f;

    [Tooltip("How quickly the body is pulled onto the ladder line, in meters per second.")]
    [SerializeField, Min(0.1f)] private float snapSpeed = 9f;

    [Tooltip("Extra gap between the ladder surface and the player capsule, in meters.")]
    [SerializeField, Min(0f)] private float standOff = 0.06f;

    [Tooltip("Duration of the mantle onto the roof, in seconds.")]
    [SerializeField, Min(0.05f)] private float mantleDuration = 0.4f;

    [Header("Optional scene transition")]
    [Tooltip("When on, climbing to the top loads another scene instead of mantling in place.")]
    [SerializeField] private bool loadSceneOnTop;

    [Tooltip("Rooftop scene name. It must be added to Build Settings > Scenes In Build.")]
    [SerializeField] private string rooftopSceneName = "Rooftop";

    [Tooltip("Optional marker in the rooftop scene used as the player's feet position. " +
             "Empty = keep the player where they are in the loaded scene.")]
    [SerializeField] private string rooftopSpawnName = "RoofSpawn";

    // ------------------------------------------------------------------ runtime state

    private FirstPersonController player;
    private CharacterController controller;

    private Collider[] ladderColliders;
    private Bounds modelBounds;

    private bool climbing;
    private bool transitioning;

    // Player capsule center relative to its feet (negative: the feet are below the pivot).
    private float feetOffset;

    private float bottomFeetY;
    private float topFeetY;
    private float feetY;

    private Vector3 approachNormal;   // horizontal direction from the ladder to the player
    private Vector3 bottomSurface;    // point on the player-facing surface of the ladder, bottom
    private Vector3 topSurface;       // same, at the top (follows a leaning ladder)
    private Vector3 exitFeet;         // where the player stands after the mantle
    private bool exitHasFloor;

    // Refuse a new grab for a moment after letting go, so the same E press cannot
    // release and re-grab in one frame (the interactor also listens to E).
    private float lastExitTime = -10f;

    private static FirstPersonController pendingPlayer;
    private static string pendingSpawnName;

    public bool IsClimbing => climbing;

    /// <summary>Verb shown next to E while the crosshair rests on the ladder.</summary>
    public override string Prompt => VrMode.Active
        ? "CLIMB LADDER (L STICK)"
        : "CLIMB LADDER (W/S)";

    public override bool CanInteract(GameObject interactor)
    {
        if (!base.CanInteract(interactor)) return false;
        if (climbing || transitioning) return false;
        return Time.time - lastExitTime > 0.25f;
    }

    // ---------------------------------------------------------------------- interact

    public override void Interact(GameObject interactor)
    {
        if (climbing)
        {
            ExitClimb();
            return;
        }

        BeginClimb(interactor);
    }

    private void BeginClimb(GameObject interactor)
    {
        player = interactor.GetComponent<FirstPersonController>();
        if (player == null) player = interactor.GetComponentInParent<FirstPersonController>();

        controller = interactor.GetComponent<CharacterController>();
        if (controller == null || player == null) return;

        if (!TryGetModelBounds(out modelBounds))
        {
            Debug.LogWarning("[Ladder] No renderer found on the ladder, cannot climb it.", this);
            return;
        }

        feetOffset = controller.center.y - controller.height * 0.5f;
        float playerFeet = player.transform.position.y + feetOffset;

        Vector3 center = modelBounds.center;

        // Grab from whichever side the player approached. This keeps imported models
        // orientation-agnostic: no "front" has to be configured in the inspector.
        Vector3 flat = player.transform.position - center;
        flat.y = 0f;
        approachNormal = flat.sqrMagnitude > 0.0001f ? flat.normalized : -transform.forward;
        approachNormal.y = 0f;
        if (approachNormal.sqrMagnitude < 0.0001f) approachNormal = Vector3.forward;

        // Half depth of the model along the approach direction, used to find its surface.
        float depthHalf = 0.5f * (Mathf.Abs(approachNormal.x) * modelBounds.size.x
                                  + Mathf.Abs(approachNormal.z) * modelBounds.size.z);

        bottomFeetY = bottomAnchor != null
            ? bottomAnchor.position.y
            : Mathf.Min(playerFeet, modelBounds.max.y - 0.4f);

        topFeetY = topAnchor != null
            ? topAnchor.position.y
            : modelBounds.max.y - 0.05f;

        if (topFeetY - bottomFeetY < 0.5f) topFeetY = bottomFeetY + 0.5f;

        feetY = Mathf.Clamp(playerFeet, bottomFeetY, topFeetY);

        // Sample the player-facing face at the bottom and at the top. A leaning ladder
        // therefore pushes the climb line outward as the player rises.
        bottomSurface = SampleLadderSurface(center, approachNormal, depthHalf,
                                            Mathf.Lerp(bottomFeetY, topFeetY, 0.1f));
        topSurface = SampleLadderSurface(center, approachNormal, depthHalf,
                                         Mathf.Lerp(bottomFeetY, topFeetY, 0.9f));

        ResolveRoofExit(center, approachNormal, out exitFeet, out exitHasFloor);

        // The capsule must not collide with the ladder while it moves along the rails.
        ladderColliders = GetComponentsInChildren<Collider>(true);
        IgnoreLadderCollisions(true);

        // Freeze walking/gravity but keep mouse look working.
        player.SetMovementLocked(true);
        controller.enabled = false;
        climbing = true;
    }

    private void Update()
    {
        if (!climbing || transitioning) return;
        if (Time.timeScale <= 0f) return;

        // Esc released the cursor: hold position until gameplay resumes.
        // VR has no cursor, so the headset is always in gameplay.
        if (!VrMode.Active && Cursor.lockState != CursorLockMode.Locked) return;

        GameState state = GameState.Instance;
        if (state != null && state.IsDead)
        {
            ExitClimb();
            return;
        }

        // E / left grip lets go. This is handled here because the crosshair may no
        // longer point at the ladder while the body hangs on it.
        if (VrInput.InteractPressed)
        {
            ExitClimb();
            return;
        }

        // W / S on desktop, left thumbstick Y in VR (both feed VrInput.Move.y).
        // Small deadzone so a resting analog stick does not creep up the ladder.
        float axis = VrInput.Move.y;
        if (Mathf.Abs(axis) < 0.2f) axis = 0f;

        if (Mathf.Abs(axis) > 0.01f)
        {
            feetY = Mathf.Clamp(feetY + axis * climbSpeed * Time.deltaTime,
                                bottomFeetY, topFeetY);
        }

        // Glue the body to the rail line for the current height.
        float t = Mathf.InverseLerp(bottomFeetY, topFeetY, feetY);
        Vector3 rail = Vector3.Lerp(bottomSurface, topSurface, t)
                       + approachNormal * (controller.radius + standOff);

        Vector3 position = player.transform.position;
        position.x = Mathf.Lerp(position.x, rail.x, 1f - Mathf.Exp(-snapSpeed * Time.deltaTime));
        position.z = Mathf.Lerp(position.z, rail.z, 1f - Mathf.Exp(-snapSpeed * Time.deltaTime));
        position.y = feetY - feetOffset;
        player.transform.position = position;

        // Top reached: mantle onto the roof instead of hovering at the last rung.
        if (axis > 0f && feetY >= topFeetY - 0.02f)
        {
            StartCoroutine(MantleOntoRoof());
        }
        // Stepping down at the very bottom is the same as letting go.
        else if (axis < 0f && feetY <= bottomFeetY + 0.01f)
        {
            ExitClimb();
        }
    }

    private void ExitClimb()
    {
        if (!climbing) return;

        climbing = false;
        lastExitTime = Time.time;

        IgnoreLadderCollisions(false);

        if (controller != null) controller.enabled = true;
        if (player != null)
        {
            player.ResetVerticalVelocity();
            player.SetMovementLocked(false);
        }
    }

    private void OnDisable()
    {
        if (climbing) ExitClimb();
    }

    // ------------------------------------------------------------------------ mantle

    private IEnumerator MantleOntoRoof()
    {
        if (transitioning) yield break;
        transitioning = true;

        Vector3 start = player.transform.position;
        Vector3 exitCenter = new Vector3(exitFeet.x, exitFeet.y - feetOffset, exitFeet.z);

        // Up first, then across the roof edge, then settle. This avoids dragging the
        // capsule through the eave and looks like a real pull-up.
        Vector3 lift = new Vector3(start.x, Mathf.Max(start.y, exitCenter.y) + 0.22f, start.z);
        Vector3 over = new Vector3(exitCenter.x, lift.y, exitCenter.z);

        yield return MovePlayer(start, lift, mantleDuration * 0.45f);
        yield return MovePlayer(lift, over, mantleDuration * 0.35f);
        yield return MovePlayer(over, exitCenter, mantleDuration * 0.2f);

        player.transform.position = exitCenter;
        controller.enabled = true;
        player.ResetVerticalVelocity();
        player.SetMovementLocked(false);

        climbing = false;
        transitioning = false;
        lastExitTime = Time.time;
        IgnoreLadderCollisions(false);

        if (!exitHasFloor)
        {
            Debug.LogWarning("[Ladder] The top exit is not above a walkable collider. " +
                             "Add a MeshCollider to the roof (CS423 > Ladder menu), " +
                             "or assign a Roof Exit Anchor on the ladder.", this);
        }

        if (loadSceneOnTop && !string.IsNullOrEmpty(rooftopSceneName))
        {
            BeginRooftopSceneTransition();
        }
    }

    private IEnumerator MovePlayer(Vector3 from, Vector3 to, float duration)
    {
        if (duration <= 0f)
        {
            player.transform.position = to;
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            player.transform.position = Vector3.LerpUnclamped(from, to, t);
            yield return null;
        }

        player.transform.position = to;
    }

    // ------------------------------------------------------------------ scene switch

    private void BeginRooftopSceneTransition()
    {
        if (!Application.CanStreamedLevelBeLoaded(rooftopSceneName))
        {
            Debug.LogWarning("[Ladder] Scene '" + rooftopSceneName + "' is not in Build Settings. " +
                             "Add it under File > Build Profiles > Scenes In Build.", this);
            return;
        }

        pendingPlayer = player;
        pendingSpawnName = rooftopSpawnName;

        // Keep the player alive across the load; the ladder itself will be destroyed.
        DontDestroyOnLoad(player.transform.root.gameObject);

        SceneManager.sceneLoaded -= HandleRooftopLoaded;
        SceneManager.sceneLoaded += HandleRooftopLoaded;
        SceneManager.LoadScene(rooftopSceneName);
    }

    /// <summary>
    /// Static handler on purpose: the ladder lives in the old scene and is destroyed by
    /// the load, so an instance callback would never run.
    /// </summary>
    private static void HandleRooftopLoaded(Scene scene, LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= HandleRooftopLoaded;

        FirstPersonController carried = pendingPlayer;
        string spawnName = pendingSpawnName;
        pendingPlayer = null;
        pendingSpawnName = null;

        if (carried == null) return;

        // If the rooftop scene ships its own player, prefer that one and drop the
        // carried player so the scene is not controlled twice.
        FirstPersonController[] players =
            Object.FindObjectsByType<FirstPersonController>();

        foreach (FirstPersonController other in players)
        {
            if (other != null && other != carried)
            {
                Object.Destroy(carried.gameObject);
                return;
            }
        }

        CharacterController cc = carried.GetComponent<CharacterController>();
        if (cc != null && !string.IsNullOrEmpty(spawnName))
        {
            GameObject spawn = GameObject.Find(spawnName);
            if (spawn != null)
            {
                float feetOffset = cc.center.y - cc.height * 0.5f;
                Vector3 feet = spawn.transform.position;

                cc.enabled = false;
                carried.transform.SetPositionAndRotation(
                    feet - Vector3.up * feetOffset, spawn.transform.rotation);
                cc.enabled = true;
                carried.ResetVerticalVelocity();
            }
            else
            {
                Debug.LogWarning("[Ladder] No '" + spawnName + "' object in the rooftop scene.");
            }
        }

        carried.SetMovementLocked(false);

        // A rooftop scene is a new safe area: falling must return the player here,
        // not to the meadow they came from.
        FallRespawn respawn = carried.GetComponent<FallRespawn>();
        if (respawn != null)
        {
            respawn.SetSpawn(carried.transform.position, carried.transform.rotation);
        }
    }

    // ---------------------------------------------------------------- geometry helpers

    /// <summary>Bounds of every visible renderer under the ladder, ignoring terrain and effects.</summary>
    private bool TryGetModelBounds(out Bounds bounds)
    {
        bounds = new Bounds(transform.position, Vector3.zero);
        bool found = false;

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || !renderer.enabled) continue;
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

    /// <summary>
    /// Finds the point on the player-facing face of the ladder at the given height by
    /// shooting a short ray toward the model. Falls back to the bounds plane if the
    /// ray hits something else (a wall, for example).
    /// </summary>
    private Vector3 SampleLadderSurface(Vector3 center, Vector3 normal, float depthHalf, float y)
    {
        float probe = depthHalf + 1.5f;
        Vector3 origin = new Vector3(center.x + normal.x * probe, y, center.z + normal.z * probe);

        if (Physics.Raycast(origin, -normal, out RaycastHit hit, probe + 0.5f,
                            ~0, QueryTriggerInteraction.Ignore)
            && IsLadderCollider(hit.collider))
        {
            return hit.point;
        }

        return new Vector3(center.x + normal.x * depthHalf, y, center.z + normal.z * depthHalf);
    }

    /// <summary>
    /// Looks for a walkable surface behind the top of the ladder. The search marches from
    /// the ladder into the roof, so short eaves and thick walls are both handled.
    /// </summary>
    private void ResolveRoofExit(Vector3 center, Vector3 normal, out Vector3 feet, out bool found)
    {
        if (roofExitAnchor != null)
        {
            feet = roofExitAnchor.position;
            found = true;
            return;
        }

        Vector3 into = -normal;
        float topY = Mathf.Max(modelBounds.max.y, topFeetY);

        feet = new Vector3(center.x + into.x * 1.2f, topY, center.z + into.z * 1.2f);
        found = false;

        for (float distance = 0.6f; distance <= 3.2f; distance += 0.4f)
        {
            Vector3 origin = new Vector3(center.x + into.x * distance,
                                         topY + 2.5f,
                                         center.z + into.z * distance);

            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 12f,
                                                   ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            foreach (RaycastHit hit in hits)
            {
                if (hit.collider == null) continue;
                if (IsLadderCollider(hit.collider)) continue;
                if (IsPlayerCollider(hit.collider)) continue;
                if (hit.normal.y < 0.55f) continue; // walls and props are not standable

                feet = hit.point + Vector3.up * 0.02f;
                found = true;
                return;
            }
        }
    }

    private bool IsLadderCollider(Collider candidate)
    {
        if (candidate == null) return false;
        return candidate.transform == transform || candidate.transform.IsChildOf(transform);
    }

    private bool IsPlayerCollider(Collider candidate)
    {
        if (candidate == null || player == null) return false;
        return candidate.transform == player.transform
               || candidate.transform.IsChildOf(player.transform);
    }

    private void IgnoreLadderCollisions(bool ignore)
    {
        if (controller == null || ladderColliders == null) return;

        foreach (Collider ladderCollider in ladderColliders)
        {
            if (ladderCollider == null) continue;
            Physics.IgnoreCollision(controller, ladderCollider, ignore);
        }
    }
}
