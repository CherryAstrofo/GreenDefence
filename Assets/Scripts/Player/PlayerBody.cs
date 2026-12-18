using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The player's visual body, built from an imported character model instead of primitives.
///
/// The Player object is a CharacterController plus a camera, so nothing is drawn for it and
/// nothing casts a shadow. This component instantiates the character under the player, fits
/// it to the player's real eye height and ground level, and gives it a shadow.
///
/// First-person problem: the camera sits inside the character's head, so the head mesh would
/// clip through the near plane. The solution has two parts:
///   - the visible copy has its head bone collapsed, so the camera never sees the head;
///   - a second, untouched copy renders into the shadow map only, which keeps the full
///     silhouette (head and hat included) in the shadow on the ground.
/// Both copies share the same mesh and materials, so the extra cost is one skeleton.
///
/// Sizes are measured at run time from the camera and the floor, so the body stays correct
/// no matter how the CharacterController or the model's own pivot is set up.
/// The body carries no colliders, so it never blocks the interaction ray.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(60)]
[AddComponentMenu("CS423/角色/玩家身体 Player Body")]
public class PlayerBody : MonoBehaviour
{
    /// <summary>How much of the body is drawn in the camera.</summary>
    public enum BodyMode
    {
        /// <summary>Body visible with a collapsed head, full shadow from a twin copy.</summary>
        FirstPersonSplit = 0,

        /// <summary>Nothing drawn in the camera; only the shadow is rendered.</summary>
        ShadowOnly = 1,

        /// <summary>Everything visible. The head will clip through the near plane.</summary>
        FullModel = 2
    }

    [Header("Model")]
    [Tooltip("Character used as the player body. Assign a prefab here for a build; in the editor " +
             "the FBX at ModelAssetPath is loaded directly.")]
    [SerializeField] private GameObject modelPrefab;

    [Tooltip("Editor-only path. A build cannot read the AssetDatabase, so it needs modelPrefab.")]
    [SerializeField] private string modelAssetPath =
        "Assets/Model/crazy-dave-pvz-garden-warfare-2/source/crazydave_body_crazydave_Mesh.fbx";

    [Tooltip("Extra yaw for the imported model, in degrees. Use 180 if it faces backwards.")]
    [SerializeField] private float modelYaw = 0f;

    [Header("Visibility")]
    [Tooltip("FirstPersonSplit = body visible, head collapsed, full shadow from a twin copy. " +
             "ShadowOnly = shadow only. FullModel = everything visible.")]
    [SerializeField] private BodyMode mode = BodyMode.FirstPersonSplit;

    [Tooltip("Collapse the head bone so the camera is never inside the head mesh.")]
    [SerializeField] private bool hideHead = true;

    [Tooltip("Bring the arms down from the imported pose so the body and its shadow do not " +
             "stay in a T-pose. Has no effect when the arms already hang.")]
    [SerializeField] private bool relaxArms = true;

    [Tooltip("How far the arms are spread away from the body, as a fraction of their length.")]
    [SerializeField, Range(0f, 0.4f)] private float armSpread = 0.16f;

    [Header("Fit")]
    [Tooltip("Eye height as a fraction of the body height (body height = eye height / eyeRatio). " +
             "Crazy Dave's head is large, so 0.88-0.90 keeps his proportions.")]
    [SerializeField, Range(0.80f, 0.98f)] private float eyeRatio = 0.89f;

    [Tooltip("Probe the floor under the player so the soles land on it. Turn off to use " +
             "manualFeetHeight instead.")]
    [SerializeField] private bool autoFitToGround = true;

    [Tooltip("Local Y of the soles when autoFitToGround is off (0 = at the player origin).")]
    [SerializeField] private float manualFeetHeight = 0f;

    [SerializeField] private float minBodyHeight = 1.2f;

    [SerializeField] private float maxBodyHeight = 2.8f;

    [Header("Walk animation")]
    [Tooltip("Editor-only path of the FBX that holds the Walk take. The clip is sampled straight " +
             "on the body bones, so the visible model and its materials stay the original FBX.")]
    [SerializeField] private string walkAssetPath =
        "Assets/Model/crazy-dave-pvz-garden-warfare-2/source/crazydave_body_crazydave_Walk.fbx";

    [Tooltip("Name of the animation take inside walkAssetPath.")]
    [SerializeField] private string walkClipName = "Walk";

    [Tooltip("Optional explicit clip for builds. Assign the Walk clip here or place it in Resources " +
             "as 'CrazyDaveWalk'.")]
    [SerializeField] private AnimationClip walkClip;

    [Tooltip("Play the walk cycle while the player moves.")]
    [SerializeField] private bool animateWalk = true;

    [Tooltip("Distance covered in the model's own units during one full cycle (two steps). " +
             "Scaled by the fitted body size at runtime to get meters per cycle.")]
    [SerializeField] private float stridePerCycle = 1.45f;

    [Tooltip("Upper clamp for the playback rate so a fast player does not turn the cycle into a blur.")]
    [SerializeField] private float maxPlaybackRate = 2f;

    [Tooltip("Horizontal speed (m/s) below which the body settles back to its standing pose.")]
    [SerializeField] private float moveThreshold = 0.15f;

    [Tooltip("Seconds to blend between the standing pose and the walk cycle.")]
    [SerializeField] private float poseBlendTime = 0.12f;

    // Scale used to collapse the first-person head bone (also re-applied after every clip sample,
    // because the baked clip resets every bone scale to 1).
    private const float HeadCollapseScale = 0.01f;

    // Bones animated by the Walk take. Only these are blended between the standing pose and the clip.
    private static readonly string[] WalkBones =
    {
        "Hips", "Spine", "Spine1", "Spine2", "Neck",
        "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot",
        "LeftArm", "LeftForeArm", "RightArm", "RightForeArm"
    };

    // Standing pose snapshot of one body copy plus the bones the clip drives on it.
    private class BonePose
    {
        public Transform root;
        public Transform[] bones;
        public Quaternion[] standRotations;
        public Transform hips;
        public Vector3 standHipsPosition;
        public Transform collapsedHead;
    }

    private CharacterController controller;

    // The copy the player can see, and the shadow-only twin (may be null).
    private Transform bodyRoot;
    private Transform shadowRoot;

    // Pose snapshots of the body copy and its shadow twin, taken right after the body is built.
    private BonePose bodyPose;
    private BonePose shadowPose;

    // 0 = standing pose, 1 = fully on the Walk clip.
    private float walkWeight;

    // 0..1 position through the current walk cycle.
    private float walkPhase;

    // True while a sampled clip pose may still differ from the standing pose.
    private bool poseDirty;

    // Model units -> meters factor chosen by FitToHeight.
    private float bodyScale = 1f;

    private AnimationClip loadedWalkClip;
    private bool walkClipResolved;
    private bool loggedMissingClip;

    private float buildTime;

    // True when the soles came from a real floor hit instead of the capsule bottom.
    private bool fittedToGround;

    private bool loggedMissingModel;

    // World size of the model as imported, kept for the start up log.
    private Vector3 lastModelSize;

    private readonly List<Renderer> bodyRenderers = new List<Renderer>();

    /// <summary>True once the body has been instantiated.</summary>
    public bool Built => bodyRoot != null;

    // ------------------------------------------------------------------ lifecycle

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
    }

    private void Start()
    {
        Rebuild();
    }

    private void Update()
    {
        // The ground probe can miss while the player is still dropping into the scene.
        // Re-fit once the controller reports ground contact, so the soles land on the floor.
        if (!Built || fittedToGround) return;
        if (controller == null || !controller.isGrounded) return;
        if (Time.time < buildTime + 0.15f) return;

        Rebuild();
    }

    private void LateUpdate()
    {
        UpdateWalk(Time.deltaTime);
    }

    /// <summary>Switches the visibility mode without rebuilding the model.</summary>
    public void SetMode(BodyMode bodyMode)
    {
        mode = bodyMode;
        ApplyMode();
    }

    /// <summary>Destroys the current model and builds a fresh one.</summary>
    [ContextMenu("重建身体模型 (Rebuild)")]
    public void Rebuild()
    {
        Clear();

        buildTime = Time.time;

        if (controller == null) controller = GetComponent<CharacterController>();

        GameObject source = LoadModel();
        if (source == null)
        {
            if (!loggedMissingModel)
            {
                loggedMissingModel = true;
                Debug.LogError("[Body] No player model found. Set modelPrefab, or check modelAssetPath: "
                               + modelAssetPath);
            }

            return;
        }

        float eyeLocal = ResolveEyeHeight();

        float capsuleBottom = controller != null
            ? controller.center.y - controller.height * 0.5f
            : eyeLocal - 1.4f;

        float feetLocal = manualFeetHeight;
        fittedToGround = false;

        if (autoFitToGround)
        {
            if (TryProbeGround(eyeLocal, capsuleBottom, out float groundLocal))
            {
                feetLocal = groundLocal;
                fittedToGround = true;
            }
            else
            {
                feetLocal = capsuleBottom;
            }
        }

        float height = Mathf.Clamp((eyeLocal - feetLocal) / Mathf.Clamp(eyeRatio, 0.5f, 0.98f),
            minBodyHeight, maxBodyHeight);

        CreateBody(source, feetLocal, height);

        Debug.Log("[Body] Player model: " + source.name + ", body height " + height.ToString("0.00")
                  + " m, feet at " + feetLocal.ToString("0.00") + " m ("
                  + (fittedToGround ? "floor probe" : "capsule bottom") + "), raw model size "
                  + lastModelSize.x.ToString("0.00") + " x " + lastModelSize.y.ToString("0.00")
                  + " x " + lastModelSize.z.ToString("0.00") + " m");
    }

    // ------------------------------------------------------------------- building

    private void CreateBody(GameObject source, float feetLocal, float height)
    {
        bodyRoot = Instantiate(source).transform;
        bodyRoot.name = source.name + " (Player)";
        bodyRoot.SetParent(transform, false);
        bodyRoot.localRotation = Quaternion.Euler(0f, modelYaw, 0f);
        bodyRoot.localScale = Vector3.one;
        bodyRoot.localPosition = Vector3.zero;

        StripModel(bodyRoot.gameObject);
        FitToHeight(bodyRoot, feetLocal, height);

        // Posing happens after the fit: the fit measures the bind pose, while the pose only
        // changes where the arms sit, not how tall the character is.
        if (relaxArms) RelaxArms(bodyRoot);

        bodyRenderers.Clear();
        foreach (Renderer renderer in bodyRoot.GetComponentsInChildren<Renderer>(true))
        {
            bodyRenderers.Add(renderer);
        }

        bool splitBody = mode == BodyMode.FirstPersonSplit;
        bool collapseHead = hideHead && splitBody;

        // The twin must be cloned before the head is collapsed, otherwise its shadow would
        // be headless too.
        if (collapseHead)
        {
            GameObject twin = Instantiate(bodyRoot.gameObject, transform);
            twin.name = "Shadow Twin (full silhouette)";
            twin.transform.localPosition = bodyRoot.localPosition;
            twin.transform.localRotation = bodyRoot.localRotation;
            twin.transform.localScale = bodyRoot.localScale;
            shadowRoot = twin.transform;

            foreach (Renderer renderer in twin.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null) continue;
                renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                renderer.receiveShadows = false;
            }
        }

        if (collapseHead) CollapseHead(bodyRoot);

        // Remember the standing pose (arms already relaxed) so the walk cycle can blend in and out.
        // Both snapshots are taken before any clip is sampled.
        bodyPose = CapturePose(bodyRoot, collapseHead ? FindHeadBone(bodyRoot) : null);
        shadowPose = shadowRoot != null ? CapturePose(shadowRoot, null) : null;
        walkWeight = 0f;
        walkPhase = 0f;
        poseDirty = false;

        ApplyMode();
    }

    /// <summary>
    /// Scales the model so its height matches the requested body height, then places it so
    /// its lowest point sits on the soles and its footprint is centred on the player axis.
    /// </summary>
    private void FitToHeight(Transform model, float feetLocal, float height)
    {
        model.localScale = Vector3.one;
        model.localPosition = Vector3.zero;

        if (!TryGetBounds(model, out Bounds raw))
        {
            model.localPosition = new Vector3(0f, feetLocal, 0f);
            return;
        }

        lastModelSize = raw.size;

        float factor = raw.size.y > 0.0001f ? height / raw.size.y : 1f;
        bodyScale = factor;
        model.localScale = Vector3.one * factor;

        // The player only ever yaws, so world height equals local height and the world
        // bounds can be converted straight into player local space.
        float minLocalY = raw.min.y - transform.position.y;

        Vector3 centreLocal = transform.InverseTransformPoint(
            new Vector3(raw.center.x, transform.position.y, raw.center.z));

        model.localPosition = new Vector3(
            -centreLocal.x * factor,
            feetLocal - minLocalY * factor,
            -centreLocal.z * factor);
    }

    /// <summary>
    /// Collapses the head bone. Skinned vertices follow the bone, so the head (and the hat
    /// weighted to it) shrinks to a speck at the neck, clear of the near clip plane.
    /// </summary>
    private void CollapseHead(Transform root)
    {
        Transform head = FindHeadBone(root);

        if (head == null)
        {
            Debug.LogWarning("[Body] No head bone found, so the head stays visible and may clip " +
                             "the camera. Turn hideHead off or set mode to ShadowOnly.");
            return;
        }

        head.localScale = Vector3.one * HeadCollapseScale;
    }

    // ------------------------------------------------------------------ walk cycle

    /// <summary>
    /// Drives the Walk clip from the player's horizontal speed: the phase advances in proportion
    /// to distance travelled (so the feet do not slide), and the pose blends in and out smoothly.
    /// The clip is sampled directly on the bones, so no Animator component is needed.
    /// </summary>
    private void UpdateWalk(float dt)
    {
        if (!animateWalk || bodyPose == null) return;

        AnimationClip clip = ResolveWalkClip();
        if (clip == null) return;

        // Horizontal speed only: falling or rising must not start the walk cycle.
        Vector3 velocity = controller != null ? controller.velocity : Vector3.zero;
        velocity.y = 0f;
        float speed = velocity.magnitude;

        bool walking = speed > moveThreshold;
        float targetWeight = walking ? 1f : 0f;
        walkWeight = Mathf.MoveTowards(walkWeight, targetWeight, dt / Mathf.Max(0.01f, poseBlendTime));

        if (walking)
        {
            // One cycle covers stridePerCycle model units, which become stridePerCycle * bodyScale meters.
            float cycleMeters = Mathf.Max(0.1f, stridePerCycle * bodyScale);
            float rate = Mathf.Min(speed / cycleMeters, maxPlaybackRate);
            walkPhase += dt * rate;
            walkPhase -= Mathf.Floor(walkPhase);
        }

        if (walkWeight <= 0f)
        {
            if (poseDirty)
            {
                // Fully idle again: restore the exact standing pose instead of a near match.
                ResetPose(bodyPose);
                ResetPose(shadowPose);
                poseDirty = false;
                walkPhase = 0f;
            }

            return;
        }

        ApplyWalk(bodyPose, clip);
        ApplyWalk(shadowPose, clip);
        poseDirty = true;
    }

    private void ApplyWalk(BonePose state, AnimationClip clip)
    {
        if (state == null || state.root == null) return;

        // SampleAnimation writes position, rotation and scale of every baked bone from the clip.
        clip.SampleAnimation(state.root.gameObject, walkPhase * clip.length);

        for (int i = 0; i < state.bones.Length; i++)
        {
            Transform bone = state.bones[i];
            if (bone == null) continue;

            // Blend with the standing pose so starting and stopping is a cross-fade, not a snap.
            bone.localRotation = Quaternion.Slerp(state.standRotations[i], bone.localRotation, walkWeight);
        }

        if (state.hips != null)
        {
            state.hips.localPosition = Vector3.Lerp(state.standHipsPosition, state.hips.localPosition, walkWeight);
        }

        // The baked clip resets every bone scale to 1, which would undo the collapsed first-person head.
        if (state.collapsedHead != null)
        {
            state.collapsedHead.localScale = Vector3.one * HeadCollapseScale;
        }
    }

    private static BonePose CapturePose(Transform root, Transform collapsedHead)
    {
        Transform[] bones = new Transform[WalkBones.Length];
        Quaternion[] rotations = new Quaternion[WalkBones.Length];

        for (int i = 0; i < WalkBones.Length; i++)
        {
            bones[i] = FindBone(root, WalkBones[i]);
            rotations[i] = bones[i] != null ? bones[i].localRotation : Quaternion.identity;
        }

        Transform hips = bones[0];

        return new BonePose
        {
            root = root,
            bones = bones,
            standRotations = rotations,
            hips = hips,
            standHipsPosition = hips != null ? hips.localPosition : Vector3.zero,
            collapsedHead = collapsedHead
        };
    }

    private static void ResetPose(BonePose state)
    {
        if (state == null) return;

        for (int i = 0; i < state.bones.Length; i++)
        {
            if (state.bones[i] != null) state.bones[i].localRotation = state.standRotations[i];
        }

        if (state.hips != null) state.hips.localPosition = state.standHipsPosition;
        if (state.collapsedHead != null) state.collapsedHead.localScale = Vector3.one * HeadCollapseScale;
    }

    private AnimationClip ResolveWalkClip()
    {
        if (walkClipResolved) return loadedWalkClip;
        walkClipResolved = true;

        if (walkClip != null)
        {
            loadedWalkClip = walkClip;
            return loadedWalkClip;
        }

#if UNITY_EDITOR
        // In the editor the clip is read straight from the walk FBX, so no inspector wiring is needed.
        if (!string.IsNullOrEmpty(walkAssetPath))
        {
            AnimationClip fallback = null;

            foreach (Object asset in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(walkAssetPath))
            {
                if (!(asset is AnimationClip candidate) || candidate.name.StartsWith("__")) continue;

                if (candidate.name == walkClipName)
                {
                    loadedWalkClip = candidate;
                    return loadedWalkClip;
                }

                // Any other clip in the file (there is only one take) still beats no animation.
                if (fallback == null) fallback = candidate;
            }

            if (fallback != null)
            {
                loadedWalkClip = fallback;
                return loadedWalkClip;
            }
        }
#endif
        // Build fallback: a clip in Resources named CrazyDaveWalk.
        loadedWalkClip = Resources.Load<AnimationClip>("CrazyDaveWalk");

        if (loadedWalkClip == null && !loggedMissingClip)
        {
            loggedMissingClip = true;
            Debug.LogWarning("[Body] Walk clip not found. Assign walkClip on PlayerBody, or check walkAssetPath: "
                             + walkAssetPath);
        }

        return loadedWalkClip;
    }

    /// <summary>
    /// Rotates the upper arm bones so the arms hang down instead of staying in the exported
    /// T-pose. The rotation is derived from the arm-to-hand direction, so a model that is
    /// already posed keeps its pose.
    /// </summary>
    private void RelaxArms(Transform root)
    {
        RelaxArm(root, "left", -1f);
        RelaxArm(root, "right", 1f);
    }

    private void RelaxArm(Transform root, string side, float outward)
    {
        Transform upperArm = FindBone(root, side + "arm");
        Transform hand = FindBone(root, side + "hand");
        if (upperArm == null || hand == null) return;

        Vector3 direction = hand.position - upperArm.position;
        if (direction.sqrMagnitude < 0.0001f) return;

        // Target: straight down, tilted slightly away from the torso so the arms do not
        // intersect the body.
        Vector3 target = (Vector3.down + root.right * (outward * armSpread)).normalized;
        Quaternion delta = Quaternion.FromToRotation(direction.normalized, target);
        upperArm.rotation = delta * upperArm.rotation;
    }

    /// <summary>Exact bone name lookup (case-insensitive), ignoring "_end" markers.</summary>
    private static Transform FindBone(Transform root, string boneName)
    {
        string wanted = boneName.ToLowerInvariant();

        foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
        {
            string name = candidate.name.ToLowerInvariant();
            if (name == wanted) return candidate;
        }

        return null;
    }

    private static Transform FindHeadBone(Transform root)
    {
        Transform best = null;
        int bestDepth = int.MaxValue;

        foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
        {
            string name = candidate.name.ToLowerInvariant();
            if (!name.Contains("head")) continue;
            if (name.Contains("prop") || name.Contains("end")) continue;

            // The shallowest "head" is the real bone; anything deeper is an attachment.
            int depth = 0;
            Transform walk = candidate;
            while (walk != null && walk != root)
            {
                depth++;
                walk = walk.parent;
            }

            if (depth < bestDepth)
            {
                bestDepth = depth;
                best = candidate;
            }
        }

        return best;
    }

    private void ApplyMode()
    {
        bool drawBody = mode != BodyMode.ShadowOnly;

        foreach (Renderer renderer in bodyRenderers)
        {
            if (renderer == null) continue;

            renderer.shadowCastingMode = drawBody ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
            renderer.receiveShadows = drawBody;
        }

        if (shadowRoot != null)
        {
            foreach (Renderer renderer in shadowRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null) continue;
                renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                renderer.receiveShadows = false;
            }
        }
    }

    // ------------------------------------------------------------------- helpers

    /// <summary>Loads the character, preferring the assigned prefab over the editor path.</summary>
    private GameObject LoadModel()
    {
        if (modelPrefab != null) return modelPrefab;

#if UNITY_EDITOR
        GameObject asset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(modelAssetPath);
        if (asset != null) return asset;
#endif
        // Build fallback: a prefab named "PlayerBody" inside any Resources folder.
        return Resources.Load<GameObject>("PlayerBody");
    }

    /// <summary>Removes everything from the imported model that would fight the player.</summary>
    private static void StripModel(GameObject root)
    {
        foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
        {
            // Disable first: Destroy only takes effect at the end of the frame, and an enabled
            // collider would block the interaction ray and the CharacterController.
            collider.enabled = false;
            Destroy(collider);
        }

        foreach (Camera camera in root.GetComponentsInChildren<Camera>(true)) camera.enabled = false;
        foreach (Light light in root.GetComponentsInChildren<Light>(true)) light.enabled = false;
        foreach (ReflectionProbe probe in root.GetComponentsInChildren<ReflectionProbe>(true)) probe.enabled = false;

        foreach (Animator animator in root.GetComponentsInChildren<Animator>(true))
        {
            // No clip is authored for this model; a stray controller would only reset the pose.
            animator.enabled = false;
        }

        foreach (AudioListener listener in root.GetComponentsInChildren<AudioListener>(true))
        {
            listener.enabled = false;
            Destroy(listener);
        }
    }

    /// <summary>Combined world bounds of every visible renderer under the root.</summary>
    private static bool TryGetBounds(Transform root, out Bounds bounds)
    {
        bounds = new Bounds(root.position, Vector3.zero);
        bool found = false;

        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer)
            {
                continue;
            }

            Bounds rendererBounds = BoundsOf(renderer);

            if (!found)
            {
                bounds = rendererBounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(rendererBounds);
            }
        }

        return found;
    }

    /// <summary>
    /// Bounds of one renderer. Skinned meshes use their authored local bounds instead of
    /// <see cref="Renderer.bounds"/>, because the skinned bounds are only refreshed while
    /// rendering and would still be empty right after the model is instantiated.
    /// </summary>
    private static Bounds BoundsOf(Renderer renderer)
    {
        SkinnedMeshRenderer skinned = renderer as SkinnedMeshRenderer;
        if (skinned == null || skinned.sharedMesh == null) return renderer.bounds;

        Bounds local = skinned.localBounds;
        Transform t = skinned.transform;
        Vector3 e = local.extents;
        Bounds world = new Bounds(t.TransformPoint(local.center), Vector3.zero);

        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = local.center + new Vector3(
                (i & 1) == 0 ? -e.x : e.x,
                (i & 2) == 0 ? -e.y : e.y,
                (i & 4) == 0 ? -e.z : e.z);

            world.Encapsulate(t.TransformPoint(corner));
        }

        return world;
    }

    /// <summary>Local Y of the camera (the eyes), with sane fallbacks.</summary>
    private float ResolveEyeHeight()
    {
        Camera camera = Camera.main;

        if (camera == null)
        {
            Camera[] all = FindObjectsByType<Camera>(FindObjectsInactive.Include);
            if (all.Length > 0) camera = all[0];
        }

        if (camera != null && camera.transform.IsChildOf(transform))
        {
            return transform.InverseTransformPoint(camera.transform.position).y;
        }

        if (controller != null)
        {
            return controller.center.y + controller.height * 0.5f;
        }

        return 1.6f;
    }

    /// <summary>
    /// Looks for the floor right under the player. Hits deeper than the collision
    /// capsule are ignored: that means the player is airborne and the soles should
    /// stay on the capsule instead of snapping to the ground far below.
    /// </summary>
    private bool TryProbeGround(float eyeLocal, float capsuleBottom, out float groundLocal)
    {
        groundLocal = 0f;

        Vector3 origin = transform.position + Vector3.up * eyeLocal;
        float distance = Mathf.Max(0.5f, eyeLocal - capsuleBottom + 2f);

        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, distance, ~0, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return false;

        float best = float.NegativeInfinity;

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null) continue;

            // Skip the player's own capsule and anything parented to it.
            if (hit.collider.transform.IsChildOf(transform)) continue;

            float local = transform.InverseTransformPoint(hit.point).y;

            // A floor cannot be higher than the knees.
            if (local > eyeLocal - 0.35f) continue;

            if (local > best) best = local;
        }

        if (best == float.NegativeInfinity) return false;
        if (best < capsuleBottom - 0.05f) return false;

        groundLocal = best;
        return true;
    }

    private void Clear()
    {
        if (bodyRoot != null)
        {
            DestroyNow(bodyRoot.gameObject);
            bodyRoot = null;
        }

        if (shadowRoot != null)
        {
            DestroyNow(shadowRoot.gameObject);
            shadowRoot = null;
        }

        bodyRenderers.Clear();

        bodyPose = null;
        shadowPose = null;
        walkWeight = 0f;
        walkPhase = 0f;
        poseDirty = false;
    }

    private static void DestroyNow(Object target)
    {
        if (Application.isPlaying) Destroy(target);
        else DestroyImmediate(target);
    }

    private void OnDestroy()
    {
        Clear();
    }
}

