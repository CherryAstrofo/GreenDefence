using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Plays the authored zombie clips (slow limping ZombieWalk and the two-chomp ZombieAttack)
/// on a zombie's twin armatures.
///
/// Zombie.fbx ships TWO armatures with identical bone names: Reference.001 drives the body,
/// Reference.008 drives the head/face. The clips are sampled on the zombie root so both
/// armatures receive the same pose in one call, and no Animator component is needed.
/// Walk playback rate comes from how far the zombie actually moved this frame, so walking,
/// staggering and the slower rooftop zombies need no extra wiring. Bite attacks are triggered
/// explicitly by ZombieWalker through <see cref="PlayAttack"/>.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("CS423/僵尸/僵尸行走动画 Zombie Walk Animator")]
public class ZombieWalkAnimator : MonoBehaviour
{
    [Header("Walk clip")]
    [Tooltip("Editor-only path of the FBX that holds the ZombieWalk take.")]
    [SerializeField] private string walkAssetPath =
        "Assets/Model/zombie-pvz-garden-warfare/source/Zombie_Walk.fbx";

    [Tooltip("Name of the walk animation take inside walkAssetPath.")]
    [SerializeField] private string walkClipName = "ZombieWalk";

    [Tooltip("Optional explicit clip for builds. Assign the ZombieWalk clip here, or place it in Resources as 'ZombieWalk'.")]
    [SerializeField] private AnimationClip walkClip;

    [Header("Attack clip")]
    [Tooltip("Editor-only path of the FBX that holds the ZombieAttack take.")]
    [SerializeField] private string attackAssetPath =
        "Assets/Model/zombie-pvz-garden-warfare/source/Zombie_Attack.fbx";

    [Tooltip("Name of the attack animation take inside attackAssetPath.")]
    [SerializeField] private string attackClipName = "ZombieAttack";

    [Tooltip("Optional explicit clip for builds. Assign the ZombieAttack clip here, or place it in Resources as 'ZombieAttack'.")]
    [SerializeField] private AnimationClip attackClip;

    [Tooltip("Seconds to blend into and out of the attack clip.")]
    [SerializeField] private float attackBlendTime = 0.08f;

    [Header("Gait")]
    [Tooltip("Distance covered in the model's own units during one full cycle (two steps). " +
             "Scaled by the zombie's lossy scale at runtime.")]
    [SerializeField] private float stridePerCycle = 1.37f;

    [Tooltip("Upper clamp for cycles played per second.")]
    [SerializeField] private float maxCyclesPerSecond = 1.8f;

    [Tooltip("Movement speed (m/s) below which the zombie settles back to its standing pose.")]
    [SerializeField] private float moveThreshold = 0.05f;

    [Tooltip("Seconds to blend between the standing pose and the walk cycle.")]
    [SerializeField] private float poseBlendTime = 0.25f;

    // Every bone driven by either clip (same names on both armatures).
    // Walk uses the first 15 entries; attack additionally drives Neck1, Head, Jaw and the hands.
    private static readonly string[] WalkBones =
    {
        "Hips", "Spine", "Spine1", "Spine2", "Neck",
        "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot",
        "LeftArm", "LeftForeArm", "RightArm", "RightForeArm"
    };

    private static readonly string[] DrivenBones =
    {
        "Hips", "Spine", "Spine1", "Spine2", "Neck", "Neck1", "Head", "Jaw",
        "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot",
        "LeftArm", "LeftForeArm", "LeftHand", "RightArm", "RightForeArm", "RightHand"
    };

    // Shared across instances: the clip assets are the same for every zombie.
    private static AnimationClip cachedWalkClip;
    private static bool walkClipResolved;
    private static bool loggedMissingWalkClip;

    private static AnimationClip cachedAttackClip;
    private static bool attackClipResolved;
    private static bool loggedMissingAttackClip;

    private Transform[] bones;
    private Quaternion[] standRotations;
    private Quaternion[] baseRotations;

    private Transform[] hipsTransforms;
    private Vector3[] standHipsPositions;
    private Vector3[] baseHipsPositions;

    private float walkWeight;   // 0 = standing pose, 1 = fully on the walk clip
    private float attackWeight; // 0 = not attacking, 1 = fully on the attack clip
    private float phase;        // 0..1 through the current walk cycle
    private float speed;        // smoothed horizontal speed in m/s
    private float modelScale = 1f;
    private bool poseDirty;
    private Vector3 lastPosition;

    private bool attackActive;
    private float attackTime;

    /// <summary>True while an attack clip is still playing (used by debug overlays).</summary>
    public bool IsAttacking => attackActive;

    private void Start()
    {
        CaptureStandPose();
        lastPosition = transform.position;
    }

    private void OnEnable()
    {
        lastPosition = transform.position;
    }

    /// <summary>
    /// Starts the authored bite animation from its first frame. Returns false when no attack
    /// clip is available, so the caller can fall back to its simple root-lunge animation.
    /// Calling this again restarts the clip; the blend weight is kept so consecutive bites
    /// do not pop back to the standing pose.
    /// </summary>
    public bool PlayAttack()
    {
        AnimationClip clip = ResolveAttackClip();
        if (clip == null) return false;

        attackActive = true;
        attackTime = 0f;
        return true;
    }

    /// <summary>
    /// Aborts an attack in progress (used when the zombie is staggered by the shovel or reaches
    /// the house), letting the skeleton settle back to the standing pose.
    /// </summary>
    public void CancelAttack()
    {
        attackActive = false;
        attackTime = 0f;
    }

    private void LateUpdate()
    {
        Tick(Time.deltaTime);
    }

    /// <summary>
    /// Advances blending and samples the active clips. Kept separate from LateUpdate so the
    /// animation state machine can also be stepped by editor/automated probes.
    /// </summary>
    private void Tick(float dt)
    {
        if (dt <= 0f) return;

        // Horizontal speed from real displacement: bite pauses, stagger freezes and the
        // rooftop zombies need no knowledge of the walk clip.
        Vector3 delta = transform.position - lastPosition;
        lastPosition = transform.position;
        delta.y = 0f;
        float instantSpeed = delta.magnitude / dt;
        // Smooth a little so single-frame steps do not jitter the playback rate.
        speed = Mathf.Lerp(speed, instantSpeed, 1f - Mathf.Exp(-dt * 12f));

        if (bones == null) return;

        AnimationClip walk = ResolveWalkClip();
        bool moving = speed > moveThreshold;
        walkWeight = Mathf.MoveTowards(walkWeight, moving ? 1f : 0f, dt / Mathf.Max(0.01f, poseBlendTime));

        if (moving)
        {
            float cycleMeters = Mathf.Max(0.05f, stridePerCycle * modelScale);
            float cyclesPerSecond = Mathf.Min(speed / cycleMeters, maxCyclesPerSecond);
            phase += dt * cyclesPerSecond;
            phase -= Mathf.Floor(phase);
        }

        AnimationClip attack = (attackActive || attackWeight > 0f) ? ResolveAttackClip() : null;
        if (attackActive)
        {
            if (attack == null)
            {
                attackActive = false;
            }
            else
            {
                attackTime += dt;
                if (attackTime >= attack.length) attackActive = false;
            }
        }
        attackWeight = Mathf.MoveTowards(attackWeight, attackActive ? 1f : 0f,
            dt / Mathf.Max(0.01f, attackBlendTime));

        if (walkWeight <= 0f && attackWeight <= 0f)
        {
            if (poseDirty)
            {
                // Fully stopped: restore the exact standing pose instead of a near match.
                ResetPose();
                poseDirty = false;
                phase = 0f;
            }

            return;
        }

        // Start from the exact standing pose every frame, so bones that are keyed by only one
        // clip (e.g. Jaw/Neck1 in the attack clip) never leak a stale pose from the other clip.
        ResetPose();

        if (walkWeight > 0f && walk != null)
        {
            // One sample drives both armatures: every curve path hangs under this root.
            walk.SampleAnimation(gameObject, phase * walk.length);

            for (int i = 0; i < bones.Length; i++)
            {
                Transform bone = bones[i];
                if (bone == null) continue;
                bone.localRotation = Quaternion.Slerp(standRotations[i], bone.localRotation, walkWeight);
            }

            for (int h = 0; h < hipsTransforms.Length; h++)
            {
                Transform hip = hipsTransforms[h];
                if (hip == null) continue;
                hip.localPosition = Vector3.Lerp(standHipsPositions[h], hip.localPosition, walkWeight);
            }
        }

        if (attackWeight > 0f && attack != null)
        {
            // Remember the walk/stand pose before the attack sample overwrites every bone.
            for (int i = 0; i < bones.Length; i++)
            {
                baseRotations[i] = bones[i] != null ? bones[i].localRotation : Quaternion.identity;
            }

            for (int h = 0; h < hipsTransforms.Length; h++)
            {
                baseHipsPositions[h] = hipsTransforms[h] != null ? hipsTransforms[h].localPosition : Vector3.zero;
            }

            attack.SampleAnimation(gameObject, Mathf.Clamp(attackTime, 0f, attack.length));

            for (int i = 0; i < bones.Length; i++)
            {
                Transform bone = bones[i];
                if (bone == null) continue;
                bone.localRotation = Quaternion.Slerp(baseRotations[i], bone.localRotation, attackWeight);
            }

            for (int h = 0; h < hipsTransforms.Length; h++)
            {
                Transform hip = hipsTransforms[h];
                if (hip == null) continue;
                hip.localPosition = Vector3.Lerp(baseHipsPositions[h], hip.localPosition, attackWeight);
            }
        }

        poseDirty = true;
    }

    /// <summary>
    /// Snapshots the standing pose of every bone driven by either clip, on every armature under
    /// this zombie (each armature carries its own "Hips" and the same 131 bone names).
    /// </summary>
    private void CaptureStandPose()
    {
        modelScale = Mathf.Max(0.01f, Mathf.Abs(transform.lossyScale.y));

        List<Transform> armatureRoots = new List<Transform>();
        foreach (Transform candidate in GetComponentsInChildren<Transform>(true))
        {
            if (!string.Equals(candidate.name, "Hips", StringComparison.OrdinalIgnoreCase)) continue;

            Transform root = candidate;
            while (root.parent != null && root.parent != transform) root = root.parent;
            if (!armatureRoots.Contains(root)) armatureRoots.Add(root);
        }

        List<Transform> foundBones = new List<Transform>();
        List<Quaternion> foundRotations = new List<Quaternion>();
        List<Transform> foundHips = new List<Transform>();
        List<Vector3> foundHipsPositions = new List<Vector3>();

        foreach (Transform armatureRoot in armatureRoots)
        {
            for (int b = 0; b < DrivenBones.Length; b++)
            {
                Transform bone = FindBone(armatureRoot, DrivenBones[b]);
                if (bone == null) continue;

                foundBones.Add(bone);
                foundRotations.Add(bone.localRotation);

                if (b == 0)
                {
                    foundHips.Add(bone);
                    foundHipsPositions.Add(bone.localPosition);
                }
            }
        }

        bones = foundBones.ToArray();
        standRotations = foundRotations.ToArray();
        baseRotations = new Quaternion[bones.Length];

        hipsTransforms = foundHips.ToArray();
        standHipsPositions = foundHipsPositions.ToArray();
        baseHipsPositions = new Vector3[hipsTransforms.Length];
    }

    private void ResetPose()
    {
        for (int i = 0; i < bones.Length; i++)
        {
            if (bones[i] != null) bones[i].localRotation = standRotations[i];
        }

        for (int h = 0; h < hipsTransforms.Length; h++)
        {
            if (hipsTransforms[h] != null) hipsTransforms[h].localPosition = standHipsPositions[h];
        }
    }

    private static Transform FindBone(Transform root, string boneName)
    {
        foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
        {
            if (string.Equals(candidate.name, boneName, StringComparison.OrdinalIgnoreCase)) return candidate;
        }

        return null;
    }

    private AnimationClip ResolveWalkClip()
    {
        return ResolveClip(walkClip, walkAssetPath, walkClipName, "ZombieWalk",
            ref walkClipResolved, ref cachedWalkClip, ref loggedMissingWalkClip);
    }

    private AnimationClip ResolveAttackClip()
    {
        return ResolveClip(attackClip, attackAssetPath, attackClipName, "ZombieAttack",
            ref attackClipResolved, ref cachedAttackClip, ref loggedMissingAttackClip);
    }

    /// <summary>
    /// Finds a clip: the explicitly assigned clip wins, then the editor path, then a
    /// Resources fallback for builds. The asset lookup result is cached because every zombie
    /// uses the same clips.
    /// </summary>
    private static AnimationClip ResolveClip(AnimationClip explicitClip, string assetPath, string clipName,
        string resourcesName, ref bool resolved, ref AnimationClip cached, ref bool loggedMissing)
    {
        if (explicitClip != null) return explicitClip;
        if (resolved) return cached;
        resolved = true;

#if UNITY_EDITOR
        // In the editor the clip is read straight from its FBX, so no inspector wiring is needed.
        if (!string.IsNullOrEmpty(assetPath))
        {
            AnimationClip fallback = null;

            foreach (UnityEngine.Object asset in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(assetPath))
            {
                if (!(asset is AnimationClip candidate) || candidate.name.StartsWith("__")) continue;

                if (candidate.name == clipName)
                {
                    cached = candidate;
                    return cached;
                }

                // Any other clip in the file (each FBX has one take) still beats no animation.
                if (fallback == null) fallback = candidate;
            }

            if (fallback != null)
            {
                cached = fallback;
                return cached;
            }
        }
#endif
        // Build fallback: a clip placed in Resources under the take name.
        cached = Resources.Load<AnimationClip>(resourcesName);

        if (cached == null && !loggedMissing)
        {
            loggedMissing = true;
            Debug.LogWarning("[Zombie] Clip '" + clipName + "' not found. Assign it on ZombieWalkAnimator, " +
                             "or check asset path: " + assetPath);
        }

        return cached;
    }
}