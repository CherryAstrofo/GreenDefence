using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Global clock and huge-wave scheduler that the two zombie spawners share.
///
/// Design notes:
///   - One instance only, created on demand just like <see cref="GameState"/>, so adding it
///     to the scene is optional. If the scene already carries one, that one is used.
///   - The director never spawns anything itself. It owns time, decides when a huge wave
///     begins, warns the player through <see cref="WaveAnnouncementUI"/> and then raises
///     <see cref="HugeWaveStarted"/>; each spawner reacts with its own row layout.
///   - Reading <see cref="ElapsedSeconds"/> from several spawners keeps the escalation of
///     lawn and roof perfectly in step, because nobody keeps a private stopwatch.
/// </summary>
[DefaultExecutionOrder(-40)]
[AddComponentMenu("CS423/僵尸/僵尸波次调度 ZombieWaveDirector")]
public class ZombieWaveDirector : MonoBehaviour
{
    [Header("Clock")]
    [Tooltip("Grace period before the wave clock starts, in seconds.")]
    [SerializeField] private float startDelay = 0f;

    [Header("Debug")]
    [Tooltip("Log every huge wave with its announce / surge times. Handy while tuning.")]
    [SerializeField] private bool verboseLogging = true;

    private static ZombieWaveDirector instance;

    private float clockZero;
    private int nextHugeWaveIndex;

    /// <summary>Single access point. Creates a hidden host object when the scene has none.</summary>
    public static ZombieWaveDirector Instance
    {
        get
        {
            if (instance != null) return instance;

            instance = FindAnyObjectByType<ZombieWaveDirector>();

            if (instance == null)
            {
                GameObject host = new GameObject("Zombie Wave Director");
                instance = host.AddComponent<ZombieWaveDirector>();
            }

            return instance;
        }
    }

    /// <summary>Seconds of play since the clock started, never negative.</summary>
    public float ElapsedSeconds => Mathf.Max(0f, Time.time - clockZero - startDelay);

    /// <summary>Raised on the frame a huge wave actually starts. Argument is the wave index.</summary>
    public event Action<int> HugeWaveStarted;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            // Keep the first director; a duplicate would restart the schedule.
            Debug.LogWarning("[ZombieWaveDirector] Duplicate director found, disabling the extra one.", this);
            enabled = false;
            return;
        }

        instance = this;
        clockZero = Time.time;
        nextHugeWaveIndex = 0;
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void Update()
    {
        // Catch up on any huge wave whose warning window opened while a frame ran long.
        // The guard keeps a pathological frame from queueing the whole schedule at once.
        int started = 0;

        while (started < 3 &&
               ZombieWaveProfile.GetHugeWaveTime(nextHugeWaveIndex)
               - ZombieWaveProfile.HugeWaveWarningLead <= ElapsedSeconds)
        {
            int waveIndex = nextHugeWaveIndex;
            nextHugeWaveIndex++;
            started++;

            StartCoroutine(RunHugeWave(waveIndex));
        }
    }

    /// <summary>
    /// Shows the banner immediately, waits for the scheduled start time, then tells the
    /// spawners to surge. Waiting on the clock every frame (instead of one long
    /// WaitForSeconds) keeps the surge aligned with the schedule even if time scale changes.
    /// </summary>
    private IEnumerator RunHugeWave(int waveIndex)
    {
        float surgeTime = ZombieWaveProfile.GetHugeWaveTime(waveIndex);

        WaveAnnouncementUI.AnnounceHugeWave(waveIndex + 1);

        if (verboseLogging)
        {
            Debug.Log("[ZombieWaveDirector] Huge wave " + (waveIndex + 1)
                      + " announced at " + ZombieWaveProfile.FormatClock(ElapsedSeconds)
                      + ", surge at " + ZombieWaveProfile.FormatClock(surgeTime) + ".");
        }

        while (ElapsedSeconds < surgeTime)
        {
            yield return null;
        }

        HugeWaveStarted?.Invoke(waveIndex);
    }

    /// <summary>Forces the next huge wave right now. Useful for testing the banner and surge.</summary>
    [ContextMenu("Trigger Huge Wave Now")]
    public void TriggerHugeWaveNow()
    {
        int waveIndex = nextHugeWaveIndex;
        nextHugeWaveIndex++;

        WaveAnnouncementUI.AnnounceHugeWave(waveIndex + 1);
        HugeWaveStarted?.Invoke(waveIndex);
    }
}
