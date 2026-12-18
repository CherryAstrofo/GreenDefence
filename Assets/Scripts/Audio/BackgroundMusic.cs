using UnityEngine;

/// <summary>
/// Looping background music for the whole session.
///
/// The component owns one 2D <see cref="AudioSource"/> and keeps it in loop mode, so a
/// single clip (GrassWalk) plays continuously behind the gameplay.
///
/// Design notes:
///   - The source is forced to 2D (spatialBlend 0). A 3D source would fade with the
///     distance between the player and the music object, which is not what a BGM wants.
///   - <see cref="persistAcrossScenes"/> keeps the music alive when the scene is reloaded
///     (the game-over flow does that), so the track does not restart from the beginning.
///   - The duplicate check in Awake is the counterpart of that flag: the reloaded scene
///     spawns a second copy, which destroys itself before it can play a second voice.
///   - Looping is done by the AudioSource itself (loop = true); no Update polling and no
///     clip-length bookkeeping is needed.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
[DefaultExecutionOrder(-50)]
public class BackgroundMusic : MonoBehaviour
{
    [Header("Clip")]
    [Tooltip("Music that loops for the whole session. Assigned in the scene.")]
    [SerializeField] private AudioClip clip = null;

    [Header("Playback")]
    [Tooltip("Background volume. Keep it below the gameplay sounds.")]
    [Range(0f, 1f)]
    [SerializeField] private float volume = 0.5f;

    [Tooltip("Start the music automatically when the scene loads.")]
    [SerializeField] private bool playOnStart = true;

    [Tooltip("Survive scene reloads, so the track keeps playing instead of restarting.")]
    [SerializeField] private bool persistAcrossScenes = true;

    private static BackgroundMusic instance;
    private AudioSource source;

    private void Awake()
    {
        // A reloaded scene creates a second copy. Keep the first one and drop this one,
        // so the music never restarts and never plays twice at the same time.
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;

        if (persistAcrossScenes)
        {
            DontDestroyOnLoad(gameObject);
        }

        source = GetComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = true;
        source.spatialBlend = 0f;
        source.volume = volume;
        source.clip = clip;
    }

    private void Start()
    {
        if (playOnStart)
        {
            Play();
        }
    }

    /// <summary>Starts (or resumes) the loop. Does nothing while it is already playing.</summary>
    public void Play()
    {
        if (source == null)
        {
            source = GetComponent<AudioSource>();
        }

        if (source.clip == null)
        {
            Debug.LogWarning("[Audio] BackgroundMusic has no clip assigned.", this);
            return;
        }

        if (!source.isPlaying)
        {
            source.Play();
        }
    }

    /// <summary>Stops the loop; the next Play() starts again from the beginning.</summary>
    public void Stop()
    {
        if (source != null)
        {
            source.Stop();
        }
    }

    /// <summary>Changes the volume at run time (0 = silent, 1 = full).</summary>
    public void SetVolume(float value)
    {
        volume = Mathf.Clamp01(value);

        if (source != null)
        {
            source.volume = volume;
        }
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }
    }
}
