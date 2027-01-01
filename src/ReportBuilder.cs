using System.Text.Json;

namespace Trysac.UnityPerfProbe;

/// <summary>An input file of the check, with a path relative to the checked root.</summary>
/// <param name="Path">Relative path.</param>
/// <param name="Sha256">Lower-case hex SHA-256.</param>
public sealed record InputFile(string Path, string Sha256);

/// <summary>The three documents of a run and its outcome.</summary>
/// <param name="C3Json">The perf-report.v1 document, or null when the limits file has no budget: the contract requires one.</param>
/// <param name="ExtraJson">The content of the .extra.json file.</param>
/// <param name="ToolJson">The tool-report.v1 document.</param>
/// <param name="Verdict">pass, fail, advisory or not_measured.</param>
/// <param name="ExitCode">Process exit code.</param>
/// <param name="Summary">One-line summary.</param>
public sealed record BuildResult(string? C3Json, string ExtraJson, string ToolJson, string Verdict, int ExitCode, string Summary);

/// <summary>Exit codes of the command.</summary>
public static class ExitCodes
{
    /// <summary>Pass or advisory.</summary>
    public const int Pass = 0;

    /// <summary>Findings with severity error.</summary>
    public const int Findings = 1;

    /// <summary>Usage or configuration error.</summary>
    public const int Usage = 2;

    /// <summary>Not measured.</summary>
    public const int NotMeasured = 3;

    /// <summary>Combines the codes of a batch: 2 wins, then 3, then 1; an empty batch is 3.</summary>
    /// <param name="codes">The codes.</param>
    /// <returns>The batch code.</returns>
    public static int Combine(IEnumerable<int> codes)
    {
        ArgumentNullException.ThrowIfNull(codes);
        var list = codes.ToList();
        if (list.Count == 0)
        {
            return NotMeasured;
        }
        if (list.Contains(Usage))
        {
            return Usage;
        }
        if (list.Contains(NotMeasured))
        {
            return NotMeasured;
        }
        return list.Contains(Findings) ? Findings : Pass;
    }
}

/// <summary>Builds the C3 report, the extra file and the C5 report from a raw run.</summary>
public static class ReportBuilder
{
    /// <summary>Tool name in the C5 report.</summary>
    public const string ToolName = "unity-perf-probe";

    /// <summary>Tool version in the C5 report.</summary>
    public const string ToolVersion = "0.1.0";

    /// <summary>Message when vertical sync or a frame cap is on.</summary>
    public const string VsyncMessage = "vsync or frame cap on";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>Builds the reports.</summary>
    /// <param name="raw">The raw run.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="configSha256">SHA-256 of the limits file.</param>
    /// <param name="inputs">Input files, with relative paths.</param>
    /// <param name="now">The report date.</param>
    /// <param name="seed">Seed of the comparison resampling.</param>
    /// <returns>The documents and the outcome.</returns>
    /// <exception cref="PerfException">The run came from the editor (editor-run) or a report failed validation.</exception>
    public static BuildResult Build(RawRun raw, Limits limits, string configSha256, IReadOnlyList<InputFile> inputs, DateTimeOffset now, ulong seed = 42)
    {
        ArgumentNullException.ThrowIfNull(raw);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(configSha256);
        ArgumentNullException.ThrowIfNull(inputs);
        if (raw.Editor)
        {
            throw new PerfException("editor-run", "the probe must run in the built executable, not in the editor");
        }
        var post = raw.Samples.Where(s => s.T >= raw.WarmupS).ToList();
        var findings = new List<Dictionary<string, object?>>();
        FrameStats? stats = null;
        Dictionary<string, object?>? previous = null;
        Dictionary<string, object?>? runs = null;
        var groups = new List<object?>();
        string summary;
        if (raw.VsyncOrCap)
        {
            findings.Add(Finding("vsync-cap", "warning", raw.Scene, true, false, VsyncMessage));
            summary = VsyncMessage;
        }
        else if (post.Count == 0)
        {
            summary = "no frame recorded after warm-up";
            findings.Add(Finding("no-frames", "warning", raw.Scene, null, null, summary));
        }
        else
        {
            var frames = post.Select(s => s.FrameMs).ToList();
            stats = PerfStats.Compute(frames, limits.HitchMs);
            CheckBudget(stats, limits, findings);
            runs = CheckVariation(raw, limits, findings);
            if (raw.Previous is not null)
            {
                var cmp = PerfStats.Compare(raw.Previous, frames, seed);
                previous = new Dictionary<string, object?>
                {
                    ["delta_p95_ms"] = Round(cmp.DeltaP95Ms),
                    ["ci_low_ms"] = Round(cmp.CiLowMs),
                    ["ci_high_ms"] = Round(cmp.CiHighMs),
                    ["iterations"] = cmp.Iterations,
                    ["seed"] = cmp.Seed,
                };
                if (cmp.CiLowMs > 0)
                {
                    findings.Add(Finding("regression", "warning", "p95_ms", Round(cmp.DeltaP95Ms), 0, Inv($"p95 is {cmp.DeltaP95Ms:F2} ms above the previous version (interval {cmp.CiLowMs:F2} to {cmp.CiHighMs:F2} ms)")));
                }
            }
            foreach (var g in raw.Groups)
            {
                groups.Add(new Dictionary<string, object?>
                {
                    ["name"] = g.Name,
                    ["cost_ms"] = Round(stats.P95 - g.P95OffMs),
                    ["kind"] = "estimate",
                });
            }
            summary = null!;
        }
        var hasError = findings.Any(f => (string?)f["severity"] == "error");
        string verdict;
        if (stats is null)
        {
            verdict = "not_measured";
        }
        else
        {
            verdict = hasError ? "fail" : findings.Count > 0 ? "advisory" : "pass";
            summary = Inv($"{verdict}: p95 {stats.P95:F2} ms over {post.Count} frames");
        }
        summary = summary.Length > 200 ? summary[..200] : summary;
        var exit = verdict == "not_measured" ? ExitCodes.NotMeasured : hasError ? ExitCodes.Findings : ExitCodes.Pass;
        var used = stats is null ? [] : post;
        var meanFrame = stats?.Mean ?? 0;
        var c3 = new Dictionary<string, object?>
        {
            ["scene"] = raw.Scene,
            ["duration_s"] = raw.DurationS,
            ["warmup_s"] = raw.WarmupS,
            ["engine_version"] = raw.EngineVersion,
            ["commit"] = raw.Commit,
            ["machine"] = new Dictionary<string, object?>
            {
                ["gpu_class"] = raw.GpuClass,
                ["cpu_class"] = raw.CpuClass,
                ["os_family"] = raw.OsFamily,
            },
            ["profile"] = raw.Profile,
            ["frame_ms"] = new Dictionary<string, object?>
            {
                ["mean"] = Round(stats?.Mean),
                ["p50"] = Round(stats?.P50),
                ["p95"] = Round(stats?.P95),
                ["p99"] = Round(stats?.P99),
                ["hitches"] = stats?.Hitches,
            },
            ["cpu"] = Share(Mean(used.Select(s => s.CpuMs)), meanFrame),
            ["gpu"] = Share(Mean(used.Select(s => s.GpuMs)), meanFrame),
            ["memory_mb"] = Round(Max(used.Select(s => s.MemoryMb))),
            ["budget"] = new Dictionary<string, object?> { ["p95_ms_max"] = limits.P95MsMax },
            ["verdict"] = verdict,
        };
        var extra = new Dictionary<string, object?>
        {
            ["worst_1pct_ms"] = Round(stats?.Worst1PctMs),
            ["cpu_ms"] = Round(Mean(used.Select(s => s.CpuMs))),
            ["gpu_ms"] = Round(Mean(used.Select(s => s.GpuMs))),
            ["gc_alloc_kb"] = Round(Sum(used.Select(s => s.GcAllocKb))),
            ["plugged"] = raw.Plugged,
            ["power_mode"] = raw.PowerMode,
            ["runs"] = runs,
            ["previous"] = previous,
            ["groups"] = groups,
        };
        var c5 = new Dictionary<string, object?>
        {
            ["tool"] = ToolName,
            ["tool_version"] = ToolVersion,
            ["date"] = now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture),
            ["inputs"] = inputs.Select(i => new Dictionary<string, object?> { ["path"] = i.Path, ["sha256"] = i.Sha256 }).ToList(),
            ["config_sha256"] = configSha256,
            ["verdict"] = verdict,
            ["findings"] = findings,
            ["summary"] = summary,
        };
        var c3Json = limits.P95MsMax is null ? null : JsonSerializer.Serialize(c3, Options);
        var c5Json = JsonSerializer.Serialize(c5, Options);
        if (c3Json is not null)
        {
            Require(SchemaValidator.ValidateC3(c3Json), "c3-perf-report.v1");
        }
        Require(SchemaValidator.ValidateC5(c5Json), "c5-tool-report.v1");
        return new BuildResult(c3Json, JsonSerializer.Serialize(extra, Options), c5Json, verdict, exit, summary);
    }

    private static void CheckBudget(FrameStats stats, Limits limits, List<Dictionary<string, object?>> findings)
    {
        if (limits.P95MsMax is not { } max)
        {
            findings.Add(Finding("no-limit", "error", "p95_ms_max", null, null, "the limits file has no p95_ms_max"));
        }
        else if (stats.P95 > max)
        {
            findings.Add(Finding("p95-budget", "error", "p95_ms", Round(stats.P95), max, Inv($"p95 {stats.P95:F2} ms is above the limit {max:F2} ms")));
        }
    }

    private static Dictionary<string, object?>? CheckVariation(RawRun raw, Limits limits, List<Dictionary<string, object?>> findings)
    {
        if (raw.RunP95s.Count < 2)
        {
            return null;
        }
        var mean = raw.RunP95s.Average();
        var pct = mean > 0 ? (raw.RunP95s.Max() - raw.RunP95s.Min()) / mean * 100 : 0;
        if (pct > limits.P95VariationPct)
        {
            findings.Add(Finding("run-variation", "warning", "p95_ms", Math.Round(pct, 2), limits.P95VariationPct, Inv($"p95 varies {pct:F2}% over {raw.RunP95s.Count} runs (limit {limits.P95VariationPct:F2}%)")));
        }
        return new Dictionary<string, object?>
        {
            ["count"] = raw.RunP95s.Count,
            ["p95_ms"] = raw.RunP95s,
            ["variation_pct"] = Math.Round(pct, 2),
        };
    }

    private static void Require(IReadOnlyList<string> errors, string name)
    {
        if (errors.Count > 0)
        {
            throw new PerfException("schema-violation", name + " output is invalid: " + errors[0]);
        }
    }

    private static string Inv(FormattableString text) => FormattableString.Invariant(text);

    private static double? Round(double? value) => value is null ? null : Math.Round(value.Value, 3);

    private static Dictionary<string, object?> Finding(string rule, string severity, string subject, object? value, object? limit, string message)
    {
        return new Dictionary<string, object?>
        {
            ["rule"] = rule,
            ["severity"] = severity,
            ["subject"] = subject,
            ["value"] = value,
            ["limit"] = limit,
            ["message"] = message.Length > 300 ? message[..300] : message,
        };
    }

    private static double? Mean(IEnumerable<double?> values)
    {
        var list = values.Where(v => v.HasValue).Select(v => v!.Value).ToList();
        return list.Count == 0 ? null : list.Average();
    }

    private static double? Sum(IEnumerable<double?> values)
    {
        var list = values.Where(v => v.HasValue).Select(v => v!.Value).ToList();
        return list.Count == 0 ? null : list.Sum();
    }

    private static double? Max(IEnumerable<double?> values)
    {
        var list = values.Where(v => v.HasValue).Select(v => v!.Value).ToList();
        return list.Count == 0 ? null : list.Max();
    }

    private static double? Share(double? mean, double meanFrame)
    {
        if (mean is null || meanFrame <= 0)
        {
            return null;
        }
        return Math.Round(Math.Clamp(mean.Value / meanFrame * 100, 0, 100), 1);
    }
}
