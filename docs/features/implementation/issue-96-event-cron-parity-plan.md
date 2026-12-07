# Issue 96: Event and Cron diagnostic parity

## Plan before implementation

Base `499f922d9be021ebea19f78c755d64b4f420827c`. Open
[#96](https://github.com/gajo357/dsharplang/issues/96) AC1 and AC3 require
located diagnostics and coverage for invalid trigger contracts. Existing
Event/Cron compiler tests cover their semantics, while the current CLI/API
parity work covers Queue and actor invocation diagnostics. The already merged
Event and Cron descriptor slices support independent cross-file verification;
owner-closed #52/#53 proposal-only work does not supply HTTP Dispatch or policy
grammar. No unsupported-draft recognizer is selected by this slice.

Add one new feature test file with four cases: Event and Cron input/Handle
mismatch, duplicate Event message contract, and duplicate Cron name. In each,
compile a multi-file source set in both input orders and assert the existing
DS2044/DS2045 code, original path, full token span and expected Handle
signature/location. Compare the shared compiler result with actual CLI `check`
and rejected `compile`, including no generated output; include a valid combined
Event/Cron control. Preserve compiler, public APIs, previous tests and trusted
checks. This is bounded evidence of existing source diagnostics, not runtime
subscription/scheduling, an implementation of HTTP/policies, or completion of
#96. Update the issue plan and implementation status with exactly observed scope.

Before writing tests, inspect and probe the current CLI from a verified external
archive to record actual codes, spans and output; use no guessed new diagnostic.
Run focused tests, bootstrap, full verifier and unchanged compiler verifier only
from a verified external source-matching archive with external reports. Compare
prior and new feature identities, record exact outcomes and isolation limits,
and require exact-head hosted trusted checks. Leave one unmerged draft with no
premature closure.

## Verification

- An external archive at the reviewed base confirmed the existing Event/Cron
  mismatch and duplicate codes and expected Handle locations before the test
  was written. All four focused cases passed from the candidate archive. Each
  exercises both source orders, exact API span/message and actual CLI check and
  compile rejection, plus a valid combined descriptor control; no delivery or
  schedule execution is claimed.
- Bootstrap passed. Documentation validation passed for 218 files and 529 local
  links; all 127 automation tests passed and locked restore completed. The pinned
  MCR SDK image pull returned `Forbidden` before isolated compiler execution.
  Exact-head hosted trusted checks and failure/clean pilots remain required.
- The unchanged standalone compiler verifier exited 0 from the source-matching
  archive: 18 baseline and 508 feature tests (284/224), no failures or skips.
  Both partitions retained all 504 previous test identities and the first added
  exactly the four named cases; reports were 358834 and 274373 bytes. Existing
  tests, compiler behavior, dependencies and trusted guards were not changed.
