using System.Globalization;
using System.Text.Json;

namespace Trysac.UnityPerfProbe;

internal static class JsonRead
{
    public static PerfException Bad(string name, string code = "bad-input")
    {
        return new PerfException(code, "field '" + name + "' is missing or invalid");
    }

    public static JsonElement Obj(JsonElement o, string name)
    {
        if (o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object)
        {
            return v;
        }
        throw Bad(name);
    }

    public static string Str(JsonElement o, string name)
    {
        if (o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String)
        {
            return v.GetString() ?? string.Empty;
        }
        throw Bad(name);
    }

    public static string Text(JsonElement o, string name, int min, int max)
    {
        var text = Str(o, name);
        return text.Length < min || text.Length > max ? throw Bad(name) : text;
    }

    public static string? OptStr(JsonElement o, string name)
    {
        if (!o.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null)
        {
            return null;
        }
        return Str(o, name);
    }

    public static double Num(JsonElement o, string name, string code = "bad-input")
    {
        if (o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d))
        {
            return d;
        }
        throw Bad(name, code);
    }

    public static double? OptNum(JsonElement o, string name, string code = "bad-input")
    {
        if (!o.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null)
        {
            return null;
        }
        return Num(o, name, code);
    }

    public static double NonNeg(JsonElement o, string name)
    {
        var d = Num(o, name);
        return d < 0 ? throw Bad(name) : d;
    }

    public static double Positive(JsonElement o, string name)
    {
        var d = Num(o, name);
        return d <= 0 ? throw Bad(name) : d;
    }

    public static double? OptNonNeg(JsonElement o, string name)
    {
        var d = OptNum(o, name);
        return d < 0 ? throw Bad(name) : d;
    }

    public static bool? OptBool(JsonElement o, string name)
    {
        if (!o.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null)
        {
            return null;
        }
        return v.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw Bad(name),
        };
    }

    public static List<JsonElement> List(JsonElement o, string name, int max)
    {
        if (!o.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null)
        {
            return [];
        }
        if (v.ValueKind != JsonValueKind.Array)
        {
            throw Bad(name);
        }
        if (v.GetArrayLength() > max)
        {
            throw new PerfException("limit-exceeded", "'" + name + "' has more than " + max.ToString(CultureInfo.InvariantCulture) + " entries");
        }
        return v.EnumerateArray().ToList();
    }

    public static List<double> NumberList(JsonElement o, string name, int max)
    {
        var result = new List<double>();
        foreach (var e in List(o, name, max))
        {
            if (e.ValueKind != JsonValueKind.Number || !e.TryGetDouble(out var d) || !double.IsFinite(d) || d <= 0)
            {
                throw Bad(name);
            }
            result.Add(d);
        }
        return result;
    }

    public static bool IsHex(string text, int min, int max)
    {
        return text.Length >= min && text.Length <= max && text.All(char.IsAsciiHexDigitLower);
    }
}

/// <summary>One raw frame sample; optional measures are null when not available.</summary>
/// <param name="T">Start of the frame, in seconds since the start of the run.</param>
/// <param name="FrameMs">Frame time in ms.</param>
/// <param name="CpuMs">CPU frame time in ms, or null.</param>
/// <param name="GpuMs">GPU frame time in ms, or null (never 0 for unknown).</param>
/// <param name="GcAllocKb">Managed allocation of the frame in KB, or null.</param>
/// <param name="MemoryMb">Memory in MB, or null.</param>
public sealed record Sample(double T, double FrameMs, double? CpuMs, double? GpuMs, double? GcAllocKb, double? MemoryMb);

/// <summary>p95 of a repeat run with one effect group turned off.</summary>
/// <param name="Name">Group name.</param>
/// <param name="P95OffMs">p95 with the group off, in ms.</param>
public sealed record GroupOff(string Name, double P95OffMs);

/// <summary>The raw samples file written by the runtime sampler.</summary>
/// <param name="Scene">Scene name.</param>
/// <param name="DurationS">Run length in seconds.</param>
/// <param name="WarmupS">Warm-up in seconds, excluded from every statistic.</param>
/// <param name="EngineVersion">Engine version.</param>
/// <param name="Commit">Commit, 7 to 40 lower-case hex characters.</param>
/// <param name="GpuClass">GPU class.</param>
/// <param name="CpuClass">CPU class.</param>
/// <param name="OsFamily">OS family.</param>
/// <param name="Profile">Active profile name.</param>
/// <param name="Editor">True when the run was started in the editor.</param>
/// <param name="VsyncOrCap">True when vertical sync or a frame cap is on.</param>
/// <param name="Plugged">Plugged in, or null when unreadable.</param>
/// <param name="PowerMode">Power mode, or null when unreadable.</param>
/// <param name="Samples">The samples.</param>
/// <param name="RunP95s">p95 of each repeat run.</param>
/// <param name="Previous">Frame times of the previous version, or null.</param>
/// <param name="Groups">Repeat runs with a group off.</param>
public sealed record RawRun(
    string Scene,
    double DurationS,
    double WarmupS,
    string EngineVersion,
    string Commit,
    string GpuClass,
    string CpuClass,
    string OsFamily,
    string Profile,
    bool Editor,
    bool VsyncOrCap,
    bool? Plugged,
    string? PowerMode,
    IReadOnlyList<Sample> Samples,
    IReadOnlyList<double> RunP95s,
    IReadOnlyList<double>? Previous,
    IReadOnlyList<GroupOff> Groups)
{
    /// <summary>Largest accepted input length in characters.</summary>
    public const int MaxChars = 32 * 1024 * 1024;

    private const int MaxGroups = 64;
    private const int MaxRuns = 1000;

    private static readonly HashSet<string> OsFamilies = ["windows", "linux", "macos", "android", "ios", "other"];

    /// <summary>Parses the raw samples JSON.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The run.</returns>
    /// <exception cref="PerfException">Too large, malformed or invalid input.</exception>
    public static RawRun Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > MaxChars)
        {
            throw new PerfException("too-large", "samples file is too large");
        }
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        }
        catch (JsonException ex)
        {
            throw new PerfException("bad-input", "samples file is not valid JSON", ex);
        }
        using (doc)
        {
            return FromElement(doc.RootElement);
        }
    }

    private static RawRun FromElement(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new PerfException("bad-input", "samples file must be a JSON object");
        }
        var machine = JsonRead.Obj(root, "machine");
        var duration = JsonRead.Num(root, "duration_s");
        if (duration <= 0)
        {
            throw JsonRead.Bad("duration_s");
        }
        var commit = JsonRead.Str(root, "commit");
        if (!JsonRead.IsHex(commit, 7, 40))
        {
            throw JsonRead.Bad("commit");
        }
        var os = JsonRead.Str(machine, "os_family");
        if (!OsFamilies.Contains(os))
        {
            throw JsonRead.Bad("os_family");
        }
        var samples = new List<Sample>();
        foreach (var s in JsonRead.List(root, "samples", PerfStats.MaxSamples))
        {
            if (s.ValueKind != JsonValueKind.Object)
            {
                throw JsonRead.Bad("samples");
            }
            samples.Add(new Sample(
                JsonRead.NonNeg(s, "t"),
                JsonRead.Positive(s, "frame_ms"),
                JsonRead.OptNonNeg(s, "cpu_ms"),
                JsonRead.OptNonNeg(s, "gpu_ms"),
                JsonRead.OptNonNeg(s, "gc_alloc_kb"),
                JsonRead.OptNonNeg(s, "memory_mb")));
        }
        var groups = new List<GroupOff>();
        foreach (var g in JsonRead.List(root, "groups", MaxGroups))
        {
            if (g.ValueKind != JsonValueKind.Object)
            {
                throw JsonRead.Bad("groups");
            }
            groups.Add(new GroupOff(JsonRead.Text(g, "name", 1, 120), JsonRead.Positive(g, "p95_off_ms")));
        }
        var previous = JsonRead.NumberList(root, "previous_frame_ms", PerfStats.MaxSamples);
        return new RawRun(
            JsonRead.Text(root, "scene", 1, 200),
            duration,
            JsonRead.NonNeg(root, "warmup_s"),
            JsonRead.Text(root, "engine_version", 1, 60),
            commit,
            JsonRead.Text(machine, "gpu_class", 0, 80),
            JsonRead.Text(machine, "cpu_class", 0, 80),
            os,
            JsonRead.Text(root, "profile", 0, 120),
            JsonRead.OptBool(root, "editor") ?? false,
            JsonRead.OptBool(root, "vsync_or_cap") ?? false,
            JsonRead.OptBool(root, "plugged"),
            JsonRead.OptStr(root, "power_mode"),
            samples,
            JsonRead.NumberList(root, "run_p95_ms", MaxRuns),
            previous.Count == 0 ? null : previous,
            groups);
    }
}

/// <summary>The limits file.</summary>
/// <param name="P95MsMax">Budget for the p95 in ms, or null when the file has none.</param>
/// <param name="P95VariationPct">Accepted p95 variation over repeat runs, in percent.</param>
/// <param name="HitchMs">A frame longer than this is a hitch, in ms.</param>
public sealed record Limits(double? P95MsMax, double P95VariationPct, double HitchMs = PerfStats.DefaultHitchThresholdMs)
{
    /// <summary>Default accepted variation in percent.</summary>
    public const double DefaultVariationPct = 5;

    /// <summary>Parses the limits JSON.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The limits.</returns>
    /// <exception cref="PerfException">Malformed or invalid configuration (code bad-config).</exception>
    public static Limits Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > 1_000_000)
        {
            throw new PerfException("too-large", "limits file is too large");
        }
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        }
        catch (JsonException ex)
        {
            throw new PerfException("bad-config", "limits file is not valid JSON", ex);
        }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new PerfException("bad-config", "limits file must be a JSON object");
            }
            var max = JsonRead.OptNum(root, "p95_ms_max", "bad-config");
            if (max <= 0)
            {
                throw JsonRead.Bad("p95_ms_max", "bad-config");
            }
            var variation = JsonRead.OptNum(root, "p95_variation_pct", "bad-config") ?? DefaultVariationPct;
            if (variation < 0)
            {
                throw JsonRead.Bad("p95_variation_pct", "bad-config");
            }
            var hitch = JsonRead.OptNum(root, "hitch_threshold_ms", "bad-config") ?? PerfStats.DefaultHitchThresholdMs;
            if (hitch <= 0)
            {
                throw JsonRead.Bad("hitch_threshold_ms", "bad-config");
            }
            return new Limits(max, variation, hitch);
        }
    }
}
