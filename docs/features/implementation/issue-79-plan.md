# Issue 79: Duration conformance and setup planning

## Plan before drafting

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
