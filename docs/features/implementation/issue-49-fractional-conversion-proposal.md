# Proposed fractional-destination conversions for #49

**Status: proposal; see the [scoped decision](issue-49-fractional-conversion-decision.md) for the review and adoption boundary. No implementation is claimed.** [#49](https://github.com/gajo357/dsharplang/issues/49) requires approved explicit conversions alongside its binary and decimal types. The representation slices [#215](https://github.com/gajo357/dsharplang/issues/215), [#225](https://github.com/gajo357/dsharplang/issues/225) and [#227](https://github.com/gajo357/dsharplang/issues/227) have merged; conversions remain open. [DEC-01](DEC-01.md#floating-point-decimal-and-numeric-conversion) adopts value, error and rounding rules but defers exact entry-point names. This document proposes a bounded surface and future evidence, not new syntax or executable behavior. The [plan](issue-49-plan.md) records the slice; #49 stays open.

## Candidate surface and separation

For review, use an ordinary `Numeric` namespace with destination-named operations `toFloat32`, `toFloat` and `toDecimal`. Each accepts one explicitly typed numeric source and returns `Result<Destination, ValueError>`. The candidate covers the eight integer types, `float32`, `float` and `decimal` as sources. Names, casing, namespace, import behavior, identity calls and the supported overload mechanism remain **unadopted**.

This complements the separately reviewed [integer-destination decision](issue-48-conversion-decision.md); the proposal below records its historical candidate and does not imply all integer operations are implemented. The documents do not approve one another or resolve #48's numeric-name reservation conflict. Reviewers may choose a coordinated family, source-specific symbols or another design; this candidate does not assume today's compiler supports ordinary library overloads. A future implementation must prove unambiguous checked binding or diagnose ambiguity without introducing implicit promotion, general casts or user-defined conversions. Select by the already checked source and explicitly named destination, not by guessing from the expected Result type.

Each source expression is evaluated once before conversion; an expression fault remains a fault. A conversion failure is a typed `Error`, not an arithmetic exception, default, wrap, saturation or implicit retry. This slice converts numeric values, not text. It does not add parsing/formatting APIs, wire encoding, nullable/Option lifting, collection conversions, arbitrary CLR objects, currency policy or implicit decimal/binary mixing. #48 owns integer destinations separately.

## Adopted value rules to preserve

DEC-01 requires finite integer-to-binary and binary narrowing conversions to round to nearest representable value, ties to even. A finite exact input outside the destination's finite range returns `OutOfRange` **before** rounding, rather than producing infinity. Binary32 finite values widen exactly to binary64. Binary-to-binary conversion preserves infinities and returns NaN for NaN without promising a NaN payload. NaN and infinity to decimal return `NonFinite`.

For finite binary-to-decimal and decimal-to-binary conversion, round the exact mathematical input to the nearest representable destination value, ties to even, and reject an exact value outside the destination finite range before rounding. Decimal is bounded by the adopted 96-bit coefficient and scale 0–28; it has no NaN or infinity. A direct backend cast must not be assumed to satisfy the exact-value and pre-round checks. `InvalidFormat` belongs to text parsing rather than these typed numeric inputs. DEC-01's scalar rules do not settle API names or authorize a new unchecked operation.

| Semantic input → destination | Required DEC-01 outcome |
| --- | --- |
| Integer 16,777,217 → `float32` | Success 16,777,216: the halfway integer rounds to the even binary32 significand. |
| Integer 9,007,199,254,740,993 → `float` | Success 9,007,199,254,740,992: the halfway integer rounds to the even binary64 significand. |
| Finite binary32 value → `float` | Success with the exact same numerical value. |
| Binary NaN or either infinity → the other binary type | Success with NaN or the corresponding infinity; no NaN-payload promise. |
| Binary NaN or either infinity → `decimal` | `Error(NonFinite)`. |
| Exact binary64 value 2^96 → `decimal` | `Error(OutOfRange)`: it exceeds decimal's maximum 2^96 − 1 before rounding. |
| Exact binary64 value `(2^128 − 2^104) + 2^75` → `float32` | `Error(OutOfRange)`: it is just above binary32's finite maximum even if an unchecked narrowing cast would produce another result. |
| Exact binary 0.5 → `decimal`; exact decimal 0.5 → either binary type | Success with the exact numerical value 0.5. |

The floating signed-zero representation and underflow-to-zero details that are not explicitly fixed by DEC-01 must be settled in review and tested without weakening its nearest-even rule. Decimal equality ignores scale and zero sign; do not infer a new bitwise equality, formatted spelling or durable encoding from a conversion.

## Acceptance-to-evidence handoff

| #49 concern | Evidence needed before implementation or closure |
| --- | --- |
| Integer → binary | Use an independent integer/rational oracle for exact values, both halfway directions and ties-to-even around the binary32 and binary64 precision boundaries, all signed/unsigned widths, and finite-range checks. |
| Binary ↔ binary | Execute exact finite widening, narrowing normal/subnormal and halfway boundaries, positive/negative zero, NaN and both infinities; assert no NaN payload promise and reject finite values just outside the target finite range before rounding. |
| Decimal ↔ binary | Compare exact input rationals with adjacent representable outputs, including ties, underflow, decimal maximum and scale limits, values just inside/outside each range and non-finite binary inputs; never use the implementation's cast as the sole oracle. |
| Binding, errors and evaluation | Test each source/destination pair, identity if adopted, invalid sources, overload/import/shadowing ambiguity, exact `Success`/`OutOfRange`/`NonFinite` tags and no `InvalidFormat` for typed numbers. Prove once-only input evaluation, ordinary expression faults and no implicit mixed arithmetic. |
| Trusted verification and scope | Add new focused generated-code and CLI tests, retain existing assertions and rejection coverage, dependencies, report guards and base-anchored trusted checks. Run bootstrap, compiler and full verification; setup or new dependencies require their own approved scope. |

Before implementation, review the names, overload/identity approach, signed-zero and underflow details, and how to implement exact comparisons and rounding efficiently without reducing coverage. This proposal adopts none of those choices, changes no compiler or test, satisfies no implementation prerequisite, and closes neither #49 nor #48.
