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

## Scoped slice: decimal coefficient-boundary rounding

Base `3c131d44a7fa9cebe0b1a193453e0aea91933e25`. The #215 decimal operators and DEC-01/#11 are merged. The prior scale-28 evidence exercises rounding near zero, but not rounding where the 96-bit coefficient bound forces a large result to discard fractional digits. Independently execute already-supported multiplication and division for positive and negative inputs near that bound, checking exact ties and neighboring remainders at multiple scales using a BigInteger rational oracle. Preserve #48's unresolved conversion and name decisions and leave #49 open; this is not new conversion behavior.

Add a separate generated-code feature test and precise status evidence. Keep the compiler, existing tests, dependencies, trusted checks and guards unchanged. Run the focused test, bootstrap, full checkout verifier, guarded compiler/runtime/SQLite checks in a fresh short snapshot, and documentation validation. Record actual results and local isolation limitations.

### Verification

- The focused generated-code test passed: 640 multiplication/division assertions
  over 320 input pairs at four scales and both signs. The exact rational oracle
  identifies 48 ties rounded up, 24 ties rounded down and 248 non-ties; it also
  checks that coefficient capacity limits the available fractional precision.
- Bootstrap passed. The full Git-checkout verifier passed documentation (172
  files/404 local links) and 77 automation tests. Locked restore passed, but the
  pinned MCR image pull returned `Forbidden` before the isolated compiler
  container started; this is not an isolated verification pass.
- The fresh short-snapshot compiler verifier passed 18 baseline and 438 feature
  tests, in 251/187 guarded partitions (319,846/231,188 bytes). Comparing result
  IDs to the source-equivalent prior snapshot found no missing IDs and exactly
  one added test. Runtime passed 2 baseline and 393 feature tests (508,080-byte
  feature report); SQLite passed 1 baseline and 56 feature tests. Existing tests,
  report limits and trusted verification remain unchanged.

## Fractional-destination conversion decision

Base `fb9c04f5d2d8f2010e4d145779ff45722d954cb8`. #11/DEC-01 and the #215/#225/#227 representation slices are closed; #48 was marked completed after #499, but its other integer-destination operations are not assumed implemented. #437 left the fractional-destination names proposed, while #497 reviewed the related integer-destination family. Review a coherent, independently scoped decision for `Numeric.toFloat32`, `Numeric.toFloat` and `Numeric.toDecimal`, including typed source selection and identity, without claiming any conversion implementation.

Write `issue-49-fractional-conversion-decision.md`, link it from the prior proposal and record this plan. Preserve DEC-01's exact pre-round range checks, nearest-even, typed errors, finite widening and nonfinite rules. Use the same qualified standard module and explicit import/lookup boundary as the reviewed #48 decision; do not add general overloading, implicit promotion, source-specific casts, parsing or lifting. Identify separately the still-unresolved signed-zero/underflow representation details and exact implementation evidence; no decimal/binary representation decision, integer conversion implementation or DEC-02 compatibility change follows. #49 remains open until its actual acceptance is met.

Run bootstrap, full checkout verifier and guarded compiler check from a fresh short snapshot; record actual results, prior test identities, report sizes and the isolation limit. Preserve source, existing tests, dependencies and trusted verification. Hosted exact-head checks and real failure/clean pilots are required before review.

### Verification

- `bash .github/ai/bootstrap.sh` passed. The full checkout verifier passed
  documentation (186 files and 440 local links) and all 121 automation tests.
  The pinned MCR image pull returned `Forbidden` before the isolated compiler
  container started, so this was not an isolated verification pass.
- The guarded compiler verifier exited successfully in a fresh short snapshot:
  18 baseline and 467 feature tests passed, with 268/199 feature partitions
  (341,481/245,824-byte reports). All 467 test identities from the preceding
  verified run were retained, with no additions or removals.
- Independent numeric checks confirmed the two integer-to-binary midpoint
  examples and the exact pre-round binary32 and decimal boundary examples.
  Existing source, tests, dependencies, trusted verifiers and guards are
  unchanged. Hosted exact-head checks and trusted pilots remain required.

## Scoped slice: binary32 widening and binary64 identity

Base `4ee2a5e0ff39df08cca942bd9e819ae06c5867ee` includes the reviewed
fractional-destination entry-point decision. Implement a first bounded
`Numeric.toFloat` slice for checked `float32` and `float` operands only:
finite binary32 widens exactly, finite binary64 retains its value, and both
binary source types preserve infinity and NaN classification. Explicit import,
source-typed selection, once-only argument evaluation, fault propagation and
ordinary user-name precedence follow the adopted decision. Preserve all prior
tests and compilation behavior. Other nine numeric sources, the other two
fractional destinations, signed-zero/underflow representation guarantees and
#49 completion remain outside this slice and are not claimed as implemented.

Add a dedicated feature test executing generated code on zeros, normal and
subnormal finite boundaries, extrema, infinities and NaNs; check typing,
import/lookup and rejection of unsupported inputs and call shapes. Exercise
once-only evaluation, propagation and ordinary user-module precedence. Update
implementation status only for the tested slice. Modify the compiler's Numeric
resolution/binding and C# generation narrowly; preserve SDK, dependencies,
trusted verifiers, tests and guards. Run the focused tests, bootstrap, full
checkout verifier, and guarded compiler verifier in a fresh short snapshot. Record
actual results, exact prior test identities and any local isolation limit; hosted
exact-head checks and trusted failure/clean pilots remain required.

### Verification

- The three focused feature tests passed with an independent IEEE-field oracle
  for binary32 widening and exact edge cases for binary64 identity; they cover
  nonfinite values, once-only evaluation, early return, awaited arguments, fault
  propagation, explicit import, invalid calls and user-name precedence. All six
  pre-existing `Numeric.toByte` feature tests also passed unchanged.
- Bootstrap passed. The full checkout verifier passed documentation (186 files,
  441 local links) and all 121 automation tests. Its isolated compiler stage
  could not start because the pinned MCR image pull returned `Forbidden`.
- The guarded compiler verifier exited 0 in a fresh short snapshot with the
  strengthened test: 18 baseline and 470 feature tests passed in 268/202
  partitions, with 341,481/249,532-byte reports. All 467 prior feature test
  identities were preserved and exactly three were added. An earlier local
  snapshot run was interrupted before completion and is not counted as a pass.
  Existing tests, dependencies, report guards and trusted verifiers are unchanged;
  exact-head hosted verification and trusted failure/clean pilots remain required.

## Scoped slice: integer to binary64

Base `c214b003bd2b43586231e8ca65c1dbdfaba5e989` includes the reviewed
fractional conversion decision and binary-source `Numeric.toFloat` slice.
Extend this operation to the eight already checked integer source types.
Use nearest-representable binary64 with ties to even, as required by DEC-01;
all these finite integers are in range. Preserve explicit import, checked source
selection, once-only argument evaluation, normal fault propagation, ordinary
name precedence and typed `Result<float, ValueError>`. Decimal-to-binary64,
other destinations and signed-zero/underflow representation guarantees remain
outside this slice. No implicit conversion or #49 completion is claimed.

Modify the Numeric binder/emitter narrowly and add generated-code tests for all
eight source types and independent BigInteger/bit-based expected binary64
rounding, with boundary neighbors and both halfway directions around 2^53 and
larger magnitudes including signed and unsigned endpoints. Exercise invalid
calls, lookup, once/await/fault where relevant. The prior #501 test deliberately
rejects integer input while it is not implemented: first verify the resulting
failure, then replace only that obsolete assertion with an unsupported decimal
case, retaining every unrelated rejection and old assertion. Update precise
implementation status. Keep dependencies, guards, trusted verification and all
other existing tests unchanged. Run focused tests, bootstrap, full checkout
verifier and guarded compiler verifier in a fresh short snapshot; record actual
results and exact previous test identities. Hosted exact-head checks and trusted
failure/clean pilots remain required.

### Verification

- Before updating the temporary unsupported-input expectation, the existing
  `ImportsUnsupportedSourcesAndUserPrecedenceAreChecked` test failed at
  `Assert.Null` when `Numeric.toFloat(1)` correctly compiled. Only that obsolete
  rejection input was changed to `1m`; decimal and all other unrelated rejection
  cases remain. The two new integer tests and the three prior widening tests
  passed together; all six pre-existing `Numeric.toByte` tests also passed.
- The integer-to-binary64 oracle builds IEEE result bits from exact BigInteger
  quotient, remainder and tie parity. Generated code was checked for 45 boundary
  inputs across eight types plus 1,024 deterministic signed/unsigned 64-bit
  inputs, including both midpoint directions, adjacent values and endpoints.
  Integer argument once-only evaluation, await and faults were executed.
- Bootstrap passed. The full checkout verifier passed documentation (186 files,
  441 local links) and all 121 automation tests. The pinned MCR image pull
  returned `Forbidden` before the isolated compiler stage could start.
- The guarded compiler verifier exited 0 in a fresh short snapshot: 18 baseline
  and 472 feature tests passed in 268/204 partitions (341,481/252,008-byte
  reports). All 470 prior test identities were retained and two added. One prior
  identity has the single intentional assertion-input update described above;
  all other existing assertions, dependencies, report guards and trusted
  verifiers are unchanged. Exact-head hosted checks and trusted failure/clean
  pilots remain required.

## Scoped slice: binary64 narrowing and binary32 identity

Base `ad72a4468c58a098d8b5d642bb66275bf24b6679` contains the reviewed
fractional-conversion decision and the preceding `Numeric.toFloat` slices.
Implement `Numeric.toFloat32` for `float` and `float32` source values only.
DEC-01 requires finite binary64 input to be checked against exact binary32
finite range before rounding; in-range values round to nearest binary32, ties
to even. Binary nonfinite values remain nonfinite and finite identity retains
its numeric value. Explicit import, checked source selection, once-only argument
evaluation, faults and ordinary name precedence follow the reviewed decision.
Integer and decimal sources for this destination, `toDecimal`, signed-zero and
underflow-to-zero representation guarantees, and #49 completion remain open.

Add the narrowly scoped Numeric resolver, binder and generated helper, retaining
existing tests and verifier safeguards. Generated-code tests use an independent
BigInteger rational/bit oracle for binary64 narrowing (normal/subnormal ties,
zero, in-range values adjacent to maximum, both out-of-range signs, infinities
and NaN), plus binary32 identity, once-only/await/faults and invalid input and
lookup coverage. Update implementation status only for tested behavior. Run
focused tests, bootstrap, full checkout verifier and guarded compiler verifier
in a fresh short snapshot; record actual results, prior test identities and the
local isolation limit. Hosted exact-head checks and trusted pilots remain
required.

### Verification

- Three focused tests passed, including generated-code checks against an
  independent exact BigInteger binary-rational rounding oracle for 21 boundary
  and special binary64 values plus 2,048 deterministic bit-pattern samples.
  The tests cover exact maximum and adjacent out-of-range inputs on both signs,
  normal and subnormal ties, nonfinite classification and binary32 identity,
  plus once-only evaluation, early return, await, faults, invalid calls and
  user-name precedence. All 11 existing Numeric feature tests passed unchanged.
- Bootstrap passed. The full checkout verifier passed documentation (186 files,
  441 local links) and all 121 automation tests. The pinned MCR image pull
  returned `Forbidden` before its isolated compiler stage could start.
- The guarded compiler verifier exited 0 in a fresh short snapshot: 18 baseline
  and 475 feature tests passed in 268/207 partitions (341,481/255,674-byte
  reports). All 472 prior feature test identities were retained, with three
  added. Existing tests, dependencies, report guards and trusted verifiers are
  unchanged. Exact-head hosted checks and trusted failure/clean pilots remain
  required.

## Scoped slice: integer to binary32

Base `5a9469a2c84de04ac4d497d07b44f73c7b41d361` includes the reviewed
fractional conversion decision and binary `Numeric.toFloat32` slices. Extend
this operation to the eight already checked integer source types. DEC-01 requires
nearest-representable binary32 with ties to even; all eight integer ranges are
finite and fit binary32's finite range. Preserve explicit import, checked source
selection, once-only argument evaluation, normal fault propagation, ordinary
name precedence and typed `Result<float32, ValueError>`. Decimal-to-binary32,
`toDecimal`, signed-zero/underflow representation guarantees and #49 completion
remain outside this slice; no implicit conversions are added.

Modify the Numeric binder/emitter narrowly and add generated-code tests covering
all eight widths against independent BigInteger/bit-based nearest-even results,
especially integer values immediately around float32 midpoints that expose
possible double rounding through binary64, with both signs and unsigned endpoints.
Exercise evaluation, await and fault behavior. The prior #503 test deliberately
rejects an integer while unsupported: first verify that it fails when integer
input is enabled, then replace only that obsolete input with a still-invalid
boolean while retaining the adjacent decimal and unrelated rejections. Update
precise implementation status. Keep other tests, dependencies, trusted
verification and guards unchanged. Run focused tests, bootstrap, full checkout
verifier and the guarded compiler verifier in a fresh short snapshot; record
actual results, previous test identities and the local isolation limit. Hosted
exact-head checks and trusted failure/clean pilots remain required.

### Verification

- Before updating the temporary unsupported-input expectation, the existing
  `ImportsInvalidSourcesAndUserPrecedenceAreChecked` test failed at `Assert.Null`
  when `Numeric.toFloat32(1)` correctly compiled. Only that obsolete rejection
  input was changed to `true`; the adjacent unsupported decimal input and all
  unrelated rejections remain. The two new integer tests and three prior binary
  narrowing tests passed together; all 11 other Numeric feature tests passed.
- The independent BigInteger oracle constructs binary32 bits from exact integer
  quotient, remainder and tie parity. Generated code was checked for 50 boundary
  inputs across eight widths and 1,024 deterministic signed/unsigned 64-bit
  inputs. The boundaries include values one unit either side of binary32
  midpoints near 2^62 and 2^63, which detect double rounding through binary64.
  Integer argument once-only evaluation, await and faults were executed.
- Bootstrap passed. The full checkout verifier passed documentation (186 files,
  441 local links) and all 121 automation tests. The pinned MCR image pull
  returned `Forbidden` before the isolated compiler stage could start.
- The guarded compiler verifier exited 0 in a fresh short snapshot: 18 baseline
  and 477 feature tests passed in 268/209 partitions (341,481/258,120-byte
  reports). All 475 prior test identities were retained and two added; one prior
  identity has the single intentional assertion-input update described above.
  Other existing assertions, dependencies, report guards and trusted verifiers
  remain unchanged. Exact-head hosted checks and trusted failure/clean pilots
  remain required.

## Scoped slice: integer to decimal and decimal identity

Base `113badf22b8438d7dd5f07f2cf4cf60adfb7aea4` includes the reviewed
fractional-conversion decision and prior binary destination slices. Implement
`Numeric.toDecimal` for all eight checked integer source types and `decimal`
identity only. All supported integer values fit exactly in decimal's 96-bit
coefficient; identity retains numeric value without a scale or representation
promise. Preserve explicit import, checked source selection, once-only argument
evaluation, normal fault propagation, ordinary name precedence and typed
`Result<decimal, ValueError>`. Binary-float-to-decimal, decimal-to-binary,
signed-zero/underflow representation guarantees and #49 completion remain
outside this slice; no implicit conversions or currency semantics are added.

Add the narrow Numeric resolver, binder and generated helper, retaining existing
tests and trusted verification. Generated-code tests cover all eight integer
widths and decimal identity with 96-bit extrema, nonzero scale and zero,
independent integer/decimal value checks, evaluation, await, faults, invalid
inputs and ordinary lookup. Update implementation status only for tested
behavior. Run focused tests, bootstrap, full checkout verifier and guarded
compiler verifier in a fresh short snapshot; record actual results, prior test
identities and local isolation limit. Exact-head hosted checks and trusted
failure/clean pilots remain required.

### Verification

- Three focused generated-code tests passed for integer-to-decimal and decimal
  identity. An independent coefficient/scale BigInteger comparison checked 36
  integer boundary inputs across eight widths plus 1,024 deterministic signed
  and unsigned 64-bit inputs, and eight decimal identity values including 96-bit
  extrema, high scales and signed zero. The tests cover once-only evaluation,
  early return, await, faults, invalid calls and ordinary name precedence.
  All 16 prior Numeric feature tests passed unchanged.
- Bootstrap passed. The full checkout verifier passed documentation (186 files,
  441 local links) and all 121 automation tests. The pinned MCR image pull
  returned `Forbidden` before its isolated compiler stage could start.
- The guarded compiler verifier exited 0 in a fresh short snapshot: 18 baseline
  and 480 feature tests passed in 268/212 partitions (341,481/261,804-byte
  reports). All 477 prior feature test identities were retained and three added.
  Existing tests, dependencies, report guards and trusted verifiers remain
  unchanged. Exact-head hosted checks and trusted failure/clean pilots remain
  required.

## Scoped slice: exact decimal to binary64

Base `f8cea943feae33a2f65bc3e7e23f250dc36d04eb` includes the reviewed
fractional-conversion decision and prior numeric slices. Extend `Numeric.toFloat`
to checked decimal inputs, using DEC-01's exact mathematical value rounded to
nearest binary64 with ties to even. Every nonzero decimal value is normal and
inside finite binary64 range; decimal zero's sign representation remains
unpromised. Preserve explicit import, checked source selection, once-only
argument evaluation, normal fault propagation, ordinary name precedence and
`Result<float, ValueError>`. Binary-to-decimal, decimal-to-binary32,
representation guarantees, implicit conversions and #49 completion remain
outside this slice.

Generate bounded integer/rational rounding from decimal's 96-bit coefficient and
scale without relying on a potentially inexact CLR decimal-to-double cast. Add
independent generated-code tests that compare exact BigInteger rational distances
to the returned binary64 and its immediate neighbors, check tie parity, extrema,
scales, signs, deterministic coefficient samples and fault/await/evaluation.
The prior #502 test temporarily rejects decimal: first verify that expectation's
actual failure after enabling this source, then replace only that input with a
still-invalid string, retaining all unrelated rejections. Update precise status.
Keep all other tests, dependencies, guards and trusted verification unchanged.
Run focused tests, bootstrap, full checkout verifier and guarded compiler
verifier in a fresh short snapshot; record actual results, prior test identities
and local isolation limit. Exact-head hosted checks and trusted failure/clean
pilots remain required.

### Verification

- Before updating the temporary unsupported-input expectation, the existing
  `ImportsUnsupportedSourcesAndUserPrecedenceAreChecked` test failed at
  `Assert.Null` when `Numeric.toFloat(1m)` correctly compiled. Only that obsolete
  rejection input was changed to a nonnumeric string; all unrelated rejections
  remain. The two new decimal tests and three prior widening tests passed
  together; all 16 other prior Numeric feature tests passed.
- The independent oracle decodes each decimal and returned binary64 into exact
  rationals, compares the exact distance to both adjacent binary64 values, and
  requires even significand parity on ties. Generated code was checked for 14
  boundary/special values and 1,024 deterministic signed coefficient/scale
  inputs, including decimal extrema, minimum nonzero magnitudes and both integer
  midpoint directions. Once-only evaluation, early return, await and faults were
  executed; no signed-zero representation claim is made.
- Bootstrap passed. The full checkout verifier passed documentation (186 files,
  441 local links) and all 121 automation tests. The pinned MCR image pull
  returned `Forbidden` before the isolated compiler stage could start.
- The guarded compiler verifier exited 0 in a fresh short snapshot: 18 baseline
  and 482 feature tests passed in 268/214 partitions (341,481/264,271-byte
  reports). All 480 prior feature identities were retained and two added; one
  prior identity has the single intentional assertion-input update above. Other
  existing assertions, dependencies, report guards and trusted verifiers remain
  unchanged. Exact-head hosted checks and trusted failure/clean pilots remain
  required.

## Scoped slice: exact decimal to binary32

Base `d1903bb4469cb0ba9952131acbdcd8d5efa6ed7e` includes the reviewed
fractional-conversion decision and exact decimal-to-binary64 implementation.
Extend `Numeric.toFloat32` to checked decimal inputs, using DEC-01's exact
mathematical value rounded to nearest binary32 with ties to even. Every nonzero
representable decimal value is normal and within finite binary32 range; decimal
zero's sign representation remains unpromised. Preserve explicit import,
checked source selection, once-only argument evaluation, faults, ordinary name
precedence and `Result<float32, ValueError>`. Binary-to-decimal, representation
guarantees, implicit conversions and #49 completion remain outside this slice.

Generate bounded integer/rational rounding directly from decimal's 96-bit
coefficient and scale, without an intermediate binary64 value. Add independent
generated-code tests comparing exact BigInteger rational distances to the
returned binary32 and its immediate neighbors, checking tie parity, extrema,
scales, signs and deterministic samples. Include decimal values immediately on
both sides of a binary32 midpoint by 1e-28 to expose possible binary64 double
rounding, plus evaluation, await and fault behavior. The prior #504 test
currently rejects decimal: first verify the actual failure after enabling the
source, then replace only that input with a still-invalid string while retaining
all unrelated rejections. Update precise status. Preserve all other tests,
dependencies, guards and trusted verification. Run focused tests, bootstrap,
full checkout verifier and guarded compiler verifier in a fresh short snapshot;
record actual results, prior test identities and local isolation limit. Hosted
exact-head checks and trusted failure/clean pilots remain required.

### Verification

- Before updating the temporary unsupported-input expectation, the existing
  `ImportsInvalidSourcesAndUserPrecedenceAreChecked` test failed at `Assert.Null`
  when `Numeric.toFloat32(1m)` correctly compiled. Only that obsolete rejection
  input was changed to a nonnumeric string; all unrelated rejections remain.
  The two new decimal tests and three prior binary32 tests passed together; all
  18 other prior Numeric feature tests passed.
- The independent oracle decodes each decimal and returned binary32 into exact
  rationals, compares the exact distance to both adjacent binary32 values and
  requires even significand parity on ties. Generated code was checked for 21
  boundary/special values and 1,024 deterministic signed coefficient/scale
  inputs. Explicit decimal inputs 10^-28 below and above a binary32 midpoint
  check against intermediate-binary64 double rounding. Once-only evaluation,
  early return, await and faults were executed; no zero-sign promise is made.
- Bootstrap passed. The full checkout verifier passed documentation (186 files,
  441 local links) and all 121 automation tests. The pinned MCR image pull
  returned `Forbidden` before the isolated compiler stage could start.
- The guarded compiler verifier exited 0 in a fresh short snapshot: 18 baseline
  and 484 feature tests passed in 268/216 partitions (341,481/266,750-byte
  reports). All 482 prior feature identities were retained and two added; one
  prior identity has the single intentional assertion-input update above. Other
  existing assertions, dependencies, report guards and trusted verifiers remain
  unchanged. Exact-head hosted checks and trusted failure/clean pilots remain
  required.

### Binary floating point to decimal — planned slice

On main `47ee2e3d29e5b2695bacee8e1186a4c7efcde387`, extend the adopted
`Numeric.toDecimal` operation to `float32` and `float`. Interpret each finite
binary input as its exact rational value, check the exact decimal finite range
before rounding, then select the nearest representable decimal with ties to
even. Return `NonFinite` for NaN and infinities and `OutOfRange` for finite
values outside the range. Preserve once-only argument evaluation, import and
lookup precedence, and typed errors. Do not promise a decimal signed-zero
representation or close #49 on this slice.

Use generated-code behavioral tests with independently checked exact rational
neighbors and midpoint, finite-boundary, subnormal, special-value, async,
early-return and fault cases. Retain prior identities and change only any
actually conflicting temporary rejection assertions required by the newly
accepted source types. Run bootstrap, documentation/automation verification,
and the full compiler checks, retaining their reported evidence.

The selected inputs and typed errors follow the merged #500 decision and DEC-01;
#11 and the existing representation slices are merged. The compiler emitter
uses a bounded 29-scale exact-rational search so a coefficient-limit transition
cannot silently skip a closer decimal. AC2 is covered by rejecting unsupported
implicit mixed expressions and accepting only the explicit operation; AC3 maps
to exact-distance comparisons against candidate neighbors at every decimal
scale, both midpoint parity directions, positive/negative finite range,
subnormals, NaN and infinities. The existing generated execution harness checks
argument evaluation, lookup, early return, await and faults. Files are the
compiler emitter/binder, the new feature tests, the minimum conflicting former
source rejections, this plan and the implementation status. No backend or
representation contract is changed.

Verification on the branch: `bash .github/ai/bootstrap.sh` passed. The
`bash .github/ai/verify.sh` documentation and automation stages passed
(186 files, 441 links; 121 automation tests); its isolated compiler stage
could not start because the pinned image download returned `Forbidden`, so no
local isolated compiler or runtime result is claimed. `bash
scripts/verify-compiler.sh` passed the pinned locked restore and build, 18
compiler acceptance tests and 486 feature tests across guarded partitions of
268 and 218 (raw reports 346305 and 273099 bytes). The new generated-code
checks include 768 deterministic binary64 and 384 binary32 inputs, 84
coefficient-boundary neighbors, exact midpoint ties, nonfinite and finite
range cases, collision-safe generated names and evaluation behavior. The two
old temporary binary-source rejection inputs were observed to conflict with
the intended acceptance and were replaced with still-invalid string and list
inputs; all unrelated assertions remain. Hosted checks must still establish
the exact-head isolated evidence.

### Fractional conversion CLI evidence — planned slice

On base `cbae4572fa9359bdc5684ea6a2a212579a496a28`, use the real CLI
`check` and `compile` commands to exercise the 33 combinations of the eight
integer, two binary floating and decimal source types with the three adopted
fractional destinations. Execute the CLI-produced assembly on a representative
exact value for each pair. For each destination, compare API and CLI diagnostics
for invalid source type, arity and missing import, and verify failed compilation
does not produce an output directory. Explicitly typed and suffixed literals
exercise the CLI path for AC1; the matrix and diagnostics exercise the merged
naming decision's CLI handoff and #49 AC2/AC3 without changing compiler behavior, syntax,
representation policy or existing tests. The merged #11, #48 and #215/#225/#227
prerequisites are complete; signed-zero and underflow representation remain open.

Add one feature test and update this plan and implementation status. Run bootstrap,
`.github/ai/verify.sh` and the guarded full compiler suite; record exact results
and keep #49 open until all of its acceptance and representation boundaries are
independently reviewed.

Verification: the two focused tests passed. `bash .github/ai/bootstrap.sh`
passed. `bash .github/ai/verify.sh` passed documentation (186 files, 441 links)
and 121 automation tests, then could not run isolated compiler verification
because the pinned image download returned `Forbidden`; no local isolated
compiler or runtime result is claimed. `bash scripts/verify-compiler.sh`
passed locked restore/build, 18 compiler acceptance tests and 488 feature tests
in guarded partitions of 268 and 220 (346305 and 275575 bytes). All 486 prior
feature test IDs were retained and two were added. The CLI-produced assembly
executed all 33 pairs and three typed literals; for each destination, five
invalid calls produced identical API/CLI diagnostics and no output directory.
Hosted exact-head isolation and verifier pilots remain required.
