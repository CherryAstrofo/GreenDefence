using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Drives a plant's bone animation clips (authored in Blender) on the prefab's existing skeleton.
///
/// Every plant shares a looping <c>Sway</c> idle clip. Special actions are one-shots
/// (<c>Shoot</c>, <c>Produce</c>, <c>Bite</c>); Chomper's bite hands over to a looping
/// <c>Chew</c> clip until the plant returns to idle. Clips are sampled on the plant root, so no
/// Animator component or controller is needed and the prefab's original model is left untouched.
///
/// Rest pose is snapshotted in Awake. Each frame the sampled pose is cross-faded from the last
/// displayed pose, so clip changes (sway -> action -> loop -> sway) never pop.
/// </summary>
[DefaultExecutionOrder(25)]
[DisallowMultipleComponent]
[AddComponentMenu("CS423/植物/植物骨骼动画 Plant Animator")]
public class PlantAnimator : MonoBehaviour
{
    [Header("Clips")]
    [Tooltip("FBX that holds the clips. In the editor the clips are read straight from it.")]
    [SerializeField] private string animAssetPath = "";

    [Tooltip("Looping idle sway take.")]
    [SerializeField] private string swayClipName = "Sway";

    [Tooltip("One-shot special action take (Shoot / Produce / Bite). Empty = no special action.")]
    [SerializeField] private string actionClipName = "";

    [Tooltip("Looping take entered when the action clip finishes (Chomper: Chew). Empty = back to Sway.")]
    [SerializeField] private string loopClipName = "";

    [Tooltip("Optional explicit clips for builds. Assign these or place clips in Resources under the same names.")]
    [SerializeField] private AnimationClip swayClip;
    [SerializeField] private AnimationClip actionClip;
    [SerializeField] private AnimationClip loopClip;

    [Header("Blending")]
    [Tooltip("Seconds used to cross-fade from the previous pose into the new clip.")]
    [SerializeField] private float blendTime = 0.15f;

    private enum Mode { Sway, Action, Loop }

    private Mode mode = Mode.Sway;
    private AnimationClip activeAction;
    private AnimationClip activeLoop;
    private float actionTimer;
    private float loopTimer;

    private bool ready;
    private Transform[] bones;
    private Quaternion[] currentRot;
    private Vector3[] currentPos;
    private Vector3[] currentScale;
    // Direct non-renderer children of the plant root (Chomper_ARM, PeaRig, the sunflower's locator
    // empties ...). Clip sampling writes FBX unit scale / axis rotation onto these nodes, so they
    // are kept at the prefab's own rest values.
    private Transform[] protectedRoots;
    private Quaternion[] protectedRot;
    private Vector3[] protectedPos;
    private Vector3[] protectedScale;

    // Skinned-mesh armature container (Chomper_ARM / Sunflower_ARM / Wallnut_ARM / PeaRig).
    private Transform armatureRoot;
    // Per clip: the GameObject to sample on. null = the plant root itself.
    private readonly Dictionary<AnimationClip, Transform> clipSampleRoots = new Dictionary<AnimationClip, Transform>();
    private float phaseOffset;
    private bool phaseSet;

    // Clip lookups are shared by every plant of the same kind.
    private static readonly Dictionary<string, AnimationClip> ClipCache = new Dictionary<string, AnimationClip>();
    private static readonly HashSet<string> MissingLogged = new HashSet<string>();

    private void Awake()
    {
        CaptureRestPose();
    }

    /// <summary>True when the plant has a sway clip (used by PlantIdle to step aside).</summary>
    public bool HasSwayClip => ResolveClip(swayClipName, swayClip) != null;

    /// <summary>Plays a one-shot action clip, then falls through to loopClipName (if any) or Sway.</summary>
    public bool PlayAction(string clipName = null)
    {
        string wanted = string.IsNullOrEmpty(clipName) ? actionClipName : clipName;
        if (string.IsNullOrEmpty(wanted)) return false;

        AnimationClip clip = ResolveClip(wanted, wanted == actionClipName ? actionClip : null);
        if (clip == null) return false;

        activeAction = clip;
        actionTimer = 0f;
        mode = Mode.Action;
        return true;
    }

    /// <summary>Switches to a looping clip (Chomper's Chew) until <see cref="PlaySway"/> is called.</summary>
    public bool PlayLoop(string clipName = null)
    {
        string wanted = string.IsNullOrEmpty(clipName) ? loopClipName : clipName;
        if (string.IsNullOrEmpty(wanted)) return false;

        AnimationClip clip = ResolveClip(wanted, wanted == loopClipName ? loopClip : null);
        if (clip == null) return false;

        activeLoop = clip;
        loopTimer = 0f;
        mode = Mode.Loop;
        return true;
    }

    /// <summary>Cross-fades back to the looping sway idle. Safe to call every frame.</summary>
    public void PlaySway()
    {
        if (mode != Mode.Sway) mode = Mode.Sway;
    }

    private void LateUpdate()
    {
        if (!ready || bones == null || bones.Length == 0) return;

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (!phaseSet)
        {
            // Computed on the first frame, after the placer has positioned the plant.
            phaseOffset = ComputePhase();
            phaseSet = true;
        }

        // Action finished -> hand over to the follow-up loop or back to sway.
        if (mode == Mode.Action)
        {
            actionTimer += dt;
            if (activeAction == null || actionTimer >= activeAction.length)
            {
                AnimationClip follow = ResolveClip(loopClipName, loopClip);
                if (follow != null)
                {
                    activeLoop = follow;
                    loopTimer = 0f;
                    mode = Mode.Loop;
                }
                else
                {
                    mode = Mode.Sway;
                }
            }
        }

        AnimationClip clip = null;
        float time = 0f;

        switch (mode)
        {
            case Mode.Action:
                clip = activeAction;
                time = Mathf.Clamp(actionTimer, 0f, clip != null ? clip.length : 0f);
                break;

            case Mode.Loop:
                if (activeLoop == null)
                {
                    mode = Mode.Sway;
                    break;
                }
                loopTimer += dt;
                clip = activeLoop;
                time = Mathf.Repeat(loopTimer, Mathf.Max(0.01f, clip.length));
                break;

            default:
                clip = ResolveClip(swayClipName, swayClip);
                if (clip != null)
                {
                    time = Mathf.Repeat(Time.time + phaseOffset, Mathf.Max(0.01f, clip.length));
                }
                break;
        }

        if (clip == null) return;

        // One sample drives the armature; curves for missing bones are ignored.
        Transform sampleRoot;
        if (!clipSampleRoots.TryGetValue(clip, out sampleRoot))
        {
            sampleRoot = DetectSampleRoot(clip);
            clipSampleRoots[clip] = sampleRoot;
        }
        clip.SampleAnimation(sampleRoot != null ? sampleRoot.gameObject : gameObject, time);

        // Put the armature containers back exactly as the prefab has them before blending bones.
        for (int i = 0; i < protectedRoots.Length; i++)
        {
            Transform root = protectedRoots[i];
            if (root == null) continue;
            root.localRotation = protectedRot[i];
            root.localPosition = protectedPos[i];
            root.localScale = protectedScale[i];
        }

        float alpha = blendTime <= 0.0001f ? 1f : Mathf.Clamp01(dt / blendTime);
        for (int i = 0; i < bones.Length; i++)
        {
            Transform bone = bones[i];
            if (bone == null) continue;

            Quaternion rot = Quaternion.Slerp(currentRot[i], bone.localRotation, alpha);
            Vector3 pos = Vector3.Lerp(currentPos[i], bone.localPosition, alpha);
            Vector3 scale = Vector3.Lerp(currentScale[i], bone.localScale, alpha);

            bone.localRotation = rot;
            bone.localPosition = pos;
            bone.localScale = scale;

            currentRot[i] = rot;
            currentPos[i] = pos;
            currentScale[i] = scale;
        }
    }

    // ------------------------------------------------------------------ pose snapshot

    private void CaptureRestPose()
    {
        armatureRoot = FindArmatureRoot();

        Transform[] all = GetComponentsInChildren<Transform>(true);
        List<Transform> list = new List<Transform>(all.Length);
        List<Quaternion> rots = new List<Quaternion>(all.Length);
        List<Vector3> pos = new List<Vector3>(all.Length);
        List<Vector3> scl = new List<Vector3>(all.Length);

        List<Transform> prot = new List<Transform>(2);
        List<Quaternion> protRot = new List<Quaternion>(2);
        List<Vector3> protPos = new List<Vector3>(2);
        List<Vector3> protScl = new List<Vector3>(2);

        for (int i = 0; i < all.Length; i++)
        {
            Transform t = all[i];
            if (t == transform) continue;

            // Direct non-renderer children are the FBX armature containers: leave them to the prefab.
            if (t.parent == transform && t.GetComponent<Renderer>() == null)
            {
                prot.Add(t);
                protRot.Add(t.localRotation);
                protPos.Add(t.localPosition);
                protScl.Add(t.localScale);
                continue;
            }

            list.Add(t);
            rots.Add(t.localRotation);
            pos.Add(t.localPosition);
            scl.Add(t.localScale);
        }

        protectedRoots = prot.ToArray();
        protectedRot = protRot.ToArray();
        protectedPos = protPos.ToArray();
        protectedScale = protScl.ToArray();

        bones = list.ToArray();
        currentRot = rots.ToArray();
        currentPos = pos.ToArray();
        currentScale = scl.ToArray();
        ready = true;
    }

    /// <summary>Armature container = the direct child of the plant root that owns the skinned bones.</summary>
    private Transform FindArmatureRoot()
    {
        SkinnedMeshRenderer[] renderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int r = 0; r < renderers.Length; r++)
        {
            Transform[] meshBones = renderers[r].bones;
            if (meshBones == null) continue;
            for (int b = 0; b < meshBones.Length; b++)
            {
                Transform bone = meshBones[b];
                if (bone == null || bone == transform) continue;
                while (bone.parent != null && bone.parent != transform) bone = bone.parent;
                if (bone.parent == transform && bone.GetComponent<Renderer>() == null) return bone;
            }
        }

        foreach (Transform child in transform)
        {
            if (child.GetComponent<Renderer>() == null && child.childCount > 0) return child;
        }
        return null;
    }

    /// <summary>
    /// Finds which GameObject a clip's curve paths are relative to. Skeleton-only exports
    /// (Chomper_Anim / Sunflower_Anim) bind relative to the armature node (their first segment is
    /// "" / "Reference"), while full-model exports (PeaShooter2 / Wallnut) bind relative to the
    /// plant root ("PeaRig/...", "Wallnut_ARM/..."). Trial-samples on the armature and checks
    /// whether any bone actually moved; restores every transform afterwards.
    /// </summary>
    private Transform DetectSampleRoot(AnimationClip clip)
    {
        if (armatureRoot == null || bones == null || bones.Length == 0) return null;

        int n = bones.Length;
        Quaternion[] saveRot = new Quaternion[n];
        Vector3[] savePos = new Vector3[n];
        Vector3[] saveScale = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            Transform b = bones[i];
            if (b == null) continue;
            saveRot[i] = b.localRotation;
            savePos[i] = b.localPosition;
            saveScale[i] = b.localScale;
        }

        int pn = protectedRoots.Length;
        Quaternion[] pRot = new Quaternion[pn];
        Vector3[] pPos = new Vector3[pn];
        Vector3[] pScale = new Vector3[pn];
        for (int i = 0; i < pn; i++)
        {
            Transform p = protectedRoots[i];
            pRot[i] = p.localRotation;
            pPos[i] = p.localPosition;
            pScale[i] = p.localScale;
        }
        Quaternion rootRot = transform.localRotation;
        Vector3 rootPos = transform.localPosition;
        Vector3 rootScale = transform.localScale;

        bool changed = false;
        try
        {
            clip.SampleAnimation(armatureRoot.gameObject, clip.length * 0.5f);
            for (int i = 0; i < n; i++)
            {
                Transform b = bones[i];
                if (b == null) continue;
                if (Quaternion.Angle(saveRot[i], b.localRotation) > 0.01f
                    || (savePos[i] - b.localPosition).sqrMagnitude > 1e-10f
                    || (saveScale[i] - b.localScale).sqrMagnitude > 1e-8f)
                {
                    changed = true;
                    break;
                }
            }
        }
        finally
        {
            for (int i = 0; i < n; i++)
            {
                Transform b = bones[i];
                if (b == null) continue;
                b.localRotation = saveRot[i];
                b.localPosition = savePos[i];
                b.localScale = saveScale[i];
            }
            for (int i = 0; i < pn; i++)
            {
                Transform p = protectedRoots[i];
                p.localRotation = pRot[i];
                p.localPosition = pPos[i];
                p.localScale = pScale[i];
            }
            transform.localRotation = rootRot;
            transform.localPosition = rootPos;
            transform.localScale = rootScale;
        }

        return changed ? armatureRoot : null;
    }

    // ------------------------------------------------------------------ clip lookup

    private AnimationClip ResolveClip(string clipName, AnimationClip serialized)
    {
        if (serialized != null) return serialized;
        if (string.IsNullOrEmpty(clipName)) return null;

        string key = animAssetPath + "|" + clipName;
        if (ClipCache.TryGetValue(key, out AnimationClip cached)) return cached;

        AnimationClip found = null;

#if UNITY_EDITOR
        if (!string.IsNullOrEmpty(animAssetPath))
        {
            AnimationClip fallback = null;
            int count = 0;
            UnityEngine.Object[] assets = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(animAssetPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (!(assets[i] is AnimationClip candidate)) continue;
                if (candidate.name.StartsWith("__")) continue;
                count++;
                if (fallback == null) fallback = candidate;

                // Blender may export takes as "<Armature>|TakeName"; accept both forms.
                if (string.Equals(candidate.name, clipName, StringComparison.OrdinalIgnoreCase)
                    || candidate.name.EndsWith("|" + clipName, StringComparison.OrdinalIgnoreCase))
                {
                    found = candidate;
                    break;
                }
            }

            if (found == null && fallback != null && count == 1)
            {
                // Single-clip files (e.g. only Sway): the take name does not matter.
                found = fallback;
            }
        }
#endif
        if (found == null)
        {
            found = Resources.Load<AnimationClip>(clipName);
        }

        if (found == null && MissingLogged.Add(key))
        {
            Debug.LogWarning("[Plant] Animation clip '" + clipName + "' not found in '" + animAssetPath +
                             "'. Check PlantAnimator on the prefab.", this);
        }

        ClipCache[key] = found;
        return found;
    }

    private float ComputePhase()
    {
        // Deterministic offset from the plant position so a row does not sway in lockstep.
        Vector3 position = transform.position;
        float hash = position.x * 12.9898f + position.z * 78.233f;
        return Mathf.Repeat(Mathf.Sin(hash) * 43758.5453f, 1f) * 10f;
    }
}