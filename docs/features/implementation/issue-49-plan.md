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
