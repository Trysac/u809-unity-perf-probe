# Trysac.UnityPerfProbe

> **Status: L1. The pure C# core is tested with `dotnet test`; the Unity runtime sampler was not tested inside Unity.** Editor and Play Mode tests are not run in CI.

A probe for a fixed scene in the built Unity executable. After a warm-up period it reports frame time statistics (mean, p50, p95, p99, hitches), CPU, GPU, memory and GC figures, estimates the cost of effect groups, and compares the result with a budget. The report follows the C3 `perf-report.v1` contract, with a companion `.extra.json` file and a C5 `tool-report.v1` report.

## Problem

`FrameTimingManager` and the Unity Performance Testing package give raw timings, but nothing produces a per-version report with a budget verdict and a comparison, taken from the built game. This library turns raw frame samples into that report.

## Install

Install from the repository until a package is published:

```
git clone https://github.com/Trysac/u809-unity-perf-probe
dotnet build
```

The Unity sampler is `src/Unity/Runtime/PerfSampler.cs.txt`, a text file that you copy into a Unity project as a `.cs` file. Frame times come from `FrameTimingManager`; the sampler has no timers of its own.

## Usage

```csharp
using Trysac.UnityPerfProbe;
var raw = RawRun.Parse(File.ReadAllText("samples.json"));
var limits = Limits.Parse("""{"p95_ms_max":16.6}""");
var result = ReportBuilder.Build(raw, limits, new string('0', 64), [], DateTimeOffset.UtcNow);
Console.WriteLine(result.Summary + " exit " + result.ExitCode);
```

The command line form is:

```
probe --samples raw-samples.json --limits limits.json --out perf.json --apply
```

Without `--apply` nothing is written. Paths are relative to the checked root. Outputs are `perf.json`, `perf.extra.json` and `perf.tool.json`.

Exit codes: `0` pass or advisory; `1` findings with severity error; `2` usage or configuration error (also a run started in the editor, code `editor-run`); `3` not measured (no frame after warm-up, or vertical sync or a frame cap is on).

Example limits (an example, not a recommendation): `{"p95_ms_max": 16.6, "p95_variation_pct": 5}`. A limits file without `p95_ms_max` produces a `no-limit` finding of severity error.

## Public API

- `RawRun.Parse(string)`: bounded, depth-limited parser for raw samples.
- `Limits.Parse(string)`: parser for the limits file.
- `ReportBuilder.Build(...)`: budget verdict, C3 report, extra file and C5 document.
- `PerfStats`: percentiles (linear interpolation between closest ranks), frame statistics, and a seeded bootstrap comparison (SplitMix64) of the p95 difference with its 95 % interval.
- `SchemaValidator`: exact-shape validation; no keys other than those defined are accepted.
- `ProbeCommand.Run`: command entry point; reads inputs and writes only with `--apply`.
- `ExitCodes.Combine`: combines exit codes across a batch (2 wins, then 3, then 1).
- Every error is a `PerfException` with a stable `Code`.

Limits and behaviour:

- Warm-up samples are dropped before any statistic.
- A missing measure is `null`, never `0`.
- A hitch is a frame longer than twice the median.
- A run with no frame after warm-up, or with vertical sync or a frame cap on, has verdict `not_measured` (exit 3).
- A group cost is always written with `kind` `estimate`, because turning one effect off changes more than one thing.
- Empty input is exit 3, never pass.

## Method

- Percentiles use linear interpolation between closest ranks.
- The comparison with the previous version resamples with a fixed seed (SplitMix64) and reports the 95 % interval of the p95 difference.
- For Play Mode tests use the Unity Performance Testing package; this probe is for the built game.

## Pitfalls

Check that vertical sync and the frame cap are off before measuring. Heat and power mode change results on laptops. Never measure with `-nographics`.

## Security

See [docs/SECURITY.md](docs/SECURITY.md) for the threat model and its limits.

## Schemas

`docs/schemas/` holds copies of the C3 and C5 schemas; the maintainer replaces them with the originals.
