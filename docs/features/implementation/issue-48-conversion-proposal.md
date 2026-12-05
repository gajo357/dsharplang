# Proposed explicit numeric conversion surface for #48

**Status: proposal; see the [scoped decision](issue-48-conversion-decision.md) for the review and adoption boundary. No implementation is claimed.** [#48](https://github.com/gajo357/dsharplang/issues/48) requires approved explicit numeric conversions; [DEC-01](DEC-01.md#floating-point-decimal-and-numeric-conversion) adopts their value/error semantics but leaves entry-point names beyond its examples to a later library API slice. This document proposes a reviewable surface, not D# syntax or evidence of executable conversions. The [plan](issue-48-plan.md) records the slice. #48 and [#49](https://github.com/gajo357/dsharplang/issues/49) remain open.

## Boundaries already specified

DEC-01 defines eight integer types, `float32`, `float` and `decimal`, no implicit mixed-numeric conversion, and explicit typed operations returning `Result<T, ValueError>`. `ValueError` has `InvalidFormat`, `OutOfRange`, and `NonFinite` cases. Integer conversion checks destination range. Decimal or finite binary-float to integer truncates toward zero and checks the resulting integer; NaN and infinity fail conversion to integer. This proposal does not change those adopted rules or the checked same-type arithmetic and literal behavior. Conversions with fractional destinations remain with #49.

DEC-01 also distinguishes source literals from invariant text parsing. Conversion here takes a numeric *value*, never text; parsing/formatting APIs and `InvalidFormat` text failures remain a separate slice. No unchecked wrap, reinterpretation, saturation, default-on-error, implicit promotion or arbitrary foreign-object conversion is introduced.

## Candidate API for review

Expose an ordinary `Numeric` namespace with one destination-named operation for each integer type: `toSByte`, `toByte`, `toShort`, `toUShort`, `toInt`, `toUInt`, `toLong` and `toULong`. Each operation accepts exactly one explicitly typed numeric source and returns `Result<Destination, ValueError>`. The names, casing, namespace, supported overload mechanism, import visibility and whether identity conversions should be exposed are **proposals**, not an adopted public interface.

Conceptually, `Numeric.toByte(value)` where `value` has type `int` returns `Result<byte, ValueError>`; `Numeric.toInt(value)` where `value` has type `decimal` returns `Result<int, ValueError>`. The compiler selects from the source's already determined numeric type and the explicitly named destination, never by the expected Result payload alone. The candidate includes same-type calls, returning `Success` of the unchanged integer. Each source expression is evaluated once and ordinary expression faults propagate before conversion. An error Result is a normal business value, not an arithmetic fault.

The candidate covers eleven numeric source types by eight integer destinations. It does **not** assume that the current compiler supports ordinary overloaded library functions: a future approved implementation must choose either checked overloads or mechanically named source-specific symbols, prove deterministic resolution and diagnose ambiguity. It must not silently add general overload resolution, special casts, user-defined conversions or new implicit behavior. Nullable, `Option`, `Result`, list and foreign numeric wrappers need explicit caller handling; this proposal does not lift conversion through them.

## Required boundary behavior

These examples describe semantic inputs and outputs; they are not executable D# fixtures or chosen syntax.

| Input and destination | Required outcome under DEC-01 |
| --- | --- |
| Integer 255 → `byte`; integer 256 → `byte` | Success 255; `Error(OutOfRange)` |
| Integer -1 → `uint`; maximum `ulong` → `long` | `Error(OutOfRange)` in both cases |
| Decimal -1.9 → `int`; decimal -0.9 → `uint` | Success -1 and 0, respectively, after truncation toward zero and destination-range checking |
| Decimal -1.1 → `uint` | `Error(OutOfRange)` after truncation |
| NaN or either infinity → integer | `Error(NonFinite)` |
| Finite floating or decimal value whose truncated integer is outside the destination range | `Error(OutOfRange)` rather than wrap, saturation or a default |

Floating negative-zero handling and exact selection of an overload on an unsuffixed literal must be specified and tested in the implementation review without claiming broader guarantees than DEC-01. Existing literal contextual-typing rules still apply; the API cannot infer a source by silently converting an already typed value.

## Acceptance-to-evidence handoff

| #48 / #49 concern | Evidence needed before implementation or closure |
| --- | --- |
| Checked integer destinations | Execute every source/destination signedness and width combination at minimum, maximum, one below/above, zero and negative boundaries using a mathematical-integer oracle; reject implicit mixed-variable operations. |
| Decimal and binary floating inputs | Exercise truncation, both signed zeros, NaN/infinities, subnormals, exact integer boundaries and values immediately outside them. Compare the exact input and truncated result with an independent exact rational or integer reference, not the same cast as implementation. |
| Typed errors and evaluation | Assert exact `Result` tags and `ValueError` cases; distinguish `NonFinite` from `OutOfRange`; prove input once-only evaluation, source-expression fault propagation, and no overflow fault or silent fallback for conversion failure. |
| Compiler binding and integration | Check valid/invalid source types, identity, destination type, shadowing/import/ambiguity, typed and contextual calls, and generated execution through normal CLI paths. Preserve existing numeric rejection tests and no implicit promotion. |
| Trusted verification and scope | Add new feature tests and preserve existing tests, pinned dependencies, report limits and base-anchored trusted checks. Run the applicable compiler, bootstrap and full verification; add setup only through its own approved scope if needed. |

The two decisions are independent: approving conversion entry points would not resolve [DEC-02](DEC-02.md)'s global numeric-name reservation, which conflicts with an existing `short` value-identifier test and requires an explicit compatibility decision. It would not approve changing that test. This proposal changes no implementation, closes no issue, satisfies no setup gate, and does not settle public signatures until reviewed and adopted.
