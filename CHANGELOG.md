# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project
adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- Add the Unity package in `unity/` and the `cli/` project.
- Add `--run`, `--previous` and `--group` to join several runs in one report.
- Add the Unity performance probe core: frame statistics, seeded p95 comparison, budget verdict, C3 perf-report.v1, `.extra.json` and C5 tool-report.v1 output, and the `probe` command.
- Initial project structure from the factory utility template.

### Changed

- Use nearest-rank percentiles and a hitch threshold in milliseconds, as `u804-ue-perf-probe-toolset` does.
- Write no C3 file when the limits have no `p95_ms_max`.
- Replace the C3 and C5 schemas with exact copies of the contracts.
