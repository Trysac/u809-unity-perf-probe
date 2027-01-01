namespace Trysac.UnityPerfProbe;

/// <summary>Joins the samples files of one measurement: the run, its repeats, the previous version and the runs with a group off.</summary>
public static class RunSet
{
    /// <summary>Adds the other runs to the main run.</summary>
    /// <param name="main">The run under check.</param>
    /// <param name="repeats">Repeat runs of the same version.</param>
    /// <param name="previous">A run of the previous version, or null.</param>
    /// <param name="groups">Runs with one effect group off.</param>
    /// <returns>The main run with the repeat p95 values, previous frames and group values filled in.</returns>
    /// <exception cref="PerfException">A run from the editor, with a frame cap, without frames, or from another scene or machine.</exception>
    public static RawRun Merge(RawRun main, IReadOnlyList<RawRun> repeats, RawRun? previous, IReadOnlyList<(string Name, RawRun Run)> groups)
    {
        ArgumentNullException.ThrowIfNull(main);
        ArgumentNullException.ThrowIfNull(repeats);
        ArgumentNullException.ThrowIfNull(groups);
        var result = main;
        if (repeats.Count > 0 && MeasuredFrames(main).Count > 0)
        {
            result = result with { RunP95s = [P95(main), .. repeats.Select(r => P95(Comparable(main, r)))] };
        }
        if (previous is not null)
        {
            result = result with { Previous = MeasuredFrames(Comparable(main, previous)) };
        }
        if (groups.Count > 0)
        {
            result = result with { Groups = groups.Select(g => new GroupOff(g.Name, P95(Comparable(main, g.Run)))).ToList() };
        }
        return result;
    }

    /// <summary>Frame times after the warm-up.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The frame times in ms.</returns>
    public static IReadOnlyList<double> MeasuredFrames(RawRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Samples.Where(s => s.T >= run.WarmupS).Select(s => s.FrameMs).ToList();
    }

    private static double P95(RawRun run) => PerfStats.Percentile(MeasuredFrames(run), 95);

    private static RawRun Comparable(RawRun main, RawRun other)
    {
        if (other.Editor)
        {
            throw new PerfException("editor-run", "every run must come from the built executable, not from the editor");
        }
        if (other.VsyncOrCap)
        {
            throw new PerfException("not-comparable", "a run has vertical sync or a frame cap on");
        }
        if (other.Scene != main.Scene || other.GpuClass != main.GpuClass || other.CpuClass != main.CpuClass || other.OsFamily != main.OsFamily)
        {
            throw new PerfException("not-comparable", "every run must be of the same scene on the same machine");
        }
        if (MeasuredFrames(other).Count == 0)
        {
            throw new PerfException("not-comparable", "a run has no frame after its warm-up");
        }
        return other;
    }
}
