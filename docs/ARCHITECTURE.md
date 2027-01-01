# Architecture

The library has three layers.

- **Core** (no UnityEngine): `PerfStats` (percentiles, frame statistics, seeded bootstrap comparison), `RawRun` and `Limits` (bounded, depth-limited parsing), `ReportBuilder` (budget verdict, C3 report, extra file and C5 document), `SchemaValidator` (exact shapes, no other keys at any level).
- **Command**: `ProbeCommand` reads raw samples and a limits file, validates both outputs, and writes only with `--apply`. Paths stay relative to the checked root.
- **Runtime sampler**: `src/Unity/Runtime/PerfSampler.cs.txt` uses `FrameTimingManager` and `ProfilerRecorder`. It is kept as text because this repository builds with dotnet only; it was not tested inside Unity.

Decisions: warm-up samples are dropped before any statistic; a missing measure is null, never 0; a hitch is a frame longer than twice the median; the verdict is `not_measured` (exit 3) when vsync or a frame cap is on or no frame remains; every error is a `PerfException` with a stable `Code`.
