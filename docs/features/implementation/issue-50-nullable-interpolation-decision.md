# Concrete nullable scalar interpolation decision for #50

**Status: decision for review; effective only when reviewed and merged.** This
selects a bounded rule from the [nullable interpolation proposal](issue-50-nullable-interpolation-proposal.md),
reviewed as blob `d6783392a9a710188fd7d7b0d1b7a50c744cba21` on base
`1704c9a1868aff3282d211e9026cc3706d66c65c`. It does not change the compiler,
implement nullable formatting, or complete [#50](https://github.com/gajo357/dsharplang/issues/50).
The [plan](issue-50-plan.md) records the evidence needed for this decision.

## Decision

For a checked interpolation hole of a **concrete** nullable type `T?`, where
`T` already has an implemented scalar interpolation formatter and `T?` is
otherwise a valid D# type, render absence as exactly the four lowercase ASCII
characters `null`. Render a present value exactly as the existing non-nullable
`T` formatter would render that value. This covers only otherwise-valid nullable
forms of already-supported scalar types; it neither adds a scalar formatter nor
makes an otherwise-invalid nullable type valid. For example, absent `int?`
renders `null`, present `int?` value 42 renders `42`, and present `string?`
value `Ada` renders `Ada`.

This is display text. In particular, a present string containing `null` renders
the same characters as an absent value, while an empty present string remains
empty. The result is not an injective encoding, JSON, a durable identity, a safe
SQL fragment or authorization evidence. It introduces no quoting, escaping,
redaction, wire format or arbitrary foreign `ToString` fallback. Callers that
need distinctions must match explicitly or use an appropriate encoder.

A hole expression is evaluated once, in the existing left-to-right order, and
its result captured before the null/present branch. A fault or early exit keeps
its existing channel and prevents later holes from running; supported awaits
retain ordering and existing lifetime rules. Null rendering has no callback or
hidden await. Existing culture-invariant scalar rules govern a present value,
including decimal normalization and the implemented binary-float formatting.

This decision does **not** adopt interpolation of unconstrained generic holes,
`Option<T>`, records, unions, tuples, collections, builders, capabilities,
services, tasks, closures or foreign objects. It does not settle generic
constraints or new diagnostic wording; existing rejection behavior remains until
a separately reviewed slice changes it. `Option<T>` is not implicitly unwrapped
and `None` and `Some(null)` are not collapsed by this rule. No composite
display, formatting mini-language or structured logging contract follows.

## Implementation evidence required

| #50 acceptance | Evidence before claiming implementation |
| --- | --- |
| AC1: checked holes and escaping | Generated execution of valid nullable value and reference scalar holes, each absent and present; controls for literal braces and existing scalar holes. Verify supported nullable types instead of assuming every scalar has a valid nullable form. |
| AC2: order and deterministic formatting | Compare present values with existing non-nullable formatters across cultures; include empty string and literal `null` versus absent string, numeric boundaries, decimal scale/zero, and binary signed zero and nonfinite values. Check null's exact token. Controlled counters, faults, early return and supported awaits must establish once-only left-to-right evaluation and later-hole suppression. |
| AC3: diagnostics and Unicode | Include supplementary text and checked source locations; retain malformed, unsupported-type and unsafe-value diagnostics. Preserve `Option`, composite and capability rejection, and retain unrelated assertions when a deliberately obsolete nullable rejection is revised under the issue's authorized implementation scope. |
| Regression and trust | Keep SDK, dependencies, trusted verification, coverage and safety invariants. Run the current required bootstrap, full verifier and compiler checks, with generated execution and exact-head hosted proof. |

The choice is deliberately limited to concrete scalar display. A reviewed and
merged decision permits a subsequent scoped implementation to follow this rule;
it does not itself adopt unreviewed generic behavior, change existing tests, or
close #50.
