using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Ordered phases of the cycle. Used by <see cref="DayNightCycle.Phase"/> and the
/// <see cref="DayNightCycle.PhaseChanged"/> event so other systems (music, spawners,
/// UI) can react without polling the clock.
/// </summary>
public enum DayPhase
{
    Day = 0,
    Dusk = 1,
    Night = 2,
    Dawn = 3
}

/// <summary>Screen corner the ring clock anchors to.</summary>
public enum HudCorner
{
    TopRight = 0,
    TopLeft = 1,
    BottomLeft = 2,
    BottomRight = 3
}

/// <summary>
/// Everything needed to describe one moment of the cycle: the directional light,
/// the ambient probe, the procedural skybox and the fog.
/// Presets are authored in the inspector; this script only blends between them.
/// </summary>
[Serializable]
public struct LightingPreset
{
    [Header("Sun / Moon Light")]
    public Color lightColor;
    public float lightIntensity;
    [Range(0f, 1f)] public float shadowStrength;

    [Tooltip("Height of the light above the horizon, in degrees.")]
    public float elevation;

    [Tooltip("Yaw of the light, in degrees. Use it to put the moon on the opposite side of the sun.")]
    public float azimuth;

    [Tooltip("Angular size of the sun disk drawn by the procedural skybox.")]
    public float sunDiskSize;

    [Header("Ambient Light")]
    public Color ambientSky;
    public Color ambientEquator;
    public Color ambientGround;
    public float ambientIntensity;

    [Header("Skybox")]
    public Color skyTint;
    public Color groundTint;
    public float skyExposure;
    public float atmosphereThickness;

    [Header("Atmosphere")]
    public Color fogColor;
    public float reflectionIntensity;

    /// <summary>
    /// Blends two presets. Azimuth takes the short way around the circle, so a 350 -> 10
    /// blend rotates 20 degrees instead of 340.
    /// </summary>
    public static LightingPreset Blend(LightingPreset a, LightingPreset b, float t)
    {
        LightingPreset result;

        result.lightColor = Color.Lerp(a.lightColor, b.lightColor, t);
        result.lightIntensity = Mathf.Lerp(a.lightIntensity, b.lightIntensity, t);
        result.shadowStrength = Mathf.Lerp(a.shadowStrength, b.shadowStrength, t);
        result.elevation = Mathf.Lerp(a.elevation, b.elevation, t);
        result.azimuth = Mathf.LerpAngle(a.azimuth, b.azimuth, t);
        result.sunDiskSize = Mathf.Lerp(a.sunDiskSize, b.sunDiskSize, t);

        result.ambientSky = Color.Lerp(a.ambientSky, b.ambientSky, t);
        result.ambientEquator = Color.Lerp(a.ambientEquator, b.ambientEquator, t);
        result.ambientGround = Color.Lerp(a.ambientGround, b.ambientGround, t);
        result.ambientIntensity = Mathf.Lerp(a.ambientIntensity, b.ambientIntensity, t);

        result.skyTint = Color.Lerp(a.skyTint, b.skyTint, t);
        result.groundTint = Color.Lerp(a.groundTint, b.groundTint, t);
        result.skyExposure = Mathf.Lerp(a.skyExposure, b.skyExposure, t);
        result.atmosphereThickness = Mathf.Lerp(a.atmosphereThickness, b.atmosphereThickness, t);

        result.fogColor = Color.Lerp(a.fogColor, b.fogColor, t);
        result.reflectionIntensity = Mathf.Lerp(a.reflectionIntensity, b.reflectionIntensity, t);

        return result;
    }
}

/// <summary>
/// Drives a repeating "4 min day -> dusk -> 3.5 min night -> dawn -> day" cycle.
///
/// Design notes:
///   - Time is kept per scene in a single scalar. Every frame the clock is wrapped into
///     [0, cycleLength) and sampled on a small keyframe track, so a long frame can never
///     desync the lighting from the schedule.
///   - The track has seven keys: two plateaus (day, night) and three transitions
///     (dusk, nightfall, dawn). Blending happens between adjacent keys, which is what
///     makes the change gradual instead of a hard cut.
///   - Four channels move together: the directional light (rotation, color, intensity,
///     shadows), the ambient probe, the procedural skybox and the linear fog. Light alone
///     is not enough - a scene that is merely dimmer still reads as "day with the lights off".
///   - Ambient is switched to Trilight once and then driven by color, so the skybox can be
///     tinted every frame without forcing Unity to re-bake the environment probe.
///   - No scene setup required: if the component is missing it is created on demand and
///     re-created after a scene reload, matching how GameState and ZombieWaveDirector work.
/// </summary>
[DefaultExecutionOrder(-70)]
[AddComponentMenu("CS423/关卡/昼夜循环 Day-Night Cycle")]
public class DayNightCycle : MonoBehaviour
{
    private const string SkyboxSkyTint = "_SkyTint";
    private const string SkyboxGroundColor = "_GroundColor";
    private const string SkyboxExposure = "_Exposure";
    private const string SkyboxAtmosphere = "_AtmosphereThickness";
    private const string SkyboxSunSize = "_SunSize";
    private const string SkyboxSunDisk = "_SunDisk";

    private const float TwoPi = Mathf.PI * 2f;

    // ------------------------------------------------------------------ cycle timing

    [Header("Cycle Timing (seconds)")]
    [Tooltip("How long the world stays in full daylight before dusk begins.")]
    [SerializeField] private float dayDuration = 240f;       // 4:00

    [Tooltip("Length of the day -> dusk -> night transition.")]
    [SerializeField] private float duskDuration = 45f;

    [Tooltip("How long the world stays at night.")]
    [SerializeField] private float nightDuration = 210f;     // 3:30

    [Tooltip("Length of the night -> dawn -> day transition.")]
    [SerializeField] private float dawnDuration = 45f;

    [Header("Transition Shape")]
    [Tooltip("Where the golden-hour key sits inside the dusk transition (0 = start, 1 = end).")]
    [Range(0.1f, 0.9f)] [SerializeField] private float duskGoldenHourPosition = 0.42f;

    [Tooltip("Where the sunrise key sits inside the dawn transition (0 = start, 1 = end).")]
    [Range(0.1f, 0.9f)] [SerializeField] private float dawnSunrisePosition = 0.35f;

    [Tooltip("Degrees the sun sinks during the 4 minute day, so the plateau is not frozen.")]
    [SerializeField] private float dayElevationDrift = -7f;

    [Tooltip("Degrees the sun swings sideways during the day. Moves shadows slowly.")]
    [SerializeField] private float dayAzimuthDrift = -14f;

    [Tooltip("Degrees the moon sinks during the 3.5 minute night. Keeps the plateau alive.")]
    [SerializeField] private float nightElevationDrift = -9f;

    [Tooltip("Degrees the moon swings sideways during the night. Moves shadows slowly.")]
    [SerializeField] private float nightAzimuthDrift = 16f;

    [Header("Clock")]
    [Tooltip("Start the cycle at this second. 0 = daytime, 240 = dusk begins immediately.")]
    [SerializeField] private float startAtCycleTime = 0f;

    [SerializeField] private bool runOnStart = true;

    [Header("Fog")]
    [SerializeField] private bool useFog = true;
    [SerializeField] private float fogStartDistance = 80f;
    [SerializeField] private float fogEndDistance = 320f;

    [Tooltip("Seconds between skybox material writes. 0 writes every frame.")]
    [SerializeField] private float skyRefreshInterval = 0.08f;

    [Tooltip("Draw the sun / moon disk on the procedural skybox.")]
    [SerializeField] private bool enableSunDisk = true;

    [Header("Clock HUD (Ring)")]
    [Tooltip("Draw the circular day/night dial in a screen corner. One full turn = one full cycle.")]
    [SerializeField] private bool showClockHud = true;

    [Tooltip("Which screen corner the dial sits in. The status panel owns the top left.")]
    [SerializeField] private HudCorner clockCorner = HudCorner.TopRight;

    [Tooltip("Dial diameter in pixels, measured on a 1080p screen. It scales with the screen height.")]
    [SerializeField] private float clockSize = 156f;

    [Tooltip("Gap between the dial and the screen edge.")]
    [SerializeField] private float clockMargin = 26f;

    [Tooltip("Show the phase name in the middle of the dial.")]
    [SerializeField] private bool showPhaseLabel = true;

    [Tooltip("Show the countdown to the next phase under the phase name.")]
    [SerializeField] private bool showCountdown = true;

    [Tooltip("Draw minute ticks around the dial. Ticks are one minute apart at the default lengths.")]
    [SerializeField] private bool showTickMarks = true;

    [Range(0.2f, 1f)] [SerializeField] private float clockOpacity = 0.92f;

    [Tooltip("Darkness of the disc inside the ring. Gives the phase text something to sit on; 0 leaves the scene visible.")]
    [Range(0f, 0.85f)] [SerializeField] private float clockFaceOpacity = 0.42f;

    [Tooltip("Colour of the day arc.")]
    [SerializeField] private Color dayRingColor = new Color(0.44f, 0.74f, 0.96f);

    [Tooltip("Colour of the dusk arc.")]
    [SerializeField] private Color duskRingColor = new Color(0.98f, 0.60f, 0.28f);

    [Tooltip("Colour of the night arc.")]
    [SerializeField] private Color nightRingColor = new Color(0.28f, 0.34f, 0.66f);

    [Tooltip("Colour of the dawn arc.")]
    [SerializeField] private Color dawnRingColor = new Color(0.88f, 0.54f, 0.74f);

    [Header("Debug")]
    [Tooltip("Raw one-line readout under the dial. Keep it off for the normal HUD look.")]
    [SerializeField] private bool showDebugText = false;

    [Tooltip("Log every phase change to the Console.")]
    [SerializeField] private bool verboseLogging = true;

    [Header("Scene References")]
    [Tooltip("Leave empty to use RenderSettings.sun, or the first directional light in the scene.")]
    [SerializeField] private Light sunLight;

    [Header("Presets")]
    [SerializeField] private LightingPreset dayPreset;
    [SerializeField] private LightingPreset duskPreset;
    [SerializeField] private LightingPreset nightPreset;
    [SerializeField] private LightingPreset dawnPreset;

    // ------------------------------------------------------------------ runtime state

    private struct TrackKey
    {
        public float time;
        public LightingPreset preset;
    }

    private static readonly int SkyTintId = Shader.PropertyToID(SkyboxSkyTint);
    private static readonly int GroundColorId = Shader.PropertyToID(SkyboxGroundColor);
    private static readonly int ExposureId = Shader.PropertyToID(SkyboxExposure);
    private static readonly int AtmosphereId = Shader.PropertyToID(SkyboxAtmosphere);
    private static readonly int SunSizeId = Shader.PropertyToID(SkyboxSunSize);
    private static readonly int SunDiskId = Shader.PropertyToID(SkyboxSunDisk);

    private static DayNightCycle instance;

    private readonly List<TrackKey> track = new List<TrackKey>(8);

    private float cycleLength;
    private float cycleTime;
    private bool isRunning;
    private bool isInitialised;

    private Material runtimeSkybox;
    private float skyTimer;
    private DayPhase currentPhase;
    private Rect clockDialRect;

    // Clock HUD: every texture here is generated at runtime, so the dial needs no sprite
    // assets and no extra scene objects.
    private Texture2D ringTexture;
    private Texture2D needleTexture;
    private int clockTextureSize;
    private int clockTickCount;
    private float clockBorderDay;
    private float clockBorderDusk;
    private float clockBorderNight;
    private GUIStyle clockPhaseStyle;
    private GUIStyle clockCountStyle;
    private GUIStyle debugTextStyle;
    private int clockStyleSize;

    // Cached scene values, restored when this component goes away.
    private AmbientMode originalAmbientMode;
    private Color originalAmbientSky;
    private Color originalAmbientEquator;
    private Color originalAmbientGround;
    private float originalAmbientIntensity;
    private float originalReflectionIntensity;
    private bool originalFog;
    private FogMode originalFogMode;
    private float originalFogStart;
    private float originalFogEnd;
    private Color originalFogColor;
    private Material originalSkyboxMaterial;
    private Light originalSun;
    private bool originalUseColorTemperature;

    /// <summary>Global access point, same lazy pattern as GameState and ZombieWaveDirector.</summary>
    public static DayNightCycle Instance =>
        instance != null ? instance : FindAnyObjectByType<DayNightCycle>();

    /// <summary>Current phase. Read it instead of parsing the clock.</summary>
    public DayPhase Phase => currentPhase;

    /// <summary>0..1 progress inside the current phase.</summary>
    public float PhaseProgress
    {
        get
        {
            float start = PhaseStartTime(currentPhase);
            float length = Mathf.Max(0.01f, PhaseLength(currentPhase));
            return Mathf.Clamp01((cycleTime - start) / length);
        }
    }

    /// <summary>0..1 progress through the whole cycle.</summary>
    public float CycleProgress => cycleLength > 0f ? Mathf.Repeat(cycleTime, cycleLength) / cycleLength : 0f;

    /// <summary>Seconds since the cycle started, wrapped into one full loop.</summary>
    public float CycleTime => cycleTime;

    /// <summary>Total length of one loop, in seconds.</summary>
    public float CycleLength => cycleLength;

    /// <summary>Raised when the phase changes. Argument is the new phase.</summary>
    public event Action<DayPhase> PhaseChanged;

    // ------------------------------------------------------------------ lifecycle

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Debug.LogWarning("[DayNightCycle] Duplicate cycle found, disabling the extra one.", this);
            enabled = false;
            return;
        }

        instance = this;
        isRunning = runOnStart;

        FillPresetsIfEmpty();
        ResolveSun();
        CacheSceneValues();
        RebuildTrack();

        cycleTime = Mathf.Repeat(startAtCycleTime, cycleLength);
        skyTimer = 0f;
        currentPhase = PhaseAt(cycleTime);

        Apply(Evaluate(cycleTime), true);
        isInitialised = true;
    }

    private void OnDestroy()
    {
        DestroyClockTextures();

        if (instance != this) return;

        instance = null;

        // A replacement cycle may already own this RenderSettings (scene reload order is
        // not guaranteed). Restoring then would overwrite its freshly applied state.
        if (FindAnyObjectByType<DayNightCycle>() != null) return;

        RestoreSceneValues();
    }

    private void Update()
    {
        if (!isInitialised || !isRunning) return;

        cycleTime = Mathf.Repeat(cycleTime + Time.deltaTime, cycleLength);

        DayPhase phase = PhaseAt(cycleTime);
        if (phase != currentPhase)
        {
            currentPhase = phase;

            if (verboseLogging)
            {
                Debug.Log("[DayNightCycle] entered " + phase + " at cycle " + FormatClock(cycleTime)
                          + " / " + FormatClock(cycleLength));
            }

            PhaseChanged?.Invoke(phase);
        }

        Apply(Evaluate(cycleTime), false);
    }

    private void OnValidate()
    {
        duskGoldenHourPosition = Mathf.Clamp(duskGoldenHourPosition, 0.1f, 0.9f);
        dawnSunrisePosition = Mathf.Clamp(dawnSunrisePosition, 0.1f, 0.9f);
        dayDuration = Mathf.Max(0.1f, dayDuration);
        duskDuration = Mathf.Max(0.1f, duskDuration);
        nightDuration = Mathf.Max(0.1f, nightDuration);
        dawnDuration = Mathf.Max(0.1f, dawnDuration);
        fogStartDistance = Mathf.Max(0f, fogStartDistance);
        fogEndDistance = Mathf.Max(fogStartDistance + 1f, fogEndDistance);

        if (isInitialised) RebuildTrack();

        // Layout or colours may have changed, so throw the generated dial away.
        clockTextureSize = 0;
    }

    /// <summary>Editor entry point: fills the presets only when they are still empty.</summary>
    private void Reset()
    {
        FillPresetsIfEmpty();
    }

    // ------------------------------------------------------------------ public API

    public void SetRunning(bool running)
    {
        isRunning = running;
    }

    /// <summary>Jumps to a point inside the cycle, e.g. 240 for the start of dusk.</summary>
    public void SetCycleTime(float seconds)
    {
        cycleTime = Mathf.Repeat(seconds, cycleLength);
        currentPhase = PhaseAt(cycleTime);
        Apply(Evaluate(cycleTime), true);
    }

    /// <summary>Jumps to the beginning of a phase, or into it when progress > 0.</summary>
    public void JumpToPhase(DayPhase phase, float progress = 0f)
    {
        float start = PhaseStartTime(phase);
        float length = Mathf.Max(0.01f, PhaseLength(phase));
        SetCycleTime(start + Mathf.Clamp01(progress) * length);
    }

    [ContextMenu("Jump To Day")]
    private void JumpToDay() => JumpToPhase(DayPhase.Day);

    [ContextMenu("Jump To Dusk")]
    private void JumpToDusk() => JumpToPhase(DayPhase.Dusk);

    [ContextMenu("Jump To Night")]
    private void JumpToNight() => JumpToPhase(DayPhase.Night);

    [ContextMenu("Jump To Dawn")]
    private void JumpToDawn() => JumpToPhase(DayPhase.Dawn);

    // ------------------------------------------------------------------ setup

    /// <summary>
    /// Creates the cycle on demand and keeps it alive across scene reloads (the restart
    /// key in GameOverController reloads the scene, which destroys every scene object).
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        EnsureInstance();
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureInstance();
    }

    private static void EnsureInstance()
    {
        if (FindAnyObjectByType<DayNightCycle>() != null) return;

        GameObject host = new GameObject("Day Night Cycle");
        host.AddComponent<DayNightCycle>();
    }

    private void ResolveSun()
    {
        if (sunLight == null) sunLight = RenderSettings.sun;

        if (sunLight == null)
        {
            Light[] lights = FindObjectsByType<Light>(FindObjectsInactive.Exclude);
            foreach (Light candidate in lights)
            {
                if (candidate.type == LightType.Directional)
                {
                    sunLight = candidate;
                    break;
                }
            }
        }

        if (sunLight == null)
        {
            GameObject host = new GameObject("Sun Light");
            sunLight = host.AddComponent<Light>();
            sunLight.type = LightType.Directional;
        }

        // Ambient is driven by explicit colors from here on, so the disk must follow our light.
        RenderSettings.sun = sunLight;

        // Color temperature would tint every preset we author, so hand full control to the presets.
        originalUseColorTemperature = sunLight.useColorTemperature;
        sunLight.useColorTemperature = false;
    }

    private void CacheSceneValues()
    {
        originalAmbientMode = RenderSettings.ambientMode;
        originalAmbientSky = RenderSettings.ambientSkyColor;
        originalAmbientEquator = RenderSettings.ambientEquatorColor;
        originalAmbientGround = RenderSettings.ambientGroundColor;
        originalAmbientIntensity = RenderSettings.ambientIntensity;
        originalReflectionIntensity = RenderSettings.reflectionIntensity;

        originalFog = RenderSettings.fog;
        originalFogMode = RenderSettings.fogMode;
        originalFogStart = RenderSettings.fogStartDistance;
        originalFogEnd = RenderSettings.fogEndDistance;
        originalFogColor = RenderSettings.fogColor;

        originalSkyboxMaterial = RenderSettings.skybox;
        originalSun = RenderSettings.sun;

        // Clone the skybox: the asset in Assets/ must not be edited from play mode.
        if (originalSkyboxMaterial != null)
        {
            runtimeSkybox = new Material(originalSkyboxMaterial);
            runtimeSkybox.name = originalSkyboxMaterial.name + " (Day Night Runtime)";
            RenderSettings.skybox = runtimeSkybox;

            if (enableSunDisk && runtimeSkybox.HasProperty(SunDiskId))
            {
                runtimeSkybox.SetFloat(SunDiskId, 2f); // 2 = high quality disk
            }
        }

        // Trilight ambient keeps the skybox visual in one channel and the lighting in another.
        RenderSettings.ambientMode = AmbientMode.Trilight;
    }

    private void RestoreSceneValues()
    {
        RenderSettings.ambientMode = originalAmbientMode;
        RenderSettings.ambientSkyColor = originalAmbientSky;
        RenderSettings.ambientEquatorColor = originalAmbientEquator;
        RenderSettings.ambientGroundColor = originalAmbientGround;
        RenderSettings.ambientIntensity = originalAmbientIntensity;
        RenderSettings.reflectionIntensity = originalReflectionIntensity;

        RenderSettings.fog = originalFog;
        RenderSettings.fogMode = originalFogMode;
        RenderSettings.fogStartDistance = originalFogStart;
        RenderSettings.fogEndDistance = originalFogEnd;
        RenderSettings.fogColor = originalFogColor;

        RenderSettings.sun = originalSun;

        if (runtimeSkybox != null)
        {
            RenderSettings.skybox = originalSkyboxMaterial;
            Destroy(runtimeSkybox);
            runtimeSkybox = null;
        }

        if (sunLight != null) sunLight.useColorTemperature = originalUseColorTemperature;
    }

    // ------------------------------------------------------------------ track

    private void RebuildTrack()
    {
        float day = Mathf.Max(0.1f, dayDuration);
        float dusk = Mathf.Max(0.1f, duskDuration);
        float night = Mathf.Max(0.1f, nightDuration);
        float dawn = Mathf.Max(0.1f, dawnDuration);

        cycleLength = day + dusk + night + dawn;

        // The day plateau ends on a slightly lower sun. Baking the drift into a second
        // key (instead of shifting the values in Apply) keeps every segment continuous:
        // the state the dusk transition starts from is exactly the state day ends on.
        LightingPreset sunkenDay = dayPreset;
        sunkenDay.elevation += dayElevationDrift;
        sunkenDay.azimuth += dayAzimuthDrift;

        track.Clear();

        // Day plateau: 0 -> sunken day runs over the whole four minutes.
        track.Add(new TrackKey { time = 0f, preset = dayPreset });
        track.Add(new TrackKey { time = day, preset = sunkenDay });

        // Golden hour halfway into dusk, then full night at the end of the transition.
        track.Add(new TrackKey { time = day + dusk * duskGoldenHourPosition, preset = duskPreset });
        track.Add(new TrackKey { time = day + dusk, preset = nightPreset });

        // Night plateau: the moon keeps sinking, so shadows still creep during the
        // three and a half minutes of darkness instead of freezing completely.
        LightingPreset sunkenNight = nightPreset;
        sunkenNight.elevation += nightElevationDrift;
        sunkenNight.azimuth += nightAzimuthDrift;

        track.Add(new TrackKey { time = day + dusk + night, preset = sunkenNight });

        // Sunrise glow, then back to plain day; the last key closes the loop at t = cycleLength.
        track.Add(new TrackKey { time = day + dusk + night + dawn * dawnSunrisePosition, preset = dawnPreset });
        track.Add(new TrackKey { time = cycleLength, preset = dayPreset });
    }

    /// <summary>Blends the two keys that surround the given clock time.</summary>
    private LightingPreset Evaluate(float time)
    {
        time = Mathf.Repeat(time, cycleLength);

        int index = track.Count - 2;
        for (int i = 0; i < track.Count - 1; i++)
        {
            if (time < track[i + 1].time)
            {
                index = i;
                break;
            }
        }

        TrackKey from = track[index];
        TrackKey to = track[index + 1];

        float span = to.time - from.time;
        float local = span > 0.0001f ? Mathf.Clamp01((time - from.time) / span) : 1f;

        // SmoothStep gives every key an easy in / easy out, which is what makes dusk and
        // dawn read as a breathing transition rather than a linear fade.
        return LightingPreset.Blend(from.preset, to.preset, Mathf.SmoothStep(0f, 1f, local));
    }

    private DayPhase PhaseAt(float time)
    {
        if (time < dayDuration) return DayPhase.Day;
        if (time < dayDuration + duskDuration) return DayPhase.Dusk;
        if (time < dayDuration + duskDuration + nightDuration) return DayPhase.Night;
        return DayPhase.Dawn;
    }

    private float PhaseStartTime(DayPhase phase)
    {
        switch (phase)
        {
            case DayPhase.Dusk: return dayDuration;
            case DayPhase.Night: return dayDuration + duskDuration;
            case DayPhase.Dawn: return dayDuration + duskDuration + nightDuration;
            default: return 0f;
        }
    }

    private float PhaseLength(DayPhase phase)
    {
        switch (phase)
        {
            case DayPhase.Dusk: return duskDuration;
            case DayPhase.Night: return nightDuration;
            case DayPhase.Dawn: return dawnDuration;
            default: return dayDuration;
        }
    }

    // ------------------------------------------------------------------ apply

    private void Apply(LightingPreset preset, bool immediate)
    {
        if (sunLight != null)
        {
            sunLight.transform.rotation = Quaternion.Euler(preset.elevation, preset.azimuth, 0f);
            sunLight.color = preset.lightColor;
            sunLight.intensity = preset.lightIntensity;
            sunLight.shadowStrength = preset.shadowStrength;
        }

        RenderSettings.ambientSkyColor = preset.ambientSky;
        RenderSettings.ambientEquatorColor = preset.ambientEquator;
        RenderSettings.ambientGroundColor = preset.ambientGround;
        RenderSettings.ambientIntensity = preset.ambientIntensity;
        RenderSettings.reflectionIntensity = preset.reflectionIntensity;

        RenderSettings.fog = useFog;
        if (useFog)
        {
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = preset.fogColor;
            RenderSettings.fogStartDistance = fogStartDistance;
            RenderSettings.fogEndDistance = fogEndDistance;
        }

        ApplySkybox(preset, immediate);
    }

    /// <summary>
    /// Tints the procedural sky. Writes are throttled: the material changes are slow and
    /// smooth, and a re-bake of the environment probe is not worth doing every frame.
    /// </summary>
    private void ApplySkybox(LightingPreset preset, bool immediate)
    {
        if (runtimeSkybox == null) return;

        if (!immediate)
        {
            skyTimer -= Time.deltaTime;
            if (skyTimer > 0f) return;
        }

        skyTimer = Mathf.Max(0f, skyRefreshInterval);

        if (runtimeSkybox.HasProperty(SkyTintId)) runtimeSkybox.SetColor(SkyTintId, preset.skyTint);
        if (runtimeSkybox.HasProperty(GroundColorId)) runtimeSkybox.SetColor(GroundColorId, preset.groundTint);
        if (runtimeSkybox.HasProperty(ExposureId)) runtimeSkybox.SetFloat(ExposureId, preset.skyExposure);
        if (runtimeSkybox.HasProperty(AtmosphereId)) runtimeSkybox.SetFloat(AtmosphereId, preset.atmosphereThickness);
        if (runtimeSkybox.HasProperty(SunSizeId)) runtimeSkybox.SetFloat(SunSizeId, preset.sunDiskSize);
    }

    // ------------------------------------------------------------------ clock HUD

    /// <summary>
    /// Circular dial: one revolution is one cycle. The ring is cut into four arcs whose
    /// sweep matches their duration, and the needle turns with the real clock, so the time
    /// of day reads at a glance the way a watch does - without any text.
    /// Everything is drawn with IMGUI and textures generated at runtime, which keeps the
    /// "zero scene setup" contract of this component.
    /// </summary>
    private void OnGUI()
    {
        if (!isInitialised) return;

        if (showClockHud) DrawClockDial();
        if (showDebugText) DrawDebugText();
    }

    private void DrawClockDial()
    {
        if (cycleLength <= 0f) return;

        // The status panel is laid out against a 1920x1080 canvas, so the dial follows the
        // same scale factor and stays the same relative size on every resolution.
        float uiScale = Mathf.Clamp(Screen.height / 1080f, 0.65f, 2.2f);
        float diameter = Mathf.Min(clockSize * uiScale, Mathf.Min(Screen.width, Screen.height) * 0.34f);
        int pixelSize = Mathf.Clamp(Mathf.RoundToInt(diameter), 72, 512);

        BuildClockTextures(pixelSize);

        float margin = clockMargin * uiScale;
        float x;
        float y;

        switch (clockCorner)
        {
            case HudCorner.TopLeft:
                x = margin;
                y = margin;
                break;
            case HudCorner.BottomLeft:
                x = margin;
                y = Screen.height - pixelSize - margin;
                break;
            case HudCorner.BottomRight:
                x = Screen.width - pixelSize - margin;
                y = Screen.height - pixelSize - margin;
                break;
            default:
                x = Screen.width - pixelSize - margin;
                y = margin;
                break;
        }

        clockDialRect = new Rect(x, y, pixelSize, pixelSize);

        // A soft shadow keeps the dial readable against the bright daytime sky.
        GUI.color = new Color(0f, 0f, 0f, 0.30f);
        GUI.DrawTexture(new Rect(x + 2f, y + 3f, pixelSize, pixelSize), ringTexture, ScaleMode.StretchToFill, true);

        GUI.color = Color.white;
        GUI.DrawTexture(clockDialRect, ringTexture, ScaleMode.StretchToFill, true);

        DrawClockNeedle();

        if (showPhaseLabel) DrawClockCenter();
    }

    /// <summary>Needle is drawn at its native pixel size and rotated around the dial centre.</summary>
    private void DrawClockNeedle()
    {
        if (needleTexture == null) return;

        Vector2 pivot = new Vector2(clockDialRect.x + clockDialRect.width * 0.5f,
                                    clockDialRect.y + clockDialRect.height * 0.5f);

        // 12 o'clock is 0 s, and the needle sweeps clockwise like a clock face.
        float angle = 360f * CycleProgress;

        Matrix4x4 savedMatrix = GUI.matrix;
        GUIUtility.RotateAroundPivot(angle, pivot);
        GUI.DrawTexture(new Rect(pivot.x - needleTexture.width * 0.5f,
                                 pivot.y - needleTexture.height,
                                 needleTexture.width,
                                 needleTexture.height),
                        needleTexture, ScaleMode.StretchToFill, true);
        GUI.matrix = savedMatrix;
    }

    private void DrawClockCenter()
    {
        int pixelSize = Mathf.RoundToInt(clockDialRect.width);
        EnsureClockStyles(pixelSize);

        float cx = clockDialRect.x + clockDialRect.width * 0.5f;
        float cy = clockDialRect.y + clockDialRect.height * 0.5f;
        float width = clockDialRect.width * 0.62f;
        float nameHeight = pixelSize * 0.2f;
        float countHeight = pixelSize * 0.11f;

        string phaseName = currentPhase.ToString().ToUpperInvariant();
        Rect nameRect = new Rect(cx - width * 0.5f, cy - nameHeight * 1.02f, width, nameHeight);

        GUI.color = new Color(0f, 0f, 0f, 0.8f);
        GUI.Label(new Rect(nameRect.x + 1f, nameRect.y + 1f, nameRect.width, nameRect.height), phaseName, clockPhaseStyle);

        GUI.color = PhaseHudColor(currentPhase);
        GUI.Label(nameRect, phaseName, clockPhaseStyle);

        if (!showCountdown)
        {
            GUI.color = Color.white;
            return;
        }

        float phaseStart = PhaseStartTime(currentPhase);
        float phaseLength = Mathf.Max(0.01f, PhaseLength(currentPhase));
        float remaining = Mathf.Clamp(phaseLength - (cycleTime - phaseStart), 0f, phaseLength);

        bool paused = Time.timeScale <= 0f;
        string countdown = paused
            ? "PAUSED"
            : FormatClock(remaining) + " TO " + NextPhaseLabel(currentPhase);

        Rect countRect = new Rect(cx - width * 0.6f, cy + countHeight * 0.18f, width * 1.2f, countHeight);

        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        GUI.Label(new Rect(countRect.x + 1f, countRect.y + 1f, countRect.width, countRect.height), countdown, clockCountStyle);

        GUI.color = paused ? new Color(1f, 0.72f, 0.32f, 1f) : new Color(0.86f, 0.91f, 0.97f, 0.95f);
        GUI.Label(countRect, countdown, clockCountStyle);

        GUI.color = Color.white;
    }

    private void EnsureClockStyles(int pixelSize)
    {
        if (clockPhaseStyle != null && clockStyleSize == pixelSize) return;

        clockStyleSize = pixelSize;

        clockPhaseStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            richText = false,
            clipping = TextClipping.Clip
        };
        clockPhaseStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(pixelSize * 0.145f));

        clockCountStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Normal,
            richText = false,
            clipping = TextClipping.Clip
        };
        clockCountStyle.fontSize = Mathf.Max(7, Mathf.RoundToInt(pixelSize * 0.076f));
    }

    // ------------------------------------------------------------------ generated dial

    /// <summary>
    /// Builds the ring and the needle, but only when the size or the segment layout changed.
    /// Both textures are drawn 1:1, which is why the arcs stay crisp instead of being a
    /// scaled-up blob.
    /// </summary>
    private void BuildClockTextures(int pixelSize)
    {
        float dayEnd = dayDuration / cycleLength;
        float duskEnd = (dayDuration + duskDuration) / cycleLength;
        float nightEnd = (dayDuration + duskDuration + nightDuration) / cycleLength;
        int tickCount = Mathf.Clamp(Mathf.RoundToInt(cycleLength / 60f), 4, 24);

        bool upToDate = ringTexture != null && needleTexture != null
                        && clockTextureSize == pixelSize
                        && clockTickCount == tickCount
                        && Mathf.Abs(clockBorderDay - dayEnd) < 0.0001f
                        && Mathf.Abs(clockBorderDusk - duskEnd) < 0.0001f
                        && Mathf.Abs(clockBorderNight - nightEnd) < 0.0001f;

        if (upToDate) return;

        clockTextureSize = pixelSize;
        clockTickCount = tickCount;
        clockBorderDay = dayEnd;
        clockBorderDusk = duskEnd;
        clockBorderNight = nightEnd;

        BuildDialTexture(pixelSize, tickCount);
        BuildNeedleTexture(pixelSize);
    }

    private void BuildDialTexture(int pixelSize, int tickCount)
    {
        if (ringTexture != null) Destroy(ringTexture);

        ringTexture = new Texture2D(pixelSize, pixelSize, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };

        float radiusMax = pixelSize * 0.5f;
        float bandOuter = radiusMax * 0.895f;
        float bandInner = radiusMax * 0.735f;
        float tickInner = showTickMarks ? radiusMax * 0.912f : 0f;
        float tickOuter = showTickMarks ? radiusMax * 0.958f : 0f;
        float rimOuter = radiusMax * 0.982f;
        float hubRadius = Mathf.Max(2.2f, radiusMax * 0.06f);

        Color trackColor = new Color(0.05f, 0.06f, 0.085f);
        Color rimColor = new Color(0.11f, 0.13f, 0.18f);
        Color tickColor = new Color(0.72f, 0.80f, 0.92f);
        Color hubColor = new Color(0.80f, 0.86f, 0.94f);
        Color faceColor = new Color(0.035f, 0.050f, 0.075f);

        Color32[] pixels = new Color32[pixelSize * pixelSize];
        float cx = radiusMax;
        float cy = radiusMax;

        for (int y = 0; y < pixelSize; y++)
        {
            for (int x = 0; x < pixelSize; x++)
            {
                float dx = x + 0.5f - cx;
                float dy = y + 0.5f - cy;    // texture space: +y is up on screen
                float radius = Mathf.Sqrt(dx * dx + dy * dy);
                int index = y * pixelSize + x;

                if (radius > rimOuter + 0.6f)
                {
                    pixels[index] = new Color32(0, 0, 0, 0);
                    continue;
                }

                // 0 at 12 o'clock, growing clockwise, in the same direction as the needle.
                float progress = Mathf.Repeat(Mathf.Atan2(dx, dy) / TwoPi, 1f);

                Color color = Color.black;
                float alpha = 0f;

                if (radius <= hubRadius + 0.6f)
                {
                    color = hubColor;
                    alpha = Mathf.Clamp01(hubRadius - radius + 0.5f);
                }
                else if (radius >= rimOuter - 1.8f)
                {
                    color = rimColor;
                    alpha = BandCoverage(radius, rimOuter - 1.8f, rimOuter);
                }
                else if (showTickMarks && radius >= tickInner - 0.5f && radius <= tickOuter + 0.5f)
                {
                    float tick = TickCoverage(progress, radius, tickCount);
                    if (tick > 0f)
                    {
                        color = tickColor;
                        alpha = Mathf.Min(BandCoverage(radius, tickInner, tickOuter), tick);
                    }
                }
                else if (radius < bandInner - 1f)
                {
                    // Dark face inside the ring: the phase name has to stay readable against
                    // a bright noon sky as well as against the night.
                    color = faceColor;
                    alpha = Mathf.Clamp01(bandInner - 1f - radius + 0.5f) * clockFaceOpacity;
                }
                else if (radius >= bandInner - 1.2f && radius <= bandOuter + 1.2f)
                {
                    // Segment colour on top of a dark track, with a small gap at each border
                    // so the four arcs read as four arcs.
                    color = Color.Lerp(trackColor, SegmentColorAt(progress), ArcCoverage(progress, radius));
                    alpha = BandCoverage(radius, bandInner, bandOuter);
                }

                alpha *= clockOpacity;
                pixels[index] = new Color32(
                    (byte)Mathf.RoundToInt(color.r * 255f),
                    (byte)Mathf.RoundToInt(color.g * 255f),
                    (byte)Mathf.RoundToInt(color.b * 255f),
                    (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }

        ringTexture.SetPixels32(pixels);
        ringTexture.Apply(false, false);
    }

    private void BuildNeedleTexture(int pixelSize)
    {
        if (needleTexture != null) Destroy(needleTexture);

        float radiusMax = pixelSize * 0.5f;
        int width = Mathf.Clamp(Mathf.RoundToInt(radiusMax * 0.095f), 3, 20);
        int length = Mathf.Max(8, Mathf.RoundToInt(radiusMax * 0.735f + 2f));

        needleTexture = new Texture2D(width, length, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };

        Color32[] pixels = new Color32[width * length];
        Color needleColor = new Color(0.96f, 0.98f, 1f);
        float cx = width * 0.5f;

        for (int y = 0; y < length; y++)
        {
            // Bottom row of the texture is the hub, top row is the tip.
            float t = length > 1 ? (float)y / (length - 1) : 0f;
            float halfWidth = Mathf.Lerp(width * 0.5f, width * 0.10f, t);

            for (int x = 0; x < width; x++)
            {
                float distance = Mathf.Abs(x + 0.5f - cx);
                float coverage = Mathf.Clamp01(halfWidth - distance + 0.5f);
                coverage *= Mathf.Clamp01((length - y) / 3f);    // soft tip
                coverage *= clockOpacity;

                pixels[y * width + x] = new Color32(
                    (byte)Mathf.RoundToInt(needleColor.r * 255f),
                    (byte)Mathf.RoundToInt(needleColor.g * 255f),
                    (byte)Mathf.RoundToInt(needleColor.b * 255f),
                    (byte)Mathf.RoundToInt(coverage * 255f));
            }
        }

        needleTexture.SetPixels32(pixels);
        needleTexture.Apply(false, false);
    }

    private void DestroyClockTextures()
    {
        if (ringTexture != null)
        {
            Destroy(ringTexture);
            ringTexture = null;
        }

        if (needleTexture != null)
        {
            Destroy(needleTexture);
            needleTexture = null;
        }

        clockTextureSize = 0;
        clockStyleSize = 0;
    }

    /// <summary>1 px anti-aliased coverage for a radial band.</summary>
    private static float BandCoverage(float radius, float inner, float outer)
    {
        float enter = Mathf.Clamp01(radius - inner + 0.5f);
        float leave = Mathf.Clamp01(outer - radius + 0.5f);
        return Mathf.Min(enter, leave);
    }

    /// <summary>Coverage of the arc, fading out at the four segment borders.</summary>
    private float ArcCoverage(float progress, float radius)
    {
        float arcPixels = radius * TwoPi;
        float distance = Mathf.Min(AngularPixels(progress, 0f, arcPixels), AngularPixels(progress, clockBorderDay, arcPixels));
        distance = Mathf.Min(distance, AngularPixels(progress, clockBorderDusk, arcPixels));
        distance = Mathf.Min(distance, AngularPixels(progress, clockBorderNight, arcPixels));
        return Mathf.Clamp01(distance - 2f + 0.5f);
    }

    private static float AngularPixels(float progress, float border, float arcPixels)
    {
        float delta = Mathf.Repeat(progress - border + 0.5f, 1f) - 0.5f;
        return Mathf.Abs(delta) * arcPixels;
    }

    /// <summary>Coverage of a tick mark, measured in pixels at the given radius.</summary>
    private static float TickCoverage(float progress, float radius, int divisions)
    {
        float step = 1f / Mathf.Max(1, divisions);
        float delta = Mathf.Repeat(progress + step * 0.5f, step) - step * 0.5f;
        float pixels = Mathf.Abs(delta) * radius * TwoPi;
        return Mathf.Clamp01(1.05f - pixels + 0.5f);
    }

    private Color SegmentColorAt(float progress)
    {
        if (progress < clockBorderDay) return dayRingColor;
        if (progress < clockBorderDusk) return duskRingColor;
        if (progress < clockBorderNight) return nightRingColor;
        return dawnRingColor;
    }

    private Color PhaseHudColor(DayPhase phase)
    {
        Color baseColor;
        switch (phase)
        {
            case DayPhase.Dusk: baseColor = duskRingColor; break;
            case DayPhase.Night: baseColor = nightRingColor; break;
            case DayPhase.Dawn: baseColor = dawnRingColor; break;
            default: baseColor = dayRingColor; break;
        }

        // Night blue and dusk orange are too dark to read as small text, so lift them.
        return Color.Lerp(baseColor, Color.white, 0.35f);
    }

    private static string NextPhaseLabel(DayPhase phase)
    {
        switch (phase)
        {
            case DayPhase.Day: return "DUSK";
            case DayPhase.Dusk: return "NIGHT";
            case DayPhase.Night: return "DAWN";
            default: return "DAY";
        }
    }

    /// <summary>Optional raw readout, kept for diagnosing a frozen clock.</summary>
    private void DrawDebugText()
    {
        if (debugTextStyle == null)
        {
            debugTextStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight,
                richText = false
            };
        }

        float phaseStart = PhaseStartTime(currentPhase);
        float phaseLength = Mathf.Max(0.01f, PhaseLength(currentPhase));
        float elapsed = Mathf.Clamp(cycleTime - phaseStart, 0f, phaseLength);
        float remaining = Mathf.Max(0f, phaseLength - elapsed);

        string text = currentPhase.ToString().ToUpperInvariant()
                      + " " + FormatClock(elapsed) + "/" + FormatClock(phaseLength)
                      + "   -> " + NextPhaseLabel(currentPhase) + " " + FormatClock(remaining)
                      + "   | cycle " + FormatClock(cycleTime) + "/" + FormatClock(cycleLength);

        if (Time.timeScale <= 0f) text += "   [PAUSED timeScale=0]";

        float y = showClockHud ? clockDialRect.yMax + 6f : 16f;
        Rect box = new Rect(Screen.width - 520f, y, 504f, 24f);

        GUI.color = new Color(0f, 0f, 0f, 0.85f);
        GUI.Label(new Rect(box.x + 1f, box.y + 1f, box.width, box.height), text, debugTextStyle);

        GUI.color = new Color(0.85f, 0.92f, 1f, 1f);
        GUI.Label(box, text, debugTextStyle);

        GUI.color = Color.white;
    }

    private static string FormatClock(float seconds)
    {
        seconds = Mathf.Max(0f, seconds);
        int minutes = Mathf.FloorToInt(seconds / 60f);
        int remainder = Mathf.FloorToInt(seconds - minutes * 60f);
        return minutes.ToString("00") + ":" + remainder.ToString("00");
    }

    // ------------------------------------------------------------------ defaults

    /// <summary>
    /// Built-in look, used when the component is created at runtime (nothing is serialized
    /// then) or when the presets are still all zero. Designers can tune every value in the
    /// inspector afterwards; tuning is kept as long as one preset is authored.
    /// </summary>
    private void FillPresetsIfEmpty()
    {
        if (dayPreset.lightIntensity > 0.001f) return;

        dayPreset = new LightingPreset
        {
            lightColor = new Color(1f, 0.98f, 0.94f),
            lightIntensity = 5f,
            shadowStrength = 0.9f,
            elevation = 55f,
            azimuth = -30f,
            sunDiskSize = 0.047f,
            ambientSky = new Color(0.55f, 0.60f, 0.70f),
            ambientEquator = new Color(0.45f, 0.46f, 0.44f),
            ambientGround = new Color(0.20f, 0.18f, 0.15f),
            ambientIntensity = 1f,
            skyTint = new Color(0.50f, 0.58f, 0.72f),
            groundTint = new Color(0.30f, 0.32f, 0.26f),
            skyExposure = 1.3f,
            atmosphereThickness = 1f,
            fogColor = new Color(0.60f, 0.68f, 0.80f),
            reflectionIntensity = 1f
        };

        duskPreset = new LightingPreset
        {
            lightColor = new Color(1f, 0.62f, 0.36f),
            lightIntensity = 2.4f,
            shadowStrength = 0.85f,
            elevation = 5f,
            azimuth = -55f,
            sunDiskSize = 0.10f,
            ambientSky = new Color(0.50f, 0.38f, 0.34f),
            ambientEquator = new Color(0.42f, 0.30f, 0.24f),
            ambientGround = new Color(0.16f, 0.11f, 0.08f),
            ambientIntensity = 0.95f,
            skyTint = new Color(0.85f, 0.52f, 0.38f),
            groundTint = new Color(0.25f, 0.18f, 0.14f),
            skyExposure = 1.1f,
            atmosphereThickness = 1.7f,
            fogColor = new Color(0.80f, 0.52f, 0.38f),
            reflectionIntensity = 0.8f
        };

        nightPreset = new LightingPreset
        {
            lightColor = new Color(0.45f, 0.58f, 1f),
            lightIntensity = 0.8f,
            shadowStrength = 0.45f,
            elevation = 40f,
            azimuth = 150f,
            sunDiskSize = 0.035f,
            ambientSky = new Color(0.06f, 0.085f, 0.16f),
            ambientEquator = new Color(0.035f, 0.045f, 0.085f),
            ambientGround = new Color(0.012f, 0.016f, 0.026f),
            ambientIntensity = 1f,
            skyTint = new Color(0.05f, 0.07f, 0.16f),
            groundTint = new Color(0.025f, 0.03f, 0.04f),
            skyExposure = 0.55f,
            atmosphereThickness = 1f,
            fogColor = new Color(0.025f, 0.04f, 0.085f),
            reflectionIntensity = 0.25f
        };

        dawnPreset = new LightingPreset
        {
            lightColor = new Color(1f, 0.70f, 0.55f),
            lightIntensity = 2.4f,
            shadowStrength = 0.8f,
            elevation = 4f,
            azimuth = 110f,
            sunDiskSize = 0.09f,
            ambientSky = new Color(0.45f, 0.42f, 0.55f),
            ambientEquator = new Color(0.36f, 0.31f, 0.34f),
            ambientGround = new Color(0.13f, 0.11f, 0.11f),
            ambientIntensity = 1f,
            skyTint = new Color(0.62f, 0.50f, 0.60f),
            groundTint = new Color(0.20f, 0.17f, 0.16f),
            skyExposure = 1f,
            atmosphereThickness = 1.5f,
            fogColor = new Color(0.55f, 0.48f, 0.52f),
            reflectionIntensity = 0.6f
        };
    }
}




