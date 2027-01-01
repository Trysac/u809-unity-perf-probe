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
    public void RunRejectsNulls()
    {
        Assert.Throws<ArgumentNullException>(() => ProbeCommand.Run(null!, dir, stdout, stderr, TestData.Now));
        Assert.Throws<ArgumentNullException>(() => ProbeCommand.Run([], null!, stdout, stderr, TestData.Now));
        Assert.Throws<ArgumentNullException>(() => ProbeCommand.Run([], dir, null!, stderr, TestData.Now));
        Assert.Throws<ArgumentNullException>(() => ProbeCommand.Run([], dir, stdout, null!, TestData.Now));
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
