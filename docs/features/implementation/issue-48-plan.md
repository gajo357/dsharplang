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
