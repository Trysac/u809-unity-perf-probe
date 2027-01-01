using System.Globalization;
using System.Text.Json;

namespace Trysac.UnityPerfProbe;

/// <summary>Validates documents against the exact shapes of perf-report.v1 (C3) and tool-report.v1 (C5).</summary>
public static class SchemaValidator
{
    private static readonly string[] C3Keys = ["scene", "duration_s", "warmup_s", "engine_version", "commit", "machine", "profile", "frame_ms", "cpu", "gpu", "memory_mb", "budget", "verdict"];
    private static readonly string[] MachineKeys = ["gpu_class", "cpu_class", "os_family"];
    private static readonly string[] FrameKeys = ["mean", "p50", "p95", "p99", "hitches"];
    private static readonly string[] BudgetKeys = ["p95_ms_max"];
    private static readonly string[] OsFamilies = ["windows", "linux", "macos", "android", "ios", "other"];
    private static readonly string[] Verdicts = ["pass", "fail", "advisory", "not_measured"];
    private static readonly string[] Severities = ["info", "warning", "error"];
    private static readonly string[] C5Keys = ["tool", "tool_version", "date", "inputs", "config_sha256", "verdict", "findings", "summary"];
    private static readonly string[] InputKeys = ["path", "sha256"];
    private static readonly string[] FindingKeys = ["rule", "severity", "subject", "value", "limit", "message"];

    /// <summary>Validates a C3 perf report.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The errors; empty when valid.</returns>
    public static IReadOnlyList<string> ValidateC3(string json)
    {
        var errors = new List<string>();
        using var doc = Parse(json, errors);
        if (doc is null || !Exact(doc.RootElement, "$", C3Keys, errors))
        {
            return errors;
        }
        var r = doc.RootElement;
        Str(r, "scene", 1, 200, errors);
        Number(r, "duration_s", errors, false, 0, double.PositiveInfinity, true);
        Number(r, "warmup_s", errors, false, 0, double.PositiveInfinity, false);
        Str(r, "engine_version", 1, 60, errors);
        Hex(r, "commit", 7, 40, errors);
        if (Exact(r.GetProperty("machine"), "machine", MachineKeys, errors))
        {
            var m = r.GetProperty("machine");
            Str(m, "gpu_class", 0, 80, errors);
            Str(m, "cpu_class", 0, 80, errors);
            Enum(m, "os_family", OsFamilies, errors);
        }
        Str(r, "profile", 0, 120, errors);
        if (Exact(r.GetProperty("frame_ms"), "frame_ms", FrameKeys, errors))
        {
            foreach (var key in FrameKeys)
            {
                Number(r.GetProperty("frame_ms"), key, errors, true, 0, double.PositiveInfinity, false);
            }
            var hitches = r.GetProperty("frame_ms").GetProperty("hitches");
            if (hitches.ValueKind == JsonValueKind.Number && hitches.TryGetDouble(out var count) && count != Math.Floor(count))
            {
                errors.Add("hitches must be an integer or null");
            }
        }
        Number(r, "cpu", errors, true, 0, 100, false);
        Number(r, "gpu", errors, true, 0, 100, false);
        Number(r, "memory_mb", errors, true, 0, double.PositiveInfinity, false);
        if (Exact(r.GetProperty("budget"), "budget", BudgetKeys, errors))
        {
            Number(r.GetProperty("budget"), "p95_ms_max", errors, false, 0, double.PositiveInfinity, true);
        }
        Enum(r, "verdict", Verdicts, errors);
        return errors;
    }

    /// <summary>Validates a C5 tool report.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The errors; empty when valid.</returns>
    public static IReadOnlyList<string> ValidateC5(string json)
    {
        var errors = new List<string>();
        using var doc = Parse(json, errors);
        if (doc is null || !Exact(doc.RootElement, "$", C5Keys, errors))
        {
            return errors;
        }
        var r = doc.RootElement;
        Str(r, "tool", 1, 120, errors);
        Str(r, "tool_version", 1, 60, errors);
        if (!(r.GetProperty("date").ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(r.GetProperty("date").GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out _)))
        {
            errors.Add("date must be an ISO date-time");
        }
        Hex(r, "config_sha256", 64, 64, errors);
        Enum(r, "verdict", Verdicts, errors);
        Str(r, "summary", 1, 200, errors);
        if (r.GetProperty("summary").ValueKind == JsonValueKind.String && r.GetProperty("summary").GetString()!.Contains('\n', StringComparison.Ordinal))
        {
            errors.Add("summary must be a single line");
        }
        Items(r, "inputs", InputKeys, errors, item =>
        {
            Str(item, "path", 1, 300, errors);
            Hex(item, "sha256", 64, 64, errors);
        });
        Items(r, "findings", FindingKeys, errors, item =>
        {
            Str(item, "rule", 1, 120, errors);
            Enum(item, "severity", Severities, errors);
            Str(item, "subject", 1, 300, errors);
            Scalar(item, "value", errors);
            Scalar(item, "limit", errors);
            Str(item, "message", 1, 300, errors);
        });
        return errors;
    }

    private static JsonDocument? Parse(string json, List<string> errors)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            return JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        }
        catch (JsonException)
        {
            errors.Add("invalid JSON");
            return null;
        }
    }

    private static bool Exact(JsonElement o, string path, string[] keys, List<string> errors)
    {
        if (o.ValueKind != JsonValueKind.Object)
        {
            errors.Add(path + " must be an object");
            return false;
        }
        var before = errors.Count;
        foreach (var key in keys.Where(k => !o.TryGetProperty(k, out _)))
        {
            errors.Add(path + " is missing " + key);
        }
        foreach (var p in o.EnumerateObject().Where(p => !keys.Contains(p.Name)))
        {
            errors.Add(path + " has an unknown key " + p.Name);
        }
        return errors.Count == before;
    }

    private static void Items(JsonElement r, string key, string[] keys, List<string> errors, Action<JsonElement> check)
    {
        var list = r.GetProperty(key);
        if (list.ValueKind != JsonValueKind.Array)
        {
            errors.Add(key + " must be an array");
            return;
        }
        foreach (var item in list.EnumerateArray())
        {
            if (Exact(item, key, keys, errors))
            {
                check(item);
            }
        }
    }

    private static void Str(JsonElement o, string key, int min, int max, List<string> errors)
    {
        if (!o.TryGetProperty(key, out var v) || v.ValueKind != JsonValueKind.String)
        {
            errors.Add(key + " must be a string");
            return;
        }
        var length = v.GetString()!.Length;
        if (length < min || length > max)
        {
            errors.Add(key + " has a length out of range");
        }
    }

    private static void Hex(JsonElement o, string key, int min, int max, List<string> errors)
    {
        if (!o.TryGetProperty(key, out var v) || v.ValueKind != JsonValueKind.String || !JsonRead.IsHex(v.GetString() ?? string.Empty, min, max))
        {
            errors.Add(key + " must be a lower-case hex string of the right length");
        }
    }

    private static void Enum(JsonElement o, string key, string[] allowed, List<string> errors)
    {
        if (!o.TryGetProperty(key, out var v) || v.ValueKind != JsonValueKind.String || !allowed.Contains(v.GetString()))
        {
            errors.Add(key + " is not an allowed value");
        }
    }

    private static void Scalar(JsonElement o, string key, List<string> errors)
    {
        if (!o.TryGetProperty(key, out var v) || v.ValueKind is JsonValueKind.Object or JsonValueKind.Array or JsonValueKind.Undefined)
        {
            errors.Add(key + " must be a number, string, boolean or null");
        }
    }

    private static void Number(JsonElement o, string key, List<string> errors, bool nullable, double min, double max, bool exclusiveMin)
    {
        if (!o.TryGetProperty(key, out var v))
        {
            errors.Add(key + " is missing");
            return;
        }
        if (v.ValueKind == JsonValueKind.Null && nullable)
        {
            return;
        }
        if (v.ValueKind != JsonValueKind.Number || !v.TryGetDouble(out var d))
        {
            errors.Add(key + (nullable ? " must be a number or null" : " must be a number"));
            return;
        }
        if (d < min || d > max || (exclusiveMin && d <= min))
        {
            errors.Add(key + " is out of range");
        }
    }
}
