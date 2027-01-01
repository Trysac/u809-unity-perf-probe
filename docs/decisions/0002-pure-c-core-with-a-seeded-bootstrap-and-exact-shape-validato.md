# Pure C# core with a seeded bootstrap and exact-shape validators

Status: accepted (generated, pending human review)

## Context

The probe must give a per-version C3 report with a budget verdict, comparison with a previous version, and no own timers, while the repository can only run dotnet tests without Unity.

## Decision

Keep statistics, parsing, verdicts and report building in a UnityEngine-free core, using linear-interpolation percentiles and a fixed-seed SplitMix64 bootstrap of the p95 difference. Validate C3 and C5 output with hand-written exact-shape validators that mirror the JSON schemas, and keep the Unity sampler as text calling FrameTimingManager.

## Consequences

The core is fully testable in CI. The sampler is untested in Unity (L1). The u804 method is assumed, not verified, until the maintainer checks the parity data. The schema copies must be replaced by the originals.
