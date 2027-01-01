using System.Text.Json;
using Xunit;

namespace Trysac.UnityPerfProbe.Tests;

public sealed class ReportTests
{
    private static readonly double[] Frames5 = [10, 11, 12, 13, 14];
    private static readonly double[] Flat = [14, 14, 14, 14, 14];
    private static readonly double[] Heavy = [30, 31, 32, 33, 34];
    private static readonly double[] None = [];
    private static readonly int[] Batch03 = [0, 3];
    private static readonly int[] Batch13 = [1, 3];
    private static readonly int[] Batch032 = [0, 3, 2];
    private static readonly int[] Batch01 = [0, 1];
    private static readonly int[] Batch00 = [0, 0];
    private static readonly int[] NoBatch = [];

    [Fact]
    public void RunEndsWithWarmupExcludedAndAValidReport()
    {
        var r = TestData.Build(TestData.Json(Frames5));
        Assert.Empty(SchemaValidator.ValidateC3(r.C3Json!));
        Assert.Empty(SchemaValidator.ValidateC5(r.ToolJson));
        using var doc = JsonDocument.Parse(r.C3Json!);
        var f = doc.RootElement.GetProperty("frame_ms");
        Assert.Equal(12, f.GetProperty("mean").GetDouble(), 3);
        Assert.Equal(14, f.GetProperty("p95").GetDouble(), 3);
        Assert.Equal(0, f.GetProperty("hitches").GetInt32());
        Assert.Equal(512, doc.RootElement.GetProperty("memory_mb").GetDouble(), 3);
        Assert.Equal("pass", r.Verdict);
        Assert.Equal(0, r.ExitCode);
    }

    [Fact]
    public void ExtraFileHoldsTheExtraMeasures()
    {
        var r = TestData.Build(TestData.Json(Frames5, gpu: "4"));
        using var extra = JsonDocument.Parse(r.ExtraJson);
        Assert.Equal(14, extra.RootElement.GetProperty("worst_1pct_ms").GetDouble(), 3);
        Assert.Equal(6, extra.RootElement.GetProperty("cpu_ms").GetDouble(), 3);
        Assert.Equal(4, extra.RootElement.GetProperty("gpu_ms").GetDouble(), 3);
        Assert.Equal(5, extra.RootElement.GetProperty("gc_alloc_kb").GetDouble(), 3);
        using var c3 = JsonDocument.Parse(r.C3Json!);
        Assert.Equal(50, c3.RootElement.GetProperty("cpu").GetDouble(), 3);
        Assert.Equal(33.3, c3.RootElement.GetProperty("gpu").GetDouble(), 3);
    }

    [Fact]
    public void UnavailableGpuIsNullNeverZero()
    {
        var r = TestData.Build(TestData.Json(Frames5));
        using var c3 = JsonDocument.Parse(r.C3Json!);
        using var extra = JsonDocument.Parse(r.ExtraJson);
        Assert.Equal(JsonValueKind.Null, c3.RootElement.GetProperty("gpu").ValueKind);
        Assert.Equal(JsonValueKind.Null, extra.RootElement.GetProperty("gpu_ms").ValueKind);
    }

    [Fact]
    public void VsyncOrFrameCapIsNotMeasured()
    {
        var r = TestData.Build(TestData.Json(Frames5, vsync: true));
        Assert.Equal("not_measured", r.Verdict);
        Assert.Equal(3, r.ExitCode);
        Assert.Equal("vsync or frame cap on", r.Summary);
        Assert.Empty(SchemaValidator.ValidateC3(r.C3Json!));
    }

    [Fact]
    public void LaptopPowerStateIsRecordedOrNull()
    {
        var on = TestData.Build(TestData.Json(Frames5, ""","plugged":true,"power_mode":"battery" """.Trim()));
        using var a = JsonDocument.Parse(on.ExtraJson);
        Assert.True(a.RootElement.GetProperty("plugged").GetBoolean());
        Assert.Equal("battery", a.RootElement.GetProperty("power_mode").GetString());
        var off = TestData.Build(TestData.Json(Frames5));
        using var b = JsonDocument.Parse(off.ExtraJson);
        Assert.Equal(JsonValueKind.Null, b.RootElement.GetProperty("plugged").ValueKind);
        Assert.Equal(JsonValueKind.Null, b.RootElement.GetProperty("power_mode").ValueKind);
    }

    [Fact]
    public void RunVariationReportsThePercentage()
    {
        var r = TestData.Build(TestData.Json(Frames5, ""","run_p95_ms":[10,10.2,10.4,10.6,11]"""));
        var f = FindingOf(r.ToolJson, "run-variation");
        Assert.Equal("warning", f.GetProperty("severity").GetString());
        Assert.Equal(9.58, f.GetProperty("value").GetDouble(), 2);
        Assert.Contains("9.58%", f.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal("advisory", r.Verdict);
        Assert.Equal(0, r.ExitCode);
        var calm = TestData.Build(TestData.Json(Frames5, ""","run_p95_ms":[10,10.1,10.2,10.1,10]"""));
        Assert.Equal("pass", calm.Verdict);
        var loose = TestData.Build(TestData.Json(Frames5, ""","run_p95_ms":[10,10.2,10.4,10.6,11]"""), """{"p95_ms_max":16.6,"p95_variation_pct":50}""");
        Assert.Equal("pass", loose.Verdict);
    }

    [Fact]
    public void HeavyEffectFailsTheBudget()
    {
        var r = TestData.Build(TestData.Json(Heavy));
        Assert.Equal("fail", r.Verdict);
        Assert.Equal(1, r.ExitCode);
        Assert.Equal("error", FindingOf(r.ToolJson, "p95-budget").GetProperty("severity").GetString());
    }

    [Fact]
    public void PreviousVersionComparisonFlagsARegression()
    {
        var previous = string.Join(",", TestData.Range(10, 10));
        var r = TestData.Build(TestData.Json(TestData.Range(20, 10), ",\"previous_frame_ms\":[" + previous + "]"), """{"p95_ms_max":100}""");
        Assert.Equal("regression", FindingOf(r.ToolJson, "regression").GetProperty("rule").GetString());
        using var extra = JsonDocument.Parse(r.ExtraJson);
        Assert.Equal(10, extra.RootElement.GetProperty("previous").GetProperty("delta_p95_ms").GetDouble(), 3);
    }

    [Fact]
    public void GroupCostIsAnEstimate()
    {
        var r = TestData.Build(TestData.Json(Flat, ""","groups":[{"name":"shadows","p95_off_ms":11}]"""));
        using var extra = JsonDocument.Parse(r.ExtraJson);
        var g = extra.RootElement.GetProperty("groups")[0];
        Assert.Equal("shadows", g.GetProperty("name").GetString());
        Assert.Equal(3, g.GetProperty("cost_ms").GetDouble(), 3);
        Assert.Equal("estimate", g.GetProperty("kind").GetString());
    }

    [Fact]
    public void NoFrameAfterWarmupIsNotMeasured()
    {
        var r = TestData.Build(TestData.Json(None));
        Assert.Equal("not_measured", r.Verdict);
        Assert.Equal(3, r.ExitCode);
        Assert.Empty(SchemaValidator.ValidateC3(r.C3Json!));
        using var c3 = JsonDocument.Parse(r.C3Json!);
        Assert.Equal(JsonValueKind.Null, c3.RootElement.GetProperty("frame_ms").GetProperty("p95").ValueKind);
    }

    [Fact]
    public void MissingLimitIsAnErrorFinding()
    {
        var r = TestData.Build(TestData.Json(Frames5), "{}");
        var f = FindingOf(r.ToolJson, "no-limit");
        Assert.Equal("error", f.GetProperty("severity").GetString());
        Assert.Equal("fail", r.Verdict);
        Assert.Equal(1, r.ExitCode);
        Assert.Null(r.C3Json);
    }

    [Fact]
    public void EditorRunIsRefused()
    {
        var ex = Assert.Throws<PerfException>(() => TestData.Build(TestData.Json(Frames5, editor: true)));
        Assert.Equal("editor-run", ex.Code);
    }

    [Fact]
    public void BuildRejectsNulls()
    {
        var raw = RawRun.Parse(TestData.Json(Frames5));
        var limits = Limits.Parse(TestData.Limit);
        Assert.Throws<ArgumentNullException>(() => ReportBuilder.Build(null!, limits, "x", [], TestData.Now));
        Assert.Throws<ArgumentNullException>(() => ReportBuilder.Build(raw, null!, "x", [], TestData.Now));
        Assert.Throws<ArgumentNullException>(() => ReportBuilder.Build(raw, limits, null!, [], TestData.Now));
        Assert.Throws<ArgumentNullException>(() => ReportBuilder.Build(raw, limits, "x", null!, TestData.Now));
        Assert.Equal("schema-violation", Assert.Throws<PerfException>(() => ReportBuilder.Build(raw, limits, "short", [], TestData.Now)).Code);
    }

    [Fact]
    public void ExitCodesOfABatch()
    {
        Assert.Equal(3, ExitCodes.Combine(Batch03));
        Assert.Equal(3, ExitCodes.Combine(Batch13));
        Assert.Equal(2, ExitCodes.Combine(Batch032));
        Assert.Equal(1, ExitCodes.Combine(Batch01));
        Assert.Equal(0, ExitCodes.Combine(Batch00));
        Assert.Equal(3, ExitCodes.Combine(NoBatch));
        Assert.Throws<ArgumentNullException>(() => ExitCodes.Combine(null!));
    }

    [Fact]
    public void RawRunRejectsBadInput()
    {
        var good = TestData.Json(Frames5);
        Assert.Equal("bad-input", Assert.Throws<PerfException>(() => RawRun.Parse("{")).Code);
        Assert.Equal("bad-input", Assert.Throws<PerfException>(() => RawRun.Parse("[]")).Code);
        Assert.Equal("bad-input", Assert.Throws<PerfException>(() => RawRun.Parse(good.Replace("abcdef1234", "xyz", StringComparison.Ordinal))).Code);
        Assert.Equal("bad-input", Assert.Throws<PerfException>(() => RawRun.Parse(good.Replace("windows", "amiga", StringComparison.Ordinal))).Code);
        Assert.Equal("bad-input", Assert.Throws<PerfException>(() => RawRun.Parse(good.Replace("\"duration_s\":10", "\"duration_s\":0", StringComparison.Ordinal))).Code);
        Assert.Equal("bad-input", Assert.Throws<PerfException>(() => RawRun.Parse(good.Replace("\"scene\"", "\"other\"", StringComparison.Ordinal))).Code);
        Assert.Equal("bad-input", Assert.Throws<PerfException>(() => RawRun.Parse(good.Replace("\"editor\":false", "\"editor\":5", StringComparison.Ordinal))).Code);
        Assert.Equal("bad-input", Assert.Throws<PerfException>(() => RawRun.Parse(good.Replace("\"frame_ms\":500", "\"frame_ms\":-1", StringComparison.Ordinal))).Code);
        Assert.Equal("bad-input", Assert.Throws<PerfException>(() => RawRun.Parse(good.Replace("\"samples\":[", "\"samples\":[5,", StringComparison.Ordinal))).Code);
        Assert.Equal("bad-input", Assert.Throws<PerfException>(() => RawRun.Parse(good.Replace("\"samples\":[", "\"x\":1,\"groups\":[5],\"samples\":[", StringComparison.Ordinal))).Code);
        Assert.Equal("bad-input", Assert.Throws<PerfException>(() => RawRun.Parse(good.Replace("\"samples\":[", "\"run_p95_ms\":\"x\",\"samples\":[", StringComparison.Ordinal))).Code);
        Assert.Equal("bad-input", Assert.Throws<PerfException>(() => RawRun.Parse(good.Replace("\"samples\":[", "\"run_p95_ms\":[\"x\"],\"samples\":[", StringComparison.Ordinal))).Code);
        Assert.Equal("too-large", Assert.Throws<PerfException>(() => RawRun.Parse(new string(' ', RawRun.MaxChars + 1))).Code);
        Assert.Throws<ArgumentNullException>(() => RawRun.Parse(null!));
    }

    [Fact]
    public void LimitsRejectBadConfiguration()
    {
        Assert.Equal(5, Limits.Parse("{}").P95VariationPct);
        Assert.Null(Limits.Parse("{}").P95MsMax);
        Assert.Equal("bad-config", Assert.Throws<PerfException>(() => Limits.Parse("{")).Code);
        Assert.Equal("bad-config", Assert.Throws<PerfException>(() => Limits.Parse("[]")).Code);
        Assert.Equal("bad-config", Assert.Throws<PerfException>(() => Limits.Parse("""{"p95_ms_max":0}""")).Code);
        Assert.Equal("bad-config", Assert.Throws<PerfException>(() => Limits.Parse("""{"p95_ms_max":"x"}""")).Code);
        Assert.Equal("bad-config", Assert.Throws<PerfException>(() => Limits.Parse("""{"p95_variation_pct":-1}""")).Code);
        Assert.Equal("too-large", Assert.Throws<PerfException>(() => Limits.Parse(new string(' ', 1_000_001))).Code);
        Assert.Throws<ArgumentNullException>(() => Limits.Parse(null!));
    }

    [Fact]
    public void ExceptionKeepsCodeAndCapsTheMessage()
    {
        var cause = new InvalidOperationException("cause");
        Assert.Equal("error", new PerfException().Code);
        Assert.Equal("custom", new PerfException("custom").Message);
        Assert.Same(cause, new PerfException("custom", cause).InnerException);
        Assert.Equal("c", new PerfException("c", "m", cause).Code);
        Assert.Equal(200, new PerfException("c", new string('x', 500)).Message.Length);
    }

    [Fact]
    public void NoOwnTimers()
    {
        // no-own-timers: frame times come from FrameTimingManager and the runtime source holds no Stopwatch.
        var text = File.ReadAllText(RepoPath("unity", "Runtime", "PerfSampler.cs"));
        Assert.Contains("FrameTimingManager", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Stopwatch", text, StringComparison.Ordinal);
    }

    [Fact]
    public void SchemaFilesMatchTheValidators()
    {
        foreach (var name in new[] { "c3-perf-report.v1.schema.json", "c5-tool-report.v1.schema.json" })
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(RepoPath("docs", "schemas", name)));
            var required = doc.RootElement.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).Order().ToList();
            var props = doc.RootElement.GetProperty("properties").EnumerateObject().Select(p => p.Name).Order().ToList();
            Assert.Equal(required, props);
            Assert.False(doc.RootElement.GetProperty("additionalProperties").GetBoolean());
        }
    }

    internal static string RepoPath(string first, string second, string third)
    {
        return Path.Combine(Root(), first, second, third);
    }

    internal static string RepoPath(string first, string second, string third, string fourth)
    {
        return Path.Combine(Root(), first, second, third, fourth);
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Library.sln")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    private static JsonElement FindingOf(string toolJson, string rule)
    {
        using var doc = JsonDocument.Parse(toolJson);
        return doc.RootElement.GetProperty("findings").EnumerateArray().First(f => f.GetProperty("rule").GetString() == rule).Clone();
    }
}
