using System.Collections;
using UnityEngine;

/// <summary>
/// Chomper behaviour: swallows the first zombie that walks into the two grid cells in
/// front of the plant, removes it in a single bite, then spends
/// <see cref="digestionDuration"/> seconds digesting before it can bite again.
///
/// The imported model is skinned but ships without animation clips, so the whole
/// performance is procedural and expressed relative to the pose captured in Start:
///   - idle      : a slow breathe plus a light sway, the plant standing upright,
///   - bite      : a short wind-up, a forward lunge and a wide open jaw,
///   - digesting : the head stays bowed down, the body is visibly squashed and chews
///                 in a slow rhythm (the pose that tells it apart from the idle plant).
/// Because every offset is relative, the plant keeps working whatever rotation, scale
/// or vertical offset <see cref="PlantPlacer"/> gives it.
///
/// Zombies are read from <see cref="ZombieHealth.Active"/> rather than through physics,
/// exactly like <see cref="PeaShooter"/> does: the models have no trigger volume and a
/// per-frame scene search would allocate.
/// </summary>
[DefaultExecutionOrder(15)]
[RequireComponent(typeof(PlantHealth))]
public class Chomper : MonoBehaviour
{
    public enum ChomperState
    {
        Idle,
        Biting,
        Digesting
    }

    [Header("Targeting")]
    [Tooltip("Direction the mouth points, in the plant's local space. The prefab turns the " +
             "model 180° so that local +Z ends up facing the zombies.")]
    [SerializeField] private Vector3 localBiteDirection = Vector3.forward;

    [Tooltip("How far ahead a zombie is swallowed, in meters. Cells are 1 m deep, so 2 means " +
             "the two cells in front of the plant.")]
    [SerializeField] private float biteRange = 2f;

    [Tooltip("Half width of the lane a zombie must be inside, in meters. Matches the zombie " +
             "lane test used by ZombieWalker.")]
    [SerializeField] private float laneHalfWidth = 0.85f;

    [Tooltip("A zombie closer than this is ignored, so the plant never eats something that is " +
             "practically inside it.")]
    [SerializeField] private float minBiteRange = 0.05f;

    [Header("Bite")]
    [Tooltip("Length of the whole bite animation, in seconds.")]
    [SerializeField] private float biteDuration = 0.45f;

    [Tooltip("Fraction of the bite at which the jaw shuts and the zombie is removed.")]
    [SerializeField, Range(0.2f, 0.95f)] private float swallowMoment = 0.58f;

    [Tooltip("Seconds a swallowed zombie takes to be pulled into the mouth.")]
    [SerializeField] private float pullInDuration = 0.16f;

    [Tooltip("Scale the zombie shrinks to while it is pulled in.")]
    [SerializeField, Range(0.05f, 0.6f)] private float pullInScale = 0.12f;

    [Header("Digestion")]
    [Tooltip("Seconds the plant spends digesting after a swallow. It cannot eat during this time.")]
    [SerializeField] private float digestionDuration = 15f;

    [Tooltip("Seconds spent easing back to the idle pose at the end of the digestion.")]
    [SerializeField] private float recoveryDuration = 0.8f;

    [Header("Idle Pose")]
    [Tooltip("Sideways sway amplitude while waiting, in degrees.")]
    [SerializeField] private float idleSwayAngle = 2.5f;

    [Tooltip("Speed of the idle sway.")]
    [SerializeField] private float idleSwaySpeed = 1.1f;

    [Tooltip("Vertical breathing, as a fraction of the model height (0.02 = 2 %).")]
    [SerializeField] private float idleBreatheAmount = 0.02f;

    [Tooltip("Speed of the idle breathing.")]
    [SerializeField] private float idleBreatheSpeed = 1.4f;

    [Header("Bite Pose")]
    [Tooltip("How far the head leans back before the lunge, in degrees.")]
    [SerializeField] private float windupAngle = 8f;

    [Tooltip("How far the head pitches forward on the lunge, in degrees.")]
    [SerializeField] private float lungeAngle = 18f;

    [Tooltip("Jaw opening at the widest point, in degrees.")]
    [SerializeField] private float jawOpenAngle = 26f;

    [Tooltip("Local axis the lower jaw rotates around.")]
    [SerializeField] private Vector3 jawAxis = Vector3.right;

    [Tooltip("Name of the lower jaw bone. Only found when the model keeps its bone hierarchy " +
             "(Optimize Game Objects off on the FBX), otherwise the jaw is simply skipped.")]
    [SerializeField] private string jawBoneName = "LowerJaw01";

    [Header("Digest Pose")]
    [Tooltip("Forward pitch the head holds while digesting, in degrees.")]
    [SerializeField] private float digestPitch = 20f;

    [Tooltip("Body squash while digesting, as a fraction of the height (0.15 = 15 % shorter).")]
    [SerializeField, Range(0f, 0.4f)] private float digestSquash = 0.15f;

    [Tooltip("Seconds between two chews.")]
    [SerializeField] private float chewInterval = 0.7f;

    [Tooltip("Pitch swing added by one chew, in degrees.")]
    [SerializeField] private float chewPitch = 4f;

    [Tooltip("Extra squash swing added by one chew.")]
    [SerializeField] private float chewSquash = 0.02f;

    [Tooltip("How far the jaw opens on a chew, 0..1 of the jaw angle.")]
    [SerializeField, Range(0f, 1f)] private float chewJaw = 0.45f;

    [Tooltip("Sideways sway while digesting, in degrees.")]
    [SerializeField] private float digestSwayAngle = 1.2f;

    [Tooltip("Speed of the digest sway.")]
    [SerializeField] private float digestSwaySpeed = 0.6f;

    [Header("Mouth / Effects")]
    [Tooltip("Height of the mouth on the model, 0 = base, 1 = top.")]
    [SerializeField, Range(0.2f, 0.95f)] private float mouthHeightRatio = 0.55f;

    [Tooltip("Spawn a small particle puff at the mouth when the jaw shuts.")]
    [SerializeField] private bool spawnBitePuff = true;

    [Tooltip("Colour of the bite puff.")]
    [SerializeField] private Color bitePuffColor = new Color(0.92f, 0.32f, 0.42f, 1f);

    [Header("Debug")]
    [Tooltip("Log every swallow and the end of the digestion to the Console.")]
    [SerializeField] private bool logCombat = false;

    private ChomperState state = ChomperState.Idle;
    private float stateTimer;

    private Quaternion baseLocalRotation;
    private Vector3 baseLocalScale;

    private PlantHealth plantHealth;
    private ZombieHealth pendingZombie;
    private bool pullStarted;
    private bool swallowed;
    private Coroutine pullRoutine;

    private Transform jawBone;
    private Quaternion jawRest = Quaternion.identity;

    private PlantAnimator plantAnimator;
    private bool useSkeletalAnim;

    /// <summary>Current behaviour state. Handy for debugging or a "digesting" icon later on.</summary>
    public ChomperState State => state;

    /// <summary>Seconds left before the plant can bite again; 0 while it is ready.</summary>
    public float DigestionRemaining =>
        state == ChomperState.Digesting ? Mathf.Max(0f, digestionDuration - stateTimer) : 0f;

    private void Start()
    {
        // Captured in Start, not Awake: the placer has already grounded, rotated and
        // scaled the plant by the time this runs, and every pose is relative to it.
        baseLocalRotation = transform.localRotation;
        baseLocalScale = transform.localScale;

        plantHealth = GetComponent<PlantHealth>();
        CacheJawBone();

        // When the prefab carries PlantAnimator clips (Sway / Bite / Chew), the pose machine
        // below steps aside and the clips drive the bones instead; all targeting, timing and
        // pull-in logic stays exactly the same.
        plantAnimator = GetComponent<PlantAnimator>();
        useSkeletalAnim = plantAnimator != null && plantAnimator.HasSwayClip;
        if (useSkeletalAnim) plantAnimator.PlaySway();
    }

    private void OnDestroy()
    {
        if (pullRoutine != null)
        {
            StopCoroutine(pullRoutine);
            pullRoutine = null;
        }

        // The plant was removed mid-bite: do not leave a frozen, half-scaled zombie behind.
        if (pendingZombie != null)
        {
            Destroy(pendingZombie.gameObject);
            pendingZombie = null;
        }
    }

    private void Update()
    {
        switch (state)
        {
            case ChomperState.Idle:
                UpdateIdle();
                break;

            case ChomperState.Biting:
                UpdateBite();
                break;

            default:
                UpdateDigest();
                break;
        }
    }

    // ---------------------------------------------------------------------- states

    private void UpdateIdle()
    {
        stateTimer = 0f;

        if (useSkeletalAnim)
        {
            // Idempotent: ends the chew loop and cross-fades back to the sway clip.
            plantAnimator.PlaySway();
        }
        else
        {
            float sway = Mathf.Sin(Time.time * idleSwaySpeed) * idleSwayAngle;
            float breathe = Mathf.Sin(Time.time * idleBreatheSpeed) * idleBreatheAmount;
            ApplyPose(0f, sway, 1f - breathe, 0f);
        }

        ZombieHealth target = FindZombieInFront();
        if (target != null) BeginBite(target);
    }

    private void UpdateBite()
    {
        stateTimer += Time.deltaTime;

        float duration = Mathf.Max(0.1f, biteDuration);
        float t = Mathf.Clamp01(stateTimer / duration);

        // Timeline: wind-up, lunge, recovery into the digest pose.
        const float windupEnd = 0.28f;
        float swallow = Mathf.Clamp(swallowMoment, windupEnd + 0.05f, 0.95f);

        float pitch;
        float jaw;
        float squash;

        if (t < windupEnd)
        {
            float k = EaseOutCubic(t / windupEnd);
            pitch = Mathf.Lerp(0f, -windupAngle, k);
            jaw = k;
            squash = Mathf.Lerp(1f, 1.05f, k);
        }
        else if (t < swallow)
        {
            float k = EaseInQuad((t - windupEnd) / (swallow - windupEnd));
            pitch = Mathf.Lerp(-windupAngle, lungeAngle, k);
            jaw = 1f;
            squash = Mathf.Lerp(1.05f, 0.94f, k);
        }
        else
        {
            float k = EaseOutCubic((t - swallow) / Mathf.Max(0.01f, 1f - swallow));
            pitch = Mathf.Lerp(lungeAngle, digestPitch, k);
            jaw = Mathf.Lerp(1f, 0f, k);
            squash = Mathf.Lerp(0.94f, 1f - digestSquash, k);
        }

        if (!useSkeletalAnim) ApplyPose(pitch, 0f, squash, jaw);

        // The pull starts early enough to end exactly on the swallow moment.
        if (!pullStarted && stateTimer >= Mathf.Max(0f, duration * swallow - pullInDuration))
        {
            pullStarted = true;
            StartPullIn();
        }

        if (!swallowed && stateTimer >= duration * swallow)
        {
            swallowed = true;
            CompleteSwallow();
        }

        if (stateTimer >= duration)
        {
            state = ChomperState.Digesting;
            stateTimer = 0f;
        }
    }

    private void UpdateDigest()
    {
        stateTimer += Time.deltaTime;

        float duration = Mathf.Max(0.2f, digestionDuration);
        float rhythm = Mathf.Sin(stateTimer * Mathf.PI * 2f / Mathf.Max(0.1f, chewInterval));

        float pitch = digestPitch + rhythm * chewPitch;
        float squash = 1f - digestSquash + rhythm * chewSquash;
        float jaw = Mathf.Abs(rhythm) * chewJaw;
        float sway = Mathf.Sin(stateTimer * digestSwaySpeed) * digestSwayAngle;

        // Ease the last stretch back into the idle pose so the plant does not pop upright.
        float recoverStart = duration - Mathf.Clamp(recoveryDuration, 0.01f, duration * 0.8f);
        if (stateTimer > recoverStart)
        {
            float k = SmoothStep01((stateTimer - recoverStart) / Mathf.Max(0.01f, duration - recoverStart));

            float idleSway = Mathf.Sin(Time.time * idleSwaySpeed) * idleSwayAngle;
            float idleSquash = 1f - Mathf.Sin(Time.time * idleBreatheSpeed) * idleBreatheAmount;

            pitch = Mathf.Lerp(pitch, 0f, k);
            squash = Mathf.Lerp(squash, idleSquash, k);
            jaw = Mathf.Lerp(jaw, 0f, k);
            sway = Mathf.Lerp(sway, idleSway, k);
        }

        if (!useSkeletalAnim) ApplyPose(pitch, sway, squash, jaw);

        if (stateTimer >= duration)
        {
            state = ChomperState.Idle;
            stateTimer = 0f;

            // End of digestion: leave the chew loop and cross-fade back to the idle sway.
            if (useSkeletalAnim) plantAnimator.PlaySway();

            if (logCombat) Debug.Log("[Chomper] digestion finished, ready to bite again.", this);
        }
    }

    // -------------------------------------------------------------------- targeting

    /// <summary>World direction the mouth points, flattened to the ground plane.</summary>
    private Vector3 BiteDirection
    {
        get
        {
            Vector3 direction = transform.rotation * localBiteDirection;
            direction.y = 0f;
            return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.back;
        }
    }

    /// <summary>
    /// Nearest living zombie inside the bite strip. Null when the lane is clear, which is
    /// what keeps the plant idling.
    /// </summary>
    private ZombieHealth FindZombieInFront()
    {
        Vector3 direction = BiteDirection;
        Vector3 right = Vector3.Cross(Vector3.up, direction);

        ZombieHealth best = null;
        float bestAlong = float.MaxValue;

        var zombies = ZombieHealth.Active;
        for (int i = 0; i < zombies.Count; i++)
        {
            ZombieHealth zombie = zombies[i];
            if (zombie == null || zombie.IsDead) continue;

            // A zombie already chewing on a different plant is not standing next to this
            // one, even when the bite strip happens to reach it (two plants in one lane).
            if (zombie.TryGetComponent(out ZombieWalker walker)
                && walker.TargetPlant != null
                && walker.TargetPlant != plantHealth)
            {
                continue;
            }

            Vector3 to = zombie.transform.position - transform.position;
            to.y = 0f;

            float along = Vector3.Dot(to, direction);
            if (along < minBiteRange || along > biteRange) continue;

            float lateral = Mathf.Abs(Vector3.Dot(to, right));
            if (lateral > laneHalfWidth) continue;

            if (along >= bestAlong) continue;

            bestAlong = along;
            best = zombie;
        }

        return best;
    }

    private void BeginBite(ZombieHealth zombie)
    {
        state = ChomperState.Biting;
        stateTimer = 0f;
        pendingZombie = zombie;
        pullStarted = false;
        swallowed = false;

        // Take the zombie out of the fight immediately: no more bites on the plant, no
        // health bar, no pea targets, while the pull-in animation plays.
        zombie.Swallowed();

        // Bite clip (wind-up, lunge, snap) then automatically hands over to the Chew loop.
        if (useSkeletalAnim) plantAnimator.PlayAction("Bite");

        if (logCombat)
        {
            Debug.Log($"[Chomper] swallowed {zombie.name}, digesting for {digestionDuration} s", this);
        }
    }

    /// <summary>
    /// Pulls the doomed zombie into the mouth while shrinking it. Runs alongside the bite
    /// pose so the two read as one motion.
    /// </summary>
    private void StartPullIn()
    {
        if (pendingZombie == null || !isActiveAndEnabled) return;

        if (pullRoutine != null) StopCoroutine(pullRoutine);
        pullRoutine = StartCoroutine(PullInRoutine(pendingZombie));
    }

    private IEnumerator PullInRoutine(ZombieHealth zombie)
    {
        GameObject target = zombie.gameObject;

        Vector3 start = target.transform.position;
        Quaternion startRotation = target.transform.rotation;
        Vector3 startScale = target.transform.localScale;
        Vector3 mouth = GetMouthWorld();

        float duration = Mathf.Max(0.05f, pullInDuration);
        float elapsed = 0f;

        while (elapsed < duration && target != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);

            // Accelerating curve: the zombie is sucked in, not dragged at constant speed.
            float eased = t * t;

            target.transform.position = Vector3.Lerp(start, mouth, eased);
            target.transform.localScale = startScale * Mathf.Lerp(1f, pullInScale, eased);
            target.transform.rotation = Quaternion.Slerp(
                startRotation,
                Quaternion.Euler(0f, startRotation.eulerAngles.y, 0f),
                t);

            yield return null;
        }

        pullRoutine = null;
    }

    private void CompleteSwallow()
    {
        if (pendingZombie == null) return;

        Vector3 mouth = GetMouthWorld();
        if (spawnBitePuff) BurstEffect.Spawn(mouth, 10, bitePuffColor, 1.1f, 2.6f);

        Destroy(pendingZombie.gameObject);
        pendingZombie = null;
    }

    // ---------------------------------------------------------------------- posing

    /// <summary>
    /// Applies a pose on top of the rest pose. Pitch is a local X rotation in degrees,
    /// positive = nose down; squash is the Y multiplier (1 = untouched); jaw is 0..1.
    /// </summary>
    private void ApplyPose(float pitch, float sway, float squash, float jaw)
    {
        transform.localRotation = baseLocalRotation * Quaternion.Euler(pitch, sway, 0f);

        // Keep the volume roughly constant: a shorter plant gets a little wider.
        float widen = 1f + (1f - Mathf.Clamp(squash, 0.5f, 1.5f)) * 0.5f;
        transform.localScale = new Vector3(
            baseLocalScale.x * widen,
            baseLocalScale.y * Mathf.Clamp(squash, 0.5f, 1.5f),
            baseLocalScale.z * widen);

        ApplyJaw(jaw);
    }

    private void ApplyJaw(float open01)
    {
        if (jawBone == null) return;

        Vector3 axis = jawAxis.sqrMagnitude > 0.0001f ? jawAxis.normalized : Vector3.right;
        jawBone.localRotation = jawRest * Quaternion.AngleAxis(jawOpenAngle * Mathf.Clamp01(open01), axis);
    }

    private void CacheJawBone()
    {
        jawBone = null;
        if (string.IsNullOrEmpty(jawBoneName)) return;

        Transform[] all = GetComponentsInChildren<Transform>(true);
        foreach (Transform candidate in all)
        {
            if (candidate.name != jawBoneName) continue;

            jawBone = candidate;
            jawRest = candidate.localRotation;
            return;
        }
    }

    /// <summary>
    /// World position of the mouth: the front face of the renderers at mouth height.
    /// Measured from the bounds instead of the pivot so the puff and the pull-in land on
    /// the model whatever scale it was planted with.
    /// </summary>
    private Vector3 GetMouthWorld()
    {
        Vector3 direction = BiteDirection;

        if (!TryGetWorldBounds(out Bounds bounds))
        {
            return transform.position + direction * 0.4f + Vector3.up * 0.6f;
        }

        Vector3 extents = bounds.extents;
        Vector3 front = new Vector3(direction.x * extents.x, 0f, direction.z * extents.z);

        Vector3 mouth = bounds.center + front;
        mouth.y = bounds.min.y + bounds.size.y * mouthHeightRatio;
        return mouth;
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

    // ------------------------------------------------------------------- helpers

    private static float EaseOutCubic(float t)
    {
        t = Mathf.Clamp01(t);
        float inverse = 1f - t;
        return 1f - inverse * inverse * inverse;
    }

    private static float EaseInQuad(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t;
    }

    private static float SmoothStep01(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Vector3 direction = transform.rotation * localBiteDirection;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f) direction = Vector3.back;
        direction.Normalize();

        Vector3 right = Vector3.Cross(Vector3.up, direction).normalized;

        Vector3 nearLeft = transform.position + right * laneHalfWidth;
        Vector3 nearRight = transform.position - right * laneHalfWidth;
        Vector3 farLeft = nearLeft + direction * biteRange;
        Vector3 farRight = nearRight + direction * biteRange;

        Gizmos.color = new Color(0.95f, 0.35f, 0.45f, 0.9f);
        Gizmos.DrawLine(nearLeft, nearRight);
        Gizmos.DrawLine(nearRight, farRight);
        Gizmos.DrawLine(farRight, farLeft);
        Gizmos.DrawLine(farLeft, nearLeft);
    }
#endif
}
