# Security notes

## Threat model

`Trysac.UnityPerfProbe` is a pure library without network access. The command writes files only when `--apply` is given, and it never deletes assets, scenes or save files.

Defended:

- **Untrusted input**: raw samples and limits files are parsed with bounded size and depth; malformed input raises a `PerfException` with a stable code (for example `bad-json`, `samples-too-large`, `limits-too-large`).
- **Path handling**: paths are relative to the checked root; outputs hold no local absolute paths.
- **Outputs**: no machine identifiers, personal data or secrets are written.
- **Supply chain**: base class library only; packages are pinned, and the lock files are checked with OSV-Scanner in the gates.
- **Leaked secrets**: `gitleaks` runs locally and in CI; `.env` files are git-ignored.

Not defended:

- The Unity runtime sampler (`PerfSampler.cs.txt`) was not tested inside Unity and is not compiled by this repository.
- The probe does not verify that the executable under test is the intended build; the caller chooses the samples.
- Measurements can be distorted by heat, power mode and background load; the verdict does not detect these beyond the recorded `plugged` and `power_mode` values.
- Publishing to nuget.org needs an account and an API key, which are never stored in the repository.

To report a vulnerability, see [SECURITY.md](../SECURITY.md).
