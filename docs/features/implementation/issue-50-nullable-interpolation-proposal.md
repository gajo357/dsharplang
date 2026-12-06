# Proposed nullable scalar interpolation for #50

**Status: proposal for review, not adopted or implemented.** [#50](https://github.com/gajo357/dsharplang/issues/50) requires deterministic, approved interpolation formatting. The [existing scalar slice](../DSharp_Implementation_Status.md) evaluates holes once, left to right, but rejects nullable and composite holes. [DEC-01](DEC-01.md) specifies scalar value formatting and idempotent nullability; it does not choose the text of a null interpolation. This document offers a narrow candidate and future evidence map. The [plan](issue-50-plan.md) records this slice; merging it would not adopt a language rule or close #50.

A later [concrete nullable scalar decision](issue-50-nullable-interpolation-decision.md)
selects a narrower rule for review; it does not itself implement interpolation.

## Candidate rule and boundaries

For review, permit an interpolation hole whose checked type is `T?` when `T` is an already-supported non-nullable scalar interpolation type and that nullable type is otherwise valid in D#. A null value renders the four lowercase characters `null`; a present value renders exactly as the existing non-nullable `T` hole does. For example, an absent `int?` yields `null`, a present `int?` containing 42 yields `42`, and a present `string?` containing `Ada` yields `Ada`. These are semantic examples, not executable fixtures or a selected syntax change. Do not assume a nullable form is valid merely because a scalar formatter exists.

The choice of `null` is proposed, not adopted. It is visible and culture-independent, but a present string whose content is `null` renders identically. The result is display text, **not** an injective serialization, JSON string, durable identity, safe SQL fragment or authorization evidence. A caller needing to distinguish those values must use explicit matching or an appropriate encoder. No escaping, quoting, canonical wire format or special redaction is implied. Alternative renderings such as empty text or a diagnostic error would make different tradeoffs and require separate review.

The candidate applies only to supported string, char, bool, Unit and numeric scalar families insofar as the current type system permits their nullable form. It does not add nullable syntax, new scalar formatting or a general format mini-language. `T?` stays idempotent across generic substitution; a generic hole can be accepted only when its checked instantiated type is provably within this bounded set. Unconstrained type parameters and unsupported types must keep their existing diagnostic until an explicitly reviewed rule covers them.

`Option<T>` remains a tagged value, not nullable `T`: neither `None` nor `Some(null)` is silently unwrapped or printed by this slice. Records, unions, tuples, collections, builders, resources, services, tasks, closures and foreign objects remain outside it. In particular, no arbitrary CLR `ToString`, reflection or provider callback may become the fallback for an unsupported value. Composite display, format specifiers, culture overrides and structured logging templates have separate owners; ordinary interpolation is not a `Logger.log` structured template.

## Evaluation and safety

Evaluate every checked hole expression once in the existing left-to-right order. Capture its nullable value before choosing a formatting branch; rendering a present value must not re-evaluate its expression. A fault or early exit from a hole retains current behavior and prevents later holes from running; supported awaits preserve the same order and resource-lifetime restrictions. Nullable text must not introduce a callback, hidden await, implicit conversion, fallback value or change to the surrounding expression's fault channel.

The null test and present-value formatting must work for both nullable value types and nullable references, including supported generic substitution, without assuming that emitting unconstrained C# `T?` automatically preserves D# semantics. Present decimal and binary floating values retain the already implemented invariant rules, including decimal zero normalization and binary signed zero/NaN/infinity where those values are valid. Null produces the same proposed token under every culture; it is not a numeric zero, empty string or `None`.

## Acceptance-to-evidence handoff

| #50 concern | Evidence needed before implementation or closure |
| --- | --- |
| Null and present cases | Generated execution for nullable value and reference scalars, each present/null, including empty string versus null, literal text `null` versus null, bool, character and integer boundaries. Test exactly the supported nullable types, not an assumed wider surface. |
| Invariant scalar rules | Compare present integer, decimal and binary floats with the existing non-nullable outputs across distinct cultures; include decimal scale/zero, floating signed zero and non-finite values. Null must render identically across cultures. |
| Generic and branch behavior | Execute closed nullable generics for value and reference instantiations, idempotent nullable substitution where supported, and both null/present branches; retain diagnostics where no safe checked formatter exists. |
| Evaluation and lifetime | Controlled counters and faults across multiple holes show exactly-once left-to-right evaluation, later-hole suppression on fault/early exit, and preserved awaited flow and scope cleanup. Preserve all existing lifetime and capture rejection tests. |
| Rejections and trusted verification | Keep `Option`, composite, capability and foreign-object rejection, malformed input and source-location tests; add new focused feature tests without changing existing assertions or trusted verifier. Run the required compiler, bootstrap and full verification with unchanged guards. |

Before implementation, reviewers must decide whether nullable holes should be accepted and, if so, whether the proposed `null` spelling and ambiguity are acceptable. Generic constraints and exact diagnostics also need review. This proposal changes no compiler or test behavior, adopts no public formatting contract, does not authorize obsolete-test edits, and does not close #50.
