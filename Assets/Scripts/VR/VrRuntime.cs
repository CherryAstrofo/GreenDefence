using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

/// <summary>
/// Watches for VR becoming active and turns the desktop player into a tracked
/// VR player without touching the scene file:
///
///   1. Camera: wraps the main camera under a "VR Head Offset" child of the
///      player, asks the XR runtime for Floor tracking (falling back to a fixed
///      1.6 m lift when only Device/eye-level tracking exists) and adds the
///      Input System's TrackedPoseDriver, bound to the headset pose
///      (&lt;XRHMD&gt;/centerEyePosition and centerEyeRotation). The camera was
///      re-parented by FirstPersonController already; this only inserts one
///      small pivot between the player and the camera.
///   2. Player body: switches PlayerBody to ShadowOnly. In first person the body
///      was drawn with a collapsed head; in VR the player's real head is inside
///      the mesh, so only the shadow stays on the ground.
///   3. HUD: adds VrHudAdapter to the camera, which moves every
///      ScreenSpaceOverlay canvas to World Space in front of the eyes.
///
/// Detection is polled in Update instead of relying on Awake order, because the
/// XR Device Simulator creates its simulated HMD a moment after the scene has
/// loaded. Waiting one or two frames means the simulator is picked up too. When
/// no headset and no simulator are present nothing here runs and the game stays
/// exactly the original keyboard + mouse build.
/// </summary>
public class VrRuntime : MonoBehaviour
{
    private const float DefaultEyeHeight = 1.6f;
    private const float VrNearClip = 0.05f;

    private Camera appliedCamera;
    private bool applied;

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        applied = false;
        appliedCamera = null;
    }

    private void Update()
    {
        if (!VrMode.Active) return;

        Camera cam = Camera.main;
        if (cam == null) return;
        if (applied && appliedCamera == cam) return;

        Apply(cam);
    }

    private void Apply(Camera cam)
    {
        applied = true;
        appliedCamera = cam;

        PrepareCamera(cam);
        HideFirstPersonBody();
        AttachHudAdapter(cam);

        Debug.Log("[VR] Headset runtime ready. " + VrMode.Describe());
    }

    // ------------------------------------------------------------------- camera

    private void PrepareCamera(Camera cam)
    {
        cam.nearClipPlane = Mathf.Min(cam.nearClipPlane, VrNearClip);

        Transform camTransform = cam.transform;

        // Floor tracking puts the tracking origin on the floor under the headset,
        // so the head pose already contains the player's real height. If the
        // runtime only offers eye-level (Device) tracking, the pose sits around
        // y = 0 and the camera needs a fixed lift instead.
        float baseHeight = 0f;
        var subsystems = new List<XRInputSubsystem>();
        SubsystemManager.GetSubsystems(subsystems);

        foreach (XRInputSubsystem subsystem in subsystems)
        {
            if (subsystem == null) continue;

            subsystem.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
            TrackingOriginModeFlags mode = subsystem.GetTrackingOriginMode();

            if ((mode & TrackingOriginModeFlags.Floor) == 0
                && (mode & TrackingOriginModeFlags.Device) != 0)
            {
                baseHeight = DefaultEyeHeight;
            }
        }

        Transform parent = camTransform.parent;
        if (parent != null && parent.GetComponent<FirstPersonController>() != null)
        {
            Transform offset = parent.Find("VR Head Offset");
            if (offset == null)
            {
                GameObject host = new GameObject("VR Head Offset");
                offset = host.transform;
                offset.SetParent(parent, false);
            }

            offset.localPosition = new Vector3(0f, baseHeight, 0f);
            offset.localRotation = Quaternion.identity;
            offset.localScale = Vector3.one;

            if (camTransform.parent != offset)
            {
                camTransform.SetParent(offset, false);
            }

            camTransform.localPosition = Vector3.zero;
            camTransform.localRotation = Quaternion.identity;
        }

        TrackedPoseDriver pose = cam.GetComponent<TrackedPoseDriver>();
        if (pose == null) pose = cam.gameObject.AddComponent<TrackedPoseDriver>();

        pose.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
        pose.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
        pose.positionInput = new InputActionProperty(
            new InputAction("VR HMD Position", InputActionType.Value, "<XRHMD>/centerEyePosition"));
        pose.rotationInput = new InputActionProperty(
            new InputAction("VR HMD Rotation", InputActionType.Value, "<XRHMD>/centerEyeRotation"));
    }

    // --------------------------------------------------------------- player body

    private void HideFirstPersonBody()
    {
        PlayerBody[] bodies = FindObjectsByType<PlayerBody>(FindObjectsInactive.Include);
        foreach (PlayerBody body in bodies)
        {
            if (body == null) continue;
            body.SetMode(PlayerBody.BodyMode.ShadowOnly);
        }
    }

    // ---------------------------------------------------------------------- HUD

    private void AttachHudAdapter(Camera cam)
    {
        VrHudAdapter adapter = cam.GetComponent<VrHudAdapter>();
        if (adapter == null) adapter = cam.gameObject.AddComponent<VrHudAdapter>();

        adapter.Scan();
    }
}