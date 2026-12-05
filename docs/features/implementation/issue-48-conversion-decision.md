# Integer-destination conversion decision for #48

**Status: decision for review; effective only when reviewed and merged.** This
accepts the integer-destination names, identity behavior and finite-source call
contract in the [#48 proposal](issue-48-conversion-proposal.md), whose reviewed
base blob is `d1f4d764652677c89f685d05fd230ba855265ca2` at
`41a48e5e0735b76efabdd6258325cfc0fdb75112`. It does not implement the operations
or complete [#48](https://github.com/gajo357/dsharplang/issues/48). The
[issue plan](issue-48-plan.md) records the review and checks.

## Scoped decision

1. The canonical qualified integer-destination operations are
   `Numeric.toSByte`, `Numeric.toByte`, `Numeric.toShort`, `Numeric.toUShort`,
   `Numeric.toInt`, `Numeric.toUInt`, `Numeric.toLong` and `Numeric.toULong`.
   A direct call supplies exactly one numeric value; it returns
   `Result<T, ValueError>` for the named destination `T`. Identity conversions
   are included and return `Success` with the unchanged value.
2. Each operation accepts each of DEC-01's eleven numeric source types: `sbyte`,
   `byte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong`, `float32`, `float`
   and `decimal`. Determine the source by its already checked type, not by the
   expected result type. An unsuffixed literal receives no destination-driven
   contextual type merely because it is an argument here; it follows the ordinary
   literal rules first. An unresolved source type is a diagnostic, not a guessed
   conversion. Unsupported source types, wrong arity and invalid names are
   diagnostics.
3. The finite numeric-source selection is part of these standard operations; it
   does not introduce general user-function overload ranking, implicit numeric
   promotion, generic constraints or user-defined conversions. Preserve DEC-02
   lookup and collision rules: lexical values keep their normal precedence over
   module qualification, and unrelated user declarations do not silently become
   numeric operations. The implementation review must prove qualified lookup,
   shadowing and ambiguity in the actual supported module/import context. This
   decision does not reserve `Numeric` as a global keyword or add implicit imports.
4. Evaluate the source expression once, before conversion; an expression fault
   propagates normally. Integer sources succeed exactly in the destination range
   and otherwise return `Error(OutOfRange)`. For finite fractional sources,
   truncate the mathematical value toward zero, then check that integer against
   the destination range; both signs of zero convert to zero. NaN and either
   infinity return `Error(NonFinite)`. Conversion failure is a typed value, not
   a thrown overflow, saturation, wrapping or default. These are the adopted
   DEC-01 rules, not claims that the operations already execute.

For example, `Numeric.toByte(255)` succeeds with byte 255; a typed integer 256
returns `OutOfRange`. A typed decimal -0.9 converted to `uint` succeeds with 0,
while -1.1 returns `OutOfRange`. A typed NaN converted to `int` returns
`NonFinite`. Examples state value behavior, not supported literal spelling or
current executable compiler output.

## Required implementation evidence and boundaries

The [proposal's acceptance-to-evidence table](issue-48-conversion-proposal.md#acceptance-to-evidence-handoff)
remains required. Exercise all eleven-by-eight source/destination pairs against an
independent exact integer or rational oracle, including signed-width boundaries,
finite fractional truncation, signed zeros, subnormals, NaN and infinities. Assert
exact `Result`/`ValueError` cases, one evaluation and fault propagation; test
invalid types, arity, identity, literal typing, qualification, shadowing and
ambiguity through generated code and normal CLI paths. Preserve existing
rejection tests and base-anchored verification. An implementation may split this
matrix into reviewed slices but cannot claim full #48 acceptance prematurely.

The implementation mechanism and packaging must realize this fixed semantic
surface without adopting general overload resolution or exposing internal helper
names. Bare function values, partial application and inferred callable types
remain with their existing #129 contracts; this decision makes no new claim about
them. Parsing, formatting, nullable/Option/Result lifting and foreign wrappers are
separate. Fractional destinations remain #49. DEC-02's global numeric-name
reservation and the existing `short` value-identifier compatibility case are a
separate decision; this does not change that test or waive the issue's other
acceptance criteria. No API is adopted before this decision is reviewed and
merged.
