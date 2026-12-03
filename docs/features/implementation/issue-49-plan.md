# Issue 49: Fractional-destination conversion proposal

## Plan before drafting

Base `06d3a6856ab3fe332a7fa1e2fe4740700da3c042`. [#49](https://github.com/gajo357/dsharplang/issues/49) owns approved binary32/binary64/decimal behavior and explicit mixed-type conversions. Its merged #215/#225/#227 representation slices leave conversions open. [DEC-01](DEC-01.md) adopts numerical results, errors, exact pre-round bounds and tie rules, but explicitly leaves conversion entry-point names for a library slice. Independently draft a candidate for fractional destinations in `issue-49-fractional-conversion-proposal.md`; this proposal does not adopt API names or implement conversions. #49 and the integer-destination and numeric-name questions in #48 remain open.

1. Describe a reviewable destination-named interface for `float32`, `float` and `decimal` from the already-specified numeric types, relating it to—but not adopting—the independent #48 candidate. Preserve DEC-01's distinct binary and decimal behavior, including non-finite and range errors.
2. Provide concrete exact-value, rounding, finite-boundary, NaN/infinity, widening and underflow examples and a future acceptance-to-evidence map, including independent exact oracles and evaluation and diagnostic cases. Separate specified outcomes from choices that need review.
3. Limit this slice to plan and proposal. Preserve compiler behavior, existing tests, dependencies, trusted checks and implementation-status claims. Do not silently select grammar, a general overload mechanism, currency policy, serialization or implementation semantics absent from DEC-01.
4. Run bootstrap and full verifier in the Git checkout, guarded compiler/runtime/SQLite checks in a fresh short snapshot, and an exact-base isolated compiler attempt. Record commands, actual evidence and limitations; publish one draft without issue-closing keywords.

## Verification

- `bash .github/ai/bootstrap.sh` passed. `bash .github/ai/verify.sh` in the
  Git checkout passed documentation (158 files, 350 local links) and all 77
  automation tests. Locked restore passed, but the pinned MCR image pull returned
  `Forbidden` before isolated compiler execution. This is not an isolation pass.
- In a fresh short snapshot, `bash scripts/verify-runtime.sh` passed 2 baseline
  and 393 feature tests (505,722-byte feature report), and
  `bash scripts/verify-sqlite.sh` passed 1 baseline and 56 feature tests.
  `bash scripts/verify-compiler.sh` passed 18 baseline and 432 feature tests in
  identity-checked 246/186 partitions (312,157 and 228,857-byte reports).
  Existing tests, per-report limits and trusted verifier were unchanged.
- The exact-base `node .github/ai/verify-compiler.mjs /tmp/TdU
  /tmp/dsharp436-isolated-reports` attempt at
  `06d3a6856ab3fe332a7fa1e2fe4740700da3c042` restored, but the pinned MCR pull
  returned `Forbidden` before the container ran. Hosted exact-head isolation
  remains required.
- A Node.js BigInt comparison confirmed the proposed binary64 just-above-maximum
  input is exactly representable, and checked the binary32/binary64 midpoint
  examples. This checks example arithmetic only, not a D# implementation.

## Scoped slice: decimal arithmetic rounding evidence

Base `a3701207baeb15481d09e8ac797770eb7eca5660`. The decimal operator implementation #215 and adopted DEC-01/#11 are merged. #49 AC3 requires decimal rounding and overflow evidence; the existing decimal suite executes `1m / 6m` but does not independently cover ties-to-even at scale 28. Add a generated-code test for the already-supported same-type decimal multiplication and division at positive and negative half-quantum and neighboring ties. Compute expected rounded quantum counts using exact integer quotient/remainder rather than decimal arithmetic, and separately verify both-sign range overflow and division by zero. This is evidence for merged arithmetic only: #48 remains open, no numeric conversion entry point or mixed-type behavior is selected, and #49 remains open.

Add one feature test, this plan and precisely scoped status evidence; leave compiler, existing tests, dependencies, trusted checks and report guards unchanged. Run the focused generated-code test, bootstrap, full verifier in the actual Git checkout, guarded compiler, runtime and SQLite checks in a fresh short snapshot, and documentation validation. Record actual results and local isolation limits.

### Verification

- The focused generated-code test passed. It checks 152 signed multiplication and
  division rounding assertions using an integer quotient/remainder oracle, including
  18 exact-tie input pairs and 58 non-tie pairs; it also checks symmetric overflow,
  the valid minimum-value negation, and division by zero.
- `bash .github/ai/bootstrap.sh` passed. The full checkout verifier passed
  documentation (172 files, 404 local links) and all 77 automation tests. Locked
  restore passed, but the pinned MCR image pull returned `Forbidden` before the
  isolated compiler container ran; this is not an isolated verification pass.
- In a fresh short snapshot, the guarded compiler verifier passed 18 baseline and
  437 feature tests in 250/187 partitions (318,122 and 230,814 bytes). Comparing
  result test IDs with the source-equivalent prior snapshot found no missing IDs
  and exactly one added ID. The runtime verifier passed 2 baseline and 393 feature
  tests (507,294-byte feature report); SQLite passed 1 baseline and 56 feature
  tests. Existing tests, report limits and trusted verification were unchanged.
