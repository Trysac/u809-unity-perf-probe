# Measure with the method of the Unreal probe

Status: accepted

## Context

The first version used interpolated percentiles and called a hitch any frame over twice the median. `u804-ue-perf-probe-toolset` uses the nearest rank and a threshold in milliseconds, so the same frames gave different figures in the two engines. The sampler was a text file that no compiler had read, and the command could not join several runs.

## Decision

- Percentiles use the nearest rank, and a hitch is a frame over `hitch_threshold_ms` (50 by default). The bootstrap uses the same index formulas as u804. The generator is SplitMix64, not Python's, so intervals agree in method but not digit by digit.
- Only p95 is compared with the previous version. A regression is a warning; the budget decides the verdict.
- Without `p95_ms_max` no C3 file is written, because the contract requires a budget.
- The schemas are exact copies of the contracts; the README records their SHA-256.
- The sampler is a Unity package. It takes `cpuFrameTime` as the frame time, which Unity documents as the time between the ends of two frames, waits included. A GPU time of 0 means that it is not available and is written as null.

## Consequences

Reports from both engines can be read side by side. A limit forced by the graphics driver is not detected, because `FrameTiming.syncInterval` is 1 in a Direct3D 12 player with vertical sync off. GC allocation is null in release builds, where Unity does not offer the counter. Unity reports frame timings a few frames late, so memory figures are paired with a slightly older frame. The cost of a group is an estimate, because switching it off changes more than one thing.
