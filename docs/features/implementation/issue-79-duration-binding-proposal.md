# Duration binding boundary: proposal for #79

This is a proposal for review, not an adopted language change or an
implementation of [#79](https://github.com/gajo357/dsharplang/issues/79).
It covers only the `Duration` value family. The packaging setup in
[#522](https://github.com/gajo357/dsharplang/issues/522) has landed in
[#524](https://github.com/gajo357/dsharplang/pull/524); the embedded source is
an inert marker and is not loaded into user programs. The adopted
[DEC-01](DEC-01.md#standard-values-and-minimum-apis) specifies the value and
minimum operations but does not by itself choose how the compiler exposes the
nominal type and its helpers. Before implementation, #79 requires an explicit
reviewed decision on integration and exact source/test paths and pinned
dependencies; this proposal does not adopt those choices. #79 remains
open; no Bytes, calendar, UUID or codec acceptance is claimed here.

## Observed current boundary

Against `856a6f40e157633b5af4ea4b861f9c4c17f8238e`, a CLI built from an
external exact-source archive returned `DS2003` and exit 1 for
`fn identity(value: Duration): Duration { value }`. The expression
`Duration.fromTicks(1L).ticks()` returned `DS2007` and exit 1 in a `long`
function. In contrast, a user-declared immutable record named `Duration` with a
`long` field checked successfully. These are observations of the current
compiler, not a choice of future diagnostic, namespace, constructor, or user
shadowing rule. In particular the compiled marker is not proof of a public
standard type.

## Choices for review

A normal user record containing ticks would reuse existing immutable record
machinery, but a user-supplied declaration can occupy the same name, record
fields and constructors have their own current visibility, and such a record
is not automatically the unique standard value promised by DEC-01. Merely
adding helper functions to the embedded marker would not make a nominal
`Duration` type available, ensure checked arithmetic, or establish the public
lookup boundary.

The recommended direction is a compiler-owned nominal value whose payload is
exactly one signed 64-bit count, with equality by ticks and no mutable or
capability-bearing state. Its internal lowering and generated names should be
private implementation details, not a promise of CLR, wire or collection layout.
Use the reviewed embedded source as the home for helper bodies only where the
existing D# subset can express the adopted semantics; any compiler intrinsic
needed for type identity, checked arithmetic or exact parse/format must be
explicitly scoped and tested. Do not silently add general string parsing,
foreign interop or overloading to fill gaps in this one value.

For review, the intended examples use `Duration.fromTicks(ticks)`,
`Duration.parse(text)`, `value.ticks()` and `value.format()` as illustrative
spellings for DEC-01's construction, parse, accessor and format targets.
Whether the standard module requires explicit import, how a user `Duration`
record or same-named module takes precedence, and how methods and arithmetic
operators resolve are **unadopted decisions**. A future implementation must
specify those cases, reject ambiguous references predictably, and preserve
existing user-declaration and import behavior. It must not silently reserve a
new name or expose the setup-only marker. The choice must also say whether
standard helpers participate in higher-order use, partial application and pipes;
anything not explicitly supported must reject clearly rather than selecting an
unrelated overload.

## Proposed bounded acceptance

| DEC-01 boundary | Evidence required from the future actual D# surface |
| --- | --- |
| Construction and identity | Every `long` tick value constructs without fault; `ticks` returns it exactly. Equality depends only on ticks. Generated values can cross ordinary immutable-data boundaries without aliasing a mutable object or capability. |
| Checked operations | Positive and negative addition/subtraction and negation produce exact ticks; max+1, min-1 and negation of minimum fault instead of wrapping or returning a business error. Test evaluation order and once-only operands. |
| Canonical text | `0tick`, positive and negative values, and both `long` endpoints parse/format and round-trip under two cultures. Reject whitespace, plus signs, leading zero, `-0tick`, non-ASCII digits, missing or wrong-case suffix as `InvalidFormat`; canonical-shaped out-of-range values are `OutOfRange`. |
| Lookup and typing | Exercise the approved import and collisions against user `Duration` types/modules, explicit and inferred types, generic data, unsupported mixed types, and exact diagnostics. Preserve existing user records and other prelude helpers. |
| Isolation | No implicit clock, calendar, timezone, transport, JSON encoding or mutable backing object is introduced. No #78 codec or #79 family-completion claim follows. |

Where applicable, independent expected values should be calculated with an
integer oracle rather than copied from the implementation. Exercise the public
surface through both compiler API and CLI, including invalid inputs with no
output artifact. Cross-module checks should include a user type with the same
name and should assert the approved meaning rather than assuming precedence.

## Candidate files and verification

Subject to a separately reviewed decision, a bounded implementation could alter only
`src/DSharp.Compiler/Prelude/Duration.ds`, the necessary compiler binding and
lowering in `src/DSharp.Compiler/Compiler.cs`, new focused files
`tests/features/DurationValueTests.cs` and
`tests/features/DurationDiagnosticsTests.cs`, the issue plan and
`docs/features/DSharp_Implementation_Status.md`. This is a proposed allowlist,
not permission to bypass #79's approval requirement. If the current type model
or helper subset needs another source file, runtime support, package, language
primitive or workflow change, stop and scope that separately before editing it.
The existing .NET SDK remains pinned to `11.0.100` and existing locked xUnit and
SDK packages remain unchanged; no additional dependency is proposed.

A reviewed implementation must retain all previous tests and the #522 exact
staging path, run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, focused generated-execution and diagnostic
tests, and the exact-head hosted trusted base and real failure/clean pilots.
Use a source-matched external archive for builds that would otherwise touch the
pre-existing checkout `r/`. Establish an actual failing named test followed by
a clean run; a document-only check is not evidence of Duration behavior.

The implementation should be a separately reviewed bounded child if the full
family cannot fit one issue run. Merging this proposal does not itself select
public names or complete #79; a separately reviewed decision may adopt the
relevant binding and paths under the standing workflow. Recheck #9, #11, #78
and #522, current feedback and actual test/setup evidence at dispatch rather
than inferring unimplemented semantics from issue closure.
