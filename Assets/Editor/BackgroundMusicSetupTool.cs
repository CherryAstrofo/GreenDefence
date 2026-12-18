#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click setup for the looping background music.
///
/// It does two things:
///   1. fixes the import settings of Assets/Audio/GrassWalk.mp3 so the track is kept
///      compressed in memory and loops without a gap (Vorbis, preload on);
///   2. creates a "Background Music" object in the open scene, adds an AudioSource in
///      2D / loop mode plus the <see cref="BackgroundMusic"/> component, and assigns the clip.
///
/// The setup runs automatically once per editor session, and can be re-applied any time from
/// "CS423/音频/设置背景音乐". It is idempotent: an existing object is reused, never duplicated.
/// </summary>
[InitializeOnLoad]
internal static class BackgroundMusicSetupTool
{
    private const string ClipPath = "Assets/Audio/GrassWalk.mp3";
    private const string HostName = "Background Music";
    private const string SessionKey = "CS423.BgmSetup.";

    private static int retries;

    static BackgroundMusicSetupTool()
    {
        // Delay one tick: on a domain reload the asset database may still be importing.
        EditorApplication.delayCall += AutoApply;
    }

    private static void AutoApply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (BuildPipeline.isBuildingPlayer) return;

        // The clip import must be finished before the scene can reference it: retry next tick.
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            if (retries++ < 120) EditorApplication.delayCall += AutoApply;
            return;
        }

        string key = SessionKey + Application.dataPath;
        if (SessionState.GetBool(key, false)) return;

        Apply();
        SessionState.SetBool(key, true);
    }

    [MenuItem("CS423/音频/设置背景音乐")]
    private static void ApplyFromMenu()
    {
        Apply();
    }

    private static void Apply()
    {
        ConfigureClip();

        AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(ClipPath);
        if (clip == null)
        {
            Debug.LogWarning($"[Audio] Clip not found at {ClipPath}.");
            return;
        }

        GameObject host = GameObject.Find(HostName);
        if (host == null)
        {
            host = new GameObject(HostName);
            Undo.RegisterCreatedObjectUndo(host, "Create Background Music");
        }

        AudioSource source = host.GetComponent<AudioSource>();
        if (source == null)
        {
            source = Undo.AddComponent<AudioSource>(host);
        }

        Undo.RecordObject(source, "Configure Background Music");
        source.playOnAwake = false;
        source.loop = true;
        source.spatialBlend = 0f;   // Pure 2D: no distance attenuation for the music.
        source.volume = 0.5f;
        EditorUtility.SetDirty(source);

        BackgroundMusic music = host.GetComponent<BackgroundMusic>();
        if (music == null)
        {
            music = Undo.AddComponent<BackgroundMusic>(host);
        }

        SerializedObject serialized = new SerializedObject(music);
        SerializedProperty clipProperty = serialized.FindProperty("clip");
        if (clipProperty != null)
        {
            clipProperty.objectReferenceValue = clip;
            serialized.ApplyModifiedProperties();
        }

        EditorUtility.SetDirty(music);
        EditorSceneManager.MarkSceneDirty(host.scene);

        Debug.Log($"[Audio] Background music ready in scene \"{host.scene.name}\". Save the scene (Ctrl+S) to keep it.");
    }

    /// <summary>
    /// Compressed in memory + Vorbis is the right trade-off for a looping track: the loop point
    /// stays seamless (unlike streaming) and the clip does not decode to raw PCM at load time.
    /// </summary>
    private static void ConfigureClip()
    {
        AudioImporter importer = AssetImporter.GetAtPath(ClipPath) as AudioImporter;
        if (importer == null) return;

        AudioImporterSampleSettings settings = importer.defaultSampleSettings;
        settings.loadType = AudioClipLoadType.CompressedInMemory;
        settings.compressionFormat = AudioCompressionFormat.Vorbis;
        settings.quality = 0.7f;
        settings.preloadAudioData = true;

        importer.defaultSampleSettings = settings;
        importer.forceToMono = false;
        importer.loadInBackground = false;
        importer.SaveAndReimport();
    }
}
#endif
