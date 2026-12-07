# Structured-template field matching proposal for #131

**Status: proposal, not adopted or implemented.** This scoped proposal for
[#131](https://github.com/gajo357/dsharplang/issues/131) addresses an unresolved
field-name comparison choice in the earlier
[LogEvent proposal](issue-131-logevent-proposal.md). It is effective only if
reviewed and merged. The [logging target](../DSharp_Pipes_and_Logging.md#7-caller-api-and-templates)
describes desired behavior, not an implemented Logger; this document does not
introduce source syntax, implement capture or complete #131. The
[plan](issue-131-template-matching-plan.md) records prerequisites and verification.

## Proposed matching rule

After the existing D# language rules have identified a valid placeholder name
and explicit event field name, compare those names ordinally and
case-sensitively. Do not apply culture-sensitive comparison or silently
normalize, fold or alias names. This proposal does not expand the language's
identifier grammar. Apply the same comparison when checking duplicate explicit
event fields: two occurrences of the exact same name are an error; `id` and
`Id` are distinct. A placeholder matches an explicitly supplied event field
with the same name; a scope field alone cannot satisfy it. Extra event fields
remain allowed, and repeated references to the same placeholder use the same
captured event field.

For scope merging, compare structured field names by the same rule: an exact
name in an inner scope overrides its outer-scope value, and an exact event
field overrides a scope value. Names differing in case do not overwrite one
another. Runtime metadata remains separate and cannot be replaced by a user
field. This rule is limited to structured field names. It does not decide the
comparison or ordering of keys inside an arbitrary map-valued field, output
schema or serialized JSON object.

The target permits a compile-time literal or constant template with `{name}`
placeholders and `{{`/`}}` for literal braces. Match only a valid placeholder
to event fields; reject an unmatched or malformed brace, unsupported format
specifier or expression inside a placeholder instead of interpreting it as a
field name. Ordinary interpolation is not a structured template; provide
appropriate guidance rather than pretending that its evaluated string retains
named fields. The exact diagnostic code, location and precedence when multiple
errors coexist remain implementation decisions consistent with the adopted
[#96 diagnostic boundary](issue-96-diagnostic-compatibility-decision.md).

### Illustrative cases

The notation below describes template text and event-field names; it is not a
claim that a Logger call or named-field syntax currently compiles.

| Template text | Explicit event fields | Proposed result |
| --- | --- | --- |
| `ready` | none | Valid complete event with no fields. |
| `{id} / {id}` | `id` | Valid; one captured field supplies both occurrences. |
| `{{{id}}}` | `id` | Valid; literal braces surround the rendered field. |
| `{id}` | `Id` | Missing `id`; case does not match. |
| `{id}` | `id`, `id` | Duplicate explicit field error. |
| `{id}` | `id`, `Id` | Valid; `Id` is an extra, distinct field. |
| `{id:000}` | `id` | Unsupported format specifier; reject. |

If `id` occurs only in a scope, `{id}` still has no explicit event field. A
same-named field in an outer and inner scope is a precedence case, not a
duplicate call-argument error. These examples do not define a general named or
variadic call feature, public API spelling, exact formatting of values or a
wire representation.

## Evaluation and evidence

Preserve the target's ordinary eager evaluation: evaluate the supplied level,
template and field expressions exactly once in source order, even when the
level is filtered out. Repeated placeholders do not reevaluate a field. An
expression fault follows ordinary expression semantics; it must not be silently
converted to a dropped-event result. Filtering may avoid later allocation and
formatting, and an explicit `isEnabled` guard remains the caller's choice.
Submission stays nonwaiting under #132; this proposal does not provide its
mailbox or output implementation.

Before claiming implementation, #131 needs compiler positive/negative tests for
literals, supported constants, escaped/malformed braces, missing and duplicate
names, `id`/`Id`, repeated placeholders, extra fields and interpolation
guidance, retaining ordinary identifier and member precedence. Generated
execution must use side effects to prove source order and once-only evaluation
with filtering enabled and disabled, including zero fields and an expression
fault. Concurrent scope/host isolation, cleanup and immutable capture require
#45 and the owning runtime setup; event representation, numeric fidelity,
#78 codec and #79 standard-value work remain distinct. A documentation proposal
is not that execution evidence and does not satisfy those gates.
