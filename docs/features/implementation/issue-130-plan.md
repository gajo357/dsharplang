# Issue 130: Result helper acceptance audit

## Task-valued Result boundary, before implementation

Base `1b90efa823264b2826b4d59ba9ced64f92881142`. The owner has closed #42,
but [#130](https://github.com/gajo357/dsharplang/issues/130) still requires the
adopted `map` rule that a returned Task is wrapped without flattening. Current
immutable-data checks reject a Task inside `Result`; #42's closure does not
change that behavior. Prepare `issue-130-task-result-proposal.md` for a narrow
reviewable boundary, not an implementation or issue closure.

1. Trace the adopted `map` signatures, actual Task and generic data restrictions,
   and existing tests. Separate the outer task of an async source from a task
   returned inside the Result, and do not equate either with a task collection.
2. Compare retaining rejection, a narrowly classified execution-only
   `Result<Task<T>, E>`, and broad task-bearing immutable data. Recommend a
   limited boundary only if it can preserve non-escape, capability, effect and
   explicit-observation guarantees; identify implementation questions and owners.
3. Map both source shapes, exact task identity, failure and cancellation,
   callback evaluation, generic substitution, and rejected escape paths to
   required future executable evidence. Preserve existing tests and trusted
   verification; do not modify compiler, test, runtime or public syntax here.
4. Run bootstrap, the full repository verifier and compiler verification; record
   actual results and limits. Leave one draft, with #130 open. Dependencies #31,
   #135, #41, #42 and children #136/#219/#221/#223 are closed; the general #42
   task-collection proposal remains unadopted.

Verification on this slice:

- The current CLI rejected a synchronous task-returning callback mapped over
  `Result<int, string>` with explicitly declared `Result<Task<int>, string>`
  at its return type (`DS2003`); the inferred-return form reported `DS2026`.
  The explicitly declared outer `Task<Result<Task<int>, string>>` form also
  reported `DS2003`. These are observed limitations, not desired diagnostics.
- `bash .github/ai/bootstrap.sh` passed with the pinned SDK. The repository
  verifier passed documentation (188 files, 452 links) and all 121 automation
  checks, then could not pull its pinned MCR image (`Forbidden`); local isolated
  compiler/runtime stages did not run. Exact-head hosted trusted checks remain
  required.
- `bash scripts/verify-compiler.sh` passed 18 compiler and 492 feature tests
  (271/221 partitions), retaining all 492 prior feature test identities. This
  verifies the unchanged implementation, not the proposed task-valued shape.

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
