using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;

/// <summary>
/// Single source of truth for "are we running in VR right now?".
///
/// True when any of these holds:
///   1. a headset is active through XR Plug-in Management / OpenXR
///      (XRSettings.isDeviceActive), or
///   2. an XR HMD device exists in the Input System. This also covers the
///      XR Device Simulator from the XR Interaction Toolkit, which spawns a
///      simulated HMD (a subclass of XRHMD) while the editor is in Play mode, or
///   3. the player was started with the "-vr-force" command line flag
///      (handy for checking the VR code path on a flat screen).
///
/// Everything VR-specific in the game (camera tracking, input, HUD, player
/// body visibility) is gated on <see cref="Active"/>, so the same build still
/// runs as the original keyboard + mouse game whenever no headset is present.
/// </summary>
public static class VrMode
{
    private const string ForceArgument = "-vr-force";

    private static bool initialized;
    private static bool xrHmdDevicePresent;

    /// <summary>Manual override, mostly for tests and for the editor menu.</summary>
    public static bool ForceEnabled { get; set; }

    /// <summary>True while an XR device is active or simulated.</summary>
    public static bool Active
    {
        get
        {
            if (ForceEnabled) return true;
            if (IsHeadsetRunning()) return true;
            EnsureInitialized();
            return xrHmdDevicePresent;
        }
    }

    /// <summary>True only when a real/simulated XR runtime reports an active display device.</summary>
    public static bool IsHeadsetRunning()
    {
        string deviceName = XRSettings.loadedDeviceName;
        return XRSettings.isDeviceActive
               && !string.IsNullOrEmpty(deviceName)
               && !string.Equals(deviceName, "None", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Human readable state for logs and the readiness menu.</summary>
    public static string Describe()
    {
        return "VrMode.Active=" + Active
               + ", ForceEnabled=" + ForceEnabled
               + ", XRSettings.isDeviceActive=" + XRSettings.isDeviceActive
               + ", loadedDevice='" + (XRSettings.loadedDeviceName ?? string.Empty) + "'"
               + ", XRHMD device present=" + xrHmdDevicePresent;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        initialized = false;
        xrHmdDevicePresent = false;
        ForceEnabled = false;

        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], ForceArgument, StringComparison.OrdinalIgnoreCase))
            {
                ForceEnabled = true;
                break;
            }
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        EnsureInitialized();
    }

    private static void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;

        InputSystem.onDeviceChange -= HandleDeviceChange;
        InputSystem.onDeviceChange += HandleDeviceChange;
        ScanDevices();
    }

    private static void HandleDeviceChange(UnityEngine.InputSystem.InputDevice device, InputDeviceChange change)
    {
        ScanDevices();
    }

    private static void ScanDevices()
    {
        bool found = false;
        var devices = InputSystem.devices;

        for (int i = 0; i < devices.Count; i++)
        {
            UnityEngine.InputSystem.InputDevice device = devices[i];
            if (device == null || !device.added) continue;

            // XRHMD is the base class of real OpenXR headsets and of the
            // XRSimulatedHMD created by the XR Device Simulator.
            if (device is XRHMD)
            {
                found = true;
                break;
            }
        }

        xrHmdDevicePresent = found;
    }
}