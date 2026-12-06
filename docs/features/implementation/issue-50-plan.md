# Issue 50: supplementary Unicode interpolation evidence

## Plan before implementation

Base `54558d716d684628e829531226cb6d6600eb291e`. #50 AC3 requires
Unicode interpolation and accurate diagnostics. Existing interpolation tests
cover BMP text, nested expressions and CRLF errors, but not supplementary
characters before an interpolation hole and its diagnostic. This independently
scoped acceptance test uses the already-supported string/int scalar surface;
#23 and #11 are closed. It does not adopt nullable, Option or composite
interpolation and does not close #50.

1. Add `tests/features/InterpolationUtf16Tests.cs`: execute generated D# with
   supplementary characters in literal text and string-valued holes, an
   escaped-brace/nested-expression control and exact ordinal UTF-16 output.
2. Compile single- and multi-file invalid interpolation sources containing
   supplementary characters before an unknown identifier; verify the exact
   file, token span, line and UTF-16 column, including CRLF. Do not weaken old
   diagnostics or broaden any supported type.
3. Update implementation status only with observed behavior. Preserve all
   existing tests, compiler semantics, dependencies and trusted verification.
   Run the focused test, bootstrap/full verifier in the Git checkout, guarded
   runtime/SQLite/compiler checks in a fresh short snapshot, and an exact-base
   isolated compiler attempt. Record actual results before opening one draft.

## Verification

- The focused `InterpolationUtf16Tests` test passed. Generated scalar
  interpolation preserved supplementary characters, nested interpolation,
  escaped braces and combining text. Single- and multi-file CRLF diagnostics
  after a supplementary character matched the expected UTF-16 token spans,
  paths, lines and columns.
- `bash .github/ai/bootstrap.sh` passed. Full `bash .github/ai/verify.sh` in
  the Git checkout passed documentation (167 files, 383 local links) and all
  77 automation tests. Locked restore passed, but the pinned MCR image pull
  returned `Forbidden` before the isolated compiler container started. This is
  not an isolation pass.
- In fresh short snapshot `/tmp/HPX`, `bash scripts/verify-runtime.sh` passed
  2 baseline and 393 feature tests (505,722-byte feature report), and
  `bash scripts/verify-sqlite.sh` passed 1 baseline and 56 feature tests.
  `bash scripts/verify-compiler.sh` passed 18 baseline and 435 feature tests in
  identity-checked 248/187 partitions (314,602 and 230,066-byte reports). The
  first report records the new test as passed. Existing tests, report guards
  and trusted verification were unchanged.
- Base-anchored `node .github/ai/verify-compiler.mjs /tmp/HPX
  /tmp/dsharp445-isolated-reports`, using the verifier from
  `54558d716d684628e829531226cb6d6600eb291e`, restored but the pinned MCR pull
  returned `Forbidden` before container start. Hosted exact-head isolated
  verification remains required. #50 remains open.

# Issue 50: Nullable scalar interpolation proposal

## Plan before drafting

Base `bfdeebbff156d5999d541f6a446a7fbb63eb84e0`. [#50](https://github.com/gajo357/dsharplang/issues/50) requires deterministic approved formatting. Its merged scalar slices reject nullable holes because no rendering rule was adopted. Independently propose a narrow nullable-scalar rule in `issue-50-nullable-interpolation-proposal.md` without adopting a language decision or claiming implementation. #50 remains open.

1. Compare the existing scalar interpolation, nullable and `Option` behavior with [DEC-01](DEC-01.md), the syntax reference and implementation status. Describe a candidate for null and present values of already-supported scalar types, preserving invariant formatting and evaluation/lifetime rules. State ambiguities and rejected alternatives for review.
2. Map proposed cases to future generated-code tests, including null versus present scalar, culture, multiple holes, exactly-once evaluation, early exit, faults and supported async flow. Treat a display string as non-round-trippable and avoid implicit `Option`, record, collection, foreign-object or wire encoding.
3. Preserve current rejection tests and compiler code. Keep public adoption, diagnostics and broader composite formatting separate; this proposal does not authorize changes to old assertions or claim #50 acceptance complete.
4. Run bootstrap and full verifier in the Git checkout, guarded compiler/runtime/SQLite checks in a fresh short snapshot, and exact-base isolated compiler attempt. Record commands, actual evidence and limitations; open one draft PR without issue-closing keywords.

## Verification

- `bash .github/ai/bootstrap.sh` passed. `bash .github/ai/verify.sh` in the
  Git checkout passed documentation (156 files, 346 local links) and all 77
  automation tests. Locked restore passed, but the pinned MCR image pull returned
  `Forbidden` before isolated compiler execution. This is not an isolation pass.
- In a fresh short snapshot, `bash scripts/verify-runtime.sh` passed 2 baseline
  and 393 feature tests (505,722-byte feature report), and
  `bash scripts/verify-sqlite.sh` passed 1 baseline and 56 feature tests.
  `bash scripts/verify-compiler.sh` passed 18 baseline and 432 feature tests in
  identity-checked 246/186 partitions (312,157 and 228,857-byte reports).
  Existing tests, per-report limits and trusted verifier were unchanged.
- The exact-base `node .github/ai/verify-compiler.mjs /tmp/gBU
  /tmp/dsharp435-isolated-reports` attempt at
  `bfdeebbff156d5999d541f6a446a7fbb63eb84e0` restored, but the pinned MCR pull
  returned `Forbidden` before the container ran. Hosted exact-head isolation
  remains required. This proposal is not evidence of implemented formatting.

# Issue 50: String interpolation

**Base:** `097be6a` (merged #177).
**Issue:** [#50](https://github.com/gajo357/dsharplang/issues/50).
**Dependencies:** [#23](https://github.com/gajo357/dsharplang/issues/23) and adopted [DEC-01](DEC-01.md).
**Status:** Scalar interpolation slice ready for review; #50 remains open.

## Scope and decisions

Implement the documented `$"text {expression}"` form, ordinary string escapes,
and `{{`/`}}` for literal braces. Interpolated expressions are checked D#
expressions, evaluated once from left to right. Format supported values
invariantly using their adopted semantics; insert a string as text as shown by
the syntax reference's `$"Hello, {name}"`. Reject unsupported types rather than
calling arbitrary foreign `ToString`. No raw strings, alignment or formatting
mini-language. The grammar decision DEC-02 explicitly defers interpolation and
DEC-01 specifies diagnostic display separately; where the desired interpolation
format or type surface is not established, keep that behavior out of scope and
leave #50 open rather than claiming unsupported cases complete.

## Steps and affected files

1. Extend lexer/parser and syntax nodes in `src/DSharp.Compiler/` for text,
   escaped braces and nested expressions with accurate D# source spans.
2. Bind expression segments and lower to readable C#, preserving evaluation
   order, exception/return/async behavior and existing lifetime safety. Implement
   only safely defined formatting types without foreign dispatch.
3. Add execution/diagnostic coverage under `tests/features/` and a runnable D#
   example. Update implementation status and this plan with exact support and
   results. Preserve existing assertions and trusted verification.

## Acceptance-to-test map

- AC1: interpolation, ordinary escapes, literal braces, nested expressions and
  checked interpolated types; reject malformed braces, escapes and expressions.
- AC2: callback and fault evidence for left-to-right, exactly-once evaluation;
  invariant formatting across cultures for every supported value type.
- AC3: Unicode, quotes, expression nesting and accurate diagnostics, including
  multiple source files; reject unsupported format syntax and unsafe values.
- Regression: existing ordinary strings, comments, generics, async and resources.

## Verification

- `bash .github/ai/bootstrap.sh`: passed.
- `bash scripts/verify-compiler.sh`: passed (18 compiler tests and 377 feature
  tests, including the aggregated interpolation suite).
- `bash .github/ai/verify.sh`: documentation checks and all 25 automation
  tests passed. The isolated Docker stage could not download the pinned SDK
  image locally because the registry returned `Forbidden`; GitHub CI runs it.
- The interpolation suite compiled generated C# with warnings as errors and
  executed scalar formatting, order, early exit, async, imports and diagnostics.
- `examples/interpolation.ds`: checked and compiled without warnings;
  `Demo.answer()` returned `Hello, Ada! You have 42 items.`

Fix any CI failure on the same PR branch.

# Issue 50: Concrete nullable scalar interpolation decision

## Plan before drafting

Base `1704c9a1868aff3282d211e9026cc3706d66c65c`. [#50](https://github.com/gajo357/dsharplang/issues/50)
requires approved deterministic formatting. The merged nullable-scalar proposal
explicitly requests a choice of whether to allow nullable holes and how to render
null. #11/DEC-01 and #23 are closed, while nullable interpolation is not yet
implemented. The existing `codex/issue-50-interpolation` remote branch belongs
to merged #178, has no unmerged commits or open PR, and is preserved; this
independent decision uses a new branch.

1. Review the nullable proposal, current scalar formatter, nullability rules,
   evaluation semantics and existing rejection coverage. Record a reviewable
   decision in `issue-50-nullable-interpolation-decision.md` and link it from
   the prior proposal. Cover concrete, otherwise-valid nullable forms of
   supported scalar types. Select `null` as
   the absence token and reuse the existing non-null scalar formatting for a
   present value, subject to review and merge. State its display ambiguity.
2. Scope generic constraints and diagnostics, Option and composite formatting,
   serialization and implementation separately. Preserve old tests and all
   current compiler behavior. Do not claim the decision itself implements #50.
3. Map #50 AC1–AC3 to concrete future generated-code, culture, evaluation,
   diagnostic and rejection checks. Run bootstrap, full verification and guarded
   compiler checks; record actual results and any isolation limitation. Open one
   draft without closing the issue. In the shared implementation status, record
   #49's confirmed owner closure without claiming additional representation
   guarantees, and keep #50's implementation status unchanged.

## Verification for the concrete nullable decision

- `bash .github/ai/bootstrap.sh` passed. `bash .github/ai/verify.sh` passed
  documentation and all 121 automation tests, then could not start the local
  isolated compiler stage because the pinned image download returned
  `Forbidden`. This is not an isolated compiler or runtime pass.
- `bash scripts/verify-compiler.sh` passed locked restore/build, 18 compiler
  acceptance tests and 488 feature tests in guarded 268/220 partitions. The
  346305- and 275575-byte reports retained all 488 prior feature test IDs, with
  none added or removed. Existing compiler and test files were unchanged.
- The decision is documentation for review. It does not implement nullable
  formatting or close #50. Hosted exact-head checks and trusted verifier pilots
  remain required before merge.
