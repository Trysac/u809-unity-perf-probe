namespace Trysac.UnityPerfProbe;

/// <summary>Frame time statistics of one run.</summary>
/// <param name="Mean">Mean frame time in ms.</param>
/// <param name="P50">Median frame time in ms.</param>
/// <param name="P95">95th percentile in ms.</param>
/// <param name="P99">99th percentile in ms.</param>
/// <param name="Hitches">Frames longer than twice the median.</param>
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
    /// <summary>Largest accepted number of values.</summary>
    public const int MaxSamples = 1_000_000;

    /// <summary>Largest accepted number of bootstrap iterations.</summary>
    public const int MaxIterations = 20_000;

    /// <summary>Percentile by linear interpolation between closest ranks.</summary>
    /// <param name="values">Non-negative finite values.</param>
    /// <param name="percentile">0 to 100.</param>
    /// <returns>The percentile.</returns>
    /// <exception cref="PerfException">Empty, too large or invalid input, or a percentile out of range.</exception>
    public static double Percentile(IReadOnlyList<double> values, double percentile)
    {
        ArgumentNullException.ThrowIfNull(values);
        Validate(values);
        if (double.IsNaN(percentile) || percentile < 0 || percentile > 100)
        {
            throw new PerfException("bad-percentile", "percentile must be within 0 and 100");
        }
        return Interpolate(Sorted(values), percentile);
    }

    /// <summary>Computes the frame statistics; a hitch is a frame longer than twice the median.</summary>
    /// <param name="frameMs">Frame times in ms.</param>
    /// <returns>The statistics.</returns>
    /// <exception cref="PerfException">Empty, too large or invalid input.</exception>
    public static FrameStats Compute(IReadOnlyList<double> frameMs)
    {
        ArgumentNullException.ThrowIfNull(frameMs);
        Validate(frameMs);
        var sorted = Sorted(frameMs);
        var p50 = Interpolate(sorted, 50);
        var worstCount = Math.Max(1, (int)Math.Ceiling(sorted.Length * 0.01));
        return new FrameStats(
            sorted.Average(),
            p50,
            Interpolate(sorted, 95),
            Interpolate(sorted, 99),
            sorted.Count(v => v > 2 * p50),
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
            diffs[i] = Interpolate(bootCur, 95) - Interpolate(bootPrev, 95);
        }
        Array.Sort(diffs);
        return new Comparison(
            Interpolate(cur, 95) - Interpolate(prev, 95),
            Interpolate(diffs, 2.5),
            Interpolate(diffs, 97.5),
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

    private static double Interpolate(double[] sorted, double percentile)
    {
        var rank = percentile / 100 * (sorted.Length - 1);
        var lo = (int)Math.Floor(rank);
        var hi = (int)Math.Ceiling(rank);
        return sorted[lo] + ((sorted[hi] - sorted[lo]) * (rank - lo));
    }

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
        if (values.Any(v => !double.IsFinite(v) || v < 0))
        {
            throw new PerfException("invalid-sample", "values must be finite and not negative");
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
