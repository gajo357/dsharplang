# Fractional-destination conversion decision for #49

**Status: decision for review; effective only when reviewed and merged.** This
accepts the scoped destination names, finite source set and identity behavior
from the [#49 proposal](issue-49-fractional-conversion-proposal.md), reviewed as
blob `082834fac4432819f8bf0b45d7088edb4b4079ac` on base
`fb9c04f5d2d8f2010e4d145779ff45722d954cb8`. It does not implement conversions
or complete [#49](https://github.com/gajo357/dsharplang/issues/49). The
[issue plan](issue-49-plan.md) records its verification.

## Scoped decision

1. The canonical qualified fractional-destination operations are
   `Numeric.toFloat32`, `Numeric.toFloat` and `Numeric.toDecimal`. Each direct
   call supplies exactly one checked numeric value and returns
   `Result<T, ValueError>` for its named destination `T`. Identity conversions
   are included: finite same-type inputs retain their numeric value; binary
   infinities and NaN retain their classification, without a NaN payload promise.
   Decimal identity does not promise preservation of representation or scale.
2. Each accepts the eight integer types, `float32`, `float` and `decimal` as
   sources. Determine the source from its already checked type, not from the
   expected result type. A destination operation supplies no implicit
   destination-driven type to an unsuffixed literal. An unresolved source type,
   unsupported source or wrong arity is a diagnostic, not an implicit conversion.
3. Use the same standard `Numeric` module, explicit import and ordinary lookup
   boundary as the reviewed [integer-destination decision](issue-48-conversion-decision.md):
   lexical values and user declarations retain their normal precedence, and
   ambiguity is diagnosed. The fixed numeric-source selection does not add
   general overload ranking, generic constraints, arbitrary casts or user-defined
   conversions. Evaluate the input once before conversion and propagate an input
   expression fault normally.
4. DEC-01's value rules remain authoritative. Finite integer-to-binary and
   binary narrowing conversions round the exact value to nearest, ties to even;
   finite exact values outside the destination range return `OutOfRange` before
   rounding. Finite binary32 widens exactly to binary64. Binary-to-binary
   conversions preserve infinities and return NaN for NaN, without a payload
   guarantee. NaN or infinity to decimal returns `NonFinite`. For finite
   binary-to-decimal and decimal-to-binary conversion, round the exact value to
   the nearest representable result, ties to even, after the specified exact
   pre-round range check. A numeric-value conversion never returns the text
   parsing error `InvalidFormat` merely for a typed numeric input.

For review, integer 16,777,217 rounds to 16,777,216 as `float32`, and integer
9,007,199,254,740,993 rounds to 9,007,199,254,740,992 as `float`. Exact binary64
2^96 is `OutOfRange` for decimal because it exceeds decimal's maximum 2^96 − 1.
A binary NaN converted to decimal returns `NonFinite`; converted to the other
binary type it remains NaN. These describe adopted value rules, not executable
fixtures or implementation evidence.

## Required implementation evidence and boundaries

Retain the [proposal's acceptance-to-evidence map](issue-49-fractional-conversion-proposal.md#acceptance-to-evidence-handoff).
For every source/destination pair, use independent exact integer or rational
references and adjacent representable values for ties, normal/subnormal and
finite-range edges. Verify nonfinite and typed error tags, once-only evaluation,
fault propagation, literal typing, invalid calls and import/shadowing behavior
through generated code and the normal CLI. Preserve existing tests and
base-anchored trusted verification; a document decision alone is not execution
or #49 completion.

DEC-01 does not fully fix signed-zero representation and underflow-to-zero
representation for these conversion operations. Those details remain explicit
implementation-review decisions and tests; this naming decision does not assign
new bitwise equality or serialization semantics. Bare function values and
partial application remain with #129. Text parsing/formatting, nullable/Option
lifting, foreign wrappers, currency policy and implicit decimal/binary mixing are
outside this slice. #48 is closed in the live issue tracker; this document does
not infer that its remaining integer-destination operations are implemented. No
API is adopted before this decision is reviewed and merged.
