# Issue 48: unsigned quotient and remainder boundaries

## Plan before implementation

Base `3c270e99f9d0dfc5448cf25cc8a04545a3fdde1e`. #48 AC2 asks for boundary
and checked arithmetic evidence across integer widths. Its current width test
executes unsigned quotient/remainder on small values and divide-by-zero; the
separate signed matrix covers signed boundaries. Neither compares unsigned
maximum-width quotient and nonzero remainder against an independent mathematical
reference. This bounded evidence slice adds that test without changing numeric
semantics or selecting an explicit conversion API. #19 and #11 are closed;
#48 remains open for its conversion and reserved-name decisions.

1. Add `tests/features/UnsignedDivisionWidthTests.cs` to compile generated D#
   functions for `byte`, `ushort`, `uint` and `ulong` division/remainder.
   Execute representative 0/1, equal, adjacent and max-width operands,
   including max / 2 and max / 3; calculate quotient, remainder and the identity
   with BigInteger so the reference cannot overflow. Check zero-divisor faults.
2. Preserve all prior tests, signed arithmetic, compiler/API behavior, report
   guards and trusted verification. Record only the actual unsigned cases in the
   implementation status; do not claim #48 or the conversion API is complete.
3. Run the new focused generated-execution test, bootstrap/full verification in
   the Git checkout, guarded runtime/SQLite/compiler checks in a fresh short
   snapshot and exact-base isolated compiler attempt. Record results and
   limitations before opening one draft without issue-closing keywords.

## Verification

- The focused `UnsignedDivisionWidthTests` test passed, executing generated D#
  for `byte`, `ushort`, `uint` and `ulong`, including maximum operands and
  zero-divisor faults, with quotient/remainder checked against BigInteger.
  The first run exposed an inherited-method lookup omission in the new test
  harness; correcting its reflection flags produced the passing result.
- `bash .github/ai/bootstrap.sh` passed. Full `bash .github/ai/verify.sh` in
  the Git checkout passed documentation (167 files, 383 local links) and all
  77 automation tests. Locked restore passed, but the pinned MCR image pull
  returned `Forbidden` before the isolated compiler container started. This is
  not an isolation pass.
- In fresh short snapshot `/tmp/cCJ`, `bash scripts/verify-runtime.sh` passed
  2 baseline and 393 feature tests (505,722-byte feature report), and
  `bash scripts/verify-sqlite.sh` passed 1 baseline and 56 feature tests.
  `bash scripts/verify-compiler.sh` passed 18 baseline and 434 feature tests in
  identity-checked 247/187 partitions (313,381 and 230,066-byte reports). The
  second report records the new test as passed. Existing tests, report guards
  and trusted verification were unchanged.
- Base-anchored `node .github/ai/verify-compiler.mjs /tmp/cCJ
  /tmp/dsharp444-isolated-reports`, using the verifier from
  `3c270e99f9d0dfc5448cf25cc8a04545a3fdde1e`, restored but the pinned MCR
  pull returned `Forbidden` before container start. Hosted exact-head isolated
  verification remains required. #48 remains open.

# Issue 48: Numeric conversion API proposal

## Plan before drafting

Base `ac42f5a6df107ec572112790a67a397e5095a9bd`. [#48](https://github.com/gajo357/dsharplang/issues/48) AC3 requires approved explicit numeric conversions; adopted [DEC-01](DEC-01.md) specifies value behavior and `ValueError` but defers the conversion entry-point names. Draft a concrete, independently reviewable naming and typing candidate with examples and an acceptance-to-evidence map in `issue-48-conversion-proposal.md`. Distinguish adopted behavior from proposed API spelling and unresolved implementation choices. This planning slice does not adopt a public API or implement conversions. #48 and #49 remain open.

1. Inventory DEC-01's numeric conversion cases and source types. Propose destination-specific ordinary functions, identifying namespace, typing, same-type behavior, overload and error semantics as choices for review. Give boundary examples and explicit negative examples without changing arithmetic, implicit-conversion, or precision rules.
2. Map candidate signatures and conversion cases to compiler, generated-code and boundary tests, including precision and `NonFinite`/`OutOfRange`. Identify limitations of CLR casts, package/setup and future implementation dependencies. Do not imply a conversion is executable today.
3. Keep DEC-02's numeric-name reservation and its conflict with the existing `short` feature-test identifier as a separate unresolved compatibility question. Do not change or weaken existing tests, source, dependencies, trusted verification or status claims.
4. Run bootstrap and the full verifier in the Git checkout, guarded compiler/runtime/SQLite verification in a fresh short snapshot, and an exact-base isolated compiler attempt; record commands, actual outcomes and limitations. Open a single draft PR with no issue-closing keyword.

## Verification

- `bash .github/ai/bootstrap.sh` passed. `bash .github/ai/verify.sh` in the
  Git checkout passed documentation (155 files, 342 local links) and all 77
  automation tests. Locked restore passed, but the pinned MCR image pull returned
  `Forbidden` before isolated compiler execution. This is not an isolation pass.
- In a fresh short snapshot, `bash scripts/verify-runtime.sh` passed 2 baseline
  and 393 feature tests (505,722-byte feature report), and
  `bash scripts/verify-sqlite.sh` passed 1 baseline and 56 feature tests.
  `bash scripts/verify-compiler.sh` passed 18 baseline and 432 feature tests in
  identity-checked 246/186 partitions (312,157 and 228,857-byte reports).
  Existing tests, per-report limits and trusted verifier were unchanged.
- The exact-base `node .github/ai/verify-compiler.mjs /tmp/zUn
  /tmp/dsharp434-isolated-reports` attempt at
  `ac42f5a6df107ec572112790a67a397e5095a9bd` restored, but the pinned MCR pull
  returned `Forbidden` before the container ran. Hosted exact-head isolation
  remains required.
- Documentation and link validation was repeated after narrowing the proposal
  to #48 integer destinations; it again passed 155 files and 342 local links.
  This is a proposal only, not evidence of a conversion implementation.

# Issue 48: Integer widths and literals

## Signed quotient and remainder evidence, before changes

Base: `134f4bfaa7f0c3428bcf5427fd731726b0df539c`. #48 AC2 requires
checked arithmetic across integer boundaries, and DEC-01 specifies truncation
toward zero and a remainder with the dividend's sign. Existing width coverage
executes positive division and minimum / -1 overflow for every signed width;
the negative-dividend/divisor sign examples are tested only for int. Add a
separate executable feature test for sbyte, short, int and long using positive
and negative operand combinations and minimum/maximum boundary operands.
Check quotient, remainder, and the mathematical identity with BigInteger so
reference calculations cannot overflow. Preserve existing tests and all numeric
behavior. No conversion API, type-name reservation, syntax or decision changes.

Add `tests/features/SignedDivisionWidthTests.cs`; update implementation
status and this plan. Dependencies #19 and #11 are closed. Run the focused
generated-code test, bootstrap and full verifier in the Git checkout, guarded
compiler/runtime and SQLite checks, and exact-base isolated compiler attempt.
Record actual results; #48 remains open for its already documented conversion
and reserved-name decisions.

## Signed quotient and remainder verification

The separate generated-code test passed for all four signed widths, checking
positive and negative divisors and dividends, zero and extreme operands against
BigInteger, as well as overflow and divide-by-zero faults. Existing tests remain
unchanged. Bootstrap passed; documentation checks covered 139 files and 318
links, and all 77 automation checks passed. Guarded runtime tests passed 2
baseline and 393 feature tests (508866-byte feature report); SQLite passed 1
baseline and 56 feature tests. The guarded compiler run passed 18 baseline and
430 feature tests, with complementary identity-checked partitions of 244 and
186 and reports of 311625 and 230345 bytes.

The full verifier in the Git checkout passed documentation and automation
checks, then could not start the isolated compiler container because the pinned
MCR image pull returned `Forbidden`. An exact-base isolated compiler attempt
restored successfully and encountered the same image-pull failure before the
container started. These are not isolated clean or failure-pilot proofs; hosted
checks must supply that evidence. #48 remains open for its existing conversion
and reserved-name decisions.

**Base:** `597c122` (merged #176).
**Issue:** [#48](https://github.com/gajo357/dsharplang/issues/48).
**Dependencies:** [#19](https://github.com/gajo357/dsharplang/issues/19) and adopted [DEC-01](DEC-01.md).
**Status:** Integer implementation slice ready for review; #48 remains open.

## Scope and decisions

Add the adopted eight integer types, contextually typed unsuffixed literals,
`L` suffix, hexadecimal/binary bases and digit separators; check numeric ranges
before unary negation. Same-type integer arithmetic and comparisons are checked
and preserve the operand type. Context does not convert already-typed values;
no implicit mixed-width operations. DEC-01 explicitly preserves rejection of
`-2147483648` and other directly spelled signed-minimum magnitudes; compute the
minimum by checked arithmetic instead. It leaves conversion entry-point names
beyond its examples to a later library slice; do not invent a conversion API.
If that means any acceptance criterion remains incomplete, keep #48 open and
record the remaining work rather than claiming completion.

DEC-02 also reserves numeric type names globally, but the existing immutable
feature suite contains a function named `short`. Until that conflict is resolved,
this slice preserves existing value identifiers and treats the new integer names
as built-ins in type positions; user-defined types and type parameters cannot
shadow them. This is a compatibility deviation, not a change to DEC-02.

## Steps and affected files

1. Extend the compiler lexer/parser, contextual binding, primitive typing and
   C# emission in `src/DSharp.Compiler/`, retaining source diagnostics and old
   int behavior. Preserve existing APIs and resource/generic safety.
2. Add executable D# acceptance tests under `tests/features/` covering the
   specified matrix and a runnable `examples/` program. Keep existing assertions
   and verification infrastructure intact; aggregate the new test with an established feature Fact to keep the
   bounded CI report within its limit.
3. Update the implementation status and this plan with exact evidence and any
   deferred conversion work.

## Acceptance-to-test map

- AC1: each width's limits; decimal, hex and binary forms; legal/illegal
  separators and `L`; expected types through arguments, returns and fields.
- AC2: positive/negative boundaries, rejected out-of-range and directly spelled
  minimum magnitudes, computed minimums, checked arithmetic and division faults.
- AC3: reject mixed typed operands and implicit conversions; demonstrate only
  adopted explicitly named conversion operations, if available.
- Regression: existing int semantics, inference, records, nullable and
  collections; run generated C# and verify positive/negative diagnostics.

## Verification

- `bash .github/ai/bootstrap.sh`: passed.
- `bash scripts/verify-compiler.sh`: passed (18 compiler tests and 377 feature
  tests, including the aggregated integer suite).
- `bash .github/ai/verify.sh`: documentation checks and 25 automation tests passed;
  the isolated Docker stage was blocked locally when the pinned SDK image download
  returned `Forbidden`. GitHub CI runs the isolated verifier.
- The integer acceptance suite passed with generated C# warnings as errors.
- The first GitHub compiler run passed all 378 tests but rejected its oversized
  report. Aggregating the new suite under an established feature Fact preserves
  every assertion while keeping the CI report within its trusted size limit.
- `examples/integer_widths.ds`: checked, compiled without warnings and executed;
  `Demo.answer()` returned `42` as a `uint`.

Fix any CI failures on the same PR branch.

## Scoped slice: checked arithmetic boundary matrix

Base `b04553a21031263189f55a46220867685189ddb3`. Issue #48 AC2 requires boundary and checked-arithmetic tests for all approved integer widths. The existing feature suite exercises max-plus-one, min-minus-one and max-times-two, and separate merged tests cover signed and unsigned division/remainder. Add a distinct generated-code feature test for addition, subtraction and multiplication across all eight existing signed and unsigned widths, comparing a cross-product of representable boundary operands with an independent `BigInteger` oracle. Include both overflow directions, minimum times negative one, maximum minus negative one and in-range results where applicable, without altering existing tests or compiler behavior. #19 and DEC-01/#11 are closed. This evidence does not adopt proposed conversion names or resolve the remaining reserved-name and conversion decisions; #48 remains open.

Add only the new feature test, this plan and accurately scoped implementation-status evidence. Run the focused test, bootstrap, full verifier in the actual Git checkout, guarded compiler, runtime and SQLite suites in a fresh short snapshot, and documentation validation. Record actual outcomes and the existing local isolated-image limitation without changing report guards or trusted verification.

### Verification

- The focused `CheckedArithmeticWidthMatrixTests` test passed. It executes 2,616 operand/operation combinations, with both successful and overflow outcomes for each operation and width, against unbounded `BigInteger` results.
- `bash .github/ai/bootstrap.sh` passed with the pinned SDK. `bash .github/ai/verify.sh` in the actual Git checkout passed documentation (172 files/404 local links) and all 77 automation tests; its isolated compiler container could not start because the pinned MCR image pull returned `Forbidden`. This is not an isolated compiler pass.
- `bash scripts/verify-compiler.sh` in a fresh short snapshot containing the new test passed 18 core and 436 feature tests, with identity-checked 249/187 partitions and guarded raw reports of 316,873/230,814 bytes. Comparing both real TRX identity sets to the previous 435-test source-equivalent baseline found no missing prior results and exactly the new test; the intervening merge changed documentation only.
- In the same snapshot, `bash scripts/verify-runtime.sh` passed 2 + 393 tests (507,294-byte guarded feature report), and `bash scripts/verify-sqlite.sh` passed 1 + 56. The new test bytes in the snapshot matched the final candidate.

## Integer conversion entry-point decision

Base `41a48e5e0735b76efabdd6258325cfc0fdb75112`. The #11/DEC-01 numeric behavior and #19 integer foundation are merged; #435 supplied the reviewable conversion proposal. #48 AC3 still requires an approved explicit conversion surface. Review the eight integer-destination names and their finite numeric-source binding against DEC-01 and DEC-02; if sound, write a decision effective only on its review and merge. Keep decimal/binary destination behavior under #49 and the separate DEC-02 `short` identifier compatibility question unchanged.

Affected files: `issue-48-conversion-decision.md`, a decision link in `issue-48-conversion-proposal.md`, and this plan. Record exact input/output types, finite-source dispatch, ordinary name lookup, literal typing, identity, failure classification, and the source-expression-once rule. Do not introduce general function overloading, generic constraints, implicit conversions, parsing, new implementation or unsupported runtime claims. Map all eleven numeric sources and eight destinations, boundary cases and diagnostic requirements to future tests. #48 remains open; no conversion implementation or issue closure is claimed.

Run bootstrap, full checkout verification, and the guarded compiler verifier from a fresh short snapshot; record actual results, exact identities and the known isolation limit. Existing tests, trusted checks, dependencies and compiler behavior remain unchanged. Hosted exact-head verification and real failure/clean pilots remain required.

### Integer conversion decision evidence

- Reviewed the #435 proposal and DEC-01's adopted range, truncation and typed-error rules against #48 AC3. This decision chooses the proposed eight qualified integer destinations, fixed numeric source set and identity behavior only after review and merge. It keeps DEC-02's separate `short` compatibility question, general overload resolution, conversion implementation and #49 fractional destinations outside this slice. #48 remains open.
- `bash .github/ai/bootstrap.sh` passed. Full checkout verification passed documentation 185/435 and automation 121/121, then the known pinned MCR image pull returned `Forbidden` before isolated compiler execution. Exact-head hosted checks and trusted failure/clean pilots remain required.
- `bash scripts/verify-compiler.sh` exited 0 in fresh short snapshot `/tmp/i48.vfU`: 18/18 baseline and 455/455 features in guarded 268/187 partitions, no skips. All 455 prior feature result identities were preserved, with no added or missing results; reports measured 341481 and 231562 bytes. No source, existing test, dependency or trusted verifier changed.

## Standard numeric value error slice

Base `5e6bdf9e4c15d7d9926f8f8d6a3c162e052aa165`. The reviewed #11/DEC-01 specifies the `ValueError` cases and #497 adopts integer conversion return contracts. The exact checked `ValueError` union is not yet available to generated programs. This independently scoped prerequisite implements that error value, not the conversion operations, parsing, formatting, or #49 fractional-destination behavior. #48 and the separate DEC-02 numeric-name compatibility decision remain open. The old remote `codex/issue-48-integer-widths` was merged as #177 and contains no commits ahead of main; preserve it unchanged.

Update `src/DSharp.Compiler/Compiler.cs` to bind the standard immutable `ValueError` nominal type and its nullary `InvalidFormat`, `OutOfRange` and `NonFinite` cases using a private nominal identity, normal existing type/value lookup precedence and generated union representation. Preserve user-declared types and cases, local/type-parameter shadowing, match exhaustiveness, data immutability and existing test behavior. Update `docs/features/DSharp_Implementation_Status.md` only for the demonstrated type seam. Add `tests/features/StandardValueErrorTests.cs` with generated execution of all three values, exhaustive matching, equality and `Result<int, ValueError>` propagation; exercise type/case name collisions, local shadowing and invalid/nonexhaustive use. Preserve existing tests, guards, dependencies, SDK and verification.

Run focused generated-code and negative tests, bootstrap, full checkout verifier, and guarded compiler verification on a fresh short snapshot. Record exact feature identities, report sizes and isolation limits. Host exact-head checks and trusted failure/clean pilots remain required. This slice introduces no conversion binding, special numeric overloading, implicit conversion or general public API beyond DEC-01's already adopted error type.

### Standard numeric value error evidence

- Six focused tests passed. Generated C# executed all three cases, exhaustive matching, equality and `Result<int, ValueError>` propagation, including separate modules. User-defined type, function and case names retained precedence, generic type-parameter use remained distinct, and invalid, shadowed or nonexhaustive uses were rejected. No numeric conversion operation is claimed.
- `bash .github/ai/bootstrap.sh` passed. Full checkout verification passed documentation 185/435 and automation 121/121, then the previously known pinned MCR image pull returned `Forbidden` before isolated compiler execution. Exact-head hosted checks and trusted failure/clean pilots remain required.
- `bash scripts/verify-compiler.sh` exited 0 in fresh short candidate snapshot `/tmp/e48.3tb`: 18/18 baseline and 461/461 features in guarded 268/193 partitions, no skips. All 455 prior feature result identities were preserved with six additions; reports measured 341481 and 238696 bytes. No existing test, dependency or trusted verifier changed.

## `Numeric.toByte` conversion slice

Base `91703e60cb5bef604defc9a83356eaa42bcda152`. The #11/DEC-01 semantics, #497 qualified conversion decision and #498 standard `ValueError` are merged. Implement the first destination `Numeric.toByte` for all eleven specified numeric source types; keep the other seven destination operations, #49 fractional destinations and DEC-02's separate `short` compatibility issue open. #48 remains open. The old remote integer-width branch belongs to merged #177 and is preserved unchanged.

Implement explicit standard `Numeric` import and direct `toByte` binding in `src/DSharp.Compiler/MultiFileResolver.cs` and `Compiler.cs` without implicit imports, general overload ranking or user-defined conversion behavior. Respect normal module, lexical and type lookup, current-module shadowing and imported ambiguity; do not capture unrelated source names or preempt a user-defined `Numeric` module. Bind the already checked numeric source type without destination-driven literal inference, evaluate once, return `Result<byte, ValueError>`, distinguish nonfinite inputs and range failures, and truncate finite fractional values before range checking. No conversion is inferred for nullable, Result, Option, foreign objects, function values or invalid arity; other destinations remain unavailable. Preserve ordinary evaluation faults and existing tests, SDK, dependencies and trusted verification.

Add generated-execution feature coverage in `tests/features/NumericToByteTests.cs` against an independent exact integer/decimal reference for all eight integer widths and boundary values plus float32, float and decimal truncation, zero signs, nonfinite and range edges. Include once-only evaluation/fault propagation, CLI diagnostics, qualified and unqualified explicit imports, shadow/collision/ambiguity, identity and result-tag tests. Update `docs/features/DSharp_Implementation_Status.md` precisely for the delivered slice. Run focused generated-host and rejection tests, bootstrap, full checkout verifier and guarded compiler suite from a fresh short snapshot; record exact identities, report sizes and isolation limits. Exact-head hosted checks and real failure/clean pilots remain required before review.

### `Numeric.toByte` evidence

- Five focused tests passed. Generated C# exercised all eleven source types at signed-width, zero, truncation, subnormal, finite-range, infinity and NaN boundaries against independent `BigInteger`/exact binary and decimal truncation references. Tests proved typed `Success`, `OutOfRange` and `NonFinite`, exactly-once argument evaluation, fault propagation, early return and awaited input. Explicit and unqualified imports, cross-module identity, user module/current-function/local/type-parameter shadowing, imported ambiguity, invalid argument/arity/type arguments, missing import and nonmatching result types were checked. CLI `check` and `compile` diagnostics matched the API and prevented output, and a valid CLI compile succeeded. The existing multi-file and standard `ValueError` focused tests also passed.
- `bash .github/ai/bootstrap.sh` passed. Full checkout verification passed documentation 185/435 and automation 121/121, then the previously known pinned MCR image pull returned `Forbidden` before isolated compiler execution. Exact-head hosted checks and trusted failure/clean pilots remain required.
- `bash scripts/verify-compiler.sh` exited 0 in fresh short candidate snapshot `/tmp/b48.lZ1`: 18/18 baseline and 466/466 features in guarded 268/198 partitions, no skips. All 461 prior feature identities were preserved with five additions; reports measured 341481 and 244610 bytes. No existing test, dependency or trusted verifier changed. #48 and the other seven integer destinations remain open.

### `Numeric` qualifier compatibility repair

Independent review of PR #499 at `4c0ed923ff8d4cca2c0bb1b6b0ae5bf9e6ff3364` found that installing the virtual standard module even when no file imports it could preempt an existing user union named `Numeric` in a multi-file compilation. The new user-union regression first failed with DS2032 on that head. Register the standard module only when a file explicitly imports it, and preserve user-value/type precedence for both called and nullary union cases when a different file does import it. Keep imports file-scoped and continue rejecting unimported qualified and unqualified calls; where no file imports the standard module, the existing unknown-local diagnostic DS2007 now applies instead of the previous DS2032. The new regression executes both cases, and the adjacent invalid-import tests assert the specific diagnostics. No existing pre-PR test, dependency or trusted verifier changes.

- The new regression failed on the original head with DS2032 and passed after the repair for both no standard import and a standard import in another file, exercising parameterized and nullary user union cases. All six focused conversion tests and the existing multi-file module test passed, including exact per-file unimported-call diagnostics.
- Bootstrap passed. Full checkout verification passed documentation 185/435 and automation 121/121, then the known pinned MCR image pull returned `Forbidden` before isolated compiler execution. Hosted checks and real failure/clean pilots must pass for the updated head.
- The compiler verifier exited 0 in fresh short candidate snapshot `/tmp/r499.IFH`: baseline 18/18 and 467/467 features in guarded 268/199 partitions, no skips. All 466 prior feature result identities were preserved with one added regression; reports measured 342017 and 246222 bytes. Existing pre-PR tests, dependencies, security checks and trusted verification remain unchanged.
