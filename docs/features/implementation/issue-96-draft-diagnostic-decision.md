# Unsupported draft syntax diagnostics for #96

**Status: proposed decision, effective only after review and merge.** This
document addresses the distinction requested by
[#96](https://github.com/gajo357/dsharplang/issues/96) AC2. It does not add a
diagnostic, implement a draft feature, change an existing output or complete
#96. The [plan](issue-96-draft-diagnostic-plan.md) records its scope and the
prior [audit](issue-96-actor-diagnostic-audit.md) records an observed ambiguity.

## Proposed boundary

Reserve `DS1005` for a source form that the compiler can recognize
unambiguously as a specifically approved D# draft form but cannot yet compile.
The code is currently unused at the reviewed base; reserving it does not cause
the current compiler to emit it. The diagnostic must identify the unsupported
feature in plain language without suggesting that the feature executed, and
must be emitted through the existing shared compiler `Diagnostic` result.

Recognition requires an approved, sufficiently specific syntactic contract
and a context that excludes currently valid user declarations, ordinary
members, identifiers and expressions. An illustrative example or a guessed
feature name alone is not a recognition rule. A future implementation must
define and test each exact recognized shape before applying `DS1005` to it.
If a source form is ambiguous or has no approved recognition rule, retain the
existing normal lexical, parsing or semantic diagnostic instead of guessing
that the author intended an unsupported feature. `DS1002` remains the existing
general parser error; it must not be globally reclassified merely because some
unsupported forms also fail to parse.

An implementation may introduce `DS1005` for a previously rejected, precisely
recognized draft form as an explicit diagnostic change, with the old behavior
and the new expected result documented and tested. It must not silently
reassign existing codes or change accepted user code. When a feature becomes
supported, valid instances should compile and malformed instances should get
the applicable supported-form diagnostic rather than `DS1005`. Error precedence
for incomplete or overlapping forms must be specified for the particular
feature; a heuristic must not steal an unrelated diagnostic.

## Location, output and compatibility

Use the original source path and a nonempty span of the distinctive source
token when one exists. Do not point at generated C# or fabricate a location in a
different file. Follow the existing `SourceSpan` representation: `Start` and
`Length` index the input .NET string, and `Line` and `Column` identify the
one-based start location. A future implementation must test supplementary
Unicode and newline handling against the shared source model, including a
multi-file case. Synthetic or absent-source situations require their own
documented location rule; do not invent a source token.

The API returns the same code, path, span and message consumed by CLI `check`
and `compile`. Both commands must fail for a source diagnostic, and failed
compilation must not create generated output for that source error. The CLI's
current display includes the source path, start line and column, code and
message; it does not display the span length. This decision adds no public API
field, editor transport or blanket promise about the stability of all existing
codes or message text. It does not prescribe how generated-C# build failures are
translated; that separate #96 concern needs its own evidence and contract.

## Current evidence and guardrails

At base `712e0c816d2b6bf004d18703c727e21965f3ae4e`, the existing CLI accepts
the audit's valid queue/Handle control. A malformed queue binding exits 1 with
`DS1002: A queue binding requires a string-literal queue name.` at line 3,
column 39. The audit's *policy-shaped* text exits 1 with `DS1002: Expected '(',
found '{'. Only supported expressions and local let bindings are accepted.` at
line 3, column 23. This is an observation about those exact inputs, not an
approved policy grammar, a claim that their codes are exclusive, or a basis to
recognize `policy` as a reserved draft form. Owner-closed #52 and #53 supplied
proposals; they did not implement HTTP Dispatch, codec or policy metadata.

Before claiming an implementation, add new feature tests that:

1. Use a **separately approved and unambiguously recognized** draft form and
   assert `DS1005`, its actual path, full span, start line/column and feature
   message through the API and both CLI commands, with failure and no output.
2. Preserve the malformed supported-form diagnostic and ordinary valid user
   names/member precedence, including ambiguous lookalikes that must not be
   classified as the draft feature. Test a valid supported control.
3. Test multi-file provenance, CRLF and supplementary Unicode; once the owning
   feature is implemented, replace only its intentionally superseded unsupported
   expectation while retaining unrelated negative assertions.

No approved recognizer is selected here. Existing policy-shaped text remains an
audit example and must not be used as a token reservation or syntax proposal.
The outstanding implementation dependencies and complete diagnostic coverage
remain open independently of this document.
