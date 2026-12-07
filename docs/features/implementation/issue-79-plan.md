# Issue 79: Duration conformance and setup planning

## Proposed Duration binding plan

Base `856a6f40e157633b5af4ea4b861f9c4c17f8238e` includes the reviewed #522
packaging setup. #79 remains open and requires approved source/test paths and
public binding before its implementation can be dispatched. This independent
planning slice will propose those boundaries without adopting a syntax, changing
the compiler, or claiming that the inert setup marker implements Duration.

1. Verify the live #79 prerequisites and the exact current CLI behavior for a
   small set of proposed Duration type and operation examples. Record the
   actual diagnostics, not an inference from the embedded resource.
2. Write `issue-79-duration-binding-proposal.md` to compare concrete binding and
   representation choices against the adopted DEC-01 rules, collision and
   import behavior, single evaluation, checked faults and immutable data
   boundaries. Recommend a reviewable scope and exact candidate source/test
   paths, pinned existing dependencies and trusted checks. Mark all proposed
   integration and source-surface choices unadopted.
3. Map the proposed acceptance examples to #79 without claiming Bytes, other
   value families, serialization or issue completion. Run bootstrap and the
   full verifier, guarded compiler verification in a source-matched external
   archive, documentation checks and `git diff --check`; record exact results
   and the local isolation limitation. Preserve the existing untracked `r/`.
   Leave one draft PR; do not close #79.

### Actual binding-proposal verification

- The initial proposal incorrectly described #79's binding and path decisions
  as requiring owner approval. Review corrected that wording to the issue's
  actual reviewed-decision and path prerequisites; the standing workflow may
  provide the necessary authority without inventing an additional human gate.
  After that documentation-only repair, bootstrap, documentation (192/472)
  and all 127 automation tests passed again; locked restore succeeded and the
  pinned MCR pull remained `Forbidden`. Compiler and test source bytes were
  unchanged from the guarded compiler run recorded below.
- Rechecked #9, #11, #78 and #522 closed and #79 open. A CLI built from an
  exact-source external archive rejected an undeclared `Duration` type with
  `DS2003` and the illustrative `fromTicks` expression with `DS2007`; a
  user-declared immutable `Duration` record checked successfully. The two
  rejected commands exited 1; the user-record check exited 0.
- `bash .github/ai/bootstrap.sh` passed. `bash .github/ai/verify.sh` passed
  documentation validation (192 files, 472 links) and all 127 automation
  tests, then restored locked packages. The pinned MCR image pull returned
  `Forbidden` before isolated compiler execution; this is not an isolated pass.
- `bash scripts/verify-compiler.sh` passed from a source-matched external
  archive: 18 baseline and 498 feature tests (275/223 partitions, 352,276 and
  277,126 bytes). All 498 prior test-name occurrences were retained. The
  pre-existing checkout `r/` path/content digest was unchanged. These checks
  validate the unchanged compiler and proposal; hosted exact-head trusted
  verification remains required, and no Duration behavior is implemented.

## Prior conformance plan (historical)

Base `81f2909e23538b503b30351cb996fef40daff211`. #79 requests standard
immutable value families and says implementation is blocked until relevant
setup is enabled. Its #9/SET-02 and #11/DEC-01 are closed, while #10/SET-03
and #78/LIB-01 are open. This independent planning slice uses the already
adopted DEC-01 `Duration` contract only. It does not implement a value, choose
an unapproved public API, claim #10 or #78 complete, or close #79.

1. Map DEC-01's signed tick representation, exact canonical parse/format and
   checked arithmetic to a focused Duration acceptance fixture matrix,
   including error classification, boundaries and culture independence.
2. Identify candidate implementation/test locations and the currently pinned
   setup as review inputs, not permission to modify project files or introduce
   dependencies. Separate tests of this value from #78 serialization and
   transport contracts; list the exact prerequisites and unresolved integration
   questions before any implementation.
3. Write `issue-79-duration-conformance.md`, with issue-to-slice acceptance
   mapping, explicit exclusions and independently reviewable positive/negative
   examples. Keep other #79 value families, Bytes ownership and time/zone
   acceptance open. Do not change compiler, runtime, API or tests.
4. Run bootstrap and full verifier in the Git checkout, guarded compiler,
   runtime and SQLite checks in a fresh short snapshot, and attempt exact-base
   isolated runtime verification. Record actual results and limitations; leave
   one draft with no issue-closing keyword.

## Verification

- `bash .github/ai/bootstrap.sh` passed. Full `bash .github/ai/verify.sh` in
  the Git checkout passed documentation (167 files, 383 local links) and all
  77 automation tests. Locked restore passed, but the pinned MCR image pull
  returned `Forbidden` before isolated compiler execution; this is not an
  isolation pass.
- In fresh short snapshot `/tmp/HlR`, `bash scripts/verify-runtime.sh` passed
  2 baseline and 393 feature tests (505,722-byte feature report), and
  `bash scripts/verify-sqlite.sh` passed 1 baseline and 56 feature tests.
  `bash scripts/verify-compiler.sh` passed 18 baseline and 433 feature tests
  in identity-checked 247/186 partitions (313,381 and 228,857-byte reports).
  Existing tests, report limits and trusted verification were unchanged.
- Base-anchored `node .github/ai/verify-runtime.mjs /tmp/HlR
  /tmp/dsharp443-isolated-reports`, using the verifier from
  `81f2909e23538b503b30351cb996fef40daff211`, restored but the pinned MCR pull
  returned `Forbidden` before container start. Hosted exact-head isolation is
  still required. These checks validate the proposal and unchanged baseline;
  they do not implement Duration or close #79.
