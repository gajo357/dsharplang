# Source diagnostic compatibility for #96

**Status: proposed, effective only after review and merge.** This bounded
[#96](https://github.com/gajo357/dsharplang/issues/96) AC1 decision addresses
how existing source diagnostics can be consumed and evolved. It changes no
compiler, CLI, API or diagnostic and does not complete #96. The
[plan](issue-96-diagnostic-compatibility-plan.md) records scope and verification.

## Code and message

A source diagnostic's `Code` identifies a stable diagnostic category. Preserve
an existing code for an already supported rejection when improving its message,
location or additional context; do not silently repurpose a code to mean an
unrelated category. Existing broad categories can cover multiple causes: for
example, `DS2042` is used for more than a missing Handle. A code is not a unique
instance identifier, a complete explanation, or an assertion that all possible
causes are implemented. Clients should use the human-readable message and
source context to explain the particular occurrence rather than parse a
specific message as a machine protocol.

If a later language change deliberately accepts an earlier rejection or needs to
change a code's meaning, that change must explicitly describe the compatibility
impact and retain meaningful coverage for applicable rejections. Adding a new
category requires an explicitly reviewed definition and tests; this decision
does not assign new codes or promise that every future malformed or unsupported
form has a distinct code. In particular the separately adopted `DS1005` boundary
requires a separately approved unambiguous source form; this policy does not
invent one.

## Source coordinates and projection

For a located diagnostic, `Path` identifies the originating source supplied to
the compiler. `Span.Start` is a zero-based offset and `Span.Length` a length
in UTF-16 code units of that source; `[Start, Start + Length)` is the selected
range. `Span.Line` and `Span.Column` are one-based start coordinates, with
columns measured in UTF-16 code units, not bytes, Unicode scalar values, or
visual display cells. A CRLF is one line break; LF and standalone CR also
advance a line. Zero-length spans can identify a source position, including an
end position, and are not a character to highlight. These conventions do not
require every diagnostic to cover the entire offending expression or freeze a
particular choice of token forever.

The CLI source-error projection uses the compiler diagnostic's path, start
line, start column, code and message; the compiler API also retains the full
span. Consumers requiring the full range must use the API rather than infer an
end from the CLI line. The compiler can use synthetic source names and spans
for errors with no user source, such as the empty-source collection. Do not
present those as a real user-file location. CLI-only `DS0001` I/O failures and
`DS0002` backend-build failures are separate, locationless tooling errors;
they are not fabricated compiler source diagnostics or proof of a specific
fault in a D# line.

## Evidence and limits

At reviewed base `1c9e863086e9eb8da40d0fc2024e149479029f3e`,
`SourceSpan` and `Diagnostic` are the public records in
[Compiler.cs](../../../src/DSharp.Compiler/Compiler.cs); lexer and
interpolation origin tracking count the .NET source string and treat line
breaks as stated. [ActorDiagnosticParityTests](../../../tests/features/ActorDiagnosticParityTests.cs)
checks existing DS2042/DS2043/DS2048 API and CLI cases, including the expected
Handle signature, while [ActorUnicodeDiagnosticParityTests](../../../tests/features/ActorUnicodeDiagnosticParityTests.cs)
checks a concrete CRLF/supplementary-Unicode span and both source orders.
[BackendBuildReportingTests](../../../tests/features/BackendBuildReportingTests.cs)
covers the distinct locationless backend result. These are concrete examples,
not proof that every diagnostic has the same token choice or that all #96
acceptance cases exist.

HTTP Dispatch and policy grammar remain unimplemented despite proposal-only
issue closures. Full policy-member and unsupported-form coverage, language
server transport, a stable structured-arguments protocol and any breaking
public API or serialization policy remain separate work. This proposal adds no
such grammar, transport or protocol.
