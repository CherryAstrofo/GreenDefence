using UnityEngine;

/// <summary>
/// Shared difficulty curve for <see cref="ZombieSpawner"/> and <see cref="RoofZombieSpawner"/>.
///
/// The normal pressure is a piecewise-linear table over seconds of play time. Each entry
/// describes one row: how many zombies it may contain (min / max) and how long the game
/// waits before the next row. Early on a row holds one or two zombies and the gap is long;
/// after a few minutes rows are full and arrive every handful of seconds.
///
/// On top of that schedule, a "huge wave" fires at fixed times. The director warns the
/// player a few seconds ahead and then both spawners push several dense rows in quick
/// succession, which is what the lawn looks like when the original game announces
/// "a huge wave of zombies is approaching".
///
/// Everything is static and read-only, so tuning the whole difficulty means editing the
/// two tables below instead of every spawner in the scene.
/// </summary>
public static class ZombieWaveProfile
{
    /// <summary>How a single row should look at one moment of the run.</summary>
    public readonly struct RowPlan
    {
        /// <summary>Fewest zombies a row may contain.</summary>
        public readonly int MinCount;

        /// <summary>Most zombies a row may contain.</summary>
        public readonly int MaxCount;

        /// <summary>Seconds between this row and the next one.</summary>
        public readonly float Interval;

        public RowPlan(int minCount, int maxCount, float interval)
        {
            MinCount = minCount;
            MaxCount = maxCount;
            Interval = interval;
        }

        /// <summary>
        /// Rolls the actual size of the row. Capacity is how many slots the area offers
        /// (five positions on the lawn, one per roof lane), so the roll never overflows.
        /// </summary>
        public int RollCount(int capacity)
        {
            int safeCapacity = Mathf.Max(1, capacity);
            int minCount = Mathf.Clamp(MinCount, 1, safeCapacity);
            int maxCount = Mathf.Clamp(MaxCount, minCount, safeCapacity);

            return Random.Range(minCount, maxCount + 1);
        }
    }

    // ------------------------------------------------------------------- tables

    // Keyframes of the normal curve, in seconds since the run started.
    private static readonly float[] CurveTimes = { 0f, 60f, 120f, 180f, 240f, 360f, 480f };

    // Zombies per row at each keyframe. The max value is clamped to the row capacity,
    // so going above five only matters once the lawn grows extra slots.
    private static readonly int[] CurveMinCounts = { 1, 1, 2, 2, 3, 4, 5 };
    private static readonly int[] CurveMaxCounts = { 2, 3, 4, 5, 6, 7, 8 };

    // Seconds between rows at each keyframe.
    private static readonly float[] CurveIntervals = { 26f, 20f, 16f, 13f, 10f, 8f, 6f };

    // ------------------------------------------------------------------ huge wave

    /// <summary>First huge wave, in seconds. Before that the run only sees normal rows.</summary>
    public const float FirstHugeWaveTime = 120f;

    /// <summary>Seconds between two huge waves.</summary>
    public const float HugeWavePeriod = 100f;

    /// <summary>How early the banner appears before the surge actually starts.</summary>
    public const float HugeWaveWarningLead = 4f;

    /// <summary>Seconds between two dense rows inside one huge wave.</summary>
    public const float HugeWaveRowInterval = 1.2f;

    /// <summary>How many dense rows a huge wave contains, growing with the wave number.</summary>
    public static int GetHugeWaveRowCount(int waveIndex)
    {
        return Mathf.Clamp(2 + waveIndex, 2, 5);
    }

    /// <summary>Start time of a huge wave, in seconds since the run started.</summary>
    public static float GetHugeWaveTime(int waveIndex)
    {
        return FirstHugeWaveTime + HugeWavePeriod * Mathf.Max(0, waveIndex);
    }

    // ---------------------------------------------------------------- roof timing

    /// <summary>Roof zombies only start 2 minutes 30 into the run.</summary>
    public const float RoofStartDelay = 150f;

    // -------------------------------------------------------------------- lookup

    /// <summary>Row plan for the given moment, linearly blended between the keyframes.</summary>
    public static RowPlan GetRowPlan(float elapsedSeconds)
    {
        float time = Mathf.Max(0f, elapsedSeconds);
        int last = CurveTimes.Length - 1;

        if (time <= CurveTimes[0])
        {
            return new RowPlan(CurveMinCounts[0], CurveMaxCounts[0], CurveIntervals[0]);
        }

        if (time >= CurveTimes[last])
        {
            return new RowPlan(CurveMinCounts[last], CurveMaxCounts[last], CurveIntervals[last]);
        }

        for (int i = 0; i < last; i++)
        {
            if (time > CurveTimes[i + 1]) continue;

            float span = CurveTimes[i + 1] - CurveTimes[i];
            float k = span > 0f ? (time - CurveTimes[i]) / span : 0f;

            int minCount = Mathf.RoundToInt(Mathf.Lerp(CurveMinCounts[i], CurveMinCounts[i + 1], k));
            int maxCount = Mathf.RoundToInt(Mathf.Lerp(CurveMaxCounts[i], CurveMaxCounts[i + 1], k));
            float interval = Mathf.Lerp(CurveIntervals[i], CurveIntervals[i + 1], k);

            return new RowPlan(minCount, Mathf.Max(minCount, maxCount), interval);
        }

        return new RowPlan(CurveMinCounts[last], CurveMaxCounts[last], CurveIntervals[last]);
    }

    /// <summary>Formats the elapsed time as m:ss for HUD / log output.</summary>
    public static string FormatClock(float elapsedSeconds)
    {
        int total = Mathf.Max(0, Mathf.FloorToInt(elapsedSeconds));
        return (total / 60) + ":" + (total % 60).ToString("00");
    }
}
