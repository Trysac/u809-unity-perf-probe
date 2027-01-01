# Architecture

The library has three layers.

- **Core** (no UnityEngine): `PerfStats` (percentiles, frame statistics, seeded bootstrap comparison), `RawRun` and `Limits` (bounded, depth-limited parsing), `ReportBuilder` (budget verdict, C3 report, extra file and C5 document), `SchemaValidator` (exact shapes, no other keys at any level).
- **Command**: `ProbeCommand` reads raw samples and a limits file, validates both outputs, and writes only with `--apply`. Paths stay relative to the checked root.
- **Unity package**: `unity/` reads `FrameTimingManager` and `ProfilerRecorder` in the built player and writes the raw samples. It holds no statistics and does not reference the core; the JSON file is the only link. This repository builds with dotnet only, so CI does not compile it.

Decisions: warm-up samples are dropped before any statistic; a missing measure is null, never 0; a hitch is a frame longer than `hitch_threshold_ms` (50 by default); the verdict is `not_measured` (exit 3) when vsync or a frame cap is on or no frame remains; every error is a `PerfException` with a stable `Code`.
