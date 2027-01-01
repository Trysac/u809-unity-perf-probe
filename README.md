# Trysac.UnityPerfProbe

> **Status: L1. The pure C# core is tested in CI; the Unity package was run by hand in a built Windows player (Unity 6000.3.27f1, mono).** Nothing that needs Unity runs in CI.

A probe for a fixed scene in the built Unity executable. After a warm-up period it reports frame time statistics (mean, p50, p95, p99, hitches), CPU, GPU, memory and GC figures, estimates the cost of effect groups, and compares the result with a budget. The report follows the C3 `perf-report.v1` contract, with a companion `.extra.json` file and a C5 `tool-report.v1` report.

## Problem

`FrameTimingManager` and the Unity Performance Testing package give raw timings, but nothing produces a per-version report with a budget verdict and a comparison, taken from the built game. This library turns raw frame samples into that report.

## Install

Install from the repository until a package is published:

```
git clone https://github.com/Trysac/u809-unity-perf-probe
dotnet build
```

The Unity sampler is the package in `unity/`. Add it to `Packages/manifest.json` and turn on *Project Settings > Player > Frame Timing Stats*:

```json
"com.trysac.unity-perf-probe": "https://github.com/Trysac/u809-unity-perf-probe.git?path=unity"
```

Frame times come from `FrameTimingManager` and memory figures from `ProfilerRecorder`; the sampler has no timers of its own. It does nothing unless the player starts with `-probe-out`.

## Usage

Measure in the built player, never in the editor:

```
game.exe -probe-out run1.json -probe-commit abc1234 -probe-scene Demo -probe-power-mode balanced
```

| Player argument | Meaning | Default |
| --- | --- | --- |
| `-probe-out` | file to write | required |
| `-probe-commit` | version measured | required |
| `-probe-scene` | scene to load | the first scene |
| `-probe-profile` | profile name | active quality level |
| `-probe-power-mode` | power mode of the machine | not recorded |
| `-probe-gpu-class`, `-probe-cpu-class` | hardware class | memory size, thread count |
| `-probe-warmup` | seconds discarded | 5 |
| `-probe-duration` | seconds in total, 1 to 600 | 30 |
| `-probe-off a,b` | groups switched off: `shadows`, or the name of a `ProbeGroup` component | none |

The player exits with `0` when the file is written, `2` for wrong arguments and `3` when it cannot measure (no graphics device, Frame Timing Stats off, or no timings).

From C#:

```csharp
using Trysac.UnityPerfProbe;
var raw = RawRun.Parse(File.ReadAllText("samples.json"));
var limits = Limits.Parse("""{"p95_ms_max":16.6}""");
var result = ReportBuilder.Build(raw, limits, new string('0', 64), [], DateTimeOffset.UtcNow);
Console.WriteLine(result.Summary + " exit " + result.ExitCode);
```

The command is the project in `cli/`. `--run` adds repeats of the same version, `--previous` a run of the version before, and `--group` a run with that group off:

```
dotnet run --project cli -- --samples run1.json --run run2.json --run run3.json --previous old.json --group shadows=noshadows.json --limits limits.json --out perf.json --apply
```

Without `--apply` nothing is written. Paths are relative to the checked root. Outputs are `perf.json`, `perf.extra.json` and `perf.tool.json`.

Exit codes: `0` pass or advisory; `1` findings with severity error; `2` usage or configuration error (also a run started in the editor, code `editor-run`); `3` not measured (no frame after warm-up, or vertical sync or a frame cap is on).

Example limits (an example, not a recommendation): `{"p95_ms_max": 16.6, "p95_variation_pct": 5}`. `hitch_threshold_ms` is optional (50). A limits file without `p95_ms_max` produces a `no-limit` finding of severity error and no C3 file, because the contract requires a budget.

## Public API

- `RawRun.Parse(string)`: bounded, depth-limited parser for raw samples.
- `Limits.Parse(string)`: parser for the limits file.
- `ReportBuilder.Build(...)`: budget verdict, C3 report, extra file and C5 document.
- `PerfStats`: percentiles (nearest rank, as in `u804-ue-perf-probe-toolset`), frame statistics, and a seeded bootstrap comparison (SplitMix64) of the p95 difference with its 95 % interval.
- `SchemaValidator`: exact-shape validation; no keys other than those defined are accepted.
- `ProbeCommand.Run`: command entry point; reads inputs and writes only with `--apply`.
- `ExitCodes.Combine`: combines exit codes across a batch (2 wins, then 3, then 1).
- Every error is a `PerfException` with a stable `Code`.

Limits and behaviour:

- Warm-up samples are dropped before any statistic.
- A missing measure is `null`, never `0`.
- A hitch is a frame longer than `hitch_threshold_ms`.
- A regression against the previous version is a warning; only the budget decides the verdict.
- A run with no frame after warm-up, or with vertical sync or a frame cap on, has verdict `not_measured` (exit 3).
- A group cost is always written with `kind` `estimate`, because turning one effect off changes more than one thing.
- Empty input is exit 3, never pass.

## Method

- Percentiles use the nearest rank, so Unity and Unreal reports of the same frames agree.
- The comparison with the previous version resamples with a fixed seed (SplitMix64) and reports the 95 % interval of the p95 difference.
- For Play Mode tests use the Unity Performance Testing package; this probe is for the built game.

## Pitfalls

The sampler turns vertical sync and the frame cap off and checks the two settings on every measured frame. It cannot see a limit forced by the graphics driver: Unity 6 reports a sync interval of 1 on Direct3D 12 even when frames take 1 ms. GC allocation per frame is only available in a development build; a release build writes null. A development build is slower, so use it for that figure and not for frame times. The scene must move by itself and always in the same way. Lights and objects created after the start are not switched off by `-probe-off`. Heat and power mode change results on laptops. Never measure with `-nographics`.

## Security

See [docs/SECURITY.md](docs/SECURITY.md) for the threat model and its limits.

## Schemas

`docs/schemas/` holds exact copies of the C3 and C5 contracts.

| File | SHA-256 |
| --- | --- |
| `c3-perf-report.v1.schema.json` | `4290d05fb085ced605114c830c09b837768dc872966f5c759a9bdb0fdb343c85` |
| `c5-tool-report.v1.schema.json` | `f02112787ac614e62a795cd60e159a6399c6a4866e74eb1d4458455fc00cd3a2` |
