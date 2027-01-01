using System.Globalization;

namespace Trysac.UnityPerfProbe.Tests;

internal static class TestData
{
    public const string Limit = """{"p95_ms_max":16.6}""";

    public static readonly DateTimeOffset Now = new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly string Sha = new('a', 64);

    public static List<double> Range(int start, int count)
    {
        return Enumerable.Range(start, count).Select(x => (double)x).ToList();
    }

    public static string Json(IReadOnlyList<double> frames, string extra = "", string gpu = "null", bool editor = false, bool vsync = false)
    {
        var parts = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            parts.Add(Sample(i * 0.5, 500, gpu));
        }
        for (var i = 0; i < frames.Count; i++)
        {
            parts.Add(Sample(2 + (i * 0.1), frames[i], gpu));
        }
        var all = string.Join(",", parts);
        var ed = editor ? "true" : "false";
        var vs = vsync ? "true" : "false";
        return $$"""{"scene":"Arena","duration_s":10,"warmup_s":2,"engine_version":"6000.0.1f1","commit":"abcdef1234","machine":{"gpu_class":"mid","cpu_class":"mid","os_family":"windows"},"profile":"high","editor":{{ed}},"vsync_or_cap":{{vs}}{{extra}},"samples":[{{all}}]}""";
    }

    public static BuildResult Build(string raw, string limits = Limit)
    {
        return ReportBuilder.Build(RawRun.Parse(raw), Limits.Parse(limits), Sha, [new InputFile("samples.json", Sha)], Now);
    }

    private static string Sample(double t, double ms, string gpu)
    {
        var tt = t.ToString(CultureInfo.InvariantCulture);
        var f = ms.ToString(CultureInfo.InvariantCulture);
        var c = (ms / 2).ToString(CultureInfo.InvariantCulture);
        return $$"""{"t":{{tt}},"frame_ms":{{f}},"cpu_ms":{{c}},"gpu_ms":{{gpu}},"gc_alloc_kb":1,"memory_mb":512}""";
    }
}
