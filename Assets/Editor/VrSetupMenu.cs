#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

/// <summary>
/// Unity menu helpers that prepare GreenDefence for a VR headset.
///
/// None of this is required to play the flat-screen game. The runtime scripts in
/// Assets/Scripts/VR activate on their own the moment a headset is connected (or
/// the XR Device Simulator is running); this menu only installs the packages
/// that provide the OpenXR runtime and prints a readiness check.
/// </summary>
public static class VrSetupMenu
{
    private const string ManifestPath = "Packages/manifest.json";
    private const string OpenXrSettingsAsset = "Assets/XR/Settings/OpenXR Package Settings.asset";
    private const string XrGeneralSettingsAsset = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";

    private static readonly string[] XrPackages =
    {
        "com.unity.xr.management",
        "com.unity.xr.openxr",
        "com.unity.xr.interaction.toolkit"
    };

    private static AddAndRemoveRequest installRequest;
    private static bool installPending;

    // ------------------------------------------------------------------ 1. install

    [MenuItem("CS423/VR/1. Install XR Packages (OpenXR)", priority = 100)]
    public static void InstallXrPackages()
    {
        if (installPending)
        {
            Debug.Log("[VR Setup] Package installation is already running...");
            return;
        }

        if (IsPackageInstalled("com.unity.xr.management")
            && IsPackageInstalled("com.unity.xr.openxr")
            && IsPackageInstalled("com.unity.xr.interaction.toolkit"))
        {
            Debug.Log("[VR Setup] XR packages are already installed. Use 'CS423/VR/2. VR Readiness Check'.");
            return;
        }

        Debug.Log("[VR Setup] Installing " + string.Join(", ", XrPackages) + " ...");
        installRequest = Client.AddAndRemove(XrPackages, null);
        installPending = true;

        EditorApplication.update -= PollInstall;
        EditorApplication.update += PollInstall;
    }

    private static void PollInstall()
    {
        if (installRequest == null) return;
        if (!installRequest.IsCompleted) return;

        EditorApplication.update -= PollInstall;
        installPending = false;

        if (installRequest.Status == StatusCode.Success)
        {
            Debug.Log("[VR Setup] XR packages installed. Next: Edit > Project Settings > XR Plug-in Management, " +
                      "enable 'OpenXR' under the Windows tab, then add an interaction profile " +
                      "(Oculus Touch / Valve Index / etc.) under OpenXR settings.");
        }
        else
        {
            Debug.LogError("[VR Setup] Package installation failed: " + installRequest.Error.message);
        }

        installRequest = null;
        AssetDatabase.Refresh();
    }

    // ----------------------------------------------------------- 1b. enable loader

    [MenuItem("CS423/VR/2. Enable OpenXR Loader (Windows)", priority = 101)]
    public static void EnableOpenXrForWindows()
    {
        if (!IsPackageInstalled("com.unity.xr.management") || !IsPackageInstalled("com.unity.xr.openxr"))
        {
            Debug.LogWarning("[VR Setup] Install the XR packages first (CS423/VR/1).");
            return;
        }

        // XRGeneralSettingsPerBuildTarget.GetOrCreate() is internal; invoke it by reflection
        // so the settings asset is created the same way the Project Settings UI does.
        MethodInfo getOrCreate = typeof(XRGeneralSettingsPerBuildTarget).GetMethod(
            "GetOrCreate", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        XRGeneralSettingsPerBuildTarget perTarget =
            getOrCreate != null ? getOrCreate.Invoke(null, null) as XRGeneralSettingsPerBuildTarget : null;

        if (perTarget == null)
        {
            Debug.LogError("[VR Setup] Could not open XRGeneralSettingsPerBuildTarget. " +
                           "Use Edit > Project Settings > XR Plug-in Management > OpenXR instead.");
            return;
        }

        BuildTargetGroup group = BuildTargetGroup.Standalone;

        if (!perTarget.HasSettingsForBuildTarget(group))
        {
            perTarget.CreateDefaultSettingsForBuildTarget(group);
        }

        if (!perTarget.HasManagerSettingsForBuildTarget(group))
        {
            perTarget.CreateDefaultManagerSettingsForBuildTarget(group);
        }

        XRManagerSettings manager = perTarget.ManagerSettingsForBuildTarget(group);
        if (manager == null)
        {
            Debug.LogError("[VR Setup] XRManagerSettings for Windows could not be created.");
            return;
        }

        string loaderName = typeof(OpenXRLoader).FullName;
        bool assigned = XRPackageMetadataStore.AssignLoader(manager, loaderName, group);

        // Make sure the XR loader starts together with the player (the checkboxes
        // "Initialize XR on Startup" in XR Plug-in Management).
        manager.automaticLoading = true;
        manager.automaticRunning = true;
        EditorUtility.SetDirty(manager);

        XRGeneralSettings general = perTarget.SettingsForBuildTarget(group);
        if (general != null)
        {
            general.InitManagerOnStart = true;
            EditorUtility.SetDirty(general);
        }

        EditorUtility.SetDirty(perTarget);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[VR Setup] OpenXR loader assigned for Windows: " + assigned
                  + ". Settings asset: " + AssetDatabase.GetAssetPath(perTarget)
                  + ". Interaction profiles (Oculus Touch etc.) are added under "
                  + "Edit > Project Settings > XR Plug-in Management > OpenXR.");
    }

    // -------------------------------------------------------------- 2. diagnostics

    [MenuItem("CS423/VR/3. VR Readiness Check", priority = 102)]
    public static void PrintReadinessCheck()
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("[VR Setup] ===== GreenDefence VR readiness check =====");

        // Packages
        sb.AppendLine("-- Packages (Packages/manifest.json) --");
        bool hasManagement = IsPackageInstalled("com.unity.xr.management");
        bool hasOpenXr = IsPackageInstalled("com.unity.xr.openxr");
        bool hasXri = IsPackageInstalled("com.unity.xr.interaction.toolkit");
        sb.AppendLine("  XR Plug-in Management : " + (hasManagement ? "OK" : "MISSING  (run CS423/VR/1)"));
        sb.AppendLine("  OpenXR                : " + (hasOpenXr ? "OK" : "MISSING  (run CS423/VR/1)"));
        sb.AppendLine("  XR Interaction Toolkit: " + (hasXri ? "OK (optional, needed for XR Device Simulator)"
                                                       : "not installed (optional)"));

        // XR assets created by the XR Plug-in Management UI
        sb.AppendLine("-- XR project settings --");
        sb.AppendLine("  XRGeneralSettings asset : " + (File.Exists(XrGeneralSettingsAsset) ? "OK" : "not found yet"));
        sb.AppendLine("  OpenXR settings asset   : " + (File.Exists(OpenXrSettingsAsset) ? "OK" : "not found yet"));
        if (hasOpenXr)
        {
            bool loaderAssigned = XRPackageMetadataStore.IsLoaderAssigned(
                typeof(OpenXRLoader).FullName, BuildTargetGroup.Standalone);
            sb.AppendLine("  OpenXR loader (Windows): " + (loaderAssigned
                ? "OK"
                : "not enabled  (run CS423/VR/2, or tick OpenXR in Project Settings > XR Plug-in Management)"));
            XRGeneralSettings general = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(
                BuildTargetGroup.Standalone);
            if (general != null)
            {
                sb.AppendLine("  InitManagerOnStart     : " + general.InitManagerOnStart
                              + ", automaticLoading=" + (general.Manager != null && general.Manager.automaticLoading)
                              + ", automaticRunning=" + (general.Manager != null && general.Manager.automaticRunning));
            }
        }

        // Runtime state (only meaningful in Play mode or a build)
        sb.AppendLine("-- Runtime --");
        sb.AppendLine("  " + VrMode.Describe());
        sb.AppendLine("  Application.isPlaying : " + Application.isPlaying);

        if (Application.isPlaying)
        {
            Canvas[] canvases = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include);
            int overlay = 0;
            int world = 0;
            foreach (Canvas canvas in canvases)
            {
                if (canvas == null) continue;
                if (canvas.renderMode == RenderMode.ScreenSpaceOverlay) overlay++;
                else if (canvas.renderMode == RenderMode.WorldSpace) world++;
            }

            sb.AppendLine("  Canvases: " + overlay + " still ScreenSpaceOverlay, " + world + " WorldSpace");
            sb.AppendLine("  (in VR mode every HUD canvas should end up WorldSpace; overlay ones are invisible in a headset)");
        }
        else
        {
            sb.AppendLine("  Enter Play mode to check HUD canvas conversion and VrMode.Active.");
        }

        // Checklist
        sb.AppendLine("-- Checklist for a real headset --");
        sb.AppendLine("  1. CS423/VR/1 installed the three XR packages.");
        sb.AppendLine("  2. Edit > Project Settings > XR Plug-in Management > enable OpenXR (Windows tab).");
        sb.AppendLine("  3. OpenXR > Interaction Profiles: add the controller profile of your headset (e.g. Oculus Touch).");
        sb.AppendLine("  4. PC VR: install the headset's OpenXR runtime (Meta Quest Link / SteamVR / PICO).");
        sb.AppendLine("  5. Standalone Quest: switch platform to Android, enable OpenXR, add the Quest feature group.");
        sb.AppendLine("  6. Press Play with the headset connected; the console should log '[VR] Headset runtime ready'.");

        Debug.Log(sb.ToString());
    }

    // ------------------------------------------------------------------- 3. guide

    [MenuItem("CS423/VR/4. Open VR Setup Guide", priority = 103)]
    public static void OpenGuide()
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string guide = Path.Combine(projectRoot, "VR_Setup_Guide.md");
        if (File.Exists(guide)) EditorUtility.OpenWithDefaultApp(guide);
        else Debug.LogWarning("[VR Setup] Guide not found: " + guide);
    }

    // ------------------------------------------------------------------- helpers

    private static bool IsPackageInstalled(string packageName)
    {
        if (!File.Exists(ManifestPath)) return false;
        string manifest = File.ReadAllText(ManifestPath);
        return manifest.Contains("\"" + packageName + "\"");
    }
}
#endif