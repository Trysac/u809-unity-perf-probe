using Xunit;

namespace Trysac.UnityPerfProbe.Tests;

public sealed class StatsTests
{
    private static readonly double[] Example = [10, 11, 12, 13, 14, 15, 16, 17, 18, 100];
    private static readonly double[] Empty = [];
    private static readonly double[] WithNaN = [1, double.NaN];
    private static readonly double[] WithZero = [1, 0];
    private static readonly double[] WithNegative = [1, -1];

    [Fact]
    public void PercentilesOfTheDocumentedExample()
    {
        // Same method as u804: nearest rank, so every percentile is a measured value.
        Assert.Equal(14, PerfStats.Percentile(Example, 50), 6);
        Assert.Equal(100, PerfStats.Percentile(Example, 95), 6);
        Assert.Equal(10, PerfStats.Percentile(Example, 1), 6);
        Assert.Equal(100, PerfStats.Percentile(Example, 100), 6);
    }

    [Fact]
    public void PercentileRejectsBadInput()
    {
        Assert.Equal("empty-input", Assert.Throws<PerfException>(() => PerfStats.Percentile(Empty, 50)).Code);
        Assert.Equal("invalid-sample", Assert.Throws<PerfException>(() => PerfStats.Percentile(WithNaN, 50)).Code);
        Assert.Equal("invalid-sample", Assert.Throws<PerfException>(() => PerfStats.Percentile(WithNegative, 50)).Code);
        Assert.Equal("bad-percentile", Assert.Throws<PerfException>(() => PerfStats.Percentile(Example, 101)).Code);
        Assert.Equal("bad-percentile", Assert.Throws<PerfException>(() => PerfStats.Percentile(Example, 0)).Code);
        Assert.Equal("invalid-sample", Assert.Throws<PerfException>(() => PerfStats.Percentile(WithZero, 50)).Code);
        Assert.Throws<ArgumentNullException>(() => PerfStats.Percentile(null!, 50));
    }

    [Fact]
    public void PercentilesAreMonotonicAndBounded()
    {
        long seed = 7;
        for (var run = 0; run < 200; run++)
        {
            seed = ((seed * 1103515245) + 12345) & 0x7fffffff;
            var n = (int)(seed % 49) + 1;
            var values = new double[n];
            for (var i = 0; i < n; i++)
            {
                seed = ((seed * 1103515245) + 12345) & 0x7fffffff;
                values[i] = ((seed % 10000) + 1) / 100.0;
            }
            var p50 = PerfStats.Percentile(values, 50);
            var p95 = PerfStats.Percentile(values, 95);
            var p99 = PerfStats.Percentile(values, 99);
            Assert.True(values.Min() <= p50 && p50 <= p95 && p95 <= p99 && p99 <= values.Max());
        }
    }

    [Fact]
    public void ComputesFrameStatistics()
    {
        var s = PerfStats.Compute(Example);
        Assert.Equal(22.6, s.Mean, 6);
        Assert.Equal(14, s.P50, 6);
        Assert.Equal(100, s.P95, 6);
        Assert.Equal(1, s.Hitches);
        Assert.Equal(0, PerfStats.Compute(Example, 100).Hitches);
        Assert.Equal(2, PerfStats.Compute(Example, 17).Hitches);
        Assert.Equal("bad-threshold", Assert.Throws<PerfException>(() => PerfStats.Compute(Example, 0)).Code);
        Assert.Equal(100, s.Worst1PctMs, 6);
        Assert.Throws<ArgumentNullException>(() => PerfStats.Compute(null!));
        Assert.Equal("empty-input", Assert.Throws<PerfException>(() => PerfStats.Compute(Empty)).Code);
    }

    [Fact]
    public void CompareDetectsARegressionAndIsDeterministic()
    {
        var prev = TestData.Range(10, 10);
        var cur = TestData.Range(20, 10);
        var a = PerfStats.Compare(prev, cur, 42, 500);
        var b = PerfStats.Compare(prev, cur, 42, 500);
        Assert.Equal(a, b);
        Assert.Equal(10, a.DeltaP95Ms, 6);
        Assert.True(a.CiLowMs > 0 && a.CiLowMs <= a.CiHighMs);
        Assert.Equal(42UL, a.Seed);
    }

    [Fact]
    public void CompareRejectsBadArguments()
    {
        var values = TestData.Range(10, 3);
        Assert.Equal("bad-iterations", Assert.Throws<PerfException>(() => PerfStats.Compare(values, values, 1, 0)).Code);
        Assert.Equal("bad-iterations", Assert.Throws<PerfException>(() => PerfStats.Compare(values, values, 1, PerfStats.MaxIterations + 1)).Code);
        Assert.Equal("empty-input", Assert.Throws<PerfException>(() => PerfStats.Compare(Empty, values)).Code);
        Assert.Throws<ArgumentNullException>(() => PerfStats.Compare(null!, values));
        Assert.Throws<ArgumentNullException>(() => PerfStats.Compare(values, null!));
    }

    [Fact]
    public void U804Parity()
    {
        // u804-parity: the fixed-seed resampling matches an independent reference implementation of the same method.
        var prev = new[] { 10.0, 12, 11, 15, 13, 40, 12 };
        var cur = new[] { 11.0, 14, 13, 18, 16, 45, 13, 12 };
        var got = PerfStats.Compare(prev, cur, 1234, 200);
        ulong state = 1234;
        var diffs = new List<double>();
        for (var i = 0; i < 200; i++)
        {
            var a = Draw(prev.OrderBy(x => x).ToArray(), prev.Length, ref state);
            var b = Draw(cur.OrderBy(x => x).ToArray(), cur.Length, ref state);
            diffs.Add(NearestRank95(b) - NearestRank95(a));
        }
        Assert.Equal(NearestRank95(cur) - NearestRank95(prev), got.DeltaP95Ms, 9);
        diffs.Sort();
        Assert.Equal(diffs[5], got.CiLowMs, 9);
        Assert.Equal(diffs[195], got.CiHighMs, 9);
    }

    [Fact]
    public void U804ParityFixedExpectedValues()
    {
        // Hard-coded expectations of the u804 method: constant samples resample to themselves.
        var got = PerfStats.Compare([10.0, 10, 10, 10], [15.0, 15, 15, 15], 1234, 100);
        Assert.Equal(5, got.DeltaP95Ms, 9);
        Assert.Equal(5, got.CiLowMs, 9);
        Assert.Equal(5, got.CiHighMs, 9);
        var spread = PerfStats.Compare([10.0, 12, 11, 15, 13, 40, 12], [11.0, 14, 13, 18, 16, 45, 13, 12], 1234, 200);
        Assert.Equal(5, spread.DeltaP95Ms, 9);
    }

    [Fact]
    public void MatchesTheValuesOfTheU804Code()
    {
        // Computed by frame_stats of u804-ue-perf-probe-toolset (core/stats.py, commit 0ccacf43) for the same 140 frames.
        var frames = Enumerable.Range(0, 137).Select(i => 8.1 + (i * 37 % 50 * 0.25)).Concat([55.5, 61.25, 50.0]).ToList();
        var got = PerfStats.Compute(frames);
        Assert.Equal(15.174642857142857, got.Mean, 9);
        Assert.Equal(14.35, got.P50, 9);
        Assert.Equal(20.1, got.P95, 9);
        Assert.Equal(55.5, got.P99, 9);
        Assert.Equal(2, got.Hitches);
    }

    private static double[] Draw(double[] source, int count, ref ulong state)
    {
        var result = new double[count];
        for (var i = 0; i < count; i++)
        {
            unchecked
            {
                state += 0x9E3779B97F4A7C15UL;
                var z = state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                z ^= z >> 31;
                result[i] = source[(int)(z % (ulong)source.Length)];
            }
        }
        return result;
    }

    private static double NearestRank95(double[] values)
    {
        var s = values.OrderBy(x => x).ToArray();
        return s[(((95 * s.Length) + 99) / 100) - 1];
    }
}
