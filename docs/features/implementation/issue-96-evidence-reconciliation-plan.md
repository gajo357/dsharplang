# Issue 96: reconcile diagnostic evidence

Base: `ef1c90cb1491e9878384ffe0f7159ef45f05bf6b`.

The original actor diagnostic baseline is explicitly dated but its opening and
remaining-work text can be mistaken for the present state. Since that audit,
the owner closed #52 and #53 after proposal-only work, and #96 gained a source
compatibility decision, backend failure reporting and further parity evidence.
Reconcile the current acceptance map with the merged decisions, implementation
and tests while retaining the original measured examples as historical data.

1. Inspect the current #96 issue, source and named tests, plus the merged
   decision and evidence plans. Map AC1 source coordinates and API/CLI parity,
   AC2 backend failure and unsupported forms, and AC3 existing invalid-contract
   cases to specific evidence and unimplemented boundaries.
2. Add a current evidence map, and identify the original audit as a historical
   snapshot. Do not claim policy syntax, HTTP Dispatch, a DS1005 recognizer or
   complete issue acceptance from proposal-only closures or selected tests.
3. Preserve compiler, CLI, tests, dependencies and trusted checks. Run bootstrap,
   full verification and the guarded compiler script from a source-matching
   external snapshot; record actual results and leave #96 open.

## Verification

- Bootstrap passed in a verified external source-matching snapshot.
  Documentation checks passed for 233 files and 569 local links, and all 127
  automation checks passed. The full verifier then reached isolated compiler
  verification, where the pinned MCR image pull returned `Forbidden`; no
  isolated success is claimed.
- The unchanged compiler script passed 18 baseline and 516 feature tests in
  291/225 partitions, retaining all previous feature identities. Reports were
  368,054 and 275,619 bytes. No existing tests, checks or guards were changed;
  exact-head hosted trusted-base and real failure/clean pilots remain required.
