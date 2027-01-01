namespace Trysac.UnityPerfProbe;

/// <summary>Frame time statistics of one run.</summary>
/// <param name="Mean">Mean frame time in ms.</param>
/// <param name="P50">Median frame time in ms.</param>
/// <param name="P95">95th percentile in ms.</param>
/// <param name="P99">99th percentile in ms.</param>
/// <param name="Hitches">Frames longer than the hitch threshold.</param>
/// <param name="Worst1PctMs">Mean of the slowest 1 % of frames in ms.</param>
public sealed record FrameStats(double Mean, double P50, double P95, double P99, int Hitches, double Worst1PctMs);

/// <summary>Bootstrap comparison of the p95 of two runs.</summary>
/// <param name="DeltaP95Ms">p95 of the current run minus p95 of the previous run.</param>
/// <param name="CiLowMs">Lower end of the 95 % interval of the difference.</param>
/// <param name="CiHighMs">Upper end of the 95 % interval of the difference.</param>
/// <param name="Iterations">Number of resamples.</param>
/// <param name="Seed">Fixed seed of the resampling.</param>
public sealed record Comparison(double DeltaP95Ms, double CiLowMs, double CiHighMs, int Iterations, ulong Seed);

/// <summary>Pure statistics: percentiles, frame statistics and seeded bootstrap comparison.</summary>
public static class PerfStats
{
    private const double Confidence = 0.95;

    /// <summary>Largest accepted number of values.</summary>
    public const int MaxSamples = 1_000_000;

    /// <summary>Largest accepted number of bootstrap iterations.</summary>
    public const int MaxIterations = 20_000;

    /// <summary>Default hitch threshold in ms, the same as the Unreal probe.</summary>
    public const double DefaultHitchThresholdMs = 50.0;

    /// <summary>Nearest-rank percentile: always one of the measured values.</summary>
    /// <param name="values">Positive finite values.</param>
    /// <param name="percentile">1 to 100.</param>
    /// <returns>The percentile.</returns>
    /// <exception cref="PerfException">Empty, too large or invalid input, or a percentile out of range.</exception>
    public static double Percentile(IReadOnlyList<double> values, int percentile)
    {
        ArgumentNullException.ThrowIfNull(values);
        Validate(values);
        if (percentile < 1 || percentile > 100)
        {
            throw new PerfException("bad-percentile", "percentile must be within 1 and 100");
        }
        return Rank(Sorted(values), percentile);
    }

    /// <summary>Computes the frame statistics; a hitch is a frame longer than a fixed threshold.</summary>
    /// <param name="frameMs">Frame times in ms.</param>
    /// <param name="hitchThresholdMs">Threshold in ms, greater than 0.</param>
    /// <returns>The statistics.</returns>
    /// <exception cref="PerfException">Empty, too large or invalid input.</exception>
    public static FrameStats Compute(IReadOnlyList<double> frameMs, double hitchThresholdMs = DefaultHitchThresholdMs)
    {
        ArgumentNullException.ThrowIfNull(frameMs);
        Validate(frameMs);
        if (!double.IsFinite(hitchThresholdMs) || hitchThresholdMs <= 0)
        {
            throw new PerfException("bad-threshold", "the hitch threshold must be finite and greater than 0");
        }
        var sorted = Sorted(frameMs);
        var worstCount = Math.Max(1, (int)Math.Ceiling(sorted.Length * 0.01));
        return new FrameStats(
            sorted.Average(),
            Rank(sorted, 50),
            Rank(sorted, 95),
            Rank(sorted, 99),
            sorted.Count(v => v > hitchThresholdMs),
            sorted.TakeLast(worstCount).Average());
    }

    /// <summary>Compares the p95 of two runs with a seeded bootstrap.</summary>
    /// <param name="previous">Frame times of the previous version.</param>
    /// <param name="current">Frame times of the current version.</param>
    /// <param name="seed">Fixed seed.</param>
    /// <param name="iterations">Number of resamples, 1 to 20000.</param>
    /// <returns>The difference and its 95 % interval.</returns>
    /// <exception cref="PerfException">Invalid input or iteration count.</exception>
    public static Comparison Compare(IReadOnlyList<double> previous, IReadOnlyList<double> current, ulong seed = 42, int iterations = 1000)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);
        Validate(previous);
        Validate(current);
        if (iterations < 1 || iterations > MaxIterations)
        {
            throw new PerfException("bad-iterations", "iterations must be within 1 and 20000");
        }
        var prev = Sorted(previous);
        var cur = Sorted(current);
        var state = new SplitMix64(seed);
        var diffs = new double[iterations];
        var bootPrev = new double[prev.Length];
        var bootCur = new double[cur.Length];
        for (var i = 0; i < iterations; i++)
        {
            Resample(prev, bootPrev, state);
            Resample(cur, bootCur, state);
            diffs[i] = Rank(bootCur, 95) - Rank(bootPrev, 95);
        }
        Array.Sort(diffs);
        var low = (int)((1 - Confidence) / 2 * iterations);
        var high = Math.Min(iterations - 1, (int)((1 + Confidence) / 2 * iterations));
        return new Comparison(
            Rank(cur, 95) - Rank(prev, 95),
            diffs[low],
            diffs[high],
            iterations,
            seed);
    }

    private static void Resample(double[] source, double[] target, SplitMix64 state)
    {
        for (var i = 0; i < target.Length; i++)
        {
            target[i] = source[(int)(state.Next() % (ulong)source.Length)];
        }
        Array.Sort(target);
    }

    private static double[] Sorted(IReadOnlyList<double> values)
    {
        var array = values.ToArray();
        Array.Sort(array);
        return array;
    }

    private static double Rank(double[] sorted, int percentile) =>
        sorted[(int)((((long)percentile * sorted.Length) + 99) / 100) - 1];

    private static void Validate(IReadOnlyList<double> values)
    {
        if (values.Count == 0)
        {
            throw new PerfException("empty-input", "no values");
        }
        if (values.Count > MaxSamples)
        {
            throw new PerfException("limit-exceeded", "too many values");
        }
        if (values.Any(v => !double.IsFinite(v) || v <= 0))
        {
            throw new PerfException("invalid-sample", "values must be finite and greater than 0");
        }
    }

    private sealed class SplitMix64(ulong seed)
    {
        private ulong state = seed;

        public ulong Next()
        {
            unchecked
            {
                state += 0x9E3779B97F4A7C15UL;
                var z = state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }
    }
}
