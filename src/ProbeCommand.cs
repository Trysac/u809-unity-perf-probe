using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Trysac.UnityPerfProbe;

/// <summary>The command that reads raw samples and writes the C3 report, the extra file and the C5 report.</summary>
public static class ProbeCommand
{
    /// <summary>Usage text.</summary>
    public const string Usage = "usage: probe --samples <raw.json> --limits <limits.json> [--run <raw.json>]... [--previous <raw.json>] [--group <name>=<raw.json>]... [--out <report.json>] [--tool-report <path>] [--seed <n>] [--apply]";

    /// <summary>Runs the command; nothing is written without <c>--apply</c>.</summary>
    /// <param name="args">Arguments.</param>
    /// <param name="root">The checked root; every path is relative to it.</param>
    /// <param name="stdout">Readable summary.</param>
    /// <param name="stderr">Errors.</param>
    /// <param name="now">The report date.</param>
    /// <returns>The exit code: 0 pass or advisory, 1 error findings, 2 usage or configuration, 3 not measured.</returns>
    public static int Run(IReadOnlyList<string> args, string root, TextWriter stdout, TextWriter stderr, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        try
        {
            return Execute(args, root, stdout, now);
        }
        catch (PerfException ex)
        {
            stderr.WriteLine(ex.Code + ": " + ex.Message);
            if (ex.Code == "usage")
            {
                stderr.WriteLine(Usage);
            }
            return ExitCodes.Usage;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            stderr.WriteLine("io-error: cannot read or write a file");
            return ExitCodes.Usage;
        }
    }

    private static int Execute(IReadOnlyList<string> args, string root, TextWriter stdout, DateTimeOffset now)
    {
        string? samples = null;
        string? limits = null;
        string? tool = null;
        string? previous = null;
        var runs = new List<string>();
        var groups = new List<(string Name, string Path)>();
        var output = "perf-report.json";
        var apply = false;
        ulong seed = 42;
        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--run":
                    runs.Add(Value(args, ref i));
                    break;
                case "--previous":
                    previous = Value(args, ref i);
                    break;
                case "--group":
                    groups.Add(GroupArgument(Value(args, ref i)));
                    break;
                case "--apply":
                    apply = true;
                    break;
                case "--samples":
                    samples = Value(args, ref i);
                    break;
                case "--limits":
                    limits = Value(args, ref i);
                    break;
                case "--out":
                    output = Value(args, ref i);
                    break;
                case "--tool-report":
                    tool = Value(args, ref i);
                    break;
                case "--seed":
                    if (!ulong.TryParse(Value(args, ref i), NumberStyles.None, CultureInfo.InvariantCulture, out seed))
                    {
                        throw new PerfException("usage", "--seed must be a non-negative integer");
                    }
                    break;
                default:
                    throw new PerfException("usage", "unknown argument");
            }
        }
        if (samples is null || limits is null)
        {
            throw new PerfException("usage", "--samples and --limits are required");
        }
        var rootFull = Path.GetFullPath(root);
        var samplesBytes = ReadBounded(rootFull, samples);
        var limitsBytes = ReadBounded(rootFull, limits);
        var parsedLimits = Limits.Parse(Encoding.UTF8.GetString(limitsBytes));
        var limitsHash = Hash(limitsBytes);
        List<InputFile> inputs = [new InputFile(Normalize(samples), Hash(samplesBytes)), new InputFile(Normalize(limits), limitsHash)];
        RawRun Load(string path)
        {
            var bytes = ReadBounded(rootFull, path);
            inputs.Add(new InputFile(Normalize(path), Hash(bytes)));
            return RawRun.Parse(Encoding.UTF8.GetString(bytes));
        }
        var raw = RunSet.Merge(
            RawRun.Parse(Encoding.UTF8.GetString(samplesBytes)),
            runs.Select(Load).ToList(),
            previous is null ? null : Load(previous),
            groups.Select(g => (g.Name, Load(g.Path))).ToList());
        var outputFull = Resolve(rootFull, output);
        var extraRel = Path.ChangeExtension(output, ".extra.json");
        var toolRel = tool ?? Path.ChangeExtension(output, ".tool.json");
        var extraFull = Resolve(rootFull, extraRel);
        var toolFull = Resolve(rootFull, toolRel);
        var result = ReportBuilder.Build(raw, parsedLimits, limitsHash, inputs, now, seed);
        stdout.WriteLine("verdict: " + result.Verdict);
        stdout.WriteLine(result.Summary);
        if (apply)
        {
            if (result.C3Json is null)
            {
                File.Delete(outputFull);
            }
            else
            {
                Write(outputFull, result.C3Json);
                stdout.WriteLine("wrote " + Normalize(output));
            }
            Write(extraFull, result.ExtraJson);
            Write(toolFull, result.ToolJson);
            stdout.WriteLine("wrote " + Normalize(extraRel));
            stdout.WriteLine("wrote " + Normalize(toolRel));
        }
        else
        {
            stdout.WriteLine("dry run: nothing written, pass --apply to write the reports");
        }
        return result.ExitCode;
    }

    private static (string Name, string Path) GroupArgument(string text)
    {
        var at = text.IndexOf('=', StringComparison.Ordinal);
        if (at < 1 || at > 120 || at == text.Length - 1)
        {
            throw new PerfException("usage", "--group must be <name>=<samples file>");
        }
        return (text[..at], text[(at + 1)..]);
    }

    private static string Value(IReadOnlyList<string> args, ref int index)
    {
        if (index + 1 >= args.Count)
        {
            throw new PerfException("usage", args[index] + " needs a value");
        }
        index++;
        return args[index];
    }

    private static string Normalize(string relative) => relative.Replace(Path.DirectorySeparatorChar, '/');

    private static string Resolve(string rootFull, string relative)
    {
        if (relative.Length is 0 or > 300)
        {
            throw new PerfException("bad-path", "paths must have 1 to 300 characters");
        }
        if (Path.IsPathRooted(relative) || relative.Split(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar).Contains(".."))
        {
            throw new PerfException("bad-path", "paths must be relative to the checked root and stay inside it");
        }
        var full = Path.GetFullPath(Path.Combine(rootFull, relative));
        if (!full.StartsWith(rootFull, StringComparison.Ordinal))
        {
            throw new PerfException("bad-path", "paths must stay inside the checked root");
        }
        return full;
    }

    private static byte[] ReadBounded(string rootFull, string relative)
    {
        var info = new FileInfo(Resolve(rootFull, relative));
        if (!info.Exists)
        {
            throw new PerfException("missing-file", "file not found: " + Normalize(relative));
        }
        if (info.Length > RawRun.MaxChars)
        {
            throw new PerfException("too-large", "file is too large: " + Normalize(relative));
        }
        return File.ReadAllBytes(info.FullName);
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static void Write(string fullPath, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
    }
}
