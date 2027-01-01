# Testing

## Running

```sh
dotnet test Library.sln                # xUnit and FsCheck tests
dotnet run --project scripts/Check --  # every gate, as CI and the factory run it
```

## Existing tests

Test files in `tests/`, namespace `Trysac.UnityPerfProbe.Tests`:

- `CommandTests.cs`: the command entry point, exit codes and the dry-run default.
- `ReportTests.cs`: building the C3 report, the extra file and the C5 document.
- `StatsTests.cs`: percentiles, frame statistics, hitches and the seeded bootstrap comparison, including the `u804-parity` check against an independent reference implementation (not real u804 data).
- `ValidatorTests.cs`: exact-shape validation and rejection of unknown keys.
- `TestData.cs`: shared synthetic sample arrays.

## Policy

- Line coverage of the library (measured by coverlet) must stay at or above 85 %; the gate fails below it. Generated files do not count.
- Tests exercise the public API and assert returned values, thrown exceptions (`Assert.Throws`) and their messages.
- Property tests (FsCheck `[Property]`) state invariants such as idempotence or round trips.
- Tests are deterministic: no network, no wall clock, no dependence on test order.

## Not covered by CI

The Unity runtime sampler and the Unity editor and Play Mode tests are not run in CI and were not tested inside Unity.

## Layout

Tests live in `tests/`. Fixtures and golden files go in `tests/fixtures/` and are copied next to the test assembly (read them from `AppContext.BaseDirectory`).
