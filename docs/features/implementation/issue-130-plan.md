# Issue 130: Result helper acceptance audit

## Plan before implementation

Base `5348f2795993b40f431fe971531b2106d286dfed`. Issue #130 requires
synchronous and asynchronous Result composition evidence and keeps the parent
open until its slices pass. Its dependency wording names #41 and #42; #41 is
closed, but #42 remains open at its separately proposed task-valued collection
boundary. The four helper children #136, #219, #221 and #223 are closed. This
independent evidence audit examines the already-merged implementation and tests;
it does not waive #42, adopt task collections, change behavior or close #130.

1. Inspect the current prelude and the executed generated-code tests for each
   helper, both outcomes, the four `andThen` combinations, eager evaluation,
   once-only invocation, faults/cancellation and nullable/Option/nested values.
2. Map each parent acceptance criterion to specific test methods and merged
   child issues, identifying precisely where aggregate registration invokes the
   async tests. Separate observed evidence from untested combinations or an
   open dependency; do not infer a green test from a source file alone.
3. Write `issue-130-acceptance-audit.md` with this map, explicit remaining
   decision and dependency boundaries, and reproducible focused verification.
   Update this plan with actual results. Preserve implementation, existing
   tests, status claims, public API, dependencies and trusted verification.
4. Run bootstrap and the full verifier in the actual Git checkout, guarded
   compiler/runtime/SQLite checks in a fresh short snapshot, and attempt
   exact-base isolated compiler verification. Record the actual outcomes; open
   one draft without an issue-closing keyword.

## Verification

- Bootstrap passed. The full `.github/ai/verify.sh` run in the Git checkout
  passed documentation (164 files, 372 local links) and all 77 automation
  tests. Locked restore passed, but the pinned MCR image pull returned
  `Forbidden` before an isolated compiler container ran; this is not an
  isolation pass.
- In fresh short snapshot `/tmp/CSm`, `scripts/verify-runtime.sh` passed 2
  baseline and 393 feature tests (505,722-byte feature report), and
  `scripts/verify-sqlite.sh` passed 1 baseline and 56 feature tests.
  `scripts/verify-compiler.sh` passed 18 baseline and 433 feature tests in
  identity-checked 247/186 partitions (313,381 and 228,857-byte reports).
  The guarded TRX records both `Synchronous Result composition` and the
  `Scoped resources follow C# disposal semantics` aggregate as passed; the
  latter awaits the async helper suites listed in the audit. Existing tests,
  verifier and report limits were unchanged.
- The base-anchored `node .github/ai/verify-compiler.mjs /tmp/CSm
  /tmp/dsharp441-isolated-reports` attempt, using the verifier from
  `5348f2795993b40f431fe971531b2106d286dfed`, restored but the pinned MCR pull
  returned `Forbidden` before container start. Hosted exact-head isolation is
  still required. This evidence does not close #130 or waive open #42.
