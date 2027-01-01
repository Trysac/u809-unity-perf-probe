using System.Text.Json;
using Xunit;

namespace Trysac.UnityPerfProbe.Tests;

public sealed class CommandTests : IDisposable
{
    private static readonly double[] Frames = [10, 11, 12, 13, 14];
    private readonly string dir = Path.Combine(Path.GetTempPath(), "probe-" + Guid.NewGuid().ToString("N"));
    private readonly StringWriter stdout = new();
    private readonly StringWriter stderr = new();

    public CommandTests()
    {
        Directory.CreateDirectory(dir);
    }

    public void Dispose()
    {
        stdout.Dispose();
        stderr.Dispose();
        Directory.Delete(dir, true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void ApplyWritesTheThreeReports()
    {
        Seed(TestData.Json(Frames), TestData.Limit);
        var code = Run("--samples", "samples.json", "--limits", "limits.json", "--out", "out/perf.json", "--apply");
        Assert.Equal(0, code);
        Assert.Contains("verdict: pass", stdout.ToString(), StringComparison.Ordinal);
        Assert.Empty(SchemaValidator.ValidateC3(File.ReadAllText(Path.Combine(dir, "out", "perf.json"))));
        Assert.Empty(SchemaValidator.ValidateC5(File.ReadAllText(Path.Combine(dir, "out", "perf.tool.json"))));
        using var extra = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "out", "perf.extra.json")));
        Assert.True(extra.RootElement.TryGetProperty("worst_1pct_ms", out _));
        Assert.DoesNotContain(dir, stdout.ToString() + File.ReadAllText(Path.Combine(dir, "out", "perf.tool.json")), StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutApplyNothingIsWritten()
    {
        Seed(TestData.Json(Frames), TestData.Limit);
        var code = Run("--samples", "samples.json", "--limits", "limits.json", "--tool-report", "t.json", "--seed", "7");
        Assert.Equal(0, code);
        Assert.Contains("dry run", stdout.ToString(), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(dir, "perf-report.json")));
        Assert.False(File.Exists(Path.Combine(dir, "t.json")));
    }

    [Fact]
    public void EditorRunExitsTwoAndWritesNothing()
    {
        Seed(TestData.Json(Frames, editor: true), TestData.Limit);
        var code = Run("--samples", "samples.json", "--limits", "limits.json", "--apply");
        Assert.Equal(2, code);
        Assert.Contains("editor-run", stderr.ToString(), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(dir, "perf-report.json")));
    }

    [Fact]
    public void VsyncExitsThreeAndFindingsExitOne()
    {
        Seed(TestData.Json(Frames, vsync: true), TestData.Limit);
        Assert.Equal(3, Run("--samples", "samples.json", "--limits", "limits.json"));
        Assert.Contains("vsync or frame cap on", stdout.ToString(), StringComparison.Ordinal);
        Seed(TestData.Json(Frames), "{}");
        Assert.Equal(1, Run("--samples", "samples.json", "--limits", "limits.json"));
    }

    [Fact]
    public void UsageAndConfigurationErrorsExitTwo()
    {
        Seed(TestData.Json(Frames), TestData.Limit);
        Assert.Equal(2, Run());
        Assert.Equal(2, Run("--bogus"));
        Assert.Equal(2, Run("--samples"));
        Assert.Equal(2, Run("--samples", "samples.json", "--limits", "limits.json", "--seed", "x"));
        Assert.Equal(2, Run("--samples", Path.Combine(dir, "samples.json"), "--limits", "limits.json"));
        Assert.Equal(2, Run("--samples", "../samples.json", "--limits", "limits.json"));
        Assert.Equal(2, Run("--samples", "nope.json", "--limits", "limits.json"));
        File.WriteAllText(Path.Combine(dir, "bad.json"), "{");
        Assert.Equal(2, Run("--samples", "bad.json", "--limits", "limits.json"));
        Assert.Equal(2, Run("--samples", "samples.json", "--limits", "bad.json"));
        Assert.Contains("usage:", stderr.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(dir, stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void MissingLimitWritesNoC3()
    {
        Seed(TestData.Json(Frames), "{}");
        Assert.Equal(1, Run("--samples", "samples.json", "--limits", "limits.json", "--out", "perf.json", "--apply"));
        Assert.False(File.Exists(Path.Combine(dir, "perf.json")));
        Assert.Empty(SchemaValidator.ValidateC5(File.ReadAllText(Path.Combine(dir, "perf.tool.json"))));
        Assert.True(File.Exists(Path.Combine(dir, "perf.extra.json")));
    }

    [Fact]
    public void OtherRunsAreJoined()
    {
        Seed(TestData.Json(Frames), TestData.Limit);
        Put("r2.json", TestData.Json([10, 11, 12, 13, 14.1]));
        Put("old.json", TestData.Json([8, 8, 8, 8, 9]));
        Put("noshadows.json", TestData.Json([7, 7, 8, 8, 9]));
        var code = Run("--samples", "samples.json", "--limits", "limits.json", "--run", "r2.json", "--previous", "old.json", "--group", "shadows=noshadows.json", "--out", "perf.json", "--apply");
        // A slower version is a warning: the verdict belongs to the budget.
        Assert.Equal(0, code);
        using var extra = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "perf.extra.json")));
        var text = extra.RootElement.GetRawText();
        Assert.Contains("shadows", text, StringComparison.Ordinal);
        var tool = File.ReadAllText(Path.Combine(dir, "perf.tool.json"));
        Assert.Contains("regression", tool, StringComparison.Ordinal);
        using var doc = JsonDocument.Parse(tool);
        Assert.Equal(5, doc.RootElement.GetProperty("inputs").GetArrayLength());
    }

    [Theory]
    [InlineData("shadows")]
    [InlineData("=x.json")]
    [InlineData("shadows=")]
    public void BadGroupArgumentIsAUsageError(string value)
    {
        Seed(TestData.Json(Frames), TestData.Limit);
        Assert.Equal(2, Run("--samples", "samples.json", "--limits", "limits.json", "--group", value));
    }

    [Fact]
    public void RunsThatCannotBeComparedAreRefused()
    {
        var main = RawRun.Parse(TestData.Json(Frames));
        Assert.Equal("not-comparable", Code(main, main with { Scene = "Other" }));
        Assert.Equal("not-comparable", Code(main, main with { GpuClass = "high" }));
        Assert.Equal("not-comparable", Code(main, RawRun.Parse(TestData.Json(Frames, vsync: true))));
        Assert.Equal("not-comparable", Code(main, RawRun.Parse(TestData.Json([]))));
        Assert.Equal("editor-run", Code(main, RawRun.Parse(TestData.Json(Frames, editor: true))));
        Assert.Equal([14.0, 14.0], RunSet.Merge(main, [main], null, []).RunP95s);
        Assert.Same(main, RunSet.Merge(main, [], null, []));
    }

    [Fact]
    public void RunRejectsNulls()
    {
        Assert.Throws<ArgumentNullException>(() => ProbeCommand.Run(null!, dir, stdout, stderr, TestData.Now));
        Assert.Throws<ArgumentNullException>(() => ProbeCommand.Run([], null!, stdout, stderr, TestData.Now));
        Assert.Throws<ArgumentNullException>(() => ProbeCommand.Run([], dir, null!, stderr, TestData.Now));
        Assert.Throws<ArgumentNullException>(() => ProbeCommand.Run([], dir, stdout, null!, TestData.Now));
    }

    private static string Code(RawRun main, RawRun other)
    {
        return Assert.Throws<PerfException>(() => RunSet.Merge(main, [other], null, [])).Code;
    }

    private void Put(string name, string text)
    {
        File.WriteAllText(Path.Combine(dir, name), text);
    }

    private void Seed(string samples, string limits)
    {
        File.WriteAllText(Path.Combine(dir, "samples.json"), samples);
        File.WriteAllText(Path.Combine(dir, "limits.json"), limits);
    }

    private int Run(params string[] args)
    {
        return ProbeCommand.Run(args, dir, stdout, stderr, TestData.Now);
    }
}
