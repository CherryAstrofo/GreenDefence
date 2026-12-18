#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click setup for the sunlight pick-up sound.
///
/// The sunlight prefab is a plain model wrapper, so until now the <see cref="SunlightPickup"/>
/// component only ever existed at run time and there was nowhere to assign a clip. This tool
/// adds the component (plus its trigger) to the prefab asset once and assigns
/// Assets/Audio/pick_up_sunlight.mp3 as the pick-up sound.
///
/// It runs automatically once per editor session, and can be re-applied any time from
/// "CS423/音频/设置阳光拾取音效". Idempotent: an already wired prefab is left untouched.
/// </summary>
[InitializeOnLoad]
internal static class SunlightPickupSetupTool
{
    private const string PrefabPath = "Assets/Prefabs/sunlight.prefab";
    private const string SfxPath = "Assets/Audio/pick_up_sunlight.mp3";
    private const string SessionKey = "CS423.SunlightPickupSetup.";

    private static int retries;

    static SunlightPickupSetupTool()
    {
        // Delay one tick: on a domain reload the asset database may still be importing.
        EditorApplication.delayCall += AutoApply;
    }

    private static void AutoApply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (BuildPipeline.isBuildingPlayer) return;

        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            if (retries++ < 120) EditorApplication.delayCall += AutoApply;
            return;
        }

        string key = SessionKey + Application.dataPath;
        if (SessionState.GetBool(key, false)) return;

        if (Apply()) SessionState.SetBool(key, true);
    }

    [MenuItem("CS423/音频/设置阳光拾取音效")]
    private static void ApplyFromMenu()
    {
        Apply();
    }

    private static bool Apply()
    {
        AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(SfxPath);
        if (clip == null)
        {
            Debug.LogWarning("[Sunlight] Pick-up clip not found at " + SfxPath + ".");
            return false;
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogWarning("[Sunlight] Prefab not found at " + PrefabPath + ".");
            return false;
        }

        // Already wired? Leave the asset alone, so nothing is rewritten every session.
        SunlightPickup existing = prefab.GetComponent<SunlightPickup>();
        if (existing != null && IsWired(existing, clip)) return true;

        // Editing the asset is not allowed while it is open in Prefab Mode.
        PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
        if (stage != null && stage.assetPath == PrefabPath)
        {
            Debug.LogWarning("[Sunlight] Close the prefab in Prefab Mode, then run " +
                             "\"CS423/音频/设置阳光拾取音效\".");
            return false;
        }

        ConfigureClip();

        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        bool saved = false;

        try
        {
            SunlightPickup pickup = root.GetComponent<SunlightPickup>();
            if (pickup == null)
            {
                // RequireComponent pulls the SphereCollider in with it.
                pickup = root.AddComponent<SunlightPickup>();
            }

            SphereCollider trigger = root.GetComponent<SphereCollider>();
            if (trigger != null)
            {
                trigger.isTrigger = true;
                // Zero tells SunlightPickup.Start to fit the sphere to the model bounds.
                trigger.radius = 0f;
            }

            SerializedObject serialized = new SerializedObject(pickup);
            SerializedProperty sound = serialized.FindProperty("pickupSound");
            if (sound != null)
            {
                sound.objectReferenceValue = clip;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            saved = true;
        }
        catch (System.Exception exception)
        {
            Debug.LogError("[Sunlight] Could not wire the pick-up sound: " + exception.Message);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        if (saved)
        {
            AssetDatabase.SaveAssets();
            Debug.Log("[Sunlight] pick_up_sunlight is assigned on " + PrefabPath + ".");
        }

        return saved;
    }

    private static bool IsWired(SunlightPickup pickup, AudioClip clip)
    {
        SerializedObject serialized = new SerializedObject(pickup);
        SerializedProperty sound = serialized.FindProperty("pickupSound");
        return sound != null && sound.objectReferenceValue == clip;
    }

    /// <summary>
    /// Short effects should be decoded when the clip loads: DecompressOnLoad avoids the
    /// small decode hitch that CompressedInMemory can add to the first pick-up.
    /// </summary>
    private static void ConfigureClip()
    {
        AudioImporter importer = AssetImporter.GetAtPath(SfxPath) as AudioImporter;
        if (importer == null) return;

        AudioImporterSampleSettings settings = importer.defaultSampleSettings;
        if (settings.loadType == AudioClipLoadType.DecompressOnLoad && settings.preloadAudioData)
        {
            return;
        }

        settings.loadType = AudioClipLoadType.DecompressOnLoad;
        settings.preloadAudioData = true;

        importer.defaultSampleSettings = settings;
        importer.SaveAndReimport();
    }
}
#endif
